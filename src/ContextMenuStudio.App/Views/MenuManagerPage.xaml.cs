using System.Windows.Controls;
using ContextMenuStudio.App.ViewModels;

namespace ContextMenuStudio.App.Views;

public partial class MenuManagerPage : UserControl
{
    public MenuManagerPage(MenuManagerViewModel viewModel)
    {
        InitializeComponent();
        DataContext = viewModel;
    }
}
