using System.Windows.Controls;
using ContextMenuStudio.App.ViewModels;

namespace ContextMenuStudio.App.Views;

public partial class CleanupPage : UserControl
{
    public CleanupPage(CleanupViewModel viewModel)
    {
        InitializeComponent();
        DataContext = viewModel;
    }
}
