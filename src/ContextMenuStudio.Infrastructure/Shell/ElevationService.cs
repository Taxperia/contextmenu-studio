using System.Diagnostics;
using System.IO;
using System.Security.Principal;
using ContextMenuStudio.Core;
using ContextMenuStudio.Core.Abstractions;
using ContextMenuStudio.Core.Models;
using ContextMenuStudio.Infrastructure.Registry;
using ContextMenuStudio.Infrastructure.Storage;
using Microsoft.Extensions.Logging;

namespace ContextMenuStudio.Infrastructure.Shell;

/// <summary>
/// Elevation is requested per operation, never for the whole app. The main process stays
/// asInvoker; batches that touch HKLM relaunch the app itself with
/// --apply-registry-ops, which performs the writes and exits.
/// </summary>
public sealed class ElevationService : IElevationService
{
    public const string ApplyArg = "--apply-registry-ops";

    private readonly string _exePath;
    private readonly IRegistryStore _store;
    private readonly ILogger<ElevationService>? _logger;

    public ElevationService(string exePath, IRegistryStore? store = null, ILogger<ElevationService>? logger = null)
    {
        _exePath = exePath;
        _store = store ?? new Registry.WindowsRegistryStore();
        _logger = logger;
    }

    public bool IsElevated
    {
        get
        {
            using var identity = WindowsIdentity.GetCurrent();
            var principal = new WindowsPrincipal(identity);
            return principal.IsInRole(WindowsBuiltInRole.Administrator);
        }
    }

    public bool RequiresElevation(IReadOnlyList<ElevatedRegistryOperation> operations)
    {
        foreach (var op in operations)
        {
            var path = RegistryPath.TryParse(op.Path);
            if (path is { Hive: RegistryHiveKind.LocalMachine })
            {
                return true;
            }
        }

        return false;
    }

    public async Task<OperationResult> ExecuteAsync(IReadOnlyList<ElevatedRegistryOperation> operations, string description)
    {
        if (operations.Count == 0)
        {
            return OperationResult.Ok();
        }

        if (!RequiresElevation(operations))
        {
            // No elevation needed: execute in-process against the injected store.
            ElevatedOperationExecutor.Apply(operations, _store, _logger);
            return OperationResult.Ok();
        }

        if (IsElevated)
        {
            ElevatedOperationExecutor.Apply(operations, _store, _logger);
            return OperationResult.Ok();
        }

        var batchFile = Path.Combine(Path.GetTempPath(), $"cms-ops-{Guid.NewGuid():N}.json");
        var resultFile = batchFile + ".result.json";

        try
        {
            var batch = new ElevatedBatch
            {
                Description = description,
                Operations = operations,
                ResultFile = resultFile,
            };
            await File.WriteAllTextAsync(batchFile, CmsJson.Serialize(batch));

            var start = new ProcessStartInfo
            {
                FileName = _exePath,
                Arguments = $"{ApplyArg} \"{batchFile}\"",
                UseShellExecute = true,
                Verb = "runas", // triggers the single UAC prompt
                WindowStyle = ProcessWindowStyle.Hidden,
            };

            _logger?.LogInformation("Requesting elevation for {Count} operations: {Description}", operations.Count, description);

            using var process = Process.Start(start);
            if (process is null)
            {
                return OperationResult.Fail(ResultErrorCode.OperationFailed, "The elevated helper could not be started.");
            }

            await process.WaitForExitAsync();

            if (process.ExitCode != 0)
            {
                var detail = File.Exists(resultFile) ? await File.ReadAllTextAsync(resultFile) : null;
                return OperationResult.Fail(ResultErrorCode.AccessDenied,
                    "The elevated operation did not complete.", detail ?? $"Exit code {process.ExitCode}");
            }

            return OperationResult.Ok();
        }
        catch (System.ComponentModel.Win32Exception ex) when (ex.NativeErrorCode == 1223)
        {
            // 1223 = ERROR_CANCELLED: the user declined the UAC prompt.
            _logger?.LogInformation("User cancelled the elevation prompt");
            return OperationResult.Fail(ResultErrorCode.Cancelled, "The administrator request was cancelled.");
        }
        catch (IOException ex)
        {
            _logger?.LogError(ex, "Elevation failed");
            return OperationResult.Fail(ResultErrorCode.OperationFailed, "The elevated operation failed.", ex.Message);
        }
        finally
        {
            TryDelete(batchFile);
            TryDelete(resultFile);
        }
    }

