using ContextMenuStudio.Core.Abstractions;
using ContextMenuStudio.Core.Models;
using ContextMenuStudio.Infrastructure.Registry;
using Xunit;

namespace ContextMenuStudio.Tests;

/// <summary>
/// End-to-end scan of crafted verb keys through the real MenuScanner against the
/// in-memory registry. Proves the read path (display name, command, icon, state,
/// origin classification, effective hive) without touching the machine registry.
/// </summary>
public class ScannerIntegrationTests
{
    private static readonly RegistryPath VerbsRoot = RegistryPath.ClassesRoot(@"*\shell");

    private static (FakeRegistryStore Store, MenuScanner Scanner) Create()
    {
        var store = new FakeRegistryStore();
        return (store, new MenuScanner(store));
    }

    private static void SeedVerb(
        FakeRegistryStore store, string keyName,
        string? muiVerb = null, string? command = null,
        string? icon = null, bool legacyDisable = false, bool extended = false,
        string? position = null)
    {
        var verb = VerbsRoot.Join(keyName);
        store.CreateKey(verb);
        if (muiVerb is not null)
        {
            store.SetValue(verb, "MUIVerb", new RegistryValueData { Name = "MUIVerb", Data = muiVerb });
        }

        if (command is not null)
        {
            store.CreateKey(verb.Join("command"));
            store.SetValue(verb.Join("command"), "", new RegistryValueData { Name = "", Data = command });
        }

        if (icon is not null)
        {
            store.SetValue(verb, "Icon", new RegistryValueData { Name = "Icon", Data = icon });
        }

        if (legacyDisable)
        {
            store.SetValue(verb, "LegacyDisable", new RegistryValueData { Name = "LegacyDisable", Data = string.Empty });
        }

        if (extended)
        {
            store.SetValue(verb, "Extended", new RegistryValueData { Name = "Extended", Data = string.Empty });
        }

        if (position is not null)
        {
            store.SetValue(verb, "Position", new RegistryValueData { Name = "Position", Data = position });
        }
    }

