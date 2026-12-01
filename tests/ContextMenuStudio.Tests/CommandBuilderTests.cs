using ContextMenuStudio.Core.Models;
using ContextMenuStudio.Infrastructure.Custom;
using Xunit;

namespace ContextMenuStudio.Tests;

/// <summary>Command line generation for every supported custom action type.</summary>
public class CommandBuilderTests
{
    private static CustomMenuItem Item(Action<CustomMenuItem> configure)
    {
        var item = new CustomMenuItem
        {
            Title = "Test item",
            ActionType = CustomActionType.LaunchApplication,
            Command = @"C:\Tools\app.exe",
        };
        configure(item);
        return item;
    }

    [Fact]
    public void LaunchApplication_QuotesTargetAndAppendsSelection()
    {
        var result = CommandBuilder.Build(Item(i => i.MultiFileBehavior = MultiFileMode.PassAllSelected));
        Assert.True(result.Success);
        Assert.Contains("\"C:\\Tools\\app.exe\"", result.Command);
        Assert.Contains("\"%1\"", result.Command);
    }

    [Fact]
    public void IgnoreSelection_OmitsPlaceholder()
    {
        var result = CommandBuilder.Build(Item(i => i.MultiFileBehavior = MultiFileMode.IgnoreSelection));
        Assert.True(result.Success);
        Assert.DoesNotContain("%1", result.Command);
    }

    [Fact]
    public void RunAsAdmin_WrapsInPowerShellRunAs()
    {
        var result = CommandBuilder.Build(Item(i => i.RunAsAdmin = true));
        Assert.True(result.Success);
        Assert.Contains("Start-Process", result.Command, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("-Verb RunAs", result.Command, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void CmdCommand_EscapesQuotes()
    {
        var result = CommandBuilder.Build(Item(i =>
        {
            i.ActionType = CustomActionType.RunCmdCommand;
            i.InlineCommand = "echo \"hello\"";
            i.MultiFileBehavior = MultiFileMode.IgnoreSelection;
        }));
        Assert.True(result.Success);
        Assert.Contains("cmd.exe /d /s /c", result.Command);
        Assert.DoesNotContain("echo \"hello\"", result.Command); // quotes must be escaped
    }

    [Fact]
    public void Website_BuildsStartCommand()
    {
        var result = CommandBuilder.Build(Item(i =>
        {
            i.ActionType = CustomActionType.OpenWebsite;
            i.Command = "https://example.com";
        }));
        Assert.True(result.Success);
        Assert.Contains("https://example.com", result.Command);
    }

    [Fact]
    public void ScriptFile_PowerShellUsesFileFlag()
    {
        var result = CommandBuilder.Build(Item(i =>
        {
            i.ActionType = CustomActionType.RunScriptFile;
            i.Command = @"C:\scripts\do.ps1";
            i.MultiFileBehavior = MultiFileMode.IgnoreSelection;
        }));
        Assert.True(result.Success);
        Assert.Contains("-File \"C:\\scripts\\do.ps1\"", result.Command);
    }

    [Fact]
    public void ScriptFile_RejectsUnknownExtension()
    {
        var result = CommandBuilder.Build(Item(i =>
        {
            i.ActionType = CustomActionType.RunScriptFile;
            i.Command = @"C:\scripts\do.rb";
        }));
        Assert.False(result.Success);
    }

    [Fact]
    public void MissingCommand_Fails()
    {
        var result = CommandBuilder.Build(Item(i => i.Command = string.Empty));
        Assert.False(result.Success);
    }

    [Theory]
    [InlineData("cms_002_Open", "Open")]
    [InlineData("cms_NotOrdered", "NotOrdered")]
    [InlineData("plain", "plain")]
    public void StripOrderPrefix_RemovesNumericPrefixOnly(string input, string expected)
    {
        Assert.Equal(expected, CommandBuilder.StripOrderPrefix(input));
    }
}
