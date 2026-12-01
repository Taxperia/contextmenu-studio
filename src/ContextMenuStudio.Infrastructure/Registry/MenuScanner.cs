using System.IO;
using ContextMenuStudio.Core.Abstractions;
using ContextMenuStudio.Core.Models;
using ContextMenuStudio.Core;
using MsReg = Microsoft.Win32;

namespace ContextMenuStudio.Infrastructure.Registry;

/// <summary>
/// Enumerates every managed context menu location from the merged HKCR view,
/// resolving display names, commands, icons, enabled state and origin.
/// </summary>
public sealed class MenuScanner : IMenuScanner
{
    private readonly IRegistryStore _store;
    private readonly ILogStore? _log;

    public MenuScanner(IRegistryStore store, ILogStore? log = null)
    {
        _store = store;
        _log = log;
    }

    public Task<IReadOnlyList<MenuEntry>> ScanAsync(IProgressSink progress, ScanOptions? options = null)
    {
        var opt = options ?? new ScanOptions();
        var rootKeys = MenuLocations.LocationRoots
            .Where(lr => opt.OnlyLocations is null || opt.OnlyLocations.Contains(lr.Location))
            .ToList();

        var entries = new List<MenuEntry>();
        var total = rootKeys.Count
            + (opt.IncludeSendTo ? 1 : 0)
            + (opt.IncludeNewMenu ? 1 : 0)
            + 1; // SystemFileAssociations pass
        var done = 0;

        foreach (var lr in rootKeys)
        {
            progress.CancellationToken.ThrowIfCancellationRequested();
            ScanLocationRoot(lr, opt, entries);
            progress.Report((int)(++done * 100.0 / total), lr.ClassKey);
        }

        progress.CancellationToken.ThrowIfCancellationRequested();
        ScanFileAssociations(opt, entries);
        progress.Report((int)(++done * 100.0 / total), "SystemFileAssociations");

        if (opt.IncludeSendTo)
        {
            progress.CancellationToken.ThrowIfCancellationRequested();
            entries.AddRange(ScanSendTo());
            progress.Report((int)(++done * 100.0 / total), "SendTo");
        }

        if (opt.IncludeNewMenu)
        {
            progress.CancellationToken.ThrowIfCancellationRequested();
            entries.AddRange(ScanNewMenu(progress));
            progress.Report(100, "New menu");
        }

        _log?.Write(new LogRecord
        {
            Kind = LogEntryKind.Info,
            Category = "Scanner",
            Message = $"Scan finished: {entries.Count} entries",
        });

        return Task.FromResult<IReadOnlyList<MenuEntry>>(entries);
    }

    public Task<IReadOnlyList<MenuEntry>> ScanLocationAsync(MenuLocation location, IProgressSink progress)
    {
        var options = new ScanOptions { OnlyLocations = new List<MenuLocation> { location } };
        return ScanAsync(progress, options);
    }

    // ---------------------------------------------------------------- verbs

    private void ScanLocationRoot(MenuLocations.LocationRoot root, ScanOptions opt, List<MenuEntry> entries)
    {
        var verbsRoot = RegistryPath.ClassesRoot(root.ClassKey + root.ShellSuffix, opt.View);
        foreach (var verbName in _store.GetSubKeyNames(verbsRoot))
        {
            if (string.IsNullOrEmpty(verbName))
            {
                continue;
            }

            var verbPath = verbsRoot.Join(verbName);
            var entry = BuildVerbEntry(verbPath, verbName, root.Location, opt, fileExtension: null, depth: 0);
            if (entry is not null)
            {
                entries.Add(entry);
            }
        }

        if (opt.IncludeShellExtensions && root.ShellexSuffix is not null)
        {
            ScanShellexHandlers(root, opt, entries);
        }
    }

