using ContextMenuStudio.Core.Models;
using ContextMenuStudio.Infrastructure.Custom;

namespace ContextMenuStudio.Infrastructure.Templates;

/// <summary>
/// The built in template catalog. Every template produces a real CustomMenuItem;
/// dependencies are checked against PATH and well known install locations.
/// </summary>
public static class TemplateCatalog
{
    public static IReadOnlyList<TemplateDefinition> CreateAll() => new List<TemplateDefinition>
    {
        // ---------------- Software development
        Dev("vscode.open", "Template.VsCodeOpen", "code.cmd", "%LOCALAPPDATA%\\Programs\\Microsoft VS Code\\bin\\code.cmd", runOnFolders: true),
        Dev("terminal.open", "Template.TerminalOpen", "wt.exe", null),
        Dev("powershell.open", "Template.PowerShellOpen", "powershell.exe", null),
        Dev("cmd.open", "Template.CmdOpen", "cmd.exe", null),
        Dev("gitbash.open", "Template.GitBashOpen", "git.exe", "%ProgramFiles%\\Git\\git-bash.exe"),
        Command("git.init", "Template.GitInit", "Template.GitInitDesc", "git.exe", "%ProgramFiles%\\Git\\bin\\git.exe", "init", foldersOnly: true),
        Command("git.status", "Template.GitStatus", "Template.GitStatusDesc", "git.exe", "%ProgramFiles%\\Git\\bin\\git.exe", "status", foldersOnly: true),
        Command("copy.path", "Template.CopyPath", "Template.CopyPathDesc", "powershell.exe", null, "Set-Clipboard -Value $args[0]", bundled: true),
        Command("hash.sha256", "Template.HashSha256", "Template.HashSha256Desc", "powershell.exe", null, "(Get-FileHash $args[0] -Algorithm SHA256).Hash | Set-Clipboard", bundled: true),
        Command("hash.md5", "Template.HashMd5", "Template.HashMd5Desc", "powershell.exe", null, "(Get-FileHash $args[0] -Algorithm MD5).Hash | Set-Clipboard", bundled: true),
        Command("python.run", "Template.PythonRun", "Template.PythonRunDesc", "python.exe", null, null, exts: new[] { ".py" }),
        Command("node.run", "Template.NodeRun", "Template.NodeRunDesc", "node.exe", null, null, exts: new[] { ".js", ".mjs", ".cjs" }),

        // ---------------- File management
        Command("copy.extension", "Template.CopyExt", "Template.CopyExtDesc", "powershell.exe", null, "Set-Clipboard -Value ([System.IO.Path]::GetExtension($args[0]))", bundled: true),
        Command("copy.name", "Template.CopyName", "Template.CopyNameDesc", "powershell.exe", null, "Set-Clipboard -Value ([System.IO.Path]::GetFileName($args[0]))", bundled: true),
        Command("zip.compress", "Template.ZipCompress", "Template.ZipCompressDesc", "powershell.exe", null, "Compress-Archive -Path $args -DestinationPath ($args[0] + '.zip') -Force", bundled: true),
        Command("file.backup", "Template.FileBackup", "Template.FileBackupDesc", "powershell.exe", null, "Copy-Item $args[0] ($args[0] + '.bak') -Force"),
        Command("folder.list", "Template.FolderList", "Template.FolderListDesc", "powershell.exe", null, "Set-Clipboard -Value ((Get-ChildItem $args[0] | Select-Object -ExpandProperty Name) -join \"`r`n\")", bundled: true, foldersOnly: true),
        Command("folder.size", "Template.FolderSize", "Template.FolderSizeDesc", "powershell.exe", null, "Set-Clipboard -Value (\"{0:N2} MB\" -f ((Get-ChildItem $args[0] -Recurse -File | Measure-Object Length -Sum).Sum / 1MB))", bundled: true, foldersOnly: true),
        Command("hidden.show", "Template.HiddenShow", "Template.HiddenShowDesc", "powershell.exe", null, "$key='HKCU:\\Software\\Microsoft\\Windows\\CurrentVersion\\Explorer\\Advanced'; Set-ItemProperty $key Hidden ($(if((Get-ItemProperty $key).Hidden -eq 1){0}else{1})); ", bundled: true, foldersOnly: true),
        Command("file.properties", "Template.FileProperties", "Template.FilePropertiesDesc", "powershell.exe", null, "Get-ItemProperty $args[0] | Out-String | Set-Clipboard"),

        // ---------------- System tools (all bundled with Windows)
        Sys("taskmgr.open", "Template.TaskManager", "taskmgr.exe"),
        Sys("devmgr.open", "Template.DeviceManager", "devmgmt.msc"),
        Sys("diskmgmt.open", "Template.DiskManagement", "diskmgmt.msc"),
        Sys("control.open", "Template.ControlPanel", "control.exe"),
        Sys("settings.open", "Template.WindowsSettings", "explorer.exe", "ms-settings:"),
        Sys("services.open", "Template.Services", "services.msc"),
        Sys("msinfo.open", "Template.SystemInfo", "msinfo32.exe"),
        Sys("resmon.open", "Template.ResourceMonitor", "resmon.exe"),
        Sys("eventvwr.open", "Template.EventViewer", "eventvwr.msc"),
        Sys("regedit.open", "Template.RegistryEditor", "regedit.exe"),

        // ---------------- Media tools
        Image("img.to.png", "Template.ImgToPng", "png"),
        Image("img.to.jpg", "Template.ImgToJpg", "jpg"),
        Image("img.to.webp", "Template.ImgToWebp", "webp"),
        Image("img.resize", "Template.ImgResize", "resize"),
        Image("img.info", "Template.ImgInfo", "info"),
        Image("img.strip", "Template.ImgStripMetadata", "strip"),
    };

