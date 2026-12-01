using System.IO;
using ContextMenuStudio.Core;
using ContextMenuStudio.Core.Abstractions;
using ContextMenuStudio.Core.Models;
using ContextMenuStudio.Infrastructure.Custom;
using ContextMenuStudio.Infrastructure.Registry;
using ContextMenuStudio.Infrastructure.Shell;
using ContextMenuStudio.Infrastructure.Storage;
using Microsoft.Extensions.Logging;

namespace ContextMenuStudio.Infrastructure.Custom;

/// <summary>
/// User authored menu items. Definitions live in SQLite; applying installs classic
/// verb keys under HKCU\Software\Classes (no admin required), backed up and undoable.
/// </summary>
public sealed class CustomMenuService : ICustomMenuService
{
    private readonly IDatabase _database;
    private readonly IRegistryStore _registry;
    private readonly IBackupService _backup;
    private readonly IHistoryService _history;
    private readonly IElevationService _elevation;
    private readonly IExplorerRefreshService _shell;
    private readonly ILogStore _log;
    private readonly ILogger<CustomMenuService>? _logger;

    public CustomMenuService(
        IDatabase database,
        IRegistryStore registry,
        IBackupService backup,
        IHistoryService history,
        IElevationService elevation,
        IExplorerRefreshService shell,
        ILogStore log,
        ILogger<CustomMenuService>? logger = null)
    {
        _database = database;
        _registry = registry;
        _backup = backup;
        _history = history;
        _elevation = elevation;
        _shell = shell;
        _log = log;
        _logger = logger;
    }

    public async Task<IReadOnlyList<CustomMenuItem>> GetAllAsync()
    {
        var rows = await _database.QueryAsync("SELECT json FROM custom_items ORDER BY title COLLATE NOCASE");
        var items = new List<CustomMenuItem>(rows.Count);
        foreach (var row in rows)
        {
            var item = CmsJson.Deserialize<CustomMenuItem>((string)row["json"]!);
            if (item is not null)
            {
                items.Add(item);
            }
        }

        return items;
    }

    public async Task<OperationResult<CustomMenuItem>> SaveAsync(CustomMenuItem item, bool applyToRegistry)
    {
        var validation = await ValidateAsync(item);
        if (!validation.Value!.IsValid)
        {
            return OperationResult<CustomMenuItem>.Fail(
                ResultErrorCode.ValidationError,
                "The item has validation errors.",
                string.Join(Environment.NewLine, validation.Value.Errors));
        }

        item.ModifiedUtc = DateTime.UtcNow;
        if (string.IsNullOrEmpty(item.VerbName))
        {
            item.VerbName = await EnsureUniqueVerbNameAsync(MenuLocations.AppVerbPrefix + CustomMenuItem.BuildVerbName(item.Title));
        }

        var json = CmsJson.SerializeCompact(item);
        await _database.ExecuteAsync("""
            INSERT INTO custom_items (id, verb_name, title, enabled, modified_utc, json)
            VALUES (@id, @verb, @title, @enabled, @modified, @json)
            ON CONFLICT(id) DO UPDATE SET
                verb_name = excluded.verb_name,
                title = excluded.title,
                enabled = excluded.enabled,
                modified_utc = excluded.modified_utc,
                json = excluded.json
            """, new Dictionary<string, object?>
        {
            ["@id"] = item.Id,
            ["@verb"] = item.VerbName,
            ["@title"] = item.Title,
            ["@enabled"] = item.Enabled ? 1L : 0L,
            ["@modified"] = item.ModifiedUtc.ToString("O"),
            ["@json"] = json,
        });

        if (applyToRegistry)
        {
            var apply = await ApplyAsync(item);
            if (!apply.Success)
            {
                return OperationResult<CustomMenuItem>.FromFailure(apply);
            }
        }

        _log.Write(new LogRecord
        {
            Kind = LogEntryKind.Info,
            Category = "CustomMenu",
            Message = $"Saved custom item '{item.Title}'",
            Detail = item.Id,
        });

        return OperationResult<CustomMenuItem>.Ok(item);
    }

