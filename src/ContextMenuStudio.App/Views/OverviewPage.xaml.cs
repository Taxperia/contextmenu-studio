using System.Windows.Controls;
using ContextMenuStudio.App.ViewModels;

namespace ContextMenuStudio.App.Views;

public partial class OverviewPage : UserControl
{
    public OverviewPage(OverviewViewModel viewModel)
    {
        InitializeComponent();
        DataContext = viewModel;
    }
}
