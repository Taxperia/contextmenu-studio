using System.Windows.Controls;
using ContextMenuStudio.App.ViewModels;

namespace ContextMenuStudio.App.Views;

public partial class TemplatesPage : UserControl
{
    public TemplatesPage(TemplatesViewModel viewModel)
    {
        InitializeComponent();
        DataContext = viewModel;
    }
}
