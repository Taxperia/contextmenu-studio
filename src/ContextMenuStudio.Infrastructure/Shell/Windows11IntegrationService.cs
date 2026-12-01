using System.IO;
using ContextMenuStudio.Core;
using ContextMenuStudio.Core.Abstractions;
using ContextMenuStudio.Core.Models;
using ContextMenuStudio.Infrastructure.Storage;
using Microsoft.Extensions.Logging;

namespace ContextMenuStudio.Infrastructure.Shell;

/// <summary>
/// Windows 11 integration:
/// - toggles the documented classic menu override ({86ca1aa0-...} InprocServer32 key)
/// - detects packaged (modern IExplorerCommand) context menu providers by reading
///   AppxManifest extensions of installed packages.
/// Modern menu entries cannot be created or removed through registry - the service is
/// honest about what is possible; the UI labels these entries as detection only.
/// </summary>
public sealed class Windows11IntegrationService
{
    private const string ClassicMenuOverridePath =
        @"Software\Classes\CLSID\{86ca1aa0-34aa-4e8b-a509-50c905bae2a2}\InprocServer32";

    private readonly IRegistryStore _registry;
    private readonly IEnvironmentInfo _environment;
    private readonly IBackupService _backup;
    private readonly ILogStore _log;
    private readonly ILogger<Windows11IntegrationService>? _logger;

    public Windows11IntegrationService(
        IRegistryStore registry,
        IEnvironmentInfo environment,
        IBackupService backup,
        ILogStore log,
        ILogger<Windows11IntegrationService>? logger = null)
    {
        _registry = registry;
        _environment = environment;
        _backup = backup;
        _log = log;
        _logger = logger;
    }

    /// <summary>True when Windows shows the classic (Windows 10 style) menu on Windows 11.</summary>
    public bool IsClassicMenuMode()
    {
        if (!_environment.IsWindows11OrLater)
        {
            return true; // Windows 10 only has the classic menu.
        }

        var path = RegistryPath.CurrentUser(ClassicMenuOverridePath);
        if (!_registry.KeyExists(path))
        {
            return false;
        }

        // The documented trick: the InprocServer32 key must exist with an EMPTY default value.
        var value = _registry.GetValues(path).FirstOrDefault(v => v.Name.Length == 0)?.AsString();
        return string.IsNullOrEmpty(value);
    }

    public async Task<OperationResult> SetClassicMenuModeAsync(bool useClassicMenu)
    {
        if (!_environment.IsWindows11OrLater)
        {
            return OperationResult.Fail(ResultErrorCode.Unsupported,
                "Classic menu mode only applies to Windows 11.");
        }

        var path = RegistryPath.CurrentUser(ClassicMenuOverridePath);
        var snapshot = _registry.CaptureKeyTree(RegistryPath.CurrentUser(
            @"Software\Classes\CLSID\{86ca1aa0-34aa-4e8b-a509-50c905bae2a2}"));

        var backup = await _backup.SaveSnapshotAsync(new BackupSnapshot
        {
            Reason = BackupReason.BeforeChange,
            Description = useClassicMenu
                ? "Enable classic context menu (Windows 11)"
                : "Restore default modern menu (Windows 11)",
            RegistryKeys = new List<RegistryKeySnapshot> { snapshot },
        });
        if (!backup.Success)
        {
            return OperationResult.Fail(ResultErrorCode.BackupFailed, backup.Message ?? "Backup failed");
        }

        if (useClassicMenu)
        {
            _registry.CreateKey(path);
            // Keep the default value empty - do not set any data.
        }
        else
        {
            _registry.DeleteKeyTree(RegistryPath.CurrentUser(
                @"Software\Classes\CLSID\{86ca1aa0-34aa-4e8b-a509-50c905bae2a2}"));
        }

        _log.Write(new LogRecord
        {
            Kind = LogEntryKind.RegistryWrite,
            Category = "Windows11",
            Message = useClassicMenu ? "Classic menu mode enabled" : "Classic menu mode disabled",
        });

        return OperationResult.Ok();
    }

    /// <summary>
    /// Detects installed packages that contribute Windows 11 modern context menu commands
    /// by scanning their AppxManifest for the windows.fileExplorerContextMenus extension.
    /// </summary>
    public IReadOnlyList<ModernMenuEntry> DetectModernMenuEntries()
    {
        var result = new List<ModernMenuEntry>();
        if (!_environment.IsWindows11OrLater)
        {
            return result;
        }

        try
        {
            var manager = new Windows.Management.Deployment.PackageManager();
            var packages = manager.FindPackagesForUser(string.Empty);
            foreach (var package in packages)
            {
                try
                {
                    var manifestPath = Path.Combine(package.InstalledPath, "AppxManifest.xml");
                    if (!File.Exists(manifestPath))
                    {
                        continue;
                    }

                    var manifest = File.ReadAllText(manifestPath);
                    if (!manifest.Contains("fileExplorerContextMenu", StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }

                    result.Add(new ModernMenuEntry
                    {
                        PackageFamilyName = package.Id.FamilyName,
                        DisplayName = package.DisplayName ?? package.Id.Name,
                        Publisher = package.PublisherDisplayName ?? string.Empty,
                        ManifestPath = manifestPath,
                    });
                }
                catch (Exception)
                {
                    // Packages unreadable by the current user are skipped silently (ACL).
                }
            }
        }
        catch (Exception ex)
        {
            _logger?.LogWarning(ex, "Modern menu detection failed");
        }

        return result;
    }
}

public sealed class ModernMenuEntry
{
    public string PackageFamilyName { get; init; } = string.Empty;
    public string DisplayName { get; init; } = string.Empty;
    public string Publisher { get; init; } = string.Empty;
    public string ManifestPath { get; init; } = string.Empty;
}
