using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using ContextMenuStudio.App.ViewModels;
using ContextMenuStudio.Core.Abstractions;
using Microsoft.Extensions.DependencyInjection;

namespace ContextMenuStudio.App.Views;

public partial class MainWindow : Window
{
    private readonly MainViewModel _viewModel;
    private readonly ILocalizationService _loc;

    public MainWindow()
    {
        InitializeComponent();
        _loc = App.Services.GetRequiredService<ILocalizationService>();
        _viewModel = App.Services.GetRequiredService<MainViewModel>();
        DataContext = _viewModel;

        Resources["BoolToVisibilityConverter"] = FindResource("BoolToVisibilityConverter");

        _viewModel.SelectedNav = _viewModel.Navigation[0];
        _ = _viewModel.RefreshUndoFlagsAsync();

        _loc.LanguageChanged += OnLanguageChanged;
        ApplyLocalizedChrome();
    }

    private void OnLanguageChanged(object? sender, EventArgs e) => ApplyLocalizedChrome();

    private void ApplyLocalizedChrome()
    {
        Title = _loc["app.name"];
        _viewModel.AppTitle = _loc["app.name"];
        _viewModel.SearchToolTip = _loc["search.tooltip"];
        _viewModel.UndoToolTip = _loc["history.undo"];
        _viewModel.RedoToolTip = _loc["history.redo"];

        // Nav labels come from localization keys by nav item key.
        foreach (var nav in _viewModel.Navigation)
        {
            nav.Label = _loc["nav." + nav.Key];
        }
    }

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        base.OnPreviewKeyDown(e);

        if (e.Key == Key.F5 || (Keyboard.Modifiers == ModifierKeys.Control && e.Key == Key.R))
        {
            _viewModel.RefreshCommand.Execute(null);
            e.Handled = true;
        }
        else if (Keyboard.Modifiers == ModifierKeys.Control && e.Key == Key.Z)
        {
            _viewModel.UndoCommand.Execute(null);
            e.Handled = true;
        }
        else if (Keyboard.Modifiers == ModifierKeys.Control && e.Key == Key.Y)
        {
            _viewModel.RedoCommand.Execute(null);
            e.Handled = true;
        }
        else if (Keyboard.Modifiers == ModifierKeys.Control && e.Key == Key.F)
        {
            SearchBox.Focus();
            SearchBox.SelectAll();
            e.Handled = true;
        }
    }

    private void OnMinimizeClick(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;

    private void OnMaximizeClick(object sender, RoutedEventArgs e) =>
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;

    private void OnCloseClick(object sender, RoutedEventArgs e) => Close();
}