    public async Task<OperationResult> DeleteAsync(string itemId, bool removeFromRegistry)
    {
        var items = await GetAllAsync();
        var item = items.FirstOrDefault(i => i.Id == itemId);
        if (item is null)
        {
            return OperationResult.Fail(ResultErrorCode.KeyNotFound, "The item does not exist.");
        }

        if (removeFromRegistry)
        {
            var uninstall = await UninstallAsync(itemId);
            if (!uninstall.Success && uninstall.ErrorCode != ResultErrorCode.KeyNotFound)
            {
                return uninstall;
            }
        }

        await _database.ExecuteAsync(
            "DELETE FROM custom_items WHERE id = @id", new Dictionary<string, object?> { ["@id"] = itemId });
        return OperationResult.Ok();
    }

    public async Task<OperationResult<ValidationResult>> ValidateAsync(CustomMenuItem item)
    {
        await Task.Yield();
        var result = new ValidationResult();

        if (string.IsNullOrWhiteSpace(item.Title))
        {
            result.AddError("A title is required.");
        }

        if (item.Locations.Count == 0 && item.FileExtensions.Count == 0)
        {
            result.AddError("Select at least one location or file extension.");
        }

        switch (item.ActionType)
        {
            case CustomActionType.LaunchApplication:
            case CustomActionType.OpenFile:
            case CustomActionType.OpenFolder:
            case CustomActionType.RunBatFile:
            case CustomActionType.RunScriptFile:
                if (string.IsNullOrWhiteSpace(item.Command))
                {
                    result.AddError("A target path is required for this action type.");
                }
                else if (item.ActionType is CustomActionType.LaunchApplication && !File.Exists(item.Command)
                         && !item.Command.Contains('\\') && !item.Command.Contains('/')
                         && !Path.HasExtension(item.Command))
                {
                    result.AddError($"'{item.Command}' does not look like an executable file.");
                }
                else if (File.Exists(item.Command) is false && item.Command.Contains('\\'))
                {
                    result.AddWarning($"'{item.Command}' does not exist on this computer right now.");
                }
                break;

            case CustomActionType.OpenWebsite:
                if (string.IsNullOrWhiteSpace(item.Command)
                    || !(item.Command.StartsWith("http://", StringComparison.OrdinalIgnoreCase)
                         || item.Command.StartsWith("https://", StringComparison.OrdinalIgnoreCase)))
                {
                    result.AddError("A website address must start with http:// or https://.");
                }
                break;

            case CustomActionType.RunCmdCommand:
            case CustomActionType.RunPowerShellCommand:
                if (string.IsNullOrWhiteSpace(item.InlineCommand))
                {
                    result.AddError("An inline command is required.");
                }
                break;

            case CustomActionType.RunPythonScript:
                ValidateInterpreter(result, item.Command, "python.exe", "Python");
                break;
            case CustomActionType.RunNodeScript:
                ValidateInterpreter(result, item.Command, "node.exe", "Node.js");
                break;
        }

        if (item.HasSubItems && item.Locations.Count == 0)
        {
            result.AddError("Submenu items need at least one location like their parent.");
        }

        foreach (var sub in item.SubItems)
        {
            if (string.IsNullOrWhiteSpace(sub.Title))
            {
                result.AddError("Every sub item needs a title.");
            }

            if (string.IsNullOrWhiteSpace(sub.Command) && string.IsNullOrWhiteSpace(sub.InlineCommand))
            {
                result.AddError($"Sub item '{sub.Title}' has no command configured.");
            }
        }

        var build = CommandBuilder.Build(item);
        if (build.Success && build.Command is { Length: > 2000 })
        {
            result.AddWarning("The generated command is very long; Windows may truncate long commands.");
        }

        return OperationResult<ValidationResult>.Ok(result);
    }

