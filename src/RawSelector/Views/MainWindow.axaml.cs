using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Platform;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Avalonia.VisualTree;
using RawSelector.ViewModels;

namespace RawSelector.Views;

public partial class MainWindow : Window
{
    private bool _spaceZoomHeld;
    private bool _wasFitBeforeSpace = true;

    public MainWindow()
    {
        InitializeComponent();
        AddHandler(DragDrop.DragOverEvent, OnDragOver);
        AddHandler(DragDrop.DropEvent, OnDrop);
        Opened += OnOpened;
        PositionChanged += OnPositionChanged;
        DataContextChanged += (_, _) => HookVm();
    }

    private Screen? _currentScreen;

    private void OnOpened(object? sender, EventArgs e)
    {
        _currentScreen = Screens.ScreenFromWindow(this);
        ApplyLayout(ClientSize.Width, ClientSize.Height);
        HookVm();
        var args = Environment.GetCommandLineArgs();
        if (DataContext is MainWindowViewModel vm && args.Length >= 2 && Directory.Exists(args[1]))
        {
            _ = vm.LoadFolderAsync(args[1]);
        }
    }

    /// <summary>
    /// После переноса на другой монитор снова разворачиваем на его рабочую область.
    /// </summary>
    private void OnPositionChanged(object? sender, EventArgs e)
    {
        var screen = Screens.ScreenFromWindow(this);
        if (screen is null || ReferenceEquals(screen, _currentScreen))
        {
            return;
        }

        _currentScreen = screen;

        // Как у обычного Win-приложения: на новом экране — снова Maximized.
        if (WindowState == WindowState.Maximized)
        {
            WindowState = WindowState.Normal;
            WindowState = WindowState.Maximized;
        }
    }

