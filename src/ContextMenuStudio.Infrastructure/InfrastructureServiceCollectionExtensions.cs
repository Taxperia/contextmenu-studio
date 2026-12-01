using ContextMenuStudio.Core.Abstractions;
using ContextMenuStudio.Infrastructure.Analysis;
using ContextMenuStudio.Infrastructure.Backup;
using ContextMenuStudio.Infrastructure.Custom;
using ContextMenuStudio.Infrastructure.Profiles;
using ContextMenuStudio.Infrastructure.Registry;
using ContextMenuStudio.Infrastructure.Shell;
using ContextMenuStudio.Infrastructure.Storage;
using ContextMenuStudio.Infrastructure.Templates;
using ContextMenuStudio.Infrastructure.Update;
using Microsoft.Extensions.DependencyInjection;

namespace ContextMenuStudio.Infrastructure;

/// <summary>Registers every infrastructure service. The app layer adds its own services on top.</summary>
public static class InfrastructureServiceCollectionExtensions
{
    public static IServiceCollection AddContextMenuStudioCoreServices(
        this IServiceCollection services, string? appDataDirectory = null)
    {
        var environment = new WindowsEnvironmentInfo();
        var dataDir = appDataDirectory ?? environment.AppDataDirectory;
        Directory.CreateDirectory(dataDir);
        var backupDir = appDataDirectory is null ? environment.BackupDirectory : Path.Combine(dataDir, "Backups");

        services.AddSingleton<IEnvironmentInfo>(environment);
        services.AddSingleton<IDatabase>(_ => new SqliteDatabase(
            appDataDirectory is null ? environment.DatabasePath : Path.Combine(dataDir, "contextmenu-studio.db")));
        services.AddSingleton<ILogStore>(_ => new JsonLogStore(Path.Combine(dataDir, "Logs")));

        services.AddSingleton<IRegistryStore, WindowsRegistryStore>();
        services.AddSingleton<MutationApplier>();
        services.AddSingleton<IMenuScanner, MenuScanner>();
        services.AddSingleton<IMenuManagementService, MenuManagementService>();
        services.AddSingleton<IBackupService>(sp => new BackupService(
            sp.GetRequiredService<IRegistryStore>(),
            sp.GetRequiredService<IDatabase>(),
            backupDir));
        services.AddSingleton<IHistoryService, HistoryService>();
        services.AddSingleton<ICustomMenuService, CustomMenuService>();
        services.AddSingleton<IProfileService, ProfileService>();
        services.AddSingleton<ITemplateService, TemplateService>();
        services.AddSingleton<IAnalysisService, AnalysisService>();
        services.AddSingleton<IElevationService>(sp => new ElevationService(
            environment.AppExecutablePath,
            sp.GetRequiredService<IRegistryStore>()));
        services.AddSingleton<IExplorerRefreshService, ExplorerRefreshService>();
        services.AddSingleton<Windows11IntegrationService>();
        services.AddSingleton<GitHubUpdateService>();
        services.AddSingleton<IUpdateService>(sp => sp.GetRequiredService<GitHubUpdateService>());
        services.AddSingleton<ISettingsService, SettingsService>();

        return services;
    }
}
