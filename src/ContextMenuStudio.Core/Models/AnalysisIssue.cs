namespace ContextMenuStudio.Core.Models;

/// <summary>A problem found by the analysis engine, attached to a concrete menu entry.</summary>
public sealed class AnalysisIssue
{
    public required string EntryId { get; init; }
    public required string EntryName { get; init; }
    public MenuLocation Location { get; init; }
    public MenuKind Kind { get; init; }
    public IssueCode Code { get; init; }
    public IssueSeverity Severity { get; init; }
    public required string Message { get; init; }
    public string? Detail { get; init; }

    /// <summary>Suggested fix shown in the UI; the app never deletes without user confirmation.</summary>
    public string? Recommendation { get; init; }

    public RegistryPath? KeyPath { get; init; }
    public string? FilePath { get; init; }
}

/// <summary>Aggregated analysis outcome for the dashboard and the cleanup page.</summary>
public sealed class AnalysisReport
{
    public DateTime StartedUtc { get; init; } = DateTime.UtcNow;
    public DateTime FinishedUtc { get; set; }
    public int ScannedEntryCount { get; set; }
    public List<AnalysisIssue> Issues { get; set; } = new();

    public int ErrorCount => Issues.Count(i => i.Severity == IssueSeverity.Error);
    public int WarningCount => Issues.Count(i => i.Severity == IssueSeverity.Warning);
    public bool HasIssues => Issues.Count > 0;
}