    public async Task<OperationResult> ApplyAsync(CustomMenuItem item)
    {
        var operations = new List<ElevatedRegistryOperation>();
        var appliedPaths = new List<string>();

        var locations = new List<MenuLocation>(item.Locations);
        if (item.FileExtensions.Count > 0)
        {
            // Extension scoped items are registered per extension under SystemFileAssociations.
            locations.RemoveAll(l => l == MenuLocation.FileType);
            foreach (var ext in item.FileExtensions)
            {
                var normalized = MenuLocations.NormalizeExtension(ext);
                RegisterItem(operations, appliedPaths, item, MenuLocation.FileType, normalized, sub: null);
                foreach (var sub in item.SubItems)
                {
                    RegisterItem(operations, appliedPaths, item, MenuLocation.FileType, normalized, sub);
                }
            }
        }

        foreach (var location in locations)
        {
            if (!MenuLocations.CustomizableLocations.Contains(location) && location != MenuLocation.AllFilesystemObjects)
            {
                continue;
            }

            RegisterItem(operations, appliedPaths, item, location, fileExtension: null, sub: null);
            foreach (var sub in item.SubItems)
            {
                RegisterItem(operations, appliedPaths, item, location, fileExtension: null, sub);
            }
        }

        if (operations.Count == 0)
        {
            return OperationResult.Fail(ResultErrorCode.ValidationError, "No applicable location for this item.");
        }

        // Back up every parent verb key we are about to touch.
        var snapshot = new BackupSnapshot
        {
            Reason = BackupReason.BeforeChange,
            Description = $"Apply custom item '{item.Title}'",
        };
        foreach (var path in appliedPaths.Where(p => !p.Contains("\\shell\\", StringComparison.OrdinalIgnoreCase)))
        {
            var parsed = RegistryPath.TryParse(path);
            if (parsed is not null && _registry.KeyExists(parsed))
            {
                ((List<RegistryKeySnapshot>)snapshot.RegistryKeys).Add(_registry.CaptureKeyTree(parsed));
            }
        }

        var backup = await _backup.SaveSnapshotAsync(snapshot);
        if (!backup.Success)
        {
            return OperationResult.Fail(ResultErrorCode.BackupFailed, backup.Message ?? "Backup failed");
        }

        var result = await _elevation.ExecuteAsync(operations, $"Apply custom item '{item.Title}'");
        if (!result.Success)
        {
            return result;
        }

        item.AppliedRegistryPaths = appliedPaths;
        await _database.ExecuteAsync(
            "UPDATE custom_items SET json = @json WHERE id = @id",
            new Dictionary<string, object?> { ["@json"] = CmsJson.SerializeCompact(item), ["@id"] = item.Id });

        _shell.NotifyMenusChanged();
        _log.Write(new LogRecord
        {
            Kind = LogEntryKind.RegistryWrite,
            Category = "CustomMenu",
            Message = $"Applied '{item.Title}' to {appliedPaths.Count} keys",
        });

        return OperationResult.Ok();
    }

    public async Task<OperationResult> UninstallAsync(string itemId)
    {
        var items = await GetAllAsync();
        var item = items.FirstOrDefault(i => i.Id == itemId);
        if (item is null)
        {
            return OperationResult.Fail(ResultErrorCode.KeyNotFound, "The item does not exist.");
        }

        var operations = new List<ElevatedRegistryOperation>();
        foreach (var path in CollectAppliedPaths(item))
        {
            operations.Add(new ElevatedRegistryOperation { Kind = "deleteKey", Path = path });
        }

        if (operations.Count == 0)
        {
            return OperationResult.Fail(ResultErrorCode.KeyNotFound, "The item is not installed.");
        }

        // Back up before removing so uninstall is reversible.
        var snapshot = new BackupSnapshot
        {
            Reason = BackupReason.BeforeChange,
            Description = $"Uninstall custom item '{item.Title}'",
        };
        foreach (var op in operations.Take(4))
        {
            var parsed = RegistryPath.TryParse(op.Path);
            if (parsed is not null && _registry.KeyExists(parsed))
            {
                ((List<RegistryKeySnapshot>)snapshot.RegistryKeys).Add(_registry.CaptureKeyTree(parsed));
            }
        }

        await _backup.SaveSnapshotAsync(snapshot);

        var result = await _elevation.ExecuteAsync(operations, $"Uninstall custom item '{item.Title}'");
        if (!result.Success)
        {
            return result;
        }

        item.AppliedRegistryPaths.Clear();
        await _database.ExecuteAsync(
            "UPDATE custom_items SET json = @json WHERE id = @id",
            new Dictionary<string, object?> { ["@json"] = CmsJson.SerializeCompact(item), ["@id"] = item.Id });

        _shell.NotifyMenusChanged();
        return OperationResult.Ok();
    }

