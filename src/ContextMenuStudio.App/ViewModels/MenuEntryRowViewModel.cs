using CommunityToolkit.Mvvm.ComponentModel;
using ContextMenuStudio.Core.Models;

namespace ContextMenuStudio.App.ViewModels;

/// <summary>Display wrapper around a discovered menu entry with UI friendly flags.</summary>
public partial class MenuEntryRowViewModel : ObservableObject
{
    public MenuEntryRowViewModel(MenuEntry entry, bool showChildren)
    {
        Entry = entry;
        _displayName = entry.DisplayName;
        _isEnabled = entry.Enabled && !entry.ProgrammaticAccessOnly;
        Indent = showChildren ? 28 : 0;
        IsChild = showChildren;
    }

    public MenuEntry Entry { get; }

    [ObservableProperty]
    private string _displayName;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StateText))]
    private bool _isEnabled;

    [ObservableProperty]
    private bool _isIssueFlagged;

    public double Indent { get; }

    public bool IsChild { get; }

    public MenuLocation Location => Entry.Location;

    public MenuKind Kind => Entry.Kind;

    public ItemOrigin Origin => Entry.Origin;

    public string? Command => Entry.Command;

    public string? CommandTarget => Entry.CommandTarget;

    public string? IconPath => Entry.IconPath;

    public string? KeyPathText => Entry.KeyPath?.ToString();

    public RegistryPath? KeyPath => Entry.KeyPath;

    public string? FilePath => Entry.FilePath;

    public string? Clsid => Entry.Clsid;

    public bool IsProtected => Entry.IsProtected;

    public bool IsAppManaged => Entry.IsAppManaged;

    public bool IsShellExtension => Entry.Kind == MenuKind.ShellExtension;

    public bool IsSendTo => Entry.Kind == MenuKind.SendToLink;

    public bool IsNewMenu => Entry.Kind == MenuKind.ShellNew;

    public bool Extended => Entry.Extended;

    public IReadOnlyList<IssueCode> Issues => Entry.Issues;

    public bool HasIssues => Entry.Issues.Count > 0;

    public string OriginText => Entry.Origin switch
    {
        ItemOrigin.WindowsBuiltIn => "Windows",
        ItemOrigin.AppManaged => "ContextMenu Studio",
        _ => "3rd party",
    };

    public string StateText
    {
        get
        {
            if (!Entry.Enabled)
            {
                return "Disabled";
            }

            return Entry.ProgrammaticAccessOnly ? "Hidden (programmatic)" : "Enabled";
        }
    }

    /// <summary>Kind/location badge text shown in the row.</summary>
    public string KindText => Entry.Kind switch
    {
        MenuKind.StaticVerb => "Verb",
        MenuKind.ShellExtension => "ShellExt",
        MenuKind.SendToLink => "SendTo",
        MenuKind.ShellNew => "New",
        MenuKind.SubVerb => "Sub",
        MenuKind.ModernPackaged => "Modern",
        _ => string.Empty,
    };

    public string LocationText => Entry.Location switch
    {
        MenuLocation.DesktopBackground => "Desktop",
        MenuLocation.File => "Files",
        MenuLocation.AllFilesystemObjects => "Files+Folders",
        MenuLocation.Folder => "Folders",
        MenuLocation.FolderBackground => "Background",
        MenuLocation.Drive => "Drives",
        MenuLocation.ThisPC => "This PC",
        MenuLocation.RecycleBin => "Recycle Bin",
        MenuLocation.SendTo => "SendTo",
        MenuLocation.NewMenu => "New",
        MenuLocation.FileType => Entry.FileExtension ?? "ext",
        _ => string.Empty,
    };

    public MenuEntryRowViewModel WithEntry(MenuEntry newEntry)
    {
        var row = new MenuEntryRowViewModel(newEntry, IsChild)
        {
            IsIssueFlagged = IsIssueFlagged,
        };
        return row;
    }
}
