using System.Windows.Controls;
using ContextMenuStudio.App.ViewModels;

namespace ContextMenuStudio.App.Views;

public partial class BackupPage : UserControl
{
    public BackupPage(BackupViewModel viewModel)
    {
        InitializeComponent();
        DataContext = viewModel;
    }
}
