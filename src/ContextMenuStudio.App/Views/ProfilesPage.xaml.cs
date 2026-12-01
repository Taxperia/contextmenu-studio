using System.Windows.Controls;
using ContextMenuStudio.App.ViewModels;

namespace ContextMenuStudio.App.Views;

public partial class ProfilesPage : UserControl
{
    public ProfilesPage(ProfilesViewModel viewModel)
    {
        InitializeComponent();
        DataContext = viewModel;
    }
}
