namespace ContextMenuStudio.Core.Models;

/// <summary>Application settings, persisted as JSON in the app data folder.</summary>
public sealed class AppSettings
{
    public ThemeMode Theme { get; set; } = ThemeMode.System;
    public string AccentColorHex { get; set; } = "#0F6CBD";
    public string Language { get; set; } = "en";
    public bool RunAtWindowsStartup { get; set; }
    public bool AutoBackup { get; set; } = true;
    public string? BackupDirectory { get; set; }
    public int BackupRetentionDays { get; set; } = 30;
    public bool ShowNotifications { get; set; } = true;
    public bool CheckForUpdatesOnStartup { get; set; } = true;
    public UpdateChannel UpdateChannel { get; set; } = UpdateChannel.Stable;
    public bool EnableAnimations { get; set; } = true;
    public bool DeveloperMode { get; set; }
    public bool SkipExplorerRefreshPrompt { get; set; }
    public string? LastUpdateCheckUtc { get; set; }
    public string? LastSeenVersion { get; set; }
    public List<string> FavoriteEntryIds { get; set; } = new();
}

/// <summary>GitHub repository coordinates used by the update service.</summary>
public static class AppMetadata
{
    public const string AppName = "ContextMenu Studio";
    public const string RepositoryOwner = "Taxperia";
    public const string RepositoryName = "contextmenu-studio";
    public const string RepositoryUrl = $"https://github.com/{RepositoryOwner}/{RepositoryName}";
    public const string ReleasesApiUrl = $"https://api.github.com/repos/{RepositoryOwner}/{RepositoryName}/releases";
    public const string IssueUrl = $"{RepositoryUrl}/issues";
}
