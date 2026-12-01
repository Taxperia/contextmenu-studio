using System.IO;
using ContextMenuStudio.Core;
using ContextMenuStudio.Core.Abstractions;
using ContextMenuStudio.Core.Models;
using ContextMenuStudio.Infrastructure.Backup;
using ContextMenuStudio.Infrastructure.Custom;
using ContextMenuStudio.Infrastructure.Registry;
using ContextMenuStudio.Infrastructure.Shell;
using ContextMenuStudio.Infrastructure.Storage;
using Microsoft.Extensions.Logging;

namespace ContextMenuStudio.Infrastructure.Registry;

/// <summary>
/// Applies state changes and edits to discovered entries.
/// Every mutation: validates, backs up the affected keys, records undo state,
/// performs the write (HKCU in-process, HKLM through the elevated helper) and notifies the shell.
/// </summary>
public sealed class MenuManagementService : IMenuManagementService
{
    private readonly IRegistryStore _registry;
    private readonly IBackupService _backup;
    private readonly IHistoryService _history;
    private readonly IElevationService _elevation;
    private readonly IExplorerRefreshService _shell;
    private readonly ILogger<MenuManagementService>? _logger;

    public MenuManagementService(
        IRegistryStore registry,
        IBackupService backup,
        IHistoryService history,
        IElevationService elevation,
        IExplorerRefreshService shell,
        ILogger<MenuManagementService>? logger = null)
    {
        _registry = registry;
        _backup = backup;
        _history = history;
        _elevation = elevation;
        _shell = shell;
        _logger = logger;
    }

    public async Task<OperationResult> SetEnabledAsync(MenuEntry entry, bool enabled)
    {
        var guard = await GuardAsync(entry, enabled ? "enable" : "disable");
        if (!guard.Success)
        {
            return guard;
        }

        switch (entry.Kind)
        {
            case MenuKind.ShellExtension:
                return await SetShellExtensionEnabledAsync(entry, enabled);
            case MenuKind.SendToLink:
                return SetSendToEnabled(entry, enabled);
            case MenuKind.ShellNew:
                return OperationResult.Fail(ResultErrorCode.Unsupported,
                    "New menu entries can only be removed, not toggled.");
            default:
                return await SetVerbEnabledAsync(entry, enabled);
        }
    }

    public async Task<OperationResult> DeleteAsync(MenuEntry entry)
    {
        if (entry.IsProtected)
        {
            return OperationResult.Fail(ResultErrorCode.ProtectedEntry,
                $"'{entry.DisplayName}' is a protected Windows entry and cannot be deleted.");
        }

        var guard = await GuardAsync(entry, "delete");
        if (!guard.Success)
        {
            return guard;
        }

        switch (entry.Kind)
        {
            case MenuKind.SendToLink:
                return DeleteSendToLink(entry);
            default:
                return await DeleteRegistryEntryAsync(entry);
        }
    }

    public async Task<OperationResult> SetDisplayNameAsync(MenuEntry entry, string newDisplayName)
    {
        if (string.IsNullOrWhiteSpace(newDisplayName))
        {
            return OperationResult.Fail(ResultErrorCode.ValidationError, "The display name cannot be empty.");
        }

        if (entry.Kind == MenuKind.SendToLink)
        {
            return RenameSendToLink(entry, newDisplayName);
        }

        return await WriteVerbValueAsync(entry, "MUIVerb", newDisplayName, "rename");
    }

    public async Task<OperationResult> SetIconAsync(MenuEntry entry, string? iconPath, int iconIndex)
    {
        if (entry.Kind == MenuKind.SendToLink)
        {
            return OperationResult.Fail(ResultErrorCode.Unsupported,
                "Send To shortcut icons must be changed in the shortcut properties.");
        }

        if (string.IsNullOrWhiteSpace(iconPath))
        {
            return await WriteVerbValueAsync(entry, "Icon", null, "icon");
        }

        var value = iconIndex > 0 ? $"{iconPath},{iconIndex}" : iconPath;
        return await WriteVerbValueAsync(entry, "Icon", value, "icon");
    }

    public async Task<OperationResult> SetExtendedAsync(MenuEntry entry, bool showOnlyWithShift)
    {
        if (entry.Kind == MenuKind.SendToLink || entry.Kind == MenuKind.ShellExtension)
        {
            return OperationResult.Fail(ResultErrorCode.Unsupported,
                "The Shift only flag is supported for classic verb entries.");
        }

        return await WriteVerbValueAsync(entry, "Extended", showOnlyWithShift ? string.Empty : null, "extended");
    }

