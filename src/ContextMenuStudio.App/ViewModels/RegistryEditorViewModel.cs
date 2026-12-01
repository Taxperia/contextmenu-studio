using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ContextMenuStudio.App.Services;
using ContextMenuStudio.Core;
using ContextMenuStudio.Core.Abstractions;
using ContextMenuStudio.Core.Models;
using ContextMenuStudio.Infrastructure.Storage;
using Microsoft.Extensions.DependencyInjection;

namespace ContextMenuStudio.App.ViewModels;

public partial class RegistryKeyNode : ObservableObject
{
    public RegistryKeyNode(string name, RegistryPath path, bool hasChildren)
    {
        Name = name;
        Path = path;
        _hasChildren = hasChildren;
    }

    public string Name { get; }

    public RegistryPath Path { get; }

    [ObservableProperty]
    private bool _hasChildren;

    [ObservableProperty]
    private bool _isExpanded;

    [ObservableProperty]
    private bool _isSelected;

    public ObservableCollection<RegistryKeyNode> Children { get; } = new();

    public string DisplayName => Name.Length == 0 ? Path.HiveToString() : Name;
}

/// <summary>
/// Advanced registry editor scoped to context menu related keys.
/// Read-only by default; value edits require confirmation and are recorded in history.
/// </summary>
public partial class RegistryEditorViewModel : LocalizableViewModel, ILocatablePage
{
    private readonly IRegistryStore _registry;
    private readonly IHistoryService _history;
    private readonly IBackupService _backup;
    private readonly DialogService _dialogs;
    private readonly MainViewModel _main;
    private readonly ILogStore _log;

    public RegistryEditorViewModel(
        IRegistryStore registry,
        IHistoryService history,
        IBackupService backup,
        DialogService dialogs,
        ILocalizationService loc,
        MainViewModel main,
        ILogStore log)
        : base(loc)
    {
        _registry = registry;
        _history = history;
        _backup = backup;
        _dialogs = dialogs;
        _main = main;
        _log = log;
        BuildRoots();
    }

    public ObservableCollection<RegistryKeyNode> Roots { get; } = new();

    [ObservableProperty]
    private RegistryKeyNode? _selectedNode;

    [ObservableProperty]
    private ObservableCollection<RegistryValueData> _values = new();

    [ObservableProperty]
    private RegistryValueData? _selectedValue;

    [ObservableProperty]
    private bool _readOnlyMode = true;

    [ObservableProperty]
    private RegistryViewKind _selectedView = RegistryViewKind.Default;

    [ObservableProperty]
    private string _searchText = string.Empty;

    [ObservableProperty]
    private string _statusText = string.Empty;

    public IReadOnlyList<RegistryViewKind> ViewChoices { get; } = new[]
    {
        RegistryViewKind.Default,
        RegistryViewKind.Registry64,
        RegistryViewKind.Registry32,
    };

    private void BuildRoots()
    {
        // Managed context menu roots: HKCR classes + shell extension catalog + blocked lists.
        var managedRoots = new[]
        {
            RegistryPath.ClassesRoot("*"),
            RegistryPath.ClassesRoot("AllFilesystemObjects"),
            RegistryPath.ClassesRoot("Directory"),
            RegistryPath.ClassesRoot("Folder"),
            RegistryPath.ClassesRoot("Drive"),
            RegistryPath.ClassesRoot($@"CLSID\{MenuLocations.ThisPcClsid}"),
            RegistryPath.ClassesRoot($@"CLSID\{MenuLocations.RecycleBinClsid}"),
            RegistryPath.ClassesRoot("SystemFileAssociations"),
        };

        foreach (var root in managedRoots)
        {
            Roots.Add(new RegistryKeyNode(root.SubKey, root, _registry.KeyExists(root)));
        }

        var approved = RegistryPath.LocalMachine(MenuLocations.ApprovedShellExtensionsPath);
        Roots.Add(new RegistryKeyNode("Shell Extensions\\Approved (HKLM)", approved, _registry.KeyExists(approved)));

        var blocked = RegistryPath.CurrentUser(MenuLocations.BlockedShellExtensionsUserPath);
        Roots.Add(new RegistryKeyNode("Shell Extensions\\Blocked (HKCU)", blocked, true));

        Roots.Add(new RegistryKeyNode("SendTo folder shortcuts", RegistryPath.CurrentUser(@"Software\ContextMenuStudio\Info"), false));
    }

    partial void OnSelectedNodeChanged(RegistryKeyNode? value)
    {
        if (value is null)
        {
            return;
        }

        LoadValues(value.Path);
        if (value.Children.Count == 0 && value.HasChildren)
        {
            LoadChildren(value);
        }
    }

    private void LoadValues(RegistryPath path)
    {
        var values = _registry.GetValues(path with { View = SelectedView });
        Values = new ObservableCollection<RegistryValueData>(values);
        StatusText = $"{path}";
    }

