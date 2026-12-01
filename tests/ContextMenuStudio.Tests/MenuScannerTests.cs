using ContextMenuStudio.Core.Models;
using ContextMenuStudio.Infrastructure.Registry;
using Xunit;

namespace ContextMenuStudio.Tests;

/// <summary>MenuScanner verb analysis over crafted registry state (no real registry access).</summary>
public class MenuScannerTests
{
    private static MenuScanner CreateScanner(FakeRegistryStore store)
    {
        // The scanner reads HKCR (merged view). The fake store mirrors hive semantics,
        // so we seed HKCR\... directly the way the merged view would resolve.
        return new MenuScanner(store);
    }

    [Fact]
    public void ParseIcon_SplitsIndex()
    {
        var (path, index) = MenuScanner.ParseIcon(@"%SystemRoot%\system32\shell32.dll,42");
        Assert.Equal(@"%SystemRoot%\system32\shell32.dll", path);
        Assert.Equal(42, index);
    }

    [Fact]
    public void ParseIcon_HandlesNoIndex()
    {
        var (path, index) = MenuScanner.ParseIcon(@"C:\icons\app.ico");
        Assert.Equal(@"C:\icons\app.ico", path);
        Assert.Equal(0, index);
    }

    [Fact]
    public void RegistryPath_JoinAndNormalize()
    {
        var path = RegistryPath.CurrentUser(@"Software\Classes\*\shell").Join("cms_test");
        Assert.Equal(@"HKCU\Software\Classes\*\shell\cms_test", path.ToString());
        Assert.Equal(@"HKEY_CURRENT_USER\Software\Classes\*\shell\cms_test", path.ToLongString());
    }

    [Fact]
    public void RegistryPath_TryParseAcceptsLongAndShortHives()
    {
        Assert.Equal(@"SOFTWARE\Test", RegistryPath.TryParse(@"HKLM\SOFTWARE\Test")!.SubKey);
        Assert.Equal(RegistryHiveKind.LocalMachine, RegistryPath.TryParse(@"HKEY_LOCAL_MACHINE\SOFTWARE\Test")!.Hive);
        Assert.Equal(RegistryHiveKind.ClassesRoot, RegistryPath.TryParse(@"HKCR\.txt")!.Hive);
        Assert.Null(RegistryPath.TryParse("not a registry path"));
    }

    [Fact]
    public void RegistryPath_ToUserClasses_MapsHkcr()
    {
        var hkcr = RegistryPath.ClassesRoot(@"*\shell\cms_x");
        var user = hkcr.ToUserClasses();
        Assert.Equal(RegistryHiveKind.CurrentUser, user.Hive);
        Assert.Equal(@"Software\Classes\*\shell\cms_x", user.SubKey);
    }

    [Fact]
    public void GetUserVerbRoot_MapsLocations()
    {
        Assert.Equal(@"HKCU\Software\Classes\Directory\Background\shell",
            MenuLocations.GetUserVerbRoot(MenuLocation.DesktopBackground).ToString());
        Assert.Equal(@"HKCU\Software\Classes\SystemFileAssociations\.txt\shell",
            MenuLocations.GetUserVerbRoot(MenuLocation.FileType, "TXT").ToString());
        Assert.Equal(@"HKCU\Software\Classes\Drive\shell",
            MenuLocations.GetUserVerbRoot(MenuLocation.Drive).ToString());
    }

    [Fact]
    public void NormalizeExtension_AddsDotAndLowercase()
    {
        Assert.Equal(".txt", MenuLocations.NormalizeExtension("TXT"));
        Assert.Equal(".md", MenuLocations.NormalizeExtension(".MD"));
    }

    [Fact]
    public void CustomMenuItem_BuildVerbName_ReplacesInvalidChars()
    {
        Assert.Equal("Open_In_App", CustomMenuItem.BuildVerbName("Open/In:App"));
        Assert.Equal("Item", CustomMenuItem.BuildVerbName("   "));
    }

    [Fact]
    public void MenuEntry_IdIsStable()
    {
        var path = RegistryPath.CurrentUser(@"Software\Classes\*\shell\cms_a");
        Assert.Equal(MenuEntry.CreateId(path), MenuEntry.CreateId(RegistryPath.CurrentUser(@"Software\Classes\*\shell\cms_a")));
    }
}
