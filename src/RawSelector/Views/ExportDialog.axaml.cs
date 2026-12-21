using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using RawSelector.ViewModels;

namespace RawSelector.Views;

public partial class ExportDialog : Window
{
    private readonly Func<ExportDialogViewModel, CancellationToken, Task> _run;
    private CancellationTokenSource? _cts;

    public ExportDialog()
        : this(new ExportDialogViewModel("", (_, _, _) => 0), (_, _) => Task.CompletedTask)
    {
    }

    public ExportDialog(ExportDialogViewModel model, Func<ExportDialogViewModel, CancellationToken, Task> run)
    {
        InitializeComponent();
        DataContext = model;
        _run = run;
    }

    private async void OnBrowse(object? sender, RoutedEventArgs e)
    {
        var folders = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            Title = "Куда сохранить JPEG",
            AllowMultiple = false
        });
        if (folders.Count > 0 && folders[0].TryGetLocalPath() is { } path && DataContext is ExportDialogViewModel vm)
        {
            vm.Destination = path;
        }
    }

    private void OnMinRatingChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (DataContext is ExportDialogViewModel vm && sender is ComboBox combo && combo.SelectedIndex >= 0)
        {
            vm.MinRating = combo.SelectedIndex + 1;
        }
    }

    private async void OnExport(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not ExportDialogViewModel vm || vm.IsExporting)
        {
            return;
        }

        if (string.IsNullOrWhiteSpace(vm.Destination))
        {
            vm.ResultText = "Укажите папку назначения.";
            return;
        }

        if (vm.FileCount == 0)
        {
            vm.ResultText = "Нет снимков для экспорта.";
            return;
        }

        _cts = new CancellationTokenSource();
        try
        {
            await _run(vm, _cts.Token);
            if (!_cts.IsCancellationRequested && string.IsNullOrWhiteSpace(vm.ResultText))
            {
                Close();
            }
        }
        catch (OperationCanceledException)
        {
            vm.ResultText = "Экспорт отменён.";
        }
    }

    private void OnCancel(object? sender, RoutedEventArgs e)
    {
        if (_cts is { IsCancellationRequested: false } && DataContext is ExportDialogViewModel { IsExporting: true })
        {
            _cts.Cancel();
            return;
        }

        Close();
    }
}