    private void LoadChildren(RegistryKeyNode parent)
    {
        var subKeys = _registry.GetSubKeyNames(parent.Path with { View = SelectedView });
        var relevant = subKeys
            .Where(k => k.Equals("shell", StringComparison.OrdinalIgnoreCase)
                || k.Equals("shellex", StringComparison.OrdinalIgnoreCase)
                || k.Equals("ShellNew", StringComparison.OrdinalIgnoreCase)
                || k.Equals("ContextMenuHandlers", StringComparison.OrdinalIgnoreCase)
                || k.Equals("command", StringComparison.OrdinalIgnoreCase)
                || k.StartsWith(".", StringComparison.Ordinal)
                || (k.StartsWith("{") && k.EndsWith("}"))
                || SearchText.Length > 0 && k.Contains(SearchText, StringComparison.OrdinalIgnoreCase))
            .OrderBy(k => k, StringComparer.OrdinalIgnoreCase)
            .ToList();

        if (SearchText.Length > 0)
        {
            relevant = subKeys.Where(k => k.Contains(SearchText, StringComparison.OrdinalIgnoreCase)).ToList();
        }

        parent.Children.Clear();
        foreach (var key in relevant.Take(400))
        {
            var childPath = parent.Path.Join(key);
            var hasChildren = _registry.GetSubKeyNames(childPath).Length > 0;
            parent.Children.Add(new RegistryKeyNode(key, childPath, hasChildren));
        }

        parent.HasChildren = parent.Children.Count > 0;
    }

    [RelayCommand]
    private void RefreshNode()
    {
        if (SelectedNode is not null)
        {
            SelectedNode.Children.Clear();
            LoadChildren(SelectedNode);
            LoadValues(SelectedNode.Path);
        }
    }

    [RelayCommand]
    private void Search()
    {
        if (SelectedNode is not null)
        {
            LoadChildren(SelectedNode);
        }
    }

    [RelayCommand]
    private void CopyPath()
    {
        if (SelectedNode is null)
        {
            return;
        }

        System.Windows.Clipboard.SetText(SelectedNode.Path.ToLongString());
        _main.ShowToast(Loc["common.copied"]);
    }

    [RelayCommand]
    private void OpenInRegedit()
    {
        if (SelectedNode is null)
        {
            return;
        }

        try
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
            {
                FileName = "regedit.exe",
                Arguments = $"\"{SelectedNode.Path.ToLongString()}\"",
                UseShellExecute = true,
            });
        }
        catch (Exception ex)
        {
            _dialogs.Error(Loc["error.generic"], ex.Message);
        }
    }

    [RelayCommand]
    private async Task EditValueAsync()
    {
        if (SelectedNode is null || SelectedValue is null)
        {
            return;
        }

        if (ReadOnlyMode)
        {
            _dialogs.Info(Loc["registry.readOnlyTitle"], Loc["registry.readOnlyMessage"]);
            return;
        }

        var newValue = PromptForValue(SelectedValue);
        if (newValue is null || newValue.Equals(SelectedValue.AsString(), StringComparison.Ordinal))
        {
            return;
        }

        // Backup, mutate, record history - same guarantees as the management service.
        var before = _registry.CaptureKeyTree(SelectedNode.Path);
        var backup = await _backup.SaveSnapshotAsync(new BackupSnapshot
        {
            Reason = BackupReason.BeforeChange,
            Description = $"Edit value {SelectedValue.Name} under {SelectedNode.Path}",
            RegistryKeys = new List<RegistryKeySnapshot> { before },
        });
        if (!backup.Success)
        {
            _dialogs.Warning(Loc["common.warning"], Loc["error.backupFailed"]);
            return;
        }

        var oldData = SelectedValue.Data;
        _registry.SetValue(SelectedNode.Path with { View = SelectedView }, SelectedValue.Name,
            SelectedValue with { Data = newValue });

        await _history.RecordAsync(new HistoryRecord
        {
            Operation = "Registry edit",
            Target = $"{SelectedNode.Path}\\{SelectedValue.Name}",
            Detail = $"{oldData} → {newValue}",
            UndoSnapshotJson = CmsJson.SerializeCompact(new MutationPayload
            {
                Before = new List<RegistryKeySnapshot> { before },
            }),
        });

        LoadValues(SelectedNode.Path);
        _main.ShowToast(Loc["registry.valueSaved"]);
    }

    private string? PromptForValue(RegistryValueData value)
    {
        var current = value.Kind switch
        {
            RegistryValueKindKind.Binary => Convert.ToHexString(value.Data as byte[] ?? Array.Empty<byte>()),
            _ => value.AsString() ?? string.Empty,
        };
        return _dialogs.Prompt(Loc["registry.editValueTitle"], value.Name, current);
    }

    [RelayCommand]
    private async Task ShowChangeHistoryAsync()
    {
        var records = await _history.GetRecentAsync(50);
        var related = records.Where(r => r.Target?.Contains(SelectedNode?.Name ?? "@@") == true).ToList();
        StatusText = related.Count == 0
            ? Loc["registry.noHistory"]
            : string.Join(" | ", related.Select(r => $"{r.Operation}: {r.Detail}"));
    }

    public void OnNavigatedTo(string globalSearch)
    {
        SearchText = globalSearch;
    }
}