    private MenuEntry? BuildVerbEntry(
        RegistryPath verbPath, string verbName, MenuLocation location,
        ScanOptions opt, string? fileExtension, int depth)
    {
        if (!_store.KeyExists(verbPath))
        {
            return null;
        }

        var values = _store.GetValues(verbPath);
        var byName = new Dictionary<string, RegistryValueData>(StringComparer.OrdinalIgnoreCase);
        foreach (var v in values)
        {
            byName[v.Name] = v;
        }

        var hasCommand = _store.KeyExists(verbPath.Join("command"));
        var commandKey = hasCommand
            ? _store.GetValues(verbPath.Join("command")).FirstOrDefault(v => v.Name.Length == 0)
            : null;
        var command = IndirectStringResolver.Expand(commandKey?.AsString());

        // A verb is only actionable when it has a command or delegates through SubCommands.
        var hasSubCommands = byName.ContainsKey("SubCommands");
        if (!hasCommand && !hasSubCommands && depth == 0)
        {
            var subShells = _store.GetSubKeyNames(verbPath.Join("shell"));
            if (subShells.Length == 0)
            {
                return null;
            }
        }

        var rawDisplay = byName.TryGetValue("MUIVerb", out var mui)
            ? IndirectStringResolver.Resolve(mui.AsString())
            : (byName.TryGetValue("", out var def) ? IndirectStringResolver.Resolve(def.AsString()) : string.Empty);
        if (string.IsNullOrWhiteSpace(rawDisplay))
        {
            rawDisplay = verbName;
        }

        var iconRaw = byName.TryGetValue("Icon", out var icon) ? icon.AsString() : null;
        var (iconPath, iconIndex) = ParseIcon(iconRaw);

        var hasLegacyDisable = byName.ContainsKey("LegacyDisable");
        var isProgrammatic = byName.ContainsKey("ProgrammaticAccessOnly");

        var target = CommandTargetResolver.Resolve(command);
        var origin = ClassifyVerbOrigin(verbName, command, target, verbPath);
        var children = depth < 2 && opt.IncludeChildren
            ? ScanChildVerbs(verbPath, location, fileExtension, depth + 1, origin)
            : new List<MenuEntry>();

        return new MenuEntry
        {
            Id = MenuEntry.CreateId(verbPath),
            KeyPath = verbPath,
            Location = location,
            Kind = depth == 0 ? MenuKind.StaticVerb : MenuKind.SubVerb,
            KeyName = verbName,
            DisplayName = rawDisplay,
            RawDisplayValue = byName.TryGetValue("", out var dv) ? dv.AsString() : null,
            Command = command.Length > 0 ? command : null,
            CommandTarget = target,
            IconPath = iconPath,
            IconIndex = iconIndex,
            Enabled = !hasLegacyDisable,
            ProgrammaticAccessOnly = isProgrammatic,
            Origin = origin,
            IsProtected = IsProtectedVerb(verbName, origin, target),
            FileExtension = fileExtension,
            Extended = byName.ContainsKey("Extended"),
            Position = byName.TryGetValue("Position", out var pos) ? pos.AsString() : null,
            EffectiveHive = ResolveEffectiveHive(verbPath),
            Children = children,
        };
    }

    private List<MenuEntry> ScanChildVerbs(
        RegistryPath verbPath, MenuLocation location, string? fileExtension, int depth, ItemOrigin parentOrigin)
    {
        var result = new List<MenuEntry>();
        var childShell = verbPath.Join("shell");
        foreach (var childName in _store.GetSubKeyNames(childShell))
        {
            var childPath = childShell.Join(childName);
            var entry = BuildVerbEntry(childPath, childName, location, new ScanOptions(), fileExtension, depth);
            if (entry is not null)
            {
                // Children inherit the parent's identity for origin/protection purposes.
                entry = entry with { Origin = parentOrigin, IsProtected = parentOrigin == ItemOrigin.WindowsBuiltIn };
                result.Add(entry);
            }
        }

        return result;
    }

