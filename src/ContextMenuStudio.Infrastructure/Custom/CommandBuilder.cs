using ContextMenuStudio.Core.Models;

namespace ContextMenuStudio.Infrastructure.Custom;

/// <summary>
/// Builds real registry command lines for every supported custom action type.
/// Windows expands %1 in a verb command to the full selection (quoted, space separated),
/// which is the documented multi select mechanism for classic verbs.
/// </summary>
public static class CommandBuilder
{
    public const string Placeholder = "%1";

    public static CommandBuildResult Build(CustomMenuItem item)
    {
        var selection = SelectionFragment(item.MultiFileBehavior);
        return item.ActionType switch
        {
            CustomActionType.LaunchApplication => BuildLaunch(item, selection),
            CustomActionType.OpenFile => BuildSimple("Open file", Quote(item.Command) + selection, item.RunAsAdmin),
            CustomActionType.OpenFolder => BuildSimple("Open folder", $"explorer.exe \"{item.Command}\"", item.RunAsAdmin),
            CustomActionType.OpenWebsite => BuildSimple("Open website", $"cmd.exe /d /s /c start \"\" \"{item.Command}\"", item.RunAsAdmin),
            CustomActionType.RunCmdCommand => BuildCmd(item, selection),
            CustomActionType.RunPowerShellCommand => BuildPowerShell(item, selection),
            CustomActionType.RunPythonScript => BuildInterpreter(item, selection, "python.exe", scriptArgs: true),
            CustomActionType.RunNodeScript => BuildInterpreter(item, selection, "node.exe", scriptArgs: true),
            CustomActionType.RunBatFile => BuildSimple("Run BAT", $"cmd.exe /d /s /c \"\"{item.Command}\"{selection}\"", item.RunAsAdmin),
            CustomActionType.RunScriptFile => BuildScriptFile(item, selection),
            _ => CommandBuildResult.Fail("Unsupported action type."),
        };
    }

    private static CommandBuildResult BuildLaunch(CustomMenuItem item, string selection)
    {
        if (string.IsNullOrWhiteSpace(item.Command))
        {
            return CommandBuildResult.Fail("An application path is required.");
        }

        var args = (item.Arguments ?? string.Empty).Trim();
        var selectionArg = selection.Length > 0 ? " " + selection : string.Empty;
        var command = Quote(item.Command)
            + (args.Length > 0 ? " " + args : string.Empty)
            + selectionArg;
        return BuildSimple("Launch", command, item.RunAsAdmin, workingDirectory: item.WorkingDirectory);
    }

    private static CommandBuildResult BuildCmd(CustomMenuItem item, string selection)
    {
        if (string.IsNullOrWhiteSpace(item.InlineCommand))
        {
            return CommandBuildResult.Fail("A command is required.");
        }

        var inline = EscapeForCmdQuotes(item.InlineCommand!.Trim());
        var tail = selection.Length > 0 ? " " + selection : string.Empty;
        var command = $"cmd.exe /d /s /c \" {inline}{tail} \"";
        return BuildSimple("CMD", command, item.RunAsAdmin, workingDirectory: item.WorkingDirectory);
    }

    private static CommandBuildResult BuildPowerShell(CustomMenuItem item, string selection)
    {
        if (string.IsNullOrWhiteSpace(item.InlineCommand))
        {
            return CommandBuildResult.Fail("A PowerShell command is required.");
        }

        var inline = EscapeForPowerShellDoubleQuotes(item.InlineCommand!.Trim());
        var selectionPart = item.MultiFileBehavior == MultiFileMode.RunOncePerItem
            ? $" foreach ($p in $args) {{ {inline.Replace("$path", "$p")} }}"
            : $" {inline}";
        var tail = selection.Length > 0 ? " " + selection : string.Empty;
        var command = $"powershell.exe -NoProfile -ExecutionPolicy Bypass -Command \"{selectionPart}{tail}\"";
        return BuildSimple("PowerShell", command, item.RunAsAdmin, workingDirectory: item.WorkingDirectory);
    }