    private static void TryDelete(string file)
    {
        try
        {
            if (File.Exists(file))
            {
                File.Delete(file);
            }
        }
        catch (IOException)
        {
            // temp files are best effort
        }
    }
}

public sealed class ElevatedBatch
{
    public string Description { get; init; } = string.Empty;
    public IReadOnlyList<ElevatedRegistryOperation> Operations { get; init; } = Array.Empty<ElevatedRegistryOperation>();
    public string ResultFile { get; init; } = string.Empty;
}

/// <summary>
/// Applies an operation batch. Used in two places: in-process when no elevation is needed,
/// and inside the elevated helper process started with --apply-registry-ops.
/// </summary>
public static class ElevatedOperationExecutor
{
    public static int Apply(IReadOnlyList<ElevatedRegistryOperation> operations, IRegistryStore? store = null, ILogger? logger = null)
    {
        var reg = store ?? new WindowsRegistryStore();
        foreach (var op in operations)
        {
            var path = RegistryPath.TryParse(op.Path);
            if (path is null)
            {
                logger?.LogError("Elevated op skipped, invalid path {Path}", op.Path);
                return 2;
            }

            try
            {
                switch (op.Kind.ToLowerInvariant())
                {
                    case "set":
                        reg.SetValue(path, op.ValueName, DeserializeValue(op));
                        break;
                    case "createkey":
                        reg.CreateKey(path);
                        break;
                    case "deletekey":
                        reg.DeleteKeyTree(path);
                        break;
                    case "deletevalue":
                        reg.DeleteValue(path, op.ValueName);
                        break;
                    case "restorekey":
                        if (op.SnapshotJson is null)
                        {
                            return 3;
                        }

                        var snapshot = CmsJson.Deserialize<RegistryKeySnapshot>(op.SnapshotJson);
                        if (snapshot is null)
                        {
                            return 3;
                        }

                        reg.RestoreKeyTree(path, snapshot);
                        break;
                    default:
                        logger?.LogError("Unknown elevated op {Kind}", op.Kind);
                        return 4;
                }
            }
            catch (RegistryOperationException ex)
            {
                logger?.LogError(ex, "Elevated op failed on {Path}", op.Path);
                return 5;
            }
        }

        return 0;
    }

    public static async Task<int> ApplyFromFileAsync(string batchFile, ILogger? logger = null)
    {
        var json = await File.ReadAllTextAsync(batchFile);
        var batch = CmsJson.Deserialize<ElevatedBatch>(json);
        if (batch is null)
        {
            return 1;
        }

        var code = Apply(batch.Operations, null, logger);
        try
        {
            await File.WriteAllTextAsync(batch.ResultFile,
                CmsJson.SerializeCompact(new { success = code == 0, exitCode = code }));
        }
        catch (IOException)
        {
            // result file is best effort
        }

        return code;
    }

    private static RegistryValueData DeserializeValue(ElevatedRegistryOperation op)
    {
        var kind = op.ValueType switch
        {
            "DWord" => RegistryValueKindKind.DWord,
            "QWord" => RegistryValueKindKind.QWord,
            "ExpandString" => RegistryValueKindKind.ExpandString,
            "Binary" => RegistryValueKindKind.Binary,
            "MultiString" => RegistryValueKindKind.MultiString,
            _ => RegistryValueKindKind.String,
        };

        object data = kind switch
        {
            RegistryValueKindKind.DWord => op.IntData,
            RegistryValueKindKind.QWord => (long)op.IntData,
            RegistryValueKindKind.Binary => ParseHex(op.HexData),
            RegistryValueKindKind.MultiString => new[] { op.StringData ?? string.Empty },
            _ => op.StringData ?? string.Empty,
        };

        return new RegistryValueData { Name = op.ValueName, Kind = kind, Data = data };
    }

    private static byte[] ParseHex(string? hex)
    {
        if (string.IsNullOrEmpty(hex))
        {
            return Array.Empty<byte>();
        }

        var bytes = new byte[hex.Length / 2];
        for (var i = 0; i < bytes.Length; i++)
        {
            bytes[i] = Convert.ToByte(hex.Substring(i * 2, 2), 16);
        }

        return bytes;
    }
}