    // ------------------------------------------------------------- shellex

    private void ScanShellexHandlers(MenuLocations.LocationRoot root, ScanOptions opt, List<MenuEntry> entries)
    {
        var shellexRoot = RegistryPath.ClassesRoot(root.ClassKey + root.ShellexSuffix, opt.View);
        foreach (var handlerName in _store.GetSubKeyNames(shellexRoot))
        {
            var handlerPath = shellexRoot.Join(handlerName);
            var clsidValue = _store.GetValues(handlerPath).FirstOrDefault(v => v.Name.Length == 0)?.AsString();
            if (string.IsNullOrWhiteSpace(clsidValue) || !clsidValue.StartsWith('{'))
            {
                // Non CLSID named handlers exist (e.g. named COM categories); keep raw name.
                clsidValue = handlerName.StartsWith('{') ? handlerName : clsidValue;
            }

            var clsidInfo = ResolveClsid(clsidValue);
            var isBlocked = IsClsidBlocked(clsidValue);

            var appliesTo = _store.GetValues(handlerPath)
                .FirstOrDefault(v => string.Equals(v.Name, "AppliesTo", StringComparison.OrdinalIgnoreCase))?.AsString();

            entries.Add(new MenuEntry
            {
                Id = MenuEntry.CreateId(handlerPath),
                KeyPath = handlerPath,
                Location = root.Location,
                Kind = MenuKind.ShellExtension,
                KeyName = handlerName,
                DisplayName = clsidInfo.DisplayName ?? handlerName,
                Command = clsidInfo.ServerPath,
                CommandTarget = clsidInfo.ServerPath,
                IconPath = clsidInfo.IconPath,
                Enabled = !isBlocked,
                Clsid = clsidValue,
                Origin = clsidInfo.Origin,
                IsProtected = KnownShellClsids.IsSystemObjectClsid(clsidValue ?? string.Empty),
                EffectiveHive = ResolveEffectiveHive(handlerPath),
                AppliesTo = string.IsNullOrWhiteSpace(appliesTo) ? null : appliesTo,
            });
        }
    }

    private sealed record ClsidInfo(string? DisplayName, string? ServerPath, string? IconPath, ItemOrigin Origin);

    private ClsidInfo ResolveClsid(string? clsid)
    {
        if (string.IsNullOrWhiteSpace(clsid) || !clsid.StartsWith('{'))
        {
            return new ClsidInfo(null, null, null, ItemOrigin.ThirdParty);
        }

        var clsidKey = RegistryPath.ClassesRoot($@"CLSID\{clsid}");
        if (!_store.KeyExists(clsidKey))
        {
            return new ClsidInfo(KnownShellClsids.Names.GetValueOrDefault(clsid), null, null, ItemOrigin.ThirdParty);
        }

        var displayName = _store.GetValues(clsidKey).FirstOrDefault(v => v.Name.Length == 0)?.AsString()
            ?? KnownShellClsids.Names.GetValueOrDefault(clsid);

        string? server = null;
        foreach (var serverKey in new[] { "InprocServer32", "LocalServer32", "InprocServer" })
        {
            var p = clsidKey.Join(serverKey);
            var v = _store.GetValues(p).FirstOrDefault(x => x.Name.Length == 0)?.AsString();
            if (!string.IsNullOrWhiteSpace(v))
            {
                server = IndirectStringResolver.Expand(v);
                break;
            }
        }

        var origin = ItemOrigin.ThirdParty;
        var approved = _store.KeyExists(
            RegistryPath.LocalMachine(MenuLocations.ApprovedShellExtensionsPath))
            && _store.GetValues(RegistryPath.LocalMachine(MenuLocations.ApprovedShellExtensionsPath))
                .Any(v => string.Equals(v.Name, clsid, StringComparison.OrdinalIgnoreCase));
        if (approved && server is not null
            && server.StartsWith(Environment.GetFolderPath(Environment.SpecialFolder.Windows), StringComparison.OrdinalIgnoreCase))
        {
            origin = ItemOrigin.WindowsBuiltIn;
        }

        var icon = _store.GetValues(clsidKey.Join("DefaultIcon")).FirstOrDefault(v => v.Name.Length == 0)?.AsString();
        var (iconPath, _) = ParseIcon(icon is null ? null : IndirectStringResolver.Expand(icon));

        return new ClsidInfo(displayName, server, iconPath, origin);
    }

