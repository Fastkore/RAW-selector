using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using RawSelector.ViewModels;

namespace RawSelector.Views;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
        Opened += OnOpened;
    }

    private void OnOpened(object? sender, EventArgs e)
    {
        if (DataContext is not MainWindowViewModel vm)
        {
            return;
        }

        vm.PickFolderAsync = PickFolderAsync;
        vm.PickExportFolderAsync = PickExportFolderAsync;
        vm.ConfirmAsync = ConfirmAsync;

        var args = Environment.GetCommandLineArgs();
        if (args.Length >= 2 && Directory.Exists(args[1]))
        {
            _ = vm.LoadFolderAsync(args[1]);
        }
    }

    private async Task<string?> PickFolderAsync()
    {
        var folders = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            Title = "Выберите папку с RAW",
            AllowMultiple = false
        });

        return folders.Count > 0 ? folders[0].TryGetLocalPath() : null;
    }

    private async Task<string?> PickExportFolderAsync()
    {
        var folders = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            Title = "Куда сохранить JPEG",
            AllowMultiple = false
        });

        return folders.Count > 0 ? folders[0].TryGetLocalPath() : null;
    }

    private async Task<bool> ConfirmAsync(string message)
    {
        var dialog = new Window
        {
            Title = "Подтверждение",
            Width = 460,
            Height = 200,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            CanResize = false
        };

        var result = false;
        var text = new TextBlock
        {
            Text = message,
            TextWrapping = Avalonia.Media.TextWrapping.Wrap,
            Margin = new Avalonia.Thickness(16)
        };
        var ok = new Button { Content = "Удалить", Margin = new Avalonia.Thickness(0, 0, 8, 0), MinWidth = 100 };
        var cancel = new Button { Content = "Отмена", MinWidth = 100 };
        ok.Click += (_, _) =>
        {
            result = true;
            dialog.Close();
        };
        cancel.Click += (_, _) => dialog.Close();

        var buttons = new StackPanel
        {
            Orientation = Avalonia.Layout.Orientation.Horizontal,
            HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Right,
            Margin = new Avalonia.Thickness(16),
            Children = { ok, cancel }
        };

        var panel = new DockPanel();
        DockPanel.SetDock(buttons, Dock.Bottom);
        panel.Children.Add(buttons);
        panel.Children.Add(text);
        dialog.Content = panel;

        await dialog.ShowDialog(this);
        return result;
    }

    private void OnMinRatingChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (DataContext is MainWindowViewModel vm && sender is ComboBox combo && combo.SelectedIndex >= 0)
        {
            vm.ExportMinRating = combo.SelectedIndex + 1;
        }
    }

    private void OnKeyDown(object? sender, KeyEventArgs e)
    {
        if (DataContext is not MainWindowViewModel vm)
        {
            return;
        }

        switch (e.Key)
        {
            case Key.Left:
                vm.PreviousCommand.Execute(null);
                e.Handled = true;
                break;
            case Key.Right:
                vm.NextCommand.Execute(null);
                e.Handled = true;
                break;
            case Key.D1:
            case Key.NumPad1:
                vm.ApplyRating(1);
                e.Handled = true;
                break;
            case Key.D2:
            case Key.NumPad2:
                vm.ApplyRating(2);
                e.Handled = true;
                break;
            case Key.D3:
            case Key.NumPad3:
                vm.ApplyRating(3);
                e.Handled = true;
                break;
            case Key.D4:
            case Key.NumPad4:
                vm.ApplyRating(4);
                e.Handled = true;
                break;
            case Key.D5:
            case Key.NumPad5:
                vm.ApplyRating(5);
                e.Handled = true;
                break;
            case Key.D0:
            case Key.NumPad0:
                vm.ApplyRating(0);
                e.Handled = true;
                break;
            case Key.Space:
                vm.ToggleSelectedCommand.Execute(null);
                e.Handled = true;
                break;
            case Key.Delete:
                vm.DeleteCurrentCommand.Execute(null);
                e.Handled = true;
                break;
        }
    }
}
