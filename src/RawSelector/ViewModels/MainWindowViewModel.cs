using System.Collections.ObjectModel;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using RawSelector.Services;

namespace RawSelector.ViewModels;

public partial class MainWindowViewModel : ViewModelBase
{
    private readonly RatingStore _ratings = new();
    private readonly List<PhotoItemViewModel> _allPhotos = new();
    private readonly SemaphoreSlim _thumbGate = new(2);
    private CancellationTokenSource? _loadCts;
    private int _previewGeneration;

    public ObservableCollection<PhotoItemViewModel> VisiblePhotos { get; } = new();

    public IReadOnlyList<FilterOption> Filters { get; } =
    [
        new("all", "Все снимки"),
        new("unrated", "Без оценки"),
        new("rated", "С оценкой"),
        new("min3", "3★ и выше"),
        new("min4", "4★ и выше"),
        new("five", "Только 5★"),
        new("selected", "Отмеченные")
    ];

    public IReadOnlyList<ExportModeOption> ExportModes { get; } =
    [
        new("threshold", "По рейтингу"),
        new("selected", "Отмеченные"),
        new("either", "Отмеченные или по рейтингу")
    ];

    [ObservableProperty]
    private string _folderPath = "";

    [ObservableProperty]
    private string _statusText = "Откройте папку со снимками Panasonic RW2.";

    [ObservableProperty]
    private FilterOption? _selectedFilter;

    [ObservableProperty]
    private PhotoItemViewModel? _selectedPhoto;

    [ObservableProperty]
    private Bitmap? _previewImage;

    [ObservableProperty]
    private bool _isBusy;

    [ObservableProperty]
    private int _exportMinRating = 4;

    [ObservableProperty]
    private ExportModeOption? _selectedExportMode;

    public MainWindowViewModel()
    {
        SelectedFilter = Filters[0];
        SelectedExportMode = ExportModes[2];
    }

    public string WindowTitle => string.IsNullOrWhiteSpace(FolderPath)
        ? "RAW Selector"
        : $"RAW Selector — {FolderPath}";

    public string CurrentCaption
    {
        get
        {
            if (SelectedPhoto is null)
            {
                return "Нет выбранного снимка";
            }

            var index = VisiblePhotos.IndexOf(SelectedPhoto) + 1;
            var mark = SelectedPhoto.IsSelected ? " · отмечен" : "";
            return $"{SelectedPhoto.FileName}   {SelectedPhoto.RatingText}   {index} из {VisiblePhotos.Count}{mark}";
        }
    }

    public bool CanGoPrevious => SelectedPhoto is not null && VisiblePhotos.IndexOf(SelectedPhoto) > 0;
    public bool CanGoNext => SelectedPhoto is not null && VisiblePhotos.IndexOf(SelectedPhoto) < VisiblePhotos.Count - 1;

    public Func<Task<string?>>? PickFolderAsync { get; set; }
    public Func<Task<string?>>? PickExportFolderAsync { get; set; }

    [RelayCommand]
    private async Task OpenFolder()
    {
        if (PickFolderAsync is null)
        {
            return;
        }

        var folder = await PickFolderAsync();
        if (!string.IsNullOrWhiteSpace(folder))
        {
            await LoadFolderAsync(folder);
        }
    }

    [RelayCommand]
    private void Previous()
    {
        Move(-1);
    }

    [RelayCommand]
    private void Next()
    {
        Move(1);
    }

    [RelayCommand]
    private void Rate(string? value)
    {
        if (SelectedPhoto is null || !int.TryParse(value, out var rating))
        {
            return;
        }

        ApplyRating(rating);
    }

    [RelayCommand]
    private void ClearRating()
    {
        ApplyRating(0);
    }

    [RelayCommand]
    private void ToggleSelected()
    {
        if (SelectedPhoto is null)
        {
            return;
        }

        SelectedPhoto.IsSelected = !SelectedPhoto.IsSelected;
        Persist(SelectedPhoto);
        RefreshCaption();
        if (SelectedFilter?.Id == "selected")
        {
            ApplyFilter(keepSelection: true);
        }
    }