    private bool IsClsidBlocked(string? clsid)
    {
        if (string.IsNullOrWhiteSpace(clsid))
        {
            return false;
        }

        foreach (var blocked in new[]
                 {
                     RegistryPath.CurrentUser(MenuLocations.BlockedShellExtensionsUserPath),
                     RegistryPath.LocalMachine(MenuLocations.BlockedShellExtensionsUserPath),
                 })
        {
            var values = _store.GetValues(blocked);
            if (values.Any(v => string.Equals(v.Name, clsid, StringComparison.OrdinalIgnoreCase)))
            {
                return true;
            }
        }

        return false;
    }

    // -------------------------------------------------- file type specific

    private void ScanFileAssociations(ScanOptions opt, List<MenuEntry> entries)
    {
        var sfaRoot = RegistryPath.ClassesRoot("SystemFileAssociations", opt.View);
        foreach (var ext in _store.GetSubKeyNames(sfaRoot))
        {
            if (!ext.StartsWith('.'))
            {
                continue;
            }

            progressSafe(ext);
            foreach (var suffix in new[] { "\\shell", "\\shellex\\ContextMenuHandlers" })
            {
                var branchRoot = sfaRoot.Join(ext + suffix);
                foreach (var name in _store.GetSubKeyNames(branchRoot))
                {
                    var path = branchRoot.Join(name);
                    if (suffix.Contains("shell", StringComparison.OrdinalIgnoreCase) && !suffix.Contains("shellex", StringComparison.OrdinalIgnoreCase))
                    {
                        var entry = BuildVerbEntry(path, name, MenuLocation.FileType, opt, ext, depth: 0);
                        if (entry is not null)
                        {
                            entries.Add(entry);
                        }
                    }
                    else
                    {
                        var clsid = _store.GetValues(path).FirstOrDefault(v => v.Name.Length == 0)?.AsString();
                        var clsidInfo = ResolveClsid(clsid);
                        entries.Add(new MenuEntry
                        {
                            Id = MenuEntry.CreateId(path),
                            KeyPath = path,
                            Location = MenuLocation.FileType,
                            Kind = MenuKind.ShellExtension,
                            KeyName = name,
                            DisplayName = clsidInfo.DisplayName ?? name,
                            Command = clsidInfo.ServerPath,
                            CommandTarget = clsidInfo.ServerPath,
                            IconPath = clsidInfo.IconPath,
                            Enabled = !IsClsidBlocked(clsid),
                            Clsid = clsid,
                            Origin = clsidInfo.Origin,
                            FileExtension = ext,
                            EffectiveHive = ResolveEffectiveHive(path),
                        });
                    }
                }
            }
        }
    }

    private void progressSafe(string ext)
    {
        // Per extension progress is not tracked; kept for trace logging hooks.
    }

    // ---------------------------------------------------------------- send to

    private List<MenuEntry> ScanSendTo()
    {
        var result = new List<MenuEntry>();
        var sendToDir = Environment.GetFolderPath(Environment.SpecialFolder.SendTo);
        if (!Directory.Exists(sendToDir))
        {
            return result;
        }

        foreach (var file in Directory.EnumerateFiles(sendToDir, "*.lnk"))
        {
            var target = ShortcutResolver.ResolveTarget(file);
            var isHidden = (File.GetAttributes(file) & FileAttributes.Hidden) != 0;
            var origin = ClassifySendToOrigin(target);
            result.Add(new MenuEntry
            {
                Id = MenuEntry.CreateIdForFile(file),
                FilePath = file,
                Location = MenuLocation.SendTo,
                Kind = MenuKind.SendToLink,
                KeyName = Path.GetFileNameWithoutExtension(file),
                DisplayName = Path.GetFileNameWithoutExtension(file),
                Command = target,
                CommandTarget = target,
                Enabled = !isHidden,
                Origin = origin,
                EffectiveHive = RegistryHiveKind.CurrentUser,
            });
        }

        return result;
    }

