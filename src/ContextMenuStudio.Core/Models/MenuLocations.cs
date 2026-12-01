namespace ContextMenuStudio.Core.Models;

/// <summary>
/// Documented registry locations backing the Windows context menus.
/// All paths are relative to HKCR unless stated otherwise; user level writes go to
/// HKCU\Software\Classes which merges into HKCR for the current user.
/// </summary>
public static class MenuLocations
{
    public const string AppVerbPrefix = "cms_";

    public const string ThisPcClsid = "{20D04FE0-3AEA-1069-A2D8-08002B30309D}";
    public const string RecycleBinClsid = "{645FF040-5081-101B-9F08-00AA002F954E}";

    /// <summary>Windows 11: creating this CLSID key under user classes restores the classic menu.</summary>
    public const string Win11ClassicMenuClsid = "{86ca1aa0-34aa-4e8b-a509-50c905bae2a2}";

    /// <summary>Per-user blocked shell extension list (documented by Microsoft).</summary>
    public const string BlockedShellExtensionsUserPath = @"Software\Microsoft\Windows\CurrentVersion\Shell Extensions\Blocked";

    public const string ApprovedShellExtensionsPath = @"Software\Microsoft\Windows\CurrentVersion\Shell Extensions\Approved";

    /// <summary>Verb key / shellex handler key pairs per managed location.</summary>
    public static readonly IReadOnlyList<LocationRoot> LocationRoots = new[]
    {
        new LocationRoot(MenuLocation.File, "*", "\\shell", "\\shellex\\ContextMenuHandlers"),
        new LocationRoot(MenuLocation.AllFilesystemObjects, "AllFilesystemObjects", "\\shell", "\\shellex\\ContextMenuHandlers"),
        new LocationRoot(MenuLocation.FileType, "SystemFileAssociations", "\\shell", "\\shellex\\ContextMenuHandlers"),
        new LocationRoot(MenuLocation.Folder, "Directory", "\\shell", "\\shellex\\ContextMenuHandlers"),
        new LocationRoot(MenuLocation.Folder, "Folder", "\\shell", "\\shellex\\ContextMenuHandlers"),
        // Directory\Background backs both the desktop and any folder empty space (same keys).
        new LocationRoot(MenuLocation.DesktopBackground, "Directory\\Background", "\\shell", "\\shellex\\ContextMenuHandlers"),
        new LocationRoot(MenuLocation.Drive, "Drive", "\\shell", "\\shellex\\ContextMenuHandlers"),
        new LocationRoot(MenuLocation.ThisPC, $@"CLSID\{ThisPcClsid}", "\\shell", null),
        new LocationRoot(MenuLocation.RecycleBin, $@"CLSID\{RecycleBinClsid}", "\\shell", null),
    };

    /// <summary>Locations that accept user created custom verbs. DesktopBackground also covers
    /// folder empty space because Windows uses the same registry keys for both.</summary>
    public static readonly IReadOnlyList<MenuLocation> CustomizableLocations = new[]
    {
        MenuLocation.DesktopBackground,
        MenuLocation.File,
        MenuLocation.Folder,
        MenuLocation.Drive,
        MenuLocation.ThisPC,
        MenuLocation.RecycleBin,
    };

    /// <summary>
    /// Where a user created verb should be registered so it merges into the visible menu without admin rights.
    /// For FileType an extension like ".txt" is required.
    /// </summary>
    public static RegistryPath GetUserVerbRoot(MenuLocation location, string? fileExtension = null)
    {
        var root = location switch
        {
            MenuLocation.DesktopBackground => @"Directory\Background\shell",
            MenuLocation.FolderBackground => @"Directory\Background\shell",
            MenuLocation.File => @"*\shell",
            MenuLocation.AllFilesystemObjects => @"AllFilesystemObjects\shell",
            MenuLocation.Folder => @"Directory\shell",
            MenuLocation.Drive => @"Drive\shell",
            MenuLocation.ThisPC => $@"CLSID\{ThisPcClsid}\shell",
            MenuLocation.RecycleBin => $@"CLSID\{RecycleBinClsid}\shell",
            MenuLocation.FileType => $@"SystemFileAssociations\{NormalizeExtension(fileExtension)}\shell",
            _ => throw new ArgumentOutOfRangeException(nameof(location), location, "Location cannot host custom verbs."),
        };
        return RegistryPath.CurrentUser($@"Software\Classes\{root}");
    }