    public async Task<OperationResult> SetPositionAsync(MenuEntry entry, string? position)
    {
        if (position is not null && !position.Equals("Top", StringComparison.OrdinalIgnoreCase)
            && !position.Equals("Bottom", StringComparison.OrdinalIgnoreCase))
        {
            return OperationResult.Fail(ResultErrorCode.ValidationError, "Position must be 'Top' or 'Bottom'.");
        }

        return await WriteVerbValueAsync(entry, "Position", position, "position");
    }

    public async Task<OperationResult> ReorderAsync(MenuLocation location, IReadOnlyList<string> orderedVerbNames)
    {
        // Registry enumerates verbs alphabetically. App managed verbs carry a numeric
        // prefix (cms_###_Name) which yields a deterministic order in the real menu.
        var appVerbs = orderedVerbNames
            .Where(n => n.StartsWith(MenuLocations.AppVerbPrefix, StringComparison.OrdinalIgnoreCase))
            .ToList();
        if (appVerbs.Count == 0)
        {
            return OperationResult.Fail(ResultErrorCode.Unsupported,
                "Windows sorts third party verbs alphabetically; only ContextMenu Studio items can be reordered.");
        }

        var operations = new List<ElevatedRegistryOperation>();
        var renames = new List<(string OldName, string NewName)>();
        for (var i = 0; i < appVerbs.Count; i++)
        {
            var stripped = CommandBuilder.StripOrderPrefix(appVerbs[i]);
            var newName = $"{MenuLocations.AppVerbPrefix}{i + 1:D3}_{stripped}";
            if (!newName.Equals(appVerbs[i], StringComparison.Ordinal))
            {
                renames.Add((appVerbs[i], newName));
            }
        }

        // Key rename = capture + create + delete. Performed under the user classes root.
        var verbsRoot = location switch
        {
            MenuLocation.File => RegistryPath.CurrentUser(@"Software\Classes\*\shell"),
            MenuLocation.Folder => RegistryPath.CurrentUser(@"Software\Classes\Directory\shell"),
            MenuLocation.DesktopBackground => RegistryPath.CurrentUser(@"Software\Classes\Directory\Background\shell"),
            MenuLocation.Drive => RegistryPath.CurrentUser(@"Software\Classes\Drive\shell"),
            _ => RegistryPath.CurrentUser(@"Software\Classes\*\shell"),
        };

        foreach (var (oldName, newName) in renames)
        {
            var oldPath = verbsRoot.Join(oldName);
            var newPath = verbsRoot.Join(newName);
            var snapshot = _registry.CaptureKeyTree(oldPath);
            if (!snapshot.Existed)
            {
                continue;
            }

            operations.Add(new ElevatedRegistryOperation
            {
                Kind = "restoreKey",
                Path = newPath.ToString(),
                SnapshotJson = CmsJson.SerializeCompact(snapshot),
            });
            operations.Add(new ElevatedRegistryOperation { Kind = "deleteKey", Path = oldPath.ToString() });
        }

        if (operations.Count == 0)
        {
            return OperationResult.Ok();
        }

        var result = await _elevation.ExecuteAsync(operations, $"Reorder {renames.Count} items in {location}");
        if (result.Success)
        {
            _shell.NotifyMenusChanged();
            await _history.RecordAsync(new HistoryRecord
            {
                Operation = "Reorder",
                Target = location.ToString(),
                Detail = string.Join(" → ", renames.Select(r => $"{r.OldName} → {r.NewName}")),
                UndoSnapshotJson = CmsJson.SerializeCompact(new MutationPayload
                {
                    Before = renames.Select(r => _registry.CaptureKeyTree(verbsRoot.Join(r.NewName))).ToList(),
                    After = renames.Select(r => _registry.CaptureKeyTree(verbsRoot.Join(r.OldName))).ToList(),
                }),
            });
        }

        return result;
    }

    public async Task<Dictionary<string, bool>> CaptureEnabledStatesAsync(IEnumerable<MenuEntry> entries)
    {
        var result = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
        await Task.Yield();
        foreach (var entry in entries)
        {
            if (entry.Kind == MenuKind.ShellNew)
            {
                continue;
            }

            result[entry.Id] = entry.Enabled;
        }

        return result;
    }

    // ------------------------------------------------------------------ internals