    private static TemplateDefinition Dev(
        string key, string nameResource, string pathExe, string? wellKnownPath, bool runOnFolders = true) =>
        new()
        {
            Key = key,
            Category = TemplateCategory.SoftwareDevelopment,
            NameResourceKey = nameResource,
            DescriptionResourceKey = nameResource + "Desc",
            Dependencies = new[]
            {
                pathExe is not null
                    ? new ExternalDependency { Name = pathExe, CheckKind = DependencyCheckKind.WellKnownPath, Target = pathExe }
                    : new ExternalDependency { Name = pathExe, CheckKind = DependencyCheckKind.PathSearch, Target = pathExe },
            },
            DefaultLocations = runOnFolders
                ? new[] { MenuLocation.FolderBackground, MenuLocation.Folder, MenuLocation.File }
                : new[] { MenuLocation.File },
        };

    private static TemplateDefinition Command(
        string key, string nameResource, string descResource, string exe, string? wellKnownPath,
        string? inlineCommand, bool bundled = false, bool foldersOnly = false, string[]? exts = null) =>
        new()
        {
            Key = key,
            Category = CategoryFor(key),
            NameResourceKey = nameResource,
            DescriptionResourceKey = descResource,
            FileExtensions = exts ?? Array.Empty<string>(),
            Dependencies = new[]
            {
                bundled
                    ? new ExternalDependency { Name = exe, CheckKind = DependencyCheckKind.BundledWithWindows, Target = exe }
                    : new ExternalDependency { Name = exe, CheckKind = DependencyCheckKind.PathSearch, Target = exe },
            },
            DefaultLocations = foldersOnly
                ? new[] { MenuLocation.Folder, MenuLocation.FolderBackground }
                : exts is { Length: > 0 }
                    ? new[] { MenuLocation.FileType }
                    : new[] { MenuLocation.File },
        };

    private static TemplateDefinition Sys(string key, string nameResource, string exe, string? arguments = null) =>
        new()
        {
            Key = key,
            Category = TemplateCategory.SystemTools,
            NameResourceKey = nameResource,
            DescriptionResourceKey = nameResource + "Desc",
            Dependencies = new[]
            {
                new ExternalDependency { Name = exe, CheckKind = DependencyCheckKind.BundledWithWindows, Target = exe },
            },
            DefaultLocations = new[] { MenuLocation.DesktopBackground, MenuLocation.ThisPC },
        };