    [Fact]
    public async Task ScanFindsVerbWithCommandAndDisplay()
    {
        var (store, scanner) = Create();
        SeedVerb(store, "cms_demo", muiVerb: "My demo item", command: @"""C:\Windows\System32\notepad.exe"" ""%1""");

        var entries = await scanner.ScanLocationAsync(MenuLocation.File, NullProgressSink.Instance);

        var entry = entries.FirstOrDefault(e => e.KeyName == "cms_demo");
        Assert.NotNull(entry);
        Assert.Equal("My demo item", entry!.DisplayName);
        Assert.Contains("notepad.exe", entry.Command, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(@"C:\Windows\System32\notepad.exe", entry.CommandTarget);
        Assert.True(entry.Enabled);
        Assert.Equal(ItemOrigin.AppManaged, entry.Origin);
    }

    [Fact]
    public async Task LegacyDisableReportsDisabled()
    {
        var (store, scanner) = Create();
        SeedVerb(store, "cms_off", muiVerb: "Off", command: "cmd.exe /c echo x", legacyDisable: true);

        var entries = await scanner.ScanLocationAsync(MenuLocation.File, NullProgressSink.Instance);

        var entry = entries.Single(e => e.KeyName == "cms_off");
        Assert.False(entry.Enabled);
        Assert.True(entry.ProgrammaticAccessOnly is false);
    }

    [Fact]
    public async Task ExtendedAndPositionAreCaptured()
    {
        var (store, scanner) = Create();
        SeedVerb(store, "cms_pos", muiVerb: "Pos", command: "cmd.exe /c echo x", extended: true, position: "Top");

        var entries = await scanner.ScanLocationAsync(MenuLocation.File, NullProgressSink.Instance);

        var entry = entries.Single(e => e.KeyName == "cms_pos");
        Assert.True(entry.Extended);
        Assert.Equal("Top", entry.Position);
        Assert.True(entry.HasPosition);
    }

    [Fact]
    public async Task IconIndexIsSplit()
    {
        var (store, scanner) = Create();
        SeedVerb(store, "cms_icon", muiVerb: "Icon", command: "cmd.exe /c echo x", icon: @"shell32.dll,17");

        var entries = await scanner.ScanLocationAsync(MenuLocation.File, NullProgressSink.Instance);

        var entry = entries.Single(e => e.KeyName == "cms_icon");
        Assert.Equal(@"shell32.dll", entry.IconPath);
        Assert.Equal(17, entry.IconIndex);
    }

    [Fact]
    public async Task WindowsVerbWithSystemTargetClassifiesBuiltIn()
    {
        var (store, scanner) = Create();
        SeedVerb(store, "open", command: @"""C:\Windows\System32\shell32.dll""");

        var entries = await scanner.ScanLocationAsync(MenuLocation.File, NullProgressSink.Instance);

        var entry = entries.Single(e => e.KeyName == "open");
        Assert.Equal(ItemOrigin.WindowsBuiltIn, entry.Origin);
        Assert.True(entry.IsProtected);
    }

    [Fact]
    public async Task VerbWithoutCommandOrSubmenuIsSkipped()
    {
        var (store, scanner) = Create();
        store.CreateKey(VerbsRoot.Join("cms_bare"));

        var entries = await scanner.ScanLocationAsync(MenuLocation.File, NullProgressSink.Instance);

        Assert.DoesNotContain(entries, e => e.KeyName == "cms_bare");
    }

    [Fact]
    public async Task SubCommandsVerbProducesChildren()
    {
        var (store, scanner) = Create();
        var parent = VerbsRoot.Join("cms_menu");
        store.CreateKey(parent);
        store.SetValue(parent, "MUIVerb", new RegistryValueData { Name = "MUIVerb", Data = "Parent menu" });
        store.SetValue(parent, "SubCommands", new RegistryValueData { Name = "SubCommands", Data = string.Empty });

        var child = parent.Join(@"shell\cms_child");
        store.CreateKey(child);
        store.SetValue(child, "MUIVerb", new RegistryValueData { Name = "MUIVerb", Data = "Child action" });
        store.CreateKey(child.Join("command"));
        store.SetValue(child.Join("command"), "", new RegistryValueData { Name = "", Data = "cmd.exe /c echo hi" });

        var entries = await scanner.ScanLocationAsync(MenuLocation.File, NullProgressSink.Instance);

        var entry = entries.Single(e => e.KeyName == "cms_menu");
        Assert.Single(entry.Children);
        Assert.Equal("Child action", entry.Children[0].DisplayName);
    }

    [Fact]
    public async Task ShelxHandlerIsResolvedAndNameable()
    {
        var (store, scanner) = Create();
        var clsid = "{11111111-2222-3333-4444-555555555555}";
        var clsidKey = RegistryPath.ClassesRoot($@"CLSID\{clsid}");
        store.CreateKey(clsidKey);
        store.SetValue(clsidKey, "", new RegistryValueData { Name = "", Data = "Test handler" });
        var inproc = clsidKey.Join("InprocServer32");
        store.CreateKey(inproc);
        store.SetValue(inproc, "", new RegistryValueData { Name = "", Data = @"C:\Windows\System32\shell32.dll" });

        var handlerRoot = RegistryPath.ClassesRoot(@"*\shellex\ContextMenuHandlers\TestHandler");
        store.CreateKey(handlerRoot);
        store.SetValue(handlerRoot, "", new RegistryValueData { Name = "", Data = clsid });

        var entries = await scanner.ScanLocationAsync(MenuLocation.File, NullProgressSink.Instance);

        var entry = entries.Single(e => e.KeyName == "TestHandler");
        Assert.Equal(MenuKind.ShellExtension, entry.Kind);
        Assert.Equal("Test handler", entry.DisplayName);
        Assert.Equal(clsid, entry.Clsid);
        Assert.True(entry.Enabled);
    }
}
