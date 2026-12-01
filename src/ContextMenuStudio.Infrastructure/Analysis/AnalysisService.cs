using System.IO;
using ContextMenuStudio.Core;
using ContextMenuStudio.Core.Abstractions;
using ContextMenuStudio.Core.Models;
using ContextMenuStudio.Infrastructure.Registry;
using Microsoft.Extensions.Logging;

namespace ContextMenuStudio.Infrastructure.Analysis;

/// <summary>
/// Finds leftover, broken and duplicate menu entries. It never deletes anything:
/// the report feeds the cleanup page where the user approves each fix.
/// </summary>
public sealed class AnalysisService : IAnalysisService
{
    private readonly IRegistryStore _registry;
    private readonly ILogger<AnalysisService>? _logger;

    public AnalysisService(IRegistryStore registry, ILogger<AnalysisService>? logger = null)
    {
        _registry = registry;
        _logger = logger;
    }

    public async Task<AnalysisReport> AnalyzeAsync(IReadOnlyList<MenuEntry> entries, IProgressSink progress)
    {
        var report = new AnalysisReport { ScannedEntryCount = entries.Count };
        var issues = new List<AnalysisIssue>();

        var total = Math.Max(1, entries.Count);
        for (var i = 0; i < entries.Count; i++)
        {
            progress.CancellationToken.ThrowIfCancellationRequested();
            if (i % 5 == 0)
            {
                progress.Report((int)(i * 100.0 / total), entries[i].DisplayName);
            }

            var entry = entries[i];
            issues.AddRange(AnalyzeEntry(entry));
        }

        issues.AddRange(FindDuplicates(entries));
        report.Issues = issues;
        report.FinishedUtc = DateTime.UtcNow;
        progress.Report(100, "Done");

        _logger?.LogInformation(
            "Analysis: {Entries} entries, {Issues} issues", entries.Count, issues.Count);
        return await Task.FromResult(report);
    }

    private IEnumerable<AnalysisIssue> AnalyzeEntry(MenuEntry entry)
    {
        var issues = new List<AnalysisIssue>();
        var severityDefault = entry.Origin == ItemOrigin.WindowsBuiltIn ? IssueSeverity.Warning : IssueSeverity.Error;

        switch (entry.Kind)
        {
            case MenuKind.StaticVerb or MenuKind.SubVerb:
                AnalyzeVerb(entry, issues, severityDefault);
                break;
            case MenuKind.ShellExtension:
                AnalyzeShellExtension(entry, issues);
                break;
            case MenuKind.SendToLink:
                AnalyzeSendTo(entry, issues);
                break;
            case MenuKind.ShellNew:
                AnalyzeShellNew(entry, issues);
                break;
        }

        if (entry.IconPath is not null && !entry.IconPath.StartsWith("@")
            && !File.Exists(ExpandPath(entry.IconPath))
            && !entry.IconPath.StartsWith("shell32.dll", StringComparison.OrdinalIgnoreCase)
            && !entry.IconPath.Contains("ms-resource:", StringComparison.OrdinalIgnoreCase))
        {
            issues.Add(Create(entry, IssueCode.IconPathMissing, IssueSeverity.Warning,
                "The icon file does not exist.",
                detail: entry.IconPath,
                recommendation: "Clear the icon value or point it at an existing file."));
        }

        return issues;
    }

    private void AnalyzeVerb(MenuEntry entry, List<AnalysisIssue> issues, IssueSeverity severity)
    {
        var hasCommandKey = entry.KeyPath is not null
            && _registry.KeyExists(entry.KeyPath.Join("command"));
        var command = entry.Command;

        if (!hasCommandKey && command is null && entry.Children.Count == 0)
        {
            issues.Add(Create(entry, IssueCode.EmptyVerbKey, IssueSeverity.Info,
                "This verb has no command and no submenu; it does nothing.",
                recommendation: "Remove the empty verb key."));
            return;
        }

        if (command is not null && entry.CommandTarget is not null
            && !entry.CommandTarget.StartsWith("ms-resource:", StringComparison.OrdinalIgnoreCase)
            && !entry.CommandTarget.StartsWith("shell:", StringComparison.OrdinalIgnoreCase)
            && !File.Exists(entry.CommandTarget)
            && ResolveOnPath(Path.GetFileName(entry.CommandTarget)) is null)
        {
            issues.Add(Create(entry, IssueCode.CommandTargetMissing, severity,
                "The command target no longer exists - typically left behind by an uninstalled program.",
                detail: entry.CommandTarget,
                recommendation: "Remove the entry or repair the application."));
        }
    }