    private static TemplateDefinition Image(string key, string nameResource, string mode) => new()
    {
        Key = key,
        Category = TemplateCategory.MediaTools,
        NameResourceKey = nameResource,
        DescriptionResourceKey = nameResource + "Desc",
        FileExtensions = new[] { ".png", ".jpg", ".jpeg", ".bmp", ".gif", ".webp", ".tif", ".tiff" },
        Dependencies = new[]
        {
            new ExternalDependency { Name = "magick.exe", CheckKind = DependencyCheckKind.PathSearch, Target = "magick.exe" },
            new ExternalDependency { Name = "ffmpeg.exe", CheckKind = DependencyCheckKind.PathSearch, Target = "ffmpeg.exe" },
        },
        DefaultLocations = new[] { MenuLocation.FileType },
    };

    private static TemplateCategory CategoryFor(string key) => key switch
    {
        "copy.path" or "hash.sha256" or "hash.md5" or "python.run" or "node.run" => TemplateCategory.SoftwareDevelopment,
        _ => TemplateCategory.FileManagement,
    };
}

/// <summary>Turns a template definition into a concrete CustomMenuItem with real commands.</summary>
public static class TemplateItemFactory
{
    public static CustomMenuItem Build(TemplateDefinition template, IReadOnlyList<MenuLocation> locations, string? iconPath)
    {
        var item = new CustomMenuItem
        {
            Title = template.Key,
            Locations = locations.ToList(),
            FileExtensions = template.FileExtensions.ToList(),
            IconPath = iconPath,
            ActionType = CustomActionType.RunCmdCommand,
            InlineCommand = string.Empty,
            ShowOnlyWithShift = false,
        };

        switch (template.Key)
        {
            case "vscode.open":
                item.ActionType = CustomActionType.LaunchApplication;
                item.Command = ResolveDependency(template, "code.cmd") ?? "code";
                item.Arguments = "\"%1\"";
                break;
            case "terminal.open":
                item.ActionType = CustomActionType.LaunchApplication;
                item.Command = "wt.exe";
                item.Arguments = "-d \"%V\"";
                break;
            case "powershell.open":
                item.ActionType = CustomActionType.LaunchApplication;
                item.Command = "powershell.exe";
                item.Arguments = "-NoExit -Command \"Set-Location '%V'\"";
                break;
            case "cmd.open":
                item.ActionType = CustomActionType.LaunchApplication;
                item.Command = "cmd.exe";
                item.Arguments = "/d /k \"cd /d \"%V\"\"";
                break;
            case "gitbash.open":
                item.ActionType = CustomActionType.LaunchApplication;
                item.Command = ResolveDependency(template, "git-bash.exe") ?? "git-bash.exe";
                break;
            case "git.init":
                item.InlineCommand = "cd /d \"%V\" && git init";
                break;
            case "git.status":
                item.InlineCommand = "cd /d \"%V\" && git status";
                break;
            case "copy.path":
            case "copy.extension":
            case "copy.name":
            case "hash.sha256":
            case "hash.md5":
            case "zip.compress":
            case "file.backup":
            case "folder.list":
            case "folder.size":
            case "file.properties":
                item.ActionType = CustomActionType.RunPowerShellCommand;
                item.InlineCommand = PowerShellFor(template.Key);
                break;
            case "hidden.show":
                item.ActionType = CustomActionType.RunPowerShellCommand;
                item.InlineCommand = "$k='HKCU:\\Software\\Microsoft\\Windows\\CurrentVersion\\Explorer\\Advanced'; $cur=(Get-ItemProperty $k).Hidden; Set-ItemProperty $k Hidden ($(if($cur -eq 1){0}else{1}));";
                break;
            case "python.run":
                item.ActionType = CustomActionType.RunPythonScript;
                item.Command = string.Empty;
                break;
            case "node.run":
                item.ActionType = CustomActionType.RunNodeScript;
                item.Command = string.Empty;
                break;
            case "taskmgr.open": item.ActionType = CustomActionType.LaunchApplication; item.Command = "taskmgr.exe"; break;
            case "devmgr.open": item.ActionType = CustomActionType.LaunchApplication; item.Command = "devmgmt.msc"; break;
            case "diskmgmt.open": item.ActionType = CustomActionType.LaunchApplication; item.Command = "diskmgmt.msc"; break;
            case "control.open": item.ActionType = CustomActionType.LaunchApplication; item.Command = "control.exe"; break;
            case "settings.open": item.ActionType = CustomActionType.OpenFolder; item.Command = "ms-settings:"; break;
            case "services.open": item.ActionType = CustomActionType.LaunchApplication; item.Command = "services.msc"; break;
            case "msinfo.open": item.ActionType = CustomActionType.LaunchApplication; item.Command = "msinfo32.exe"; break;
            case "resmon.open": item.ActionType = CustomActionType.LaunchApplication; item.Command = "resmon.exe"; break;
            case "eventvwr.open": item.ActionType = CustomActionType.LaunchApplication; item.Command = "eventvwr.msc"; break;
            case "regedit.open": item.ActionType = CustomActionType.LaunchApplication; item.Command = "regedit.exe"; item.RunAsAdmin = true; break;
            case "img.to.png": item.InlineCommand = MagickConvertTo("png"); item.ActionType = CustomActionType.RunCmdCommand; break;
            case "img.to.jpg": item.InlineCommand = MagickConvertTo("jpg"); item.ActionType = CustomActionType.RunCmdCommand; break;
            case "img.to.webp": item.InlineCommand = MagickConvertTo("webp"); item.ActionType = CustomActionType.RunCmdCommand; break;
            case "img.resize":
                item.ActionType = CustomActionType.RunCmdCommand;
                item.InlineCommand = "magick convert \"%1\" -resize 1280x1280\\> \"%~dpn1_resized%~x1\"";
                break;
            case "img.info":
                item.ActionType = CustomActionType.RunCmdCommand;
                item.InlineCommand = "magick identify \"%1\"";
                break;
            case "img.strip":
                item.ActionType = CustomActionType.RunCmdCommand;
                item.InlineCommand = "magick convert \"%1\" -strip \"%~dpn1_clean%~x1\"";
                break;
            default:
                item.ActionType = CustomActionType.RunCmdCommand;
                item.InlineCommand = "echo %1";
                break;
        }

        return item;
    }

