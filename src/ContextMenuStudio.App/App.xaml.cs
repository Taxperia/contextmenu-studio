using System.IO;
using System.Windows;
using ContextMenuStudio.App.Localization;
using ContextMenuStudio.App.Services;
using ContextMenuStudio.App.Theming;
using ContextMenuStudio.App.ViewModels;
using ContextMenuStudio.App.Views;
using ContextMenuStudio.Core.Abstractions;
using ContextMenuStudio.Infrastructure;
using ContextMenuStudio.Infrastructure.Shell;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace ContextMenuStudio.App;

/// <summary>
/// Application bootstrap: builds the DI container, initializes storage, applies the
/// saved theme/language, and handles the --apply-registry-ops elevated helper mode.
/// </summary>
public partial class App : Application
{
    public static IServiceProvider Services { get; private set; } = null!;

    public static new App Current => (App)Application.Current;

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        // Elevated helper mode: apply a serialized registry batch and exit. No UI, no locale.
        if (e.Args.Length >= 2 && e.Args[0].Equals(ElevationService.ApplyArg, StringComparison.OrdinalIgnoreCase))
        {
            ExitWithHelperCode(await ElevatedOperationExecutor.ApplyFromFileAsync(e.Args[1]));
            return;
        }

        var services = new ServiceCollection();
        services.AddContextMenuStudioCoreServices();
        services.AddSingleton<ILocalizationService, LocalizationService>();
        services.AddSingleton<ThemeService>();
        services.AddSingleton<IconService>();
        services.AddSingleton<DialogService>();
        services.AddSingleton<MainViewModel>();
        services.AddTransient<OverviewViewModel>();
        services.AddTransient<OverviewPage>();
        services.AddTransient<MenuManagerViewModel>();
        services.AddTransient<MenuManagerPage>();
        services.AddTransient<MenuCreatorViewModel>();
        services.AddTransient<MenuCreatorPage>();
        services.AddTransient<VisualEditorViewModel>();
        services.AddTransient<VisualEditorPage>();
        services.AddTransient<TemplatesViewModel>();
        services.AddTransient<TemplatesPage>();
        services.AddTransient<CleanupViewModel>();
        services.AddTransient<CleanupPage>();
        services.AddTransient<ProfilesViewModel>();
        services.AddTransient<ProfilesPage>();
        services.AddTransient<RegistryEditorViewModel>();
        services.AddTransient<RegistryEditorPage>();
        services.AddTransient<BackupViewModel>();
        services.AddTransient<BackupPage>();
        services.AddTransient<HistoryViewModel>();
        services.AddTransient<HistoryPage>();
        services.AddTransient<SettingsViewModel>();
        services.AddTransient<SettingsPage>();
        services.AddTransient<AboutViewModel>();
        services.AddTransient<AboutPage>();
        Services = services.BuildServiceProvider();

        HookGlobalExceptionHandlers();

        await InitializeServicesAsync();
        ApplyThemeAndLanguage();

        var window = new MainWindow();
        MainWindow = window;
        window.Show();
    }

    private async Task InitializeServicesAsync()
    {
        var database = Services.GetRequiredService<IDatabase>();
        await database.InitializeAsync();

        var settings = Services.GetRequiredService<ISettingsService>();
        await ((Infrastructure.Storage.SettingsService)settings).LoadAsync();

        var localization = Services.GetRequiredService<ILocalizationService>();
        var language = settings.Settings.Language;
        if (!string.IsNullOrWhiteSpace(language))
        {
            localization.SetLanguage(language);
        }

        // Automatic backup pruning according to the retention setting.
        try
        {
            var backups = Services.GetRequiredService<IBackupService>();
            await backups.PruneOldBackupsAsync(settings.Settings.BackupRetentionDays);
        }
        catch (Exception ex)
        {
            Services.GetRequiredService<ILogStore>().Write(new Core.Models.LogRecord
            {
                Kind = Core.Models.LogEntryKind.Warning,
                Category = "Startup",
                Message = "Backup pruning failed",
                ExceptionType = ex.GetType().Name,
                ExceptionMessage = ex.Message,
            });
        }
    }

    private void ApplyThemeAndLanguage()
    {
        var settings = Services.GetRequiredService<ISettingsService>();
        var theme = Services.GetRequiredService<ThemeService>();
        theme.ApplyTheme();

        settings.SettingsChanged += (_, _) => theme.ApplyTheme();
    }

    private void HookGlobalExceptionHandlers()
    {
        DispatcherUnhandledException += (_, args) =>
        {
            LogFatal(args.Exception);
            args.Handled = ShowFatalDialog(args.Exception);
        };

        AppDomain.CurrentDomain.UnhandledException += (_, args) =>
        {
            if (args.ExceptionObject is Exception ex)
            {
                LogFatal(ex);
            }
        };

        System.Threading.Tasks.TaskScheduler.UnobservedTaskException += (_, args) =>
        {
            LogFatal(args.Exception);
            args.SetObserved();
        };
    }

    private void LogFatal(Exception exception)
    {
        try
        {
            Services?.GetRequiredService<ILogStore>().Write(new Core.Models.LogRecord
            {
                Kind = Core.Models.LogEntryKind.Error,
                Category = "Global",
                Message = "Unhandled exception",
                ExceptionType = exception.GetType().FullName,
                ExceptionMessage = exception.Message,
                Detail = exception.StackTrace,
            });
        }
        catch
        {
            // If logging itself is broken there is nothing left to do.
        }
    }

    private bool ShowFatalDialog(Exception exception)
    {
        var message = string.Format(
            TryLocate("error.unexpected"),
            exception.Message);

        var result = MessageBox.Show(
            $"{message}\n\n{exception.StackTrace}",
            TryLocate("app.name"),
            MessageBoxButton.YesNo,
            MessageBoxImage.Error);

        return result == MessageBoxResult.Yes; // continue running when the user chooses to
    }

    private static string TryLocate(string key) =>
        Services?.GetService<ILocalizationService>() is { } loc ? loc[key] : key;

    private void ExitWithHelperCode(int code)
    {
        Environment.ExitCode = code;
        Shutdown();
    }
}
