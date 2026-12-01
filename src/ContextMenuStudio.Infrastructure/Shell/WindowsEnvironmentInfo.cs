using System.IO;
using System.Reflection;
using ContextMenuStudio.Core.Abstractions;

namespace ContextMenuStudio.Infrastructure.Shell;

/// <summary>Real environment facts, computed once per process.</summary>
public sealed class WindowsEnvironmentInfo : IEnvironmentInfo
{
    public WindowsEnvironmentInfo()
    {
        BuildNumber = Environment.OSVersion.Version.Build;
        IsWindows11OrLater = BuildNumber >= 22000;
        OsVersionString = Environment.OSVersion.Version.ToString();
        OsDisplayName = IsWindows11OrLater
            ? $"Windows 11 ({BuildNumber})"
            : $"Windows 10 ({BuildNumber})";
        Architecture = Environment.Is64BitOperatingSystem
            ? (Environment.Is64BitProcess ? "x64" : "x64 OS / x86 process")
            : "x86";
        AppVersion = Assembly.GetEntryAssembly()?.GetName().Version?.ToString(3) ?? "1.0.0";

        var appData = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "ContextMenuStudio");
        AppDataDirectory = appData;
        BackupDirectory = Path.Combine(appData, "Backups");
        DatabasePath = Path.Combine(appData, "contextmenu-studio.db");
        AppExecutablePath = Environment.ProcessPath
            ?? Path.Combine(AppContext.BaseDirectory, "ContextMenuStudio.exe");

        using var identity = System.Security.Principal.WindowsIdentity.GetCurrent();
        IsUserAdministrator = new System.Security.Principal.WindowsPrincipal(identity)
            .IsInRole(System.Security.Principal.WindowsBuiltInRole.Administrator);
    }

    public bool IsWindows11OrLater { get; }
    public int BuildNumber { get; }
    public string OsVersionString { get; }
    public string OsDisplayName { get; }
    public string Architecture { get; }
    public bool IsUserAdministrator { get; }
    public string AppVersion { get; }
    public string AppDataDirectory { get; }
    public string BackupDirectory { get; }
    public string DatabasePath { get; }
    public string AppExecutablePath { get; }
}