    private async Task<OperationResult> GuardAsync(MenuEntry entry, string verb)
    {
        await Task.Yield();
        if (entry.KeyPath is null && entry.FilePath is null)
        {
            return OperationResult.Fail(ResultErrorCode.InvalidPath, "The entry has no registry key or file backing.");
        }

        if (entry.Kind == MenuKind.ShellNew && verb != "delete")
        {
            return OperationResult.Fail(ResultErrorCode.Unsupported, "New menu entries can only be removed.");
        }

        return OperationResult.Ok();
    }

    private async Task<OperationResult> SetVerbEnabledAsync(MenuEntry entry, bool enabled)
    {
        var (writePath, _) = ResolveWritePath(entry);
        if (writePath is null)
        {
            return OperationResult.Fail(ResultErrorCode.InvalidPath, "The entry has no writable registry location.");
        }

        // Back up exactly what we are about to change.
        var before = _registry.CaptureKeyTree(writePath);
        var backup = await _backup.SaveSnapshotAsync(new BackupSnapshot
        {
            Reason = BackupReason.BeforeChange,
            Description = $"{(enabled ? "Enable" : "Disable")} '{entry.DisplayName}'",
            RegistryKeys = new List<RegistryKeySnapshot> { before },
        });
        if (!backup.Success)
        {
            return OperationResult.Fail(ResultErrorCode.BackupFailed, backup.Message ?? "Backup failed");
        }

        var operation = enabled
            ? new ElevatedRegistryOperation { Kind = "deleteValue", Path = writePath.ToString(), ValueName = "LegacyDisable" }
            : new ElevatedRegistryOperation
            {
                Kind = "set",
                Path = writePath.ToString(),
                ValueName = "LegacyDisable",
                ValueType = "String",
                StringData = string.Empty,
            };

        var result = await _elevation.ExecuteAsync(new[] { operation },
            $"{(enabled ? "Enable" : "Disable")} '{entry.DisplayName}'");
        if (!result.Success)
        {
            return result;
        }

        _shell.NotifyMenusChanged();
        await _history.RecordAsync(new HistoryRecord
        {
            Operation = enabled ? "Enable" : "Disable",
            Target = entry.DisplayName,
            Detail = writePath.ToString(),
            UndoSnapshotJson = CmsJson.SerializeCompact(new MutationPayload
            {
                Before = new List<RegistryKeySnapshot> { enabled ? DisabledState(writePath) : before },
                After = new List<RegistryKeySnapshot> { enabled ? before : DisabledState(writePath) },
            }),
        });

        _logger?.LogInformation("{Action} verb {Path}", enabled ? "Enabled" : "Disabled", writePath);
        return OperationResult.Ok();
    }

    private static RegistryKeySnapshot DisabledState(RegistryPath path) => new()
    {
        Path = path.ToString(),
        Existed = true,
        Values = new List<RegistryValueData>
        {
            new() { Name = "LegacyDisable", Kind = RegistryValueKindKind.String, Data = string.Empty },
        },
    };

    private async Task<OperationResult> SetShellExtensionEnabledAsync(MenuEntry entry, bool enabled)
    {
        if (string.IsNullOrWhiteSpace(entry.Clsid))
        {
            return OperationResult.Fail(ResultErrorCode.ValidationError, "The handler has no CLSID.");
        }

        var blockedPath = RegistryPath.CurrentUser(MenuLocations.BlockedShellExtensionsUserPath);
        _registry.CreateKey(blockedPath);

        var before = _registry.CaptureKeyTree(blockedPath);
        var operation = enabled
            ? new ElevatedRegistryOperation { Kind = "deleteValue", Path = blockedPath.ToString(), ValueName = entry.Clsid }
            : new ElevatedRegistryOperation
            {
                Kind = "set",
                Path = blockedPath.ToString(),
                ValueName = entry.Clsid,
                ValueType = "String",
                StringData = entry.DisplayName,
            };

        var result = await _elevation.ExecuteAsync(new[] { operation },
            $"{(enabled ? "Enable" : "Disable")} shell extension '{entry.DisplayName}'");
        if (!result.Success)
        {
            return result;
        }

        // HKLM blocked entries also need removal for a full enable.
        if (enabled && entry.EffectiveHive == RegistryHiveKind.LocalMachine)
        {
            var machineBlocked = RegistryPath.LocalMachine(MenuLocations.BlockedShellExtensionsUserPath);
            if (_registry.KeyExists(machineBlocked))
            {
                var machineResult = await _elevation.ExecuteAsync(
                    new[]
                    {
                        new ElevatedRegistryOperation { Kind = "deleteValue", Path = machineBlocked.ToString(), ValueName = entry.Clsid },
                    }, $"Remove machine level block for '{entry.DisplayName}'");
                if (!machineResult.Success && machineResult.ErrorCode != ResultErrorCode.Cancelled)
                {
                    return machineResult;
                }
            }
        }

        _shell.NotifyMenusChanged();
        await _history.RecordAsync(new HistoryRecord
        {
            Operation = enabled ? "Enable" : "Disable",
            Target = entry.DisplayName,
            Detail = $"Shell extension {entry.Clsid}",
            UndoSnapshotJson = CmsJson.SerializeCompact(new MutationPayload { Before = new List<RegistryKeySnapshot> { before } }),
        });

        return OperationResult.Ok();
    }