    private static CommandBuildResult BuildInterpreter(CustomMenuItem item, string selection, string defaultExe, bool scriptArgs)
    {
        var exe = string.IsNullOrWhiteSpace(item.Command) ? defaultExe : item.Command;

        // Inline scripts run through -c; script files are passed as the first argument.
        if (!string.IsNullOrWhiteSpace(item.InlineCommand))
        {
            var inlineScript = item.InlineCommand!.Replace("\r", " ").Replace("\n", "; ");
            var tail = selection.Length > 0 ? " " + selection : string.Empty;
            return BuildSimple("Interpreter", $"{Quote(exe)} -c \"{inlineScript}\"{tail}", item.RunAsAdmin, workingDirectory: item.WorkingDirectory);
        }

        var scriptArg = scriptArgs && !string.IsNullOrWhiteSpace(item.Arguments)
            ? " " + Quote(item.Arguments!)
            : string.Empty;
        return BuildSimple("Interpreter", $"{Quote(exe)}{scriptArg}{(selection.Length > 0 ? " " + selection : string.Empty)}",
            item.RunAsAdmin, workingDirectory: item.WorkingDirectory);
    }

    private static CommandBuildResult BuildScriptFile(CustomMenuItem item, string selection)
    {
        var script = item.Command;
        if (string.IsNullOrWhiteSpace(script))
        {
            return CommandBuildResult.Fail("A script file is required.");
        }

        var ext = System.IO.Path.GetExtension(script).ToLowerInvariant();
        var selectionPart = selection.Length > 0 ? " " + selection : string.Empty;
        var command = ext switch
        {
            ".ps1" => $"powershell.exe -NoProfile -ExecutionPolicy Bypass -File \"{script}\"{selectionPart}",
            ".py" => $"python.exe \"{script}\"{selectionPart}",
            ".js" or ".mjs" or ".cjs" => $"node.exe \"{script}\"{selectionPart}",
            ".bat" or ".cmd" => $"cmd.exe /d /s /c \"\"{script}\"{selectionPart}\"",
            _ => null,
        };

        if (command is null)
        {
            return CommandBuildResult.Fail($"Unsupported script type '{ext}'. Supported: .ps1, .py, .js, .bat, .cmd");
        }

        return BuildSimple("Script", command, item.RunAsAdmin, workingDirectory: item.WorkingDirectory);
    }

    private static CommandBuildResult BuildSimple(
        string label, string command, bool runAsAdmin, string? workingDirectory = null)
    {
        if (runAsAdmin)
        {
            // Documented elevation wrapper: Start-Process -Verb RunAs works for any target
            // and avoids the single "runas" verb name collision.
            var escaped = command.Replace("\"", "\\\"");
            command = $"powershell.exe -NoProfile -WindowStyle Hidden -Command \"Start-Process -FilePath cmd.exe -ArgumentList '/d /s /c {escaped}' -Verb RunAs\"";
        }

        return CommandBuildResult.Ok(command, workingDirectory);
    }

    /// <summary>%1 fragment per multi file mode. Windows expands %1 to every selected path.</summary>
    private static string SelectionFragment(MultiFileMode mode) => mode switch
    {
        MultiFileMode.PassAllSelected => $" \"{Placeholder}\"",
        MultiFileMode.RunOncePerItem => $" \"{Placeholder}\"",
        _ => string.Empty,
    };

    public static string Quote(string path) => "\"" + path.Trim('"') + "\"";

    private static string EscapeForCmdQuotes(string text) => text.Replace("\"", "\\\"");

    private static string EscapeForPowerShellDoubleQuotes(string text) => text
        .Replace("`", "``")
        .Replace("\"", "`\"")
        .Replace("$", "`$");

    /// <summary>Strips the numeric order prefix from app managed verbs (cms_003_Name → Name).</summary>
    public static string StripOrderPrefix(string verbName)
    {
        if (!verbName.StartsWith(MenuLocations.AppVerbPrefix, StringComparison.OrdinalIgnoreCase))
        {
            return verbName;
        }

        var rest = verbName[MenuLocations.AppVerbPrefix.Length..];
        var underscore = rest.IndexOf('_');
        return underscore > 0 && rest[..underscore].All(char.IsDigit)
            ? rest[(underscore + 1)..]
            : rest;
    }
}

public sealed class CommandBuildResult
{
    public bool Success { get; init; }
    public string? Command { get; init; }
    public string? WorkingDirectory { get; init; }
    public string? Error { get; init; }

    public static CommandBuildResult Ok(string command, string? workingDirectory = null) =>
        new() { Success = true, Command = command, WorkingDirectory = workingDirectory };

    public static CommandBuildResult Fail(string error) => new() { Success = false, Error = error };
}