    private void AnalyzeShellExtension(MenuEntry entry, List<AnalysisIssue> issues)
    {
        if (entry.Clsid is null)
        {
            issues.Add(Create(entry, IssueCode.InvalidRegistryData, IssueSeverity.Error,
                "The handler key does not point to a valid CLSID.",
                recommendation: "Remove the handler key."));
            return;
        }

        var clsidKey = ContextMenuStudio.Core.Models.RegistryPath.ClassesRoot($@"CLSID\{entry.Clsid}");
        if (!_registry.KeyExists(clsidKey))
        {
            issues.Add(Create(entry, IssueCode.ClsidNotRegistered, IssueSeverity.Error,
                "The CLSID is not registered - this is an orphaned menu entry.",
                detail: entry.Clsid,
                recommendation: "Remove the orphaned handler key."));
            return;
        }

        if (entry.CommandTarget is null)
        {
            issues.Add(Create(entry, IssueCode.ClsidServerMissing, IssueSeverity.Error,
                "The COM server (InprocServer32/LocalServer32) is missing.",
                detail: entry.Clsid,
                recommendation: "Remove the broken registration or reinstall the application."));
            return;
        }

        var dllCandidate = entry.CommandTarget;
        if (dllCandidate.EndsWith(".dll", StringComparison.OrdinalIgnoreCase)
            && !File.Exists(ExpandPath(dllCandidate))
            && ResolveOnPath(Path.GetFileName(dllCandidate)) is null)
        {
            issues.Add(Create(entry, IssueCode.HandlerDllMissing, IssueSeverity.Error,
                "The handler DLL no longer exists - left behind by an uninstalled program.",
                detail: dllCandidate,
                recommendation: "Remove the orphaned handler key."));
        }
    }

    private void AnalyzeSendTo(MenuEntry entry, List<AnalysisIssue> issues)
    {
        if (entry.CommandTarget is not null
            && !entry.CommandTarget.StartsWith("shell:", StringComparison.OrdinalIgnoreCase)
            && !entry.CommandTarget.Contains("::{", StringComparison.OrdinalIgnoreCase)
            && !File.Exists(ExpandPath(entry.CommandTarget))
            && ResolveOnPath(Path.GetFileName(entry.CommandTarget)) is null)
        {
            issues.Add(Create(entry, IssueCode.BrokenSendToLink, IssueSeverity.Error,
                "The Send To shortcut points to a missing target.",
                detail: entry.CommandTarget,
                recommendation: "Remove the shortcut."));
        }
    }

    private void AnalyzeShellNew(MenuEntry entry, List<AnalysisIssue> issues)
    {
        if (entry.FileExtension is null)
        {
            return;
        }

        // A ShellNew entry is useless when the extension itself has no association anymore.
        var extKey = ContextMenuStudio.Core.Models.RegistryPath.ClassesRoot(entry.FileExtension);
        if (!_registry.KeyExists(extKey))
        {
            issues.Add(Create(entry, IssueCode.ShellNewExtensionMissing, IssueSeverity.Warning,
                $"The extension {entry.FileExtension} has no registration anymore.",
                recommendation: "Remove the ShellNew registration."));
            return;
        }

        if (entry.CommandTarget is not null && File.Exists(ExpandPath(entry.CommandTarget)) is false
            && (entry.Command?.StartsWith('%') != true))
        {
            issues.Add(Create(entry, IssueCode.IconPathMissing, IssueSeverity.Info,
                "The new item template file is missing.",
                detail: entry.CommandTarget,
                recommendation: "Remove the template reference or recreate the template file."));
        }
    }

    private IEnumerable<AnalysisIssue> FindDuplicates(IReadOnlyList<MenuEntry> entries)
    {
        // True duplicates: same location + same command registered more than once,
        // regardless of display name. Same name with a different command is legitimate.
        var byCommand = entries
            .Where(e => e.Kind is MenuKind.StaticVerb or MenuKind.SubVerb)
            .Where(e => !string.IsNullOrWhiteSpace(e.Command))
            .GroupBy(e => $"{e.Location}|{e.Command!.Trim()}", StringComparer.OrdinalIgnoreCase);

        foreach (var dup in byCommand.Where(g => g.Count() > 1))
        {
            var first = dup.First();
            yield return Create(first, IssueCode.DuplicateDisplayName, IssueSeverity.Info,
                $"'{first.DisplayName}' is registered {dup.Count()} times with the same command in {first.Location}.",
                detail: string.Join(" | ", dup.Select(d => d.KeyPath?.ToString() ?? d.FilePath ?? "")),
                recommendation: "Keep one registration and remove the redundant copies.");
        }
    }

    private static AnalysisIssue Create(
        MenuEntry entry, IssueCode code, IssueSeverity severity, string message,
        string? detail = null, string? recommendation = null) => new()
    {
        EntryId = entry.Id,
        EntryName = entry.DisplayName,
        Location = entry.Location,
        Kind = entry.Kind,
        Code = code,
        Severity = severity,
        Message = message,
        Detail = detail,
        Recommendation = recommendation,
        KeyPath = entry.KeyPath,
        FilePath = entry.FilePath,
    };

    private static string ExpandPath(string path) =>
        Environment.ExpandEnvironmentVariables(path.Replace('"', ' ').Trim());

    internal static string? ResolveOnPath(string fileName)
    {
        if (string.IsNullOrWhiteSpace(fileName) || !Path.HasExtension(fileName))
        {
            return null;
        }

        foreach (var dir in (Environment.GetEnvironmentVariable("PATH") ?? string.Empty)
                     .Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            try
            {
                var candidate = Path.Combine(dir, fileName);
                if (File.Exists(candidate))
                {
                    return candidate;
                }
            }
            catch (ArgumentException)
            {
                // malformed PATH entry
            }
        }

        return null;
    }
}
