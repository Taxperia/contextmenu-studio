namespace ContextMenuStudio.Core.Models;

/// <summary>Context menu target locations the app can manage.</summary>
public enum MenuLocation
{
    /// <summary>Right click on the desktop background (Directory\Background\shell).</summary>
    DesktopBackground = 0,

    /// <summary>Right click on one or more files (*, AllFilesystemObjects, SystemFileAssociations).</summary>
    File = 1,

    /// <summary>Right click on a folder (Folder / Directory).</summary>
    Folder = 2,

    /// <summary>Right click on the empty area inside a folder (Directory\Background\shell).</summary>
    FolderBackground = 3,

    /// <summary>Right click on a disk drive root (Drive).</summary>
    Drive = 4,

    /// <summary>Right click on "This PC" (CLSID {20D04FE0-...}).</summary>
    ThisPC = 5,

    /// <summary>Right click on the Recycle Bin (CLSID {645FF040-...}).</summary>
    RecycleBin = 6,

    /// <summary>The Send To flyout menu (SendTo folder links).</summary>
    SendTo = 7,

    /// <summary>The New submenu (ShellNew registrations).</summary>
    NewMenu = 8,

    /// <summary>Menus registered for a specific file extension (SystemFileAssociations\.ext).</summary>
    FileType = 9,

    /// <summary>Entries visible on both files and folders (AllFilesystemObjects).</summary>
    AllFilesystemObjects = 10,
}

/// <summary>How a menu entry is implemented by Windows.</summary>
public enum MenuKind
{
    /// <summary>Classic static verb: shell\verb\command registry key.</summary>
    StaticVerb = 0,

    /// <summary>COM shell extension: shellex\ContextMenuHandlers\{clsid}.</summary>
    ShellExtension = 1,

    /// <summary>A shortcut (.lnk) inside the SendTo folder.</summary>
    SendToLink = 2,

    /// <summary>A ShellNew registration shown in the New submenu.</summary>
    ShellNew = 3,

    /// <summary>A packaged (sparse/MSIX) IExplorerCommand entry - Windows 11 modern menu.</summary>
    ModernPackaged = 4,

    /// <summary>A sub verb nested under another static verb (classic submenu).</summary>
    SubVerb = 5,
}

/// <summary>Where a menu entry comes from.</summary>
public enum ItemOrigin
{
    /// <summary>Registered by Windows itself.</summary>
    WindowsBuiltIn = 0,

    /// <summary>Registered by third party software.</summary>
    ThirdParty = 1,

    /// <summary>Registered and tracked by ContextMenu Studio (cms_* verbs).</summary>
    AppManaged = 2,
}

/// <summary>Health classification assigned by the analyzer.</summary>
public enum IssueSeverity
{
    Info = 0,
    Warning = 1,
    Error = 2,
}

/// <summary>Well known issue codes produced by the analysis engine.</summary>
public enum IssueCode
{
    None = 0,
    CommandTargetMissing,
    IconPathMissing,
    ClsidNotRegistered,
    ClsidServerMissing,
    HandlerDllMissing,
    DuplicateDisplayName,
    EmptyVerbKey,
    BrokenSendToLink,
    ShellNewExtensionMissing,
    SuspiciousOrphanedEntry,
    ReservedKeyConflict,
    InvalidRegistryData,
}

/// <summary>Action types supported by the custom menu creator.</summary>
public enum CustomActionType
{
    LaunchApplication = 0,
    OpenFile = 1,
    OpenFolder = 2,
    OpenWebsite = 3,
    RunCmdCommand = 4,
    RunPowerShellCommand = 5,
    RunPythonScript = 6,
    RunNodeScript = 7,
    RunBatFile = 8,
    RunScriptFile = 9,
}

/// <summary>How a custom command behaves when multiple items are selected.</summary>
public enum MultiFileMode
{
    /// <summary>Windows expands %1 to every selected path (quoted, space separated).</summary>
    PassAllSelected = 0,

    /// <summary>A PowerShell wrapper runs the command once per selected path.</summary>
    RunOncePerItem = 1,

    /// <summary>Command ignores the selection entirely.</summary>
    IgnoreSelection = 2,
}

public enum ProfileKind
{
    Custom = 0,
    Preset = 1,
    Snapshot = 2,
}

public enum BackupReason
{
    Manual = 0,
    BeforeChange = 1,
    BeforeProfileSwitch = 2,
    BeforeImport = 3,
    BeforeRestore = 4,
    BeforeCleanup = 5,
}

public enum ThemeMode
{
    System = 0,
    Light = 1,
    Dark = 2,
}

public enum UpdateChannel
{
    Stable = 0,
    Beta = 1,
}

public enum ResultErrorCode
{
    None = 0,
    AccessDenied,
    KeyNotFound,
    KeyAlreadyExists,
    InvalidPath,
    ProtectedEntry,
    OperationFailed,
    BackupFailed,
    RestoreFailed,
    VerificationFailed,
    Cancelled,
    Unsupported,
    NetworkError,
    ValidationError,
}

public enum LogEntryKind
{
    Trace = 0,
    Info = 1,
    Warning = 2,
    Error = 3,
    RegistryWrite = 4,
    RegistryDelete = 5,
    Backup = 6,
    Restore = 7,
}