    private static ItemOrigin ClassifySendToOrigin(string? target)
    {
        if (string.IsNullOrWhiteSpace(target))
        {
            return ItemOrigin.ThirdParty;
        }

        if (target.StartsWith("shell:", StringComparison.OrdinalIgnoreCase)
            || target.Contains("::{", StringComparison.OrdinalIgnoreCase))
        {
            return ItemOrigin.WindowsBuiltIn;
        }

        var winDir = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        var expanded = IndirectStringResolver.Expand(target);
        return expanded.StartsWith(winDir, StringComparison.OrdinalIgnoreCase)
            ? ItemOrigin.WindowsBuiltIn
            : ItemOrigin.ThirdParty;
    }

    // ---------------------------------------------------------------- new menu

    private List<MenuEntry> ScanNewMenu(IProgressSink progress)
    {
        var result = new List<MenuEntry>();
        var classesRoot = RegistryPath.ClassesRoot(string.Empty);
        var extensions = _store.GetSubKeyNames(classesRoot).Where(k => k.StartsWith('.')).ToList();
        var total = Math.Max(1, extensions.Count);

        for (var i = 0; i < extensions.Count; i++)
        {
            if ((i & 0x3F) == 0)
            {
                progress.CancellationToken.ThrowIfCancellationRequested();
                progress.Report((int)(i * 100.0 / total), extensions[i]);
            }

            var ext = extensions[i];
            var extPath = classesRoot.Join(ext);
            var entry = BuildShellNewEntry(extPath, ext, progId: null);
            if (entry is not null)
            {
                result.Add(entry);
            }

            var progId = _store.GetValues(extPath).FirstOrDefault(v => v.Name.Length == 0)?.AsString();
            if (!string.IsNullOrWhiteSpace(progId) && progId != ext)
            {
                var progIdPath = RegistryPath.ClassesRoot(progId);
                var progEntry = BuildShellNewEntry(progIdPath, ext, progId);
                if (progEntry is not null)
                {
                    result.Add(progEntry);
                }
            }
        }

        return result;
    }

    private MenuEntry? BuildShellNewEntry(RegistryPath ownerPath, string ext, string? progId)
    {
        var shellNewPath = ownerPath.Join("ShellNew");
        if (!_store.KeyExists(shellNewPath))
        {
            return null;
        }

        var values = _store.GetValues(shellNewPath);
        var hasContent = values.Any(v =>
            v.Name.Length == 0
            || string.Equals(v.Name, "NullFile", StringComparison.OrdinalIgnoreCase)
            || string.Equals(v.Name, "FileName", StringComparison.OrdinalIgnoreCase)
            || string.Equals(v.Name, "Data", StringComparison.OrdinalIgnoreCase)
            || !string.IsNullOrEmpty(v.AsString()));
        if (!hasContent)
        {
            return null;
        }

        var fileName = values.FirstOrDefault(v => string.Equals(v.Name, "FileName", StringComparison.OrdinalIgnoreCase))?.AsString();
        var command = values.FirstOrDefault(v => string.Equals(v.Name, "Command", StringComparison.OrdinalIgnoreCase))?.AsString();
        var template = fileName is null ? null : IndirectStringResolver.Expand(fileName);

        var ownerName = progId is null
            ? ext
            : (_store.GetValues(ownerPath).FirstOrDefault(v => v.Name.Length == 0)?.AsString() ?? progId);
        if (string.IsNullOrWhiteSpace(ownerName))
        {
            ownerName = ext;
        }

        var hive = progId is null
            ? ResolveEffectiveHive(shellNewPath)
            : ResolveEffectiveHive(ownerPath);

        return new MenuEntry
        {
            Id = MenuEntry.CreateId(shellNewPath),
            KeyPath = shellNewPath,
            Location = MenuLocation.NewMenu,
            Kind = MenuKind.ShellNew,
            KeyName = ext,
            DisplayName = ownerName,
            Command = template ?? command,
            CommandTarget = template ?? command,
            FileExtension = ext,
            Enabled = true,
            Origin = ClassifyShellNewOrigin(template, command, hive),
            EffectiveHive = hive,
        };
    }