    public async Task<OperationResult<CustomMenuItem>> DuplicateAsync(string itemId)
    {
        var items = await GetAllAsync();
        var source = items.FirstOrDefault(i => i.Id == itemId);
        if (source is null)
        {
            return OperationResult<CustomMenuItem>.Fail(ResultErrorCode.KeyNotFound, "The item does not exist.");
        }

        var json = CmsJson.SerializeCompact(source);
        _ = CmsJson.Deserialize<CustomMenuItem>(json); // sanity check the round trip
        var copyId = Guid.NewGuid().ToString("N");

        // Deep copy mutable fields with fresh identity.
        var duplicate = new CustomMenuItem
        {
            Id = copyId,
            Title = source.Title + " (copy)",
            Description = source.Description,
            IconPath = source.IconPath,
            ActionType = source.ActionType,
            Command = source.Command,
            InlineCommand = source.InlineCommand,
            Arguments = source.Arguments,
            WorkingDirectory = source.WorkingDirectory,
            RunAsAdmin = source.RunAsAdmin,
            MultiFileBehavior = source.MultiFileBehavior,
            Locations = new List<MenuLocation>(source.Locations),
            FileExtensions = new List<string>(source.FileExtensions),
            ShowOnlyWithShift = source.ShowOnlyWithShift,
            Position = source.Position,
            Enabled = source.Enabled,
            SubItems = source.SubItems.Select(CloneSub).ToList(),
        };

        await SaveAsync(duplicate, applyToRegistry: false);
        return OperationResult<CustomMenuItem>.Ok(duplicate);
    }

    // ------------------------------------------------------------------ internals

    private static CustomMenuItem CloneSub(CustomMenuItem sub) => new()
    {
        Id = Guid.NewGuid().ToString("N"),
        Title = sub.Title,
        Description = sub.Description,
        IconPath = sub.IconPath,
        ActionType = sub.ActionType,
        Command = sub.Command,
        InlineCommand = sub.InlineCommand,
        Arguments = sub.Arguments,
        WorkingDirectory = sub.WorkingDirectory,
        RunAsAdmin = sub.RunAsAdmin,
        MultiFileBehavior = sub.MultiFileBehavior,
        ShowOnlyWithShift = sub.ShowOnlyWithShift,
    };