    private OperationResult SetSendToEnabled(MenuEntry entry, bool enabled)
    {
        if (entry.FilePath is null || !File.Exists(entry.FilePath))
        {
            return OperationResult.Fail(ResultErrorCode.KeyNotFound, "The shortcut file no longer exists.");
        }

        try
        {
            var attributes = File.GetAttributes(entry.FilePath);
            File.SetAttributes(entry.FilePath,
                enabled ? attributes & ~FileAttributes.Hidden : attributes | FileAttributes.Hidden);
            _shell.NotifyMenusChanged();
            return OperationResult.Ok();
        }
        catch (IOException ex)
        {
            return OperationResult.Fail(ResultErrorCode.OperationFailed, "The shortcut attribute could not be changed.", ex.Message);
        }
    }

    private OperationResult RenameSendToLink(MenuEntry entry, string newName)
    {
        if (entry.FilePath is null || !File.Exists(entry.FilePath))
        {
            return OperationResult.Fail(ResultErrorCode.KeyNotFound, "The shortcut file no longer exists.");
        }

        var safeName = string.Join("_", newName.Split(Path.GetInvalidFileNameChars())).Trim();
        if (safeName.Length == 0)
        {
            return OperationResult.Fail(ResultErrorCode.ValidationError, "The name is not valid for a file.");
        }

        try
        {
            var newPath = Path.Combine(Path.GetDirectoryName(entry.FilePath)!, safeName + ".lnk");
            if (File.Exists(newPath) && !newPath.Equals(entry.FilePath, StringComparison.OrdinalIgnoreCase))
            {
                return OperationResult.Fail(ResultErrorCode.KeyAlreadyExists, "A shortcut with that name already exists.");
            }

            var payload = new MutationPayload
            {
                Files = new List<FileMutationRecord>
                {
                    new()
                    {
                        Path = entry.FilePath,
                        Before = File.ReadAllBytes(entry.FilePath),
                        After = null,
                    },
                },
            };

            File.Move(entry.FilePath, newPath);
            _shell.NotifyMenusChanged();
            _ = _history.RecordAsync(new HistoryRecord
            {
                Operation = "Rename",
                Target = entry.DisplayName,
                Detail = newPath,
                UndoSnapshotJson = CmsJson.SerializeCompact(payload),
            });
            return OperationResult.Ok();
        }
        catch (IOException ex)
        {
            return OperationResult.Fail(ResultErrorCode.OperationFailed, "The shortcut could not be renamed.", ex.Message);
        }
    }