    private static ItemOrigin ClassifyShellNewOrigin(string? template, string? command, RegistryHiveKind hive)
    {
        var winDir = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        var probe = template ?? command;
        if (probe is not null && IndirectStringResolver.Expand(probe).StartsWith(winDir, StringComparison.OrdinalIgnoreCase))
        {
            return ItemOrigin.WindowsBuiltIn;
        }

        return hive == RegistryHiveKind.CurrentUser ? ItemOrigin.ThirdParty : ItemOrigin.WindowsBuiltIn;
    }

    // ---------------------------------------------------------------- helpers

    internal RegistryHiveKind ResolveEffectiveHive(RegistryPath hkcrPath)
    {
        var user = hkcrPath.ToUserClasses();
        if (_store.KeyExists(user))
        {
            return RegistryHiveKind.CurrentUser;
        }

        var machineSub = hkcrPath.SubKey.StartsWith(RegistryPath.HkcrRoot + "\\", StringComparison.OrdinalIgnoreCase)
            ? hkcrPath.SubKey[(RegistryPath.HkcrRoot.Length + 1)..]
            : hkcrPath.SubKey;
        if (_store.KeyExists(RegistryPath.LocalMachine($@"Software\Classes\{machineSub}")))
        {
            return RegistryHiveKind.LocalMachine;
        }

        // Writes under HKCU\Software\Classes always merge into HKCR, so default to user scope.
        return RegistryHiveKind.CurrentUser;
    }

    private ItemOrigin ClassifyVerbOrigin(string verbName, string command, string? target, RegistryPath verbPath)
    {
        if (verbName.StartsWith(MenuLocations.AppVerbPrefix, StringComparison.OrdinalIgnoreCase))
        {
            return ItemOrigin.AppManaged;
        }

        var winDir = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        var isWindowsTarget = target is not null
            && (target.StartsWith(winDir, StringComparison.OrdinalIgnoreCase) || target.StartsWith("shell:", StringComparison.OrdinalIgnoreCase));
        if (KnownShellClsids.WindowsVerbNames.Contains(verbName) && (isWindowsTarget || string.IsNullOrWhiteSpace(command)))
        {
            return ItemOrigin.WindowsBuiltIn;
        }

        return ItemOrigin.ThirdParty;
    }

    private static bool IsProtectedVerb(string verbName, ItemOrigin origin, string? target)
    {
        if (origin != ItemOrigin.WindowsBuiltIn)
        {
            return false;
        }

        return verbName.Equals("open", StringComparison.OrdinalIgnoreCase)
            || verbName.Equals("runas", StringComparison.OrdinalIgnoreCase)
            || verbName.Equals("opennewprocess", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Splits "path,index" without expanding variables; callers expand when rendering.</summary>
    public static (string? Path, int Index) ParseIcon(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return (null, 0);
        }

        var value = raw.Trim();
        var comma = value.LastIndexOf(',');
        if (comma > 0 && int.TryParse(value[(comma + 1)..].Trim(), out var index))
        {
            return (value[..comma], index);
        }

        return (value, 0);
    }
}