    [RelayCommand]
    private async Task Export()
    {
        if (_allPhotos.Count == 0)
        {
            StatusText = "Сначала откройте папку со снимками.";
            return;
        }

        if (PickExportFolderAsync is null)
        {
            return;
        }

        var destination = await PickExportFolderAsync();
        if (string.IsNullOrWhiteSpace(destination))
        {
            return;
        }

        var files = ChooseExportFiles();
        if (files.Count == 0)
        {
            StatusText = "Нет снимков для экспорта. Поставьте рейтинг или отметьте кадры.";
            return;
        }

        IsBusy = true;
        StatusText = $"Экспорт {files.Count} снимков в JPEG…";
        var ok = 0;
        var errors = new List<string>();

        await Task.Run(() =>
        {
            foreach (var photo in files)
            {
                try
                {
                    var dest = Path.Combine(destination, Path.GetFileNameWithoutExtension(photo.FileName) + ".jpg");
                    RawDecoder.ExportJpeg(photo.Path, dest);
                    ok++;
                }
                catch (Exception ex)
                {
                    errors.Add($"{photo.FileName}: {ex.Message}");
                }
            }
        });

        IsBusy = false;
        StatusText = errors.Count == 0
            ? $"Готово: {ok} JPEG в {destination}"
            : $"Экспортировано {ok}, ошибок {errors.Count}. {errors[0]}";
    }

    public async Task LoadFolderAsync(string folder)
    {
        _loadCts?.Cancel();
        _loadCts = new CancellationTokenSource();
        var token = _loadCts.Token;

        FolderPath = folder;
        OnPropertyChanged(nameof(WindowTitle));
        StatusText = "Чтение папки…";
        IsBusy = true;
        PreviewImage = null;
        VisiblePhotos.Clear();
        _allPhotos.Clear();

        _ratings.Load(folder);
        var files = PhotoScanner.FindRawFiles(folder);
        foreach (var file in files)
        {
            var item = new PhotoItemViewModel(file);
            var record = _ratings.Get(item.FileName);
            item.Rating = record.Rating;
            item.IsSelected = record.Selected;
            _allPhotos.Add(item);
        }

        ApplyFilter(keepSelection: false);
        IsBusy = false;

        if (_allPhotos.Count == 0)
        {
            StatusText = "В папке нет файлов RW2/RAW.";
            return;
        }

        StatusText = $"Найдено {_allPhotos.Count} снимков. Оценки пишутся в {RatingStore.SidecarFileName} рядом с фото и в данные приложения.";
        _ = LoadThumbnailsAsync(token);
        await Task.CompletedTask;
    }

    public void ApplyRating(int rating)
    {
        if (SelectedPhoto is null)
        {
            return;
        }

        SelectedPhoto.Rating = Math.Clamp(rating, 0, 5);
        Persist(SelectedPhoto);
        RefreshCaption();

        if (SelectedFilter?.Id is "unrated" or "rated" or "min3" or "min4" or "five")
        {
            var current = SelectedPhoto;
            ApplyFilter(keepSelection: true);
            if (!VisiblePhotos.Contains(current) && VisiblePhotos.Count > 0)
            {
                SelectedPhoto = VisiblePhotos[0];
            }
        }
    }

    partial void OnSelectedFilterChanged(FilterOption? value)
    {
        ApplyFilter(keepSelection: true);
    }

    partial void OnSelectedPhotoChanged(PhotoItemViewModel? value)
    {
        RefreshCaption();
        OnPropertyChanged(nameof(CanGoPrevious));
        OnPropertyChanged(nameof(CanGoNext));
        _ = LoadPreviewAsync(value);
    }

    private void Persist(PhotoItemViewModel photo)
    {
        _ratings.Set(photo.FileName, photo.Rating, photo.IsSelected);
    }

