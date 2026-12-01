using System.IO;
using System.Windows;
using Microsoft.Win32;

namespace ContextMenuStudio.App.Services;

/// <summary>Central file/folder dialogs and confirmations, so pages never touch Windows dialogs directly.</summary>
public sealed class DialogService
{
    public bool Confirm(string title, string message, string confirmText = "OK")
    {
        var result = MessageBox.Show(
            System.Windows.Application.Current.MainWindow,
            message, title, MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No);
        return result == MessageBoxResult.Yes;
    }

    public void Info(string title, string message) =>
        MessageBox.Show(System.Windows.Application.Current.MainWindow, message, title,
            MessageBoxButton.OK, MessageBoxImage.Information);

    public void Warning(string title, string message) =>
        MessageBox.Show(System.Windows.Application.Current.MainWindow, message, title,
            MessageBoxButton.OK, MessageBoxImage.Warning);

    public void Error(string title, string message) =>
        MessageBox.Show(System.Windows.Application.Current.MainWindow, message, title,
            MessageBoxButton.OK, MessageBoxImage.Error);

    public string? PickFile(string title, string filter = "All files (*.*)|*.*")
    {
        var dialog = new OpenFileDialog
        {
            Title = title,
            Filter = filter,
            CheckFileExists = true,
        };
        return dialog.ShowDialog(System.Windows.Application.Current.MainWindow) == true ? dialog.FileName : null;
    }

    public string? PickFileToSave(string title, string defaultName, string filter = "All files (*.*)|*.*")
    {
        var dialog = new SaveFileDialog
        {
            Title = title,
            FileName = defaultName,
            Filter = filter,
        };
        return dialog.ShowDialog(System.Windows.Application.Current.MainWindow) == true ? dialog.FileName : null;
    }

    public string? PickFolder(string title)
    {
        // OpenFolderDialog ships with .NET's WPF (documented since .NET 8).
        var dialog = new OpenFolderDialog
        {
            Title = title,
        };
        return dialog.ShowDialog(System.Windows.Application.Current.MainWindow) == true ? dialog.FolderName : null;
    }

    public string? PickIconFile()
    {
        var dialog = new OpenFileDialog
        {
            Title = "Select icon",
            Filter = "Icons and images (*.ico;*.exe;*.dll;*.png;*.jpg)|*.ico;*.exe;*.dll;*.png;*.jpg|All files (*.*)|*.*",
            CheckFileExists = true,
        };
        return dialog.ShowDialog(System.Windows.Application.Current.MainWindow) == true ? dialog.FileName : null;
    }

    /// <summary>Small modal text input dialog (rename/edit value flows).</summary>
    public string? Prompt(string title, string label, string initialValue)
    {
        var window = new Window
        {
            Title = title,
            Width = 460,
            SizeToContent = SizeToContent.Height,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Owner = System.Windows.Application.Current.MainWindow,
            Background = (System.Windows.Media.Brush)System.Windows.Application.Current.Resources["SurfaceBrush"],
        };

        var box = new System.Windows.Controls.TextBox
        {
            Text = initialValue,
            Margin = new Thickness(0, 8, 0, 16),
            Style = (Style)System.Windows.Application.Current.Resources["InputTextBox"],
        };
        var ok = new System.Windows.Controls.Button
        {
            Content = "OK",
            Style = (Style)System.Windows.Application.Current.Resources["PrimaryButton"],
            IsDefault = true,
        };
        var cancel = new System.Windows.Controls.Button
        {
            Content = "Cancel",
            Style = (Style)System.Windows.Application.Current.Resources["StandardButton"],
            IsCancel = true,
            Margin = new Thickness(8, 0, 0, 0),
        };

        string? result = null;
        ok.Click += (_, _) => { result = box.Text; window.Close(); };

        var buttons = new System.Windows.Controls.StackPanel
        {
            Orientation = System.Windows.Controls.Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
        };
        buttons.Children.Add(ok);
        buttons.Children.Add(cancel);

        var panel = new System.Windows.Controls.StackPanel { Margin = new Thickness(20) };
        panel.Children.Add(new System.Windows.Controls.TextBlock
        {
            Text = label,
            Foreground = (System.Windows.Media.Brush)System.Windows.Application.Current.Resources["TextPrimaryBrush"],
            TextWrapping = TextWrapping.Wrap,
        });
        panel.Children.Add(box);
        panel.Children.Add(buttons);
        window.Content = panel;

        window.ShowDialog();
        return result;
    }
}