    /// <summary>User writable shellex handler root. Registering COM handlers usually requires admin.</summary>
    public static RegistryPath GetUserShellexRoot(MenuLocation location, string? fileExtension = null)
    {
        var root = location switch
        {
            MenuLocation.DesktopBackground or MenuLocation.FolderBackground => @"Directory\Background\shellex\ContextMenuHandlers",
            MenuLocation.File => @"*\shellex\ContextMenuHandlers",
            MenuLocation.AllFilesystemObjects => @"AllFilesystemObjects\shellex\ContextMenuHandlers",
            MenuLocation.Folder => @"Directory\shellex\ContextMenuHandlers",
            MenuLocation.Drive => @"Drive\shellex\ContextMenuHandlers",
            MenuLocation.FileType => $@"SystemFileAssociations\{NormalizeExtension(fileExtension)}\shellex\ContextMenuHandlers",
            _ => throw new ArgumentOutOfRangeException(nameof(location), location, "Location cannot host shellex handlers."),
        };
        return RegistryPath.CurrentUser($@"Software\Classes\{root}");
    }

    public static string NormalizeExtension(string? extension)
    {
        if (string.IsNullOrWhiteSpace(extension))
        {
            throw new ArgumentException("A file extension such as '.txt' is required.", nameof(extension));
        }

        var value = extension.Trim();
        return value.StartsWith('.') ? value.ToLowerInvariant() : "." + value.ToLowerInvariant();
    }

    /// <summary>Maps a scanned registry root back to its managed location.</summary>
    public static MenuLocation? LocationForClassRoot(string classKey, out string rootKey)
    {
        rootKey = classKey.Trim().TrimEnd('\\');
        foreach (var lr in LocationRoots)
        {
            if (string.Equals(lr.ClassKey, rootKey, StringComparison.OrdinalIgnoreCase))
            {
                return lr.Location;
            }
        }

        return null;
    }

    public sealed record LocationRoot(MenuLocation Location, string ClassKey, string ShellSuffix, string? ShellexSuffix);
}

/// <summary>Well known CLSIDs the app treats specially (system objects, documented overrides).</summary>
public static class KnownShellClsids
{
    public static readonly IReadOnlyDictionary<string, string> Names = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        [MenuLocations.ThisPcClsid] = "This PC",
        [MenuLocations.RecycleBinClsid] = "Recycle Bin",
        [MenuLocations.Win11ClassicMenuClsid] = "Windows 11 classic menu override",
        ["{7AD84985-87B4-4a16-BE58-8B72A5B390F7}"] = "Cast to Device",
        ["{90AA3A0E-1CBA-4233-B8BB-535773D48449}"] = "Pin to taskbar",
        ["{a2a9545d-a0c2-42b4-9708-a0b2badd77c8}"] = "Pin to Start",
        ["{596AB062-B4D2-4215-9F74-E9109B0A8153}"] = "Previous Versions",
        ["{1d27f844-3a1f-4410-85ac-14651078412d}"] = "Run with graphics processor",
    };

    public static bool IsSystemObjectClsid(string clsid) =>
        clsid.Equals(MenuLocations.ThisPcClsid, StringComparison.OrdinalIgnoreCase) ||
        clsid.Equals(MenuLocations.RecycleBinClsid, StringComparison.OrdinalIgnoreCase);

    /// <summary>Classic verbs shipped with Windows. Origin is still verified against the command path at runtime.</summary>
    public static readonly HashSet<string> WindowsVerbNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "open", "opennewprocess", "opencontaining", "opennewwindow", "edit", "print", "printto",
        "play", "playto", "runas", "cmd", "powershell", "powershell7", "find", "browse",
        "mount", "burn", "eject", "format", "scan", "cleanup", "optimize", "bitlocker",
        "encrypt", "decrypt", "restore", "pintohome", "pintostartscreen", "taskbarpin",
        "taskbarunpin", "extract", "share", "alwaysshowicons", "personalize", "display",
        "screenresolution", "gadgets", "empty",
    };
}