    private void ApplyFilter(bool keepSelection)
    {
        var previous = keepSelection ? SelectedPhoto : null;
        VisiblePhotos.Clear();
        foreach (var photo in _allPhotos.Where(MatchesFilter))
        {
            VisiblePhotos.Add(photo);
        }

        if (previous is not null && VisiblePhotos.Contains(previous))
        {
            SelectedPhoto = previous;
        }
        else
        {
            SelectedPhoto = VisiblePhotos.FirstOrDefault();
        }

        RefreshCaption();
    }

    private bool MatchesFilter(PhotoItemViewModel photo)
    {
        return SelectedFilter?.Id switch
        {
            "unrated" => photo.Rating == 0,
            "rated" => photo.Rating > 0,
            "min3" => photo.Rating >= 3,
            "min4" => photo.Rating >= 4,
            "five" => photo.Rating == 5,
            "selected" => photo.IsSelected,
            _ => true
        };
    }

    private void Move(int delta)
    {
        if (VisiblePhotos.Count == 0)
        {
            return;
        }

        var index = SelectedPhoto is null ? 0 : VisiblePhotos.IndexOf(SelectedPhoto);
        index = Math.Clamp(index + delta, 0, VisiblePhotos.Count - 1);
        SelectedPhoto = VisiblePhotos[index];
    }

    private List<PhotoItemViewModel> ChooseExportFiles()
    {
        var mode = SelectedExportMode?.Id ?? "either";
        var min = Math.Clamp(ExportMinRating, 1, 5);
        return _allPhotos.Where(photo => mode switch
        {
            "selected" => photo.IsSelected,
            "threshold" => photo.Rating >= min,
            _ => photo.IsSelected || photo.Rating >= min
        }).ToList();
    }

    private async Task LoadPreviewAsync(PhotoItemViewModel? photo)
    {
        var generation = ++_previewGeneration;
        if (photo is null)
        {
            PreviewImage = null;
            return;
        }

        try
        {
            var bytes = await Task.Run(() => RawDecoder.LoadPreviewJpeg(photo.Path, maxEdge: 2400));
            if (generation != _previewGeneration)
            {
                return;
            }

            await Dispatcher.UIThread.InvokeAsync(() =>
            {
                if (generation != _previewGeneration)
                {
                    return;
                }

                using var stream = new MemoryStream(bytes);
                PreviewImage = new Bitmap(stream);
            });
        }
        catch (Exception ex)
        {
            if (generation == _previewGeneration)
            {
                StatusText = $"Не удалось открыть {photo.FileName}: {ex.Message}";
            }
        }
    }

    private async Task LoadThumbnailsAsync(CancellationToken token)
    {
        foreach (var photo in _allPhotos)
        {
            if (token.IsCancellationRequested)
            {
                return;
            }

            _ = LoadOneThumbnailAsync(photo, token);
        }

        await Task.CompletedTask;
    }

    private async Task LoadOneThumbnailAsync(PhotoItemViewModel photo, CancellationToken token)
    {
        await _thumbGate.WaitAsync(token);
        try
        {
            if (token.IsCancellationRequested)
            {
                return;
            }

            var bytes = await Task.Run(() => RawDecoder.LoadPreviewJpeg(photo.Path, maxEdge: 240), token);
            if (token.IsCancellationRequested)
            {
                return;
            }

            await Dispatcher.UIThread.InvokeAsync(() =>
            {
                using var stream = new MemoryStream(bytes);
                photo.Thumbnail = new Bitmap(stream);
            });
        }
        catch (OperationCanceledException)
        {
        }
        catch
        {
            // Миниатюра не обязательна: имя файла всё равно видно.
        }
        finally
        {
            _thumbGate.Release();
        }
    }

    private void RefreshCaption()
    {
        OnPropertyChanged(nameof(CurrentCaption));
        OnPropertyChanged(nameof(CanGoPrevious));
        OnPropertyChanged(nameof(CanGoNext));
    }
}

public sealed record FilterOption(string Id, string Title);

public sealed record ExportModeOption(string Id, string Title);