    private void HookVm()
    {
        if (DataContext is not MainWindowViewModel vm)
        {
            return;
        }

        vm.PickFolderAsync = PickFolderAsync;
        vm.PickExportFolderAsync = PickExportFolderAsync;
        vm.ConfirmAsync = ConfirmAsync;
        vm.ShowExportDialogAsync = ShowExportDialogAsync;
        vm.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(MainWindowViewModel.EffectiveRating)
                or nameof(MainWindowViewModel.AutoRating)
                or nameof(MainWindowViewModel.SelectedPhoto)
                or nameof(MainWindowViewModel.ViewMode)
                or nameof(MainWindowViewModel.IsFitZoom))
            {
                UpdateChrome();
            }

        };
        UpdateChrome();
        ApplyLayout(ClientSize.Width, ClientSize.Height);
    }

    private static readonly Avalonia.Media.IBrush StarOn = Avalonia.Media.Brush.Parse("#FFC568");
    private static readonly Avalonia.Media.IBrush StarOff = Avalonia.Media.Brush.Parse("#55595C");
    private static readonly Avalonia.Media.IBrush AutoOn = Avalonia.Media.Brush.Parse("#A0F5C3");
    private static readonly Avalonia.Media.IBrush AutoOff = Avalonia.Media.Brush.Parse("#414447");

    private void UpdateChrome()
    {
        if (DataContext is not MainWindowViewModel vm)
        {
            return;
        }

        var rating = vm.EffectiveRating;
        SetStar(Star1, rating >= 1);
        SetStar(Star2, rating >= 2);
        SetStar(Star3, rating >= 3);
        SetStar(Star4, rating >= 4);
        SetStar(Star5, rating >= 5);

        var auto = vm.AutoRating;
        AutoStar1.Foreground = auto >= 1 ? AutoOn : AutoOff;
        AutoStar2.Foreground = auto >= 2 ? AutoOn : AutoOff;
        AutoStar3.Foreground = auto >= 3 ? AutoOn : AutoOff;
        AutoStar4.Foreground = auto >= 4 ? AutoOn : AutoOff;
        AutoStar5.Foreground = auto >= 5 ? AutoOn : AutoOff;

        var flagged = vm.SelectedPhoto?.IsSelected == true;
        FlagGlyph.Stroke = flagged
            ? Avalonia.Media.Brush.Parse("#A0F5C3")
            : Avalonia.Media.Brush.Parse("#F5F6F7");
        RejectGlyph.Stroke = vm.SelectedPhoto?.IsRejected == true
            ? Avalonia.Media.Brush.Parse("#F48181")
            : Avalonia.Media.Brush.Parse("#F5F6F7");
        CompareLeftFrame.BorderBrush = vm.CompareLeftActive
            ? Avalonia.Media.Brush.Parse("#A0F5C3")
            : Avalonia.Media.Brush.Parse("#414447");
        CompareRightFrame.BorderBrush = vm.CompareLeftActive
            ? Avalonia.Media.Brush.Parse("#414447")
            : Avalonia.Media.Brush.Parse("#A0F5C3");

        SetActive(ModeGrid, vm.IsGridMode);
        SetActive(ModeSingle, vm.IsSingleMode);
        SetActive(ModeCompare, vm.IsCompareMode);
        SetActive(HundredBtn, !vm.IsFitZoom);
    }

    private static void SetStar(Button button, bool on)
    {
        button.Classes.Set("on", on);
    }

    private static void SetActive(Button button, bool on)
    {
        button.Classes.Set("active", on);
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
            CanResize = false,
            Background = Avalonia.Media.Brush.Parse("#141618")
        };

        var result = false;
        var text = new TextBlock
        {
            Text = message,
            TextWrapping = Avalonia.Media.TextWrapping.Wrap,
            Margin = new Avalonia.Thickness(16),
            Foreground = Avalonia.Media.Brushes.WhiteSmoke
        };
        var ok = new Button { Content = "Удалить", Margin = new Avalonia.Thickness(0, 0, 8, 0), MinWidth = 100 };
        var cancel = new Button { Content = "Отмена", MinWidth = 100 };
        ok.Click += (_, _) => { result = true; dialog.Close(); };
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

    private void OnFilterClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not MainWindowViewModel vm || sender is not Button button)
        {
            return;
        }

        var flyout = new MenuFlyout();
        foreach (var filter in vm.Filters)
        {
            var item = new MenuItem { Header = filter.Title, Tag = filter };
            item.Click += (_, _) =>
            {
                if (item.Tag is FilterOption opt)
                {
                    vm.SelectedFilter = opt;
                }
            };
            flyout.Items.Add(item);
        }

        flyout.Items.Add(new Separator());
        var collapse = new MenuItem { Header = vm.CollapseSeries ? "Показать все кадры серий" : "Свернуть серии" };
        collapse.Click += (_, _) => vm.ToggleCollapseSeriesCommand.Execute(null);
        flyout.Items.Add(collapse);
        flyout.ShowAt(button);
    }

    private void OnModeClick(object? sender, RoutedEventArgs e) => UpdateChrome();

    private void OnZoomClick(object? sender, RoutedEventArgs e) => UpdateChrome();

    private void OnFilmstripWheel(object? sender, PointerWheelEventArgs e)
    {
        // Вертикальное колесо → горизонтальный скролл ленты.
        var scroll = Filmstrip.GetVisualDescendants().OfType<ScrollViewer>().FirstOrDefault();
        if (scroll is null)
        {
            return;
        }

        var delta = e.Delta.Y != 0 ? e.Delta.Y : e.Delta.X;
        if (Math.Abs(delta) < 0.001)
        {
            return;
        }

        // Один «щелчок» ≈ ширина миниатюры + зазор.
        scroll.Offset = new Avalonia.Vector(
            Math.Max(0, scroll.Offset.X - delta * 138),
            scroll.Offset.Y);
        e.Handled = true;
    }

    private void OnGridDoubleTapped(object? sender, TappedEventArgs e)
    {
        if (DataContext is not MainWindowViewModel vm || vm.SelectedPhoto is null)
        {
            return;
        }

        vm.OpenPhotoFromGridCommand.Execute(vm.SelectedPhoto);
        UpdateChrome();
    }

    private void OnCompareLeftPressed(object? sender, PointerPressedEventArgs e)
    {
        if (DataContext is not MainWindowViewModel vm)
        {
            return;
        }

        vm.ActivateCompareLeftCommand.Execute(null);
        UpdateChrome();
    }

    private void OnCompareRightPressed(object? sender, PointerPressedEventArgs e)
    {
        if (DataContext is not MainWindowViewModel vm)
        {
            return;
        }

        vm.ActivateCompareRightCommand.Execute(null);
        UpdateChrome();
    }

    private void OnStarClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not MainWindowViewModel vm || sender is not Button { Tag: string tag })
        {
            return;
        }

        if (int.TryParse(tag, out var rating))
        {
            vm.ApplyRating(rating);
            vm.SetHoverRating(0);
            UpdateChrome();
            Focus();
        }
    }

    private void OnStarEnter(object? sender, PointerEventArgs e)
    {
        if (DataContext is not MainWindowViewModel vm || sender is not Button { Tag: string tag })
        {
            return;
        }

        if (int.TryParse(tag, out var rating))
        {
            vm.SetHoverRating(rating);
            UpdateChrome();
        }
    }

    private void OnStarLeave(object? sender, PointerEventArgs e)
    {
        if (DataContext is not MainWindowViewModel vm)
        {
            return;
        }

        vm.SetHoverRating(0);
        UpdateChrome();
    }

    private void OnKeyDown(object? sender, KeyEventArgs e)
    {
        if (DataContext is not MainWindowViewModel vm)
        {
            return;
        }

        if (e.Source is TextBox or ComboBox or Slider)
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
                UpdateChrome();
                e.Handled = true;
                break;
            case Key.D2:
            case Key.NumPad2:
                vm.ApplyRating(2);
                UpdateChrome();
                e.Handled = true;
                break;
            case Key.D3:
            case Key.NumPad3:
                vm.ApplyRating(3);
                UpdateChrome();
                e.Handled = true;
                break;
            case Key.D4:
            case Key.NumPad4:
                vm.ApplyRating(4);
                UpdateChrome();
                e.Handled = true;
                break;
            case Key.D5:
            case Key.NumPad5:
                vm.ApplyRating(5);
                UpdateChrome();
                e.Handled = true;
                break;
            case Key.D0:
            case Key.NumPad0:
                vm.ApplyRating(0);
                UpdateChrome();
                e.Handled = true;
                break;
            case Key.F:
            case Key.A:
                if (IsFlagKey(e))
                {
                    vm.ToggleSelectedCommand.Execute(null);
                    UpdateChrome();
                    e.Handled = true;
                }
                break;
            case Key.X:
                if (IsRejectKey(e))
                {
                    vm.ToggleRejectedCommand.Execute(null);
                    UpdateChrome();
                    e.Handled = true;
                }
                break;
            case Key.Tab:
                if (e.KeyModifiers == KeyModifiers.None && e.Source is not Button and not TextBox)
                {
                    vm.IsChromeVisible = !vm.IsChromeVisible;
                    ApplyLayout(ClientSize.Width, ClientSize.Height);
                    e.Handled = true;
                }
                break;
            case Key.Escape:
                if (vm.IsSeriesOpen)
                {
                    vm.CloseSeriesCommand.Execute(null);
                    e.Handled = true;
                }
                else if (vm.ViewMode == "compare")
                {
                    vm.SetViewModeCommand.Execute("single");
                    e.Handled = true;
                }
                else if (!vm.IsChromeVisible)
                {
                    vm.IsChromeVisible = true;
                    ApplyLayout(ClientSize.Width, ClientSize.Height);
                    e.Handled = true;
                }
                break;
            case Key.F6:
                CycleZone();
                e.Handled = true;
                break;
            case Key.Z when e.KeyModifiers == KeyModifiers.Control:
                vm.Undo();
                UpdateChrome();
                e.Handled = true;
                break;
            case Key.Y when e.KeyModifiers == KeyModifiers.Control:
                vm.Redo();
                UpdateChrome();
                e.Handled = true;
                break;
            case Key.Space:
                if (!_spaceZoomHeld)
                {
                    _spaceZoomHeld = true;
                    _wasFitBeforeSpace = vm.IsFitZoom;
                    ZoomView.TemporaryHundredPercent();
                    vm.IsFitZoom = false;
                    UpdateChrome();
                }
                e.Handled = true;
                break;
            case Key.Delete:
                vm.DeleteCurrentCommand.Execute(null);
                e.Handled = true;
                break;
        }
    }

    private void OnKeyUp(object? sender, KeyEventArgs e)
    {
        if (DataContext is not MainWindowViewModel vm)
        {
            return;
        }

        if (e.Key == Key.Space && _spaceZoomHeld)
        {
            _spaceZoomHeld = false;
            vm.IsFitZoom = _wasFitBeforeSpace;
            if (_wasFitBeforeSpace)
            {
                ZoomView.SetFit();
            }

            UpdateChrome();
            e.Handled = true;
        }
    }

    private bool _inspectorOpen = true;
    private int _focusZone;

    private void OnWindowSizeChanged(object? sender, SizeChangedEventArgs e) =>
        ApplyLayout(e.NewSize.Width, e.NewSize.Height);

    private void ApplyLayout(double width, double height)
    {
        if (width <= 0 || height <= 0 || RootGrid.RowDefinitions.Count < 4 || MainGrid.ColumnDefinitions.Count < 2)
        {
            return;
        }

        var chrome = DataContext is not MainWindowViewModel vm || vm.IsChromeVisible;
        double inspector;
        if (!chrome)
        {
            inspector = 0;
        }
        else if (width >= 1440)
        {
            inspector = Math.Abs(width - 1672) < 12
                ? 379
                : Math.Clamp(Math.Round(width * 0.227), 344, 400);
        }
        else if (width >= 1120)
        {
            inspector = Math.Clamp(Math.Round(width * 0.24), 304, 336);
        }
        else
        {
            inspector = _inspectorOpen ? Math.Min(340, Math.Max(260, width * 0.46)) : 0;
        }

        InspectorHost.IsVisible = chrome;
        MainGrid.ColumnDefinitions[1].Width = new GridLength(Math.Max(0, inspector));
        RootGrid.RowDefinitions[0].Height = new GridLength(!chrome ? 0 : height >= 820 ? 58 : 48);
        RootGrid.RowDefinitions[2].Height = new GridLength(!chrome ? 0 : height >= 820 ? 152 : height >= 650 ? 116 : 40);
        RootGrid.RowDefinitions[3].Height = new GridLength(!chrome ? 0 : height >= 820 ? 51 : height >= 650 ? 34 : 32);
        BrandText.IsVisible = chrome && width >= 820;
        HeaderBar.IsVisible = chrome;
        FilmstripHost.IsVisible = chrome;
        StatusBar.IsVisible = chrome;
    }

    private async Task ShowExportDialogAsync(ExportDialogViewModel model)
    {
        var dialog = new ExportDialog(model, (vm, token) =>
        {
            if (DataContext is not MainWindowViewModel owner)
            {
                return Task.CompletedTask;
            }

            return owner.RunExportAsync(vm, token);
        });
        await dialog.ShowDialog(this);
    }

    private void OnSeriesBadgePressed(object? sender, PointerPressedEventArgs e)
    {
        if (sender is not Control control || DataContext is not MainWindowViewModel vm)
        {
            return;
        }

        var photo = control.DataContext as PhotoItemViewModel;
        if (photo is null)
        {
            return;
        }

        vm.OpenSeries(photo);
        e.Handled = true;
    }

    private void OnDragOver(object? sender, DragEventArgs e)
    {
        e.DragEffects = e.DataTransfer.Contains(DataFormat.File) ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    private async void OnDrop(object? sender, DragEventArgs e)
    {
        if (DataContext is not MainWindowViewModel vm)
        {
            return;
        }

        var path = e.DataTransfer.TryGetFiles()?.FirstOrDefault()?.TryGetLocalPath();
        if (string.IsNullOrWhiteSpace(path))
        {
            return;
        }

        if (File.Exists(path))
        {
            path = Path.GetDirectoryName(path);
        }

        if (!string.IsNullOrWhiteSpace(path) && Directory.Exists(path))
        {
            await vm.LoadFolderAsync(path);
        }
    }

    private void CycleZone()
    {
        _focusZone = (_focusZone + 1) % 4;
        Control? target = _focusZone switch
        {
            0 => ZoomView,
            1 => Filmstrip,
            2 => InspectorHost,
            _ => HeaderBar
        };
        target.Focusable = true;
        target.Focus();
    }

    private static bool IsFlagKey(KeyEventArgs e)
    {
        if (e.KeyModifiers != KeyModifiers.None)
        {
            return false;
        }

        if (e.PhysicalKey == PhysicalKey.F || e.Key == Key.F)
        {
            return true;
        }

        if (e.Key == Key.A && e.PhysicalKey != PhysicalKey.A)
        {
            return true;
        }

        return e.KeySymbol is "а" or "А";
    }

    private static bool IsRejectKey(KeyEventArgs e)
    {
        if (e.KeyModifiers != KeyModifiers.None)
        {
            return false;
        }

        if (e.PhysicalKey == PhysicalKey.X || e.Key == Key.X)
        {
            return true;
        }

        return e.KeySymbol is "ч" or "Ч";
    }
}