    private OperationResult DeleteSendToLink(MenuEntry entry)
    {
        if (entry.FilePath is null || !File.Exists(entry.FilePath))
        {
            return OperationResult.Fail(ResultErrorCode.KeyNotFound, "The shortcut file no longer exists.");
        }

        try
        {
            var trashDirectory = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "ContextMenuStudio", "SendToTrash");
            Directory.CreateDirectory(trashDirectory);
            var trashPath = Path.Combine(trashDirectory, $"{Guid.NewGuid():N}.lnk");

            var payload = new MutationPayload
            {
                Files = new List<FileMutationRecord>
                {
                    new()
                    {
                        Path = entry.FilePath,
                        Before = File.ReadAllBytes(entry.FilePath),
                        After = null,
                    },
                },
            };

            File.Move(entry.FilePath, trashPath);
            _shell.NotifyMenusChanged();

            _ = _history.RecordAsync(new HistoryRecord
            {
                Operation = "Delete",
                Target = entry.DisplayName,
                Detail = $"Moved to {trashPath}",
                UndoSnapshotJson = CmsJson.SerializeCompact(payload),
            });
            return OperationResult.Ok();
        }
        catch (IOException ex)
        {
            return OperationResult.Fail(ResultErrorCode.OperationFailed, "The shortcut could not be deleted.", ex.Message);
        }
    }

    private async Task<OperationResult> DeleteRegistryEntryAsync(MenuEntry entry)
    {
        var (writePath, _) = ResolveWritePath(entry);
        if (writePath is null)
        {
            return OperationResult.Fail(ResultErrorCode.InvalidPath, "The entry has no writable registry location.");
        }

        var before = _registry.CaptureKeyTree(writePath);
        var backup = await _backup.SaveSnapshotAsync(new BackupSnapshot
        {
            Reason = BackupReason.BeforeChange,
            Description = $"Delete '{entry.DisplayName}'",
            RegistryKeys = new List<RegistryKeySnapshot> { before },
        });
        if (!backup.Success)
        {
            return OperationResult.Fail(ResultErrorCode.BackupFailed, backup.Message ?? "Backup failed");
        }

        var operation = new ElevatedRegistryOperation { Kind = "deleteKey", Path = writePath.ToString() };
        var result = await _elevation.ExecuteAsync(new[] { operation }, $"Delete '{entry.DisplayName}'");
        if (!result.Success)
        {
            return result;
        }

        _shell.NotifyMenusChanged();
        await _history.RecordAsync(new HistoryRecord
        {
            Operation = "Delete",
            Target = entry.DisplayName,
            Detail = writePath.ToString(),
            UndoSnapshotJson = CmsJson.SerializeCompact(new MutationPayload
            {
                Before = new List<RegistryKeySnapshot> { new() { Path = writePath.ToString(), Existed = false } },
                After = new List<RegistryKeySnapshot> { before },
            }),
        });

        _logger?.LogInformation("Deleted {Path}", writePath);
        return OperationResult.Ok();
    }

    private async Task<OperationResult> WriteVerbValueAsync(MenuEntry entry, string valueName, string? value, string operationName)
    {
        var (writePath, _) = ResolveWritePath(entry);
        if (writePath is null)
        {
            return OperationResult.Fail(ResultErrorCode.InvalidPath, "The entry has no writable registry location.");
        }

        var before = _registry.CaptureKeyTree(writePath);
        var backup = await _backup.SaveSnapshotAsync(new BackupSnapshot
        {
            Reason = BackupReason.BeforeChange,
            Description = $"{operationName} '{entry.DisplayName}'",
            RegistryKeys = new List<RegistryKeySnapshot> { before },
        });
        if (!backup.Success)
        {
            return OperationResult.Fail(ResultErrorCode.BackupFailed, backup.Message ?? "Backup failed");
        }

        var operation = value is null
            ? new ElevatedRegistryOperation { Kind = "deleteValue", Path = writePath.ToString(), ValueName = valueName }
            : new ElevatedRegistryOperation
            {
                Kind = "set",
                Path = writePath.ToString(),
                ValueName = valueName,
                ValueType = "String",
                StringData = value,
            };

        var result = await _elevation.ExecuteAsync(new[] { operation }, $"{operationName} '{entry.DisplayName}'");
        if (!result.Success)
        {
            return result;
        }

        _shell.NotifyMenusChanged();
        await _history.RecordAsync(new HistoryRecord
        {
            Operation = operationName,
            Target = entry.DisplayName,
            Detail = $"{valueName} = {value ?? "(deleted)"}",
            UndoSnapshotJson = CmsJson.SerializeCompact(new MutationPayload { Before = new List<RegistryKeySnapshot> { before } }),
        });

        return OperationResult.Ok();
    }

    /// <summary>Returns the path mutations must target and whether elevation is needed.</summary>
    internal static (RegistryPath? Path, bool NeedsElevation) ResolveWritePath(MenuEntry entry)
    {
        var key = entry.KeyPath;
        if (key is null)
        {
            return (null, false);
        }

        if (key.Hive != RegistryHiveKind.ClassesRoot)
        {
            return (key, key.Hive == RegistryHiveKind.LocalMachine);
        }

        if (entry.EffectiveHive == RegistryHiveKind.LocalMachine)
        {
            return (BackupService.ToMachineClasses(key), true);
        }

        return (key.ToUserClasses(), false);
    }
}