    private void RegisterItem(
        List<ElevatedRegistryOperation> operations,
        List<string> appliedPaths,
        CustomMenuItem item,
        MenuLocation location,
        string? fileExtension,
        CustomMenuItem? sub)
    {
        var target = sub ?? item;
        var build = CommandBuilder.Build(target);
        if (!build.Success)
        {
            throw new CmsException(ResultErrorCode.ValidationError,
                $"Command for '{target.Title}' could not be built: {build.Error}");
        }

        var root = MenuLocations.GetUserVerbRoot(location, fileExtension);
        var verbName = sub is null
            ? item.VerbName
            : $"{item.VerbName}\\shell\\{MenuLocations.AppVerbPrefix}{CustomMenuItem.BuildVerbName(sub.Title)}";

        var verbPath = root.Join(verbName);
        appliedPaths.Add(verbPath.ToString());

        // MUIVerb is the documented display name value for verbs.
        Add(operations, verbPath, "MUIVerb", sub is null ? item.Title : sub.Title);
        if (build.Command!.Length > 0)
        {
            Add(operations, verbPath.Join("command"), "", build.Command);
        }

        if (!string.IsNullOrEmpty(build.WorkingDirectory))
        {
            Add(operations, verbPath.Join("command"), "WorkingDirectory", build.WorkingDirectory);
        }

        if (!string.IsNullOrEmpty(sub?.IconPath ?? item.IconPath))
        {
            Add(operations, verbPath, "Icon", sub?.IconPath ?? item.IconPath);
        }

        if (!string.IsNullOrEmpty(target.Description))
        {
            Add(operations, verbPath, "Description", target.Description);
        }

        if (target.RunAsAdmin)
        {
            Add(operations, verbPath, "HasLUAShield", string.Empty);
        }

        if (target.ShowOnlyWithShift)
        {
            Add(operations, verbPath, "Extended", string.Empty);
        }

        if (sub is null)
        {
            if (item.HasSubItems)
            {
                // SubCommands value (may be empty) turns the verb into a submenu container.
                Add(operations, verbPath, "SubCommands", string.Empty);
            }

            if (item.Position is "Top" or "Bottom")
            {
                Add(operations, verbPath, "Position", item.Position);
            }

            if (!item.Enabled)
            {
                Add(operations, verbPath, "LegacyDisable", string.Empty);
            }
        }

        if (sub is null)
        {
            // Remember the verbs root so uninstall covers all locations even if edits moved things.
            appliedPaths.Add(root.Join(item.VerbName).ToString());
        }
    }

    private static void Add(
        List<ElevatedRegistryOperation> operations, RegistryPath path, string valueName, string? data)
    {
        operations.Add(new ElevatedRegistryOperation
        {
            Kind = "set",
            Path = path.ToString(),
            ValueName = valueName,
            ValueType = "String",
            StringData = data ?? string.Empty,
        });
    }

    private List<string> CollectAppliedPaths(CustomMenuItem item)
    {
        if (item.AppliedRegistryPaths.Count > 0)
        {
            return item.AppliedRegistryPaths.Distinct().ToList();
        }

        // Fallback: compute from current configuration.
        var paths = new List<string>();
        var locations = new List<MenuLocation>(item.Locations);
        foreach (var location in locations)
        {
            if (MenuLocations.CustomizableLocations.Contains(location))
            {
                paths.Add(MenuLocations.GetUserVerbRoot(location).Join(item.VerbName).ToString());
            }
        }

        foreach (var ext in item.FileExtensions)
        {
            paths.Add(MenuLocations.GetUserVerbRoot(MenuLocation.FileType, ext).Join(item.VerbName).ToString());
        }

        return paths;
    }

    private async Task<string> EnsureUniqueVerbNameAsync(string baseName)
    {
        var taken = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var rows = await _database.QueryAsync("SELECT verb_name FROM custom_items");
        foreach (var row in rows)
        {
            if (row["verb_name"] is string v)
            {
                taken.Add(v);
            }
        }

        var candidate = baseName;
        var suffix = 2;
        while (taken.Contains(candidate))
        {
            candidate = $"{baseName}_{suffix++}";
        }

        return candidate;
    }

    private static void ValidateInterpreter(ValidationResult result, string command, string defaultExe, string label)
    {
        var exe = string.IsNullOrWhiteSpace(command) ? defaultExe : command;
        if (exe.Contains('\\') && !File.Exists(exe))
        {
            result.AddError($"{label} executable '{exe}' was not found.");
        }
        else if (!exe.Contains('\\') && exe != defaultExe)
        {
            var onPath = FindOnPath(exe);
            if (onPath is null)
            {
                result.AddWarning($"{label} executable '{exe}' was not found on PATH; the menu item may fail.");
            }
        }
    }

    internal static string? FindOnPath(string fileName)
    {
        var paths = (Environment.GetEnvironmentVariable("PATH") ?? string.Empty)
            .Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        foreach (var dir in paths)
        {
            try
            {
                var candidate = Path.Combine(dir, fileName);
                if (File.Exists(candidate))
                {
                    return candidate;
                }
            }
            catch (ArgumentException)
            {
                // ignore malformed PATH entries
            }
        }

        return null;
    }
}
