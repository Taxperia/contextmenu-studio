using ContextMenuStudio.Core.Abstractions;
using ContextMenuStudio.Core.Models;
using ContextMenuStudio.Infrastructure.Analysis;
using ContextMenuStudio.Infrastructure.Registry;
using Xunit;

namespace ContextMenuStudio.Tests;

/// <summary>
/// Analyzer rules run against crafted registry state. Real machine state is never touched.
/// </summary>
public class AnalysisServiceTests
{
    private static (FakeRegistryStore Store, AnalysisService Analyzer) Create()
    {
        var store = new FakeRegistryStore();
        return (store, new AnalysisService(store));
    }

    private static MenuEntry VerbEntry(FakeRegistryStore store, string keyName, string command, string? target = null)
    {
        var path = RegistryPath.CurrentUser(@"Software\Classes\*\shell\" + keyName);
        store.CreateKey(path.Join("command"));
        store.SetValue(path.Join("command"), "",
            new RegistryValueData { Name = "", Data = command });

        return new MenuEntry
        {
            Id = MenuEntry.CreateId(path),
            KeyPath = path,
            Location = MenuLocation.File,
            Kind = MenuKind.StaticVerb,
            KeyName = keyName,
            DisplayName = keyName,
            Command = command,
            CommandTarget = target ?? CommandTargetResolver.Resolve(command),
            Origin = ItemOrigin.ThirdParty,
        };
    }

    [Fact]
    public async Task MissingCommandTarget_IsReportedAsError()
    {
        var (store, analyzer) = Create();
        var entry = VerbEntry(store, "cms_leftover", @"""C:\Program Files\Gone\tool.exe"" ""%1""",
            target: @"C:\Program Files\Gone\tool.exe");

        var report = await analyzer.AnalyzeAsync(new[] { entry }, NullProgressSink.Instance);

        Assert.Contains(report.Issues, i => i.Code == IssueCode.CommandTargetMissing && i.Severity == IssueSeverity.Error);
    }

    [Fact]
    public async Task ExistingTarget_IsHealthy()
    {
        var (store, analyzer) = Create();
        var existingExe = Environment.GetCommandLineArgs()[0]; // testhost, definitely exists
        var entry = VerbEntry(store, "cms_ok", $@"""{existingExe}"" ""%1""", target: existingExe);

        var report = await analyzer.AnalyzeAsync(new[] { entry }, NullProgressSink.Instance);

        Assert.DoesNotContain(report.Issues, i => i.EntryId == entry.Id && i.Code == IssueCode.CommandTargetMissing);
    }

    [Fact]
    public async Task MissingIcon_IsReportedAsWarning()
    {
        var (store, analyzer) = Create();
        var entry = VerbEntry(store, "cms_icon", @"cmd.exe /c echo %1");
        entry = entry with { IconPath = @"C:\gone\icon.dll,4", CommandTarget = @"C:\Windows\System32\cmd.exe" };

        var report = await analyzer.AnalyzeAsync(new[] { entry }, NullProgressSink.Instance);

        Assert.Contains(report.Issues, i => i.Code == IssueCode.IconPathMissing && i.Severity == IssueSeverity.Warning);
    }

    [Fact]
    public async Task UnregisteredClsid_IsOrphanedHandler()
    {
        var (store, analyzer) = Create();
        var handlerPath = RegistryPath.CurrentUser(@"Software\Classes\*\shellex\ContextMenuHandlers\Orphan");
        store.CreateKey(handlerPath);
        store.SetValue(handlerPath, "", new RegistryValueData
        {
            Name = "",
            Data = "{B1B2C3D4-1111-2222-3333-444455556666}",
        });

        var entry = new MenuEntry
        {
            Id = MenuEntry.CreateId(handlerPath),
            KeyPath = handlerPath,
            Location = MenuLocation.File,
            Kind = MenuKind.ShellExtension,
            KeyName = "Orphan",
            DisplayName = "Orphan",
            Clsid = "{B1B2C3D4-1111-2222-3333-444455556666}",
            Origin = ItemOrigin.ThirdParty,
        };

        var report = await analyzer.AnalyzeAsync(new[] { entry }, NullProgressSink.Instance);

        Assert.Contains(report.Issues, i => i.Code == IssueCode.ClsidNotRegistered && i.Severity == IssueSeverity.Error);
    }

    [Fact]
    public async Task DuplicateEntries_SameCommandAreReported()
    {
        var (store, analyzer) = Create();
        var existingExe = Environment.GetCommandLineArgs()[0];
        var a = VerbEntry(store, "cms_dup_a", $@"""{existingExe}"" ""%1""", target: existingExe);
        var b = VerbEntry(store, "cms_dup_b", $@"""{existingExe}"" ""%1""", target: existingExe);

        var report = await analyzer.AnalyzeAsync(new[] { a, b }, NullProgressSink.Instance);

        Assert.Contains(report.Issues, i => i.Code == IssueCode.DuplicateDisplayName);
    }

    [Fact]
    public async Task EmptyVerbKey_IsInfo()
    {
        var (store, analyzer) = Create();
        var path = RegistryPath.CurrentUser(@"Software\Classes\*\shell\cms_empty");
        store.CreateKey(path);
        var entry = new MenuEntry
        {
            Id = MenuEntry.CreateId(path),
            KeyPath = path,
            Location = MenuLocation.File,
            Kind = MenuKind.StaticVerb,
            KeyName = "cms_empty",
            DisplayName = "Empty",
            Origin = ItemOrigin.ThirdParty,
        };

        var report = await analyzer.AnalyzeAsync(new[] { entry }, NullProgressSink.Instance);

        Assert.Contains(report.Issues, i => i.Code == IssueCode.EmptyVerbKey && i.Severity == IssueSeverity.Info);
    }
}