    private static string? ResolveDependency(TemplateDefinition template, string name) =>
        template.Dependencies.FirstOrDefault(d => d.ResolvedPath?.EndsWith(name, StringComparison.OrdinalIgnoreCase) == true)?.ResolvedPath;

    private static string MagickConvertTo(string format) =>
        $"magick convert \"%1\" \"%~dpn1.{format}\"";

    private static string PowerShellFor(string key) => key switch
    {
        "copy.path" => "Set-Clipboard -Value $args[0]",
        "copy.extension" => "Set-Clipboard -Value ([System.IO.Path]::GetExtension($args[0]))",
        "copy.name" => "Set-Clipboard -Value ([System.IO.Path]::GetFileName($args[0]))",
        "hash.sha256" => "(Get-FileHash $args[0] -Algorithm SHA256).Hash | Set-Clipboard",
        "hash.md5" => "(Get-FileHash $args[0] -Algorithm MD5).Hash | Set-Clipboard",
        "zip.compress" => "Compress-Archive -Path $args -DestinationPath ($args[0] + '.zip') -Force",
        "file.backup" => "Copy-Item $args[0] ($args[0] + '.bak') -Force",
        "folder.list" => "Set-Clipboard -Value ((Get-ChildItem $args[0] | Select-Object -ExpandProperty Name) -join \"`r`n\")",
        "folder.size" => "Set-Clipboard -Value (\"{0:N2} MB\" -f ((Get-ChildItem $args[0] -Recurse -File | Measure-Object Length -Sum).Sum / 1MB))",
        "file.properties" => "Get-ItemProperty $args[0] | Out-String | Set-Clipboard",
        _ => "echo $args",
    };
}
