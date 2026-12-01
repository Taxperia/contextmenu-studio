using System.Windows;
using System.Windows.Controls;
using ContextMenuStudio.App.ViewModels;

namespace ContextMenuStudio.App.Views;

public partial class SettingsPage : UserControl
{
    public SettingsPage(SettingsViewModel viewModel)
    {
        InitializeComponent();
        DataContext = viewModel;
    }

    private void OnAccentChecked(object sender, RoutedEventArgs e)
    {
        if (DataContext is SettingsViewModel vm && sender is System.Windows.Controls.RadioButton radio
            && radio.DataContext is string accentHex)
        {
            vm.SelectedAccent = accentHex;
        }
    }
}
