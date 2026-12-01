using System.Windows.Controls;
using ContextMenuStudio.App.ViewModels;

namespace ContextMenuStudio.App.Views;

public partial class RegistryEditorPage : UserControl
{
    public RegistryEditorPage(RegistryEditorViewModel viewModel)
    {
        InitializeComponent();
        DataContext = viewModel;
    }
}
