using System.Windows;
using System.Windows.Controls;
using ContextMenuStudio.App.ViewModels;

namespace ContextMenuStudio.App.Views;

public partial class MenuCreatorPage : UserControl
{
    public MenuCreatorPage(MenuCreatorViewModel viewModel)
    {
        InitializeComponent();
        DataContext = viewModel;
    }

    private void OnLocationChanged(object sender, RoutedEventArgs e)
    {
        if (DataContext is MenuCreatorViewModel vm)
        {
            vm.RefreshPreviewCommand.Execute(null);
        }
    }
}
