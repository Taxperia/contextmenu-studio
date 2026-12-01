using System.Windows;
using System.Windows.Controls;
using ContextMenuStudio.App.ViewModels;

namespace ContextMenuStudio.App.Views;

public partial class VisualEditorPage : UserControl
{
    private Point _dragStart;

    public VisualEditorPage(VisualEditorViewModel viewModel)
    {
        InitializeComponent();
        DataContext = viewModel;
        EditorList.PreviewMouseLeftButtonDown += OnMouseDown;
        EditorList.PreviewMouseMove += OnMouseMove;
        EditorList.Drop += OnDrop;
    }

    private void OnMouseDown(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        _dragStart = e.GetPosition(EditorList);
    }

    private void OnMouseMove(object sender, System.Windows.Input.MouseEventArgs e)
    {
        if (e.LeftButton != System.Windows.Input.MouseButtonState.Pressed)
        {
            return;
        }

        var position = e.GetPosition(EditorList);
        if (Math.Abs(position.X - _dragStart.X) < SystemParameters.MinimumHorizontalDragDistance
            && Math.Abs(position.Y - _dragStart.Y) < SystemParameters.MinimumVerticalDragDistance)
        {
            return;
        }

        if ((e.OriginalSource as DependencyObject)?.FindAncestor<ListBoxItem>() is { } sourceItem
            && sourceItem.DataContext is EditorItemRow)
        {
            var data = new DataObject("cms-editor-row", sourceItem.DataContext);
            DragDrop.DoDragDrop(sourceItem, data, DragDropEffects.Move);
        }
    }

    private void OnDrop(object sender, DragEventArgs e)
    {
        if (e.Data.GetDataPresent("cms-editor-row")
            && e.Data.GetData("cms-editor-row") is EditorItemRow source
            && (e.OriginalSource as DependencyObject)?.FindAncestor<ListBoxItem>() is { } targetItem
            && targetItem.DataContext is EditorItemRow target
            && DataContext is VisualEditorViewModel vm)
        {
            _ = vm.DropMoveAsync(source, target);
            e.Handled = true;
        }
    }
}

internal static class VisualTreeExtensions
{
    public static T? FindAncestor<T>(this DependencyObject current)
        where T : DependencyObject
    {
        while (current is not null)
        {
            if (current is T match)
            {
                return match;
            }

            current = System.Windows.Media.VisualTreeHelper.GetParent(current);
        }

        return null;
    }
}
