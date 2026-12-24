using System.Collections.ObjectModel;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using RawSelector.Models;
using RawSelector.Services;

namespace RawSelector.ViewModels;

public partial class MainWindowViewModel : ViewModelBase
{
    private readonly RatingStore _ratings = new();
    private readonly FolderQualityService _folderQuality = new();
    private readonly PreviewCache _previewCache = new();
    private readonly List<PhotoItemViewModel> _allPhotos = new();
    private readonly SemaphoreSlim _thumbGate = new(2);
    private readonly SemaphoreSlim _analyzeGate = new(2);
    private const int ScreenPreviewEdge = 1920;
    private TaskCompletionSource? _firstPreviewReady;
    private CancellationTokenSource? _loadCts;
    private CancellationTokenSource? _editPreviewCts;
    private int _previewGeneration;
    private int _qualityUiGeneration;
    private int _editUiLock;
    private string? _cachedPreviewPath;
    private byte[]? _cachedBasePreview;

    public ObservableCollection<PhotoItemViewModel> VisiblePhotos { get; } = new();
    public ObservableCollection<HistogramBar> CurrentHistogram { get; } = new();

    public IReadOnlyList<FilterOption> Filters { get; } =
    [
        new("all", "Все снимки"),
        new("selected", "Отмеченные"),
        new("unrated", "Без оценки"),
        new("ready", "К оценке"),
        new("soft", "Мягкие кадры"),
        new("faces", "С лицами"),
        new("nofaces", "Без лиц"),
        new("clipped", "Пересветы"),
        new("highiso", "Высокое ISO"),
        new("rejected", "Брак"),
        new("series", "Только серии"),
        new("rated", "С оценкой"),
        new("min3", "3★ и выше"),
        new("min4", "4★ и выше"),
        new("five", "Только 5★")
    ];

    public IReadOnlyList<SortOption> SortModes { get; } =
    [
        new("name", "По имени"),
        new("sharp", "Сначала резкие"),
        new("clip", "Сначала пересвет"),
        new("iso", "Сначала высокий ISO")
    ];

    public IReadOnlyList<TriageStageOption> TriageStages { get; } =
    [
        new("browse", "Просмотр"),
        new("soft", "1. Мягкие"),
        new("clipped", "2. Пересвет"),
        new("highiso", "3. Высокий ISO"),
        new("rate", "4. Оценка")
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
    private SortOption? _selectedSort;

    [ObservableProperty]
    private TriageStageOption? _selectedTriageStage;

    [ObservableProperty]
    private PhotoItemViewModel? _selectedPhoto;

    [ObservableProperty]
    private Bitmap? _previewImage;

    [ObservableProperty]
    private bool _isPreviewLoading;

    [ObservableProperty]
    private bool _isBusy;

    [ObservableProperty]
    private bool _isAnalyzing;

    [ObservableProperty]
    private double _analysisProgress;

    [ObservableProperty]
    private string _analysisStatus = "";

    [ObservableProperty]
    private int _exportMinRating = 4;

    [ObservableProperty]
    private ExportModeOption? _selectedExportMode;

    [ObservableProperty]
    private string _qualitySharpnessText = "Резкость: —";

    [ObservableProperty]
    private string _qualityBadgeText = "—";

    [ObservableProperty]
    private string _qualityExifText = "EXIF: —";

    [ObservableProperty]
    private string _qualityClipText = "";

    [ObservableProperty]
    private string _triageSummary = "";

    [ObservableProperty]
    private int _softRejectCount;

    // --- Коррекция текущего кадра (привязка слайдеров) ---

    [ObservableProperty]
    private double _editExposure;

    [ObservableProperty]
    private double _editContrast;

    [ObservableProperty]
    private double _editHighlights;

    [ObservableProperty]
    private double _editShadows;

    [ObservableProperty]
    private double _editTemperature;

    [ObservableProperty]
    private double _editTint;

    [ObservableProperty]
    private double _editSaturation;

    [ObservableProperty]
    private double _editVibrance;

    [ObservableProperty]
    private double _editSharpen;

    [ObservableProperty]
    private double _editDenoise;

    [ObservableProperty]
    private bool _hasActiveEdit;

    [ObservableProperty]
    private string _viewMode = "single";

    [ObservableProperty]
    private PhotoItemViewModel? _comparePhoto;

    [ObservableProperty]
    private Bitmap? _comparePreviewImage;

    [ObservableProperty]
    private bool _compareLeftActive = true;

    [ObservableProperty]
    private bool _isQualityExpanded = true;

    [ObservableProperty]
    private bool _isCorrectionExpanded = true;

    [ObservableProperty]
    private bool _isColorExpanded;

    [ObservableProperty]
    private bool _isFitZoom = true;

    [ObservableProperty]
    private int _hoverRating;

    [ObservableProperty]
    private string _sharpnessStatus = "Нет данных";

    [ObservableProperty]
    private string _clipStatus = "Нет данных";

    [ObservableProperty]
    private string _noiseStatus = "Нет данных";

    [ObservableProperty]
    private string _faceStatus = "Нет данных";

    [ObservableProperty]
    private Avalonia.Media.IBrush _faceIconBrush = Avalonia.Media.Brush.Parse("#C5C9CC");

    [ObservableProperty]
    private bool _sharpnessOk;

    [ObservableProperty]
    private bool _clipOk;

    [ObservableProperty]
    private bool _noiseOk;

    [ObservableProperty]
    private string _cameraModel = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSelectedFile))]
    [NotifyPropertyChangedFor(nameof(WindowTitle))]
    private string _selectedFileName = "";

    public MainWindowViewModel()
    {
        SelectedFilter = Filters[0];
        SelectedSort = SortModes[0];
        SelectedTriageStage = TriageStages[0];
        SelectedExportMode = ExportModes[2];
    }

    public string WindowTitle => string.IsNullOrWhiteSpace(FolderPath)
        ? "RAW Selector 0.9"
        : string.IsNullOrWhiteSpace(SelectedFileName)
            ? $"RAW Selector 0.9 — {FolderPath}"
            : $"RAW Selector 0.9 — {SelectedFileName} — {FolderPath}";

    public bool HasSelectedFile => !string.IsNullOrWhiteSpace(SelectedFileName);

    public string FolderDisplayName => string.IsNullOrWhiteSpace(FolderPath)
        ? "Открыть папку"
        : Path.GetFileName(FolderPath.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));

    public string CurrentCaption
    {
        get
        {
            if (SelectedPhoto is null || VisiblePhotos.Count == 0)
            {
                return "—";
            }

            var index = VisiblePhotos.IndexOf(SelectedPhoto) + 1;
            if (!string.IsNullOrEmpty(OpenSeriesId))
            {
                return $"Кадр {index} из {VisiblePhotos.Count}";
            }

            if (CollapseSeries)
            {
                return $"Позиции {index} из {VisiblePhotos.Count}";
            }

            return $"{index} из {VisiblePhotos.Count}";
        }
    }

    public string FlaggedCountText => $"Отмечено {_allPhotos.Count(p => p.IsSelected)}";

    public string AnalysisLabel
    {
        get
        {
            if (_allPhotos.Count == 0)
            {
                return "Откройте папку";
            }

            if (IsAnalyzing)
            {
                var done = (int)Math.Round(AnalysisProgress / 100.0 * _allPhotos.Count);
                return $"Анализ {done} из {_allPhotos.Count}";
            }

            return $"Анализ завершён · {_allPhotos.Count}";
        }
    }

    public bool ShowAnalysisProgress => IsAnalyzing;

    public string FilterTitle => SelectedFilter?.Title ?? "Все снимки";

    public string ExposureValueText => FormatSigned(EditExposure, 1);
    public string ContrastValueText => FormatSigned(EditContrast, 0);
    public string HighlightsValueText => FormatSigned(EditHighlights, 0);
    public string ShadowsValueText => FormatSigned(EditShadows, 0);

    public bool IsGridMode => ViewMode == "grid";
    public bool IsSingleMode => ViewMode == "single";
    public bool IsCompareMode => ViewMode == "compare";
    public bool ShowOpenFolderPrompt =>
        IsSingleMode && !IsPreviewLoading && PreviewImage is null && SelectedPhoto is null;

    /// <summary>Рабочая зона фото+команды; скрыта, пока висит «Открыть папку».</summary>
    public bool ShowPhotoWorkspace => !ShowOpenFolderPrompt;

    public bool ShowCommandBar =>
        ShowPhotoWorkspace && (IsSingleMode || IsCompareMode);

    public bool ShowPreviewLoading => IsPreviewLoading && IsSingleMode && PreviewImage is null;

    public bool ShowPreviewImage => IsSingleMode && PreviewImage is not null;

    public bool CanGoPrevious => SelectedPhoto is not null && VisiblePhotos.IndexOf(SelectedPhoto) > 0;
    public bool CanGoNext => SelectedPhoto is not null && VisiblePhotos.IndexOf(SelectedPhoto) < VisiblePhotos.Count - 1;
    public bool CanCompare => VisiblePhotos.Count >= 2;
    public bool CanDeleteSoftRejects => SoftRejectCount > 0 && !IsBusy;
    public int MarkedCount => _allPhotos.Count(p => p.IsSelected);
    public bool CanSelectSoftRejects => SoftRejectCount > 0 && !IsBusy;
    public bool CanClearMarks => MarkedCount > 0 && !IsBusy;
    public bool CanDeleteMarked => MarkedCount > 0 && !IsBusy;

    public int EffectiveRating => HoverRating > 0 ? HoverRating : SelectedPhoto?.Rating ?? 0;

    public int AutoRating => SelectedPhoto?.AutoRating ?? 0;

    public bool HasAutoRating => SelectedPhoto?.HasAutoRating == true;

    public bool IsSelectedSoftReject => SelectedPhoto?.IsSoftReject == true;

    public string AutoRatingLabel => !HasAutoRating
        ? "авто …"
        : IsSelectedSoftReject
            ? "авто брак"
            : $"авто {AutoRating}";

    public Func<Task<string?>>? PickFolderAsync { get; set; }
    public Func<Task<string?>>? PickExportFolderAsync { get; set; }
    public Func<string, Task<bool>>? ConfirmAsync { get; set; }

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
    private void Previous() => Move(-1);

    [RelayCommand]
    private void Next() => Move(1);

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
    private void ClearRating() => ApplyRating(0);

    [RelayCommand]
    private void ToggleSelected()
    {
        if (SelectedPhoto is null)
        {
            return;
        }

        var before = Capture(SelectedPhoto);
        SelectedPhoto.IsSelected = !SelectedPhoto.IsSelected;
        if (SelectedPhoto.IsSelected)
        {
            SelectedPhoto.IsRejected = false;
        }

        PushUndo(before);
        Persist(SelectedPhoto);
        RefreshCaption();
        if (SelectedFilter?.Id == "selected")
        {
            ApplyFilterAndSort(keepSelection: true);
        }
    }

    public void CommitPhotoMark(PhotoItemViewModel photo)
    {
        if (photo.IsSelected)
        {
            photo.IsRejected = false;
        }

        Persist(photo);
        RefreshCaption();
        if (SelectedFilter?.Id == "selected")
        {
            ApplyFilterAndSort(keepSelection: true);
        }
    }

    [RelayCommand]
    private void SelectSoftRejects()
    {
        var marked = 0;
        foreach (var photo in _allPhotos)
        {
            var shouldMark = photo.IsSoftReject;
            if (photo.IsSelected == shouldMark)
            {
                if (shouldMark)
                {
                    marked++;
                }

                continue;
            }

            photo.IsSelected = shouldMark;
            if (shouldMark)
            {
                photo.IsRejected = false;
                marked++;
            }

            Persist(photo);
        }

        RefreshCaption();
        if (SelectedFilter?.Id == "selected")
        {
            ApplyFilterAndSort(keepSelection: true);
        }

        StatusText = marked == 0
            ? "Автобрака для отметки пока нет."
            : $"Отмечен брак: {marked}. Снимите галочки с кадров, которые нужно оставить, затем удалите отмеченные.";
    }

    [RelayCommand]
    private void ClearMarks()
    {
        foreach (var photo in _allPhotos.Where(p => p.IsSelected))
        {
            photo.IsSelected = false;
            Persist(photo);
        }

        RefreshCaption();
        if (SelectedFilter?.Id == "selected")
        {
            ApplyFilterAndSort(keepSelection: true);
        }

        StatusText = "Выделение снято.";
    }

    [RelayCommand]
    private void ToggleRejected()
    {
        if (SelectedPhoto is null)
        {
            return;
        }

        var before = Capture(SelectedPhoto);
        SelectedPhoto.IsRejected = !SelectedPhoto.IsRejected;
        if (SelectedPhoto.IsRejected)
        {
            SelectedPhoto.IsSelected = false;
        }

        PushUndo(before);
        Persist(SelectedPhoto);
        RefreshCaption();
    }

    [RelayCommand]
    private void SetViewMode(string? mode)
    {
        if (string.IsNullOrWhiteSpace(mode))
        {
            return;
        }

        if (mode == "compare" && VisiblePhotos.Count < 2)
        {
            StatusText = "Для сравнения нужно минимум два кадра.";
            return;
        }

        ViewMode = mode;
        OnPropertyChanged(nameof(IsGridMode));
        OnPropertyChanged(nameof(IsSingleMode));
        OnPropertyChanged(nameof(IsCompareMode));
        OnPropertyChanged(nameof(ShowCommandBar));
        OnPropertyChanged(nameof(CanCompare));
        OnPropertyChanged(nameof(ShowPreviewLoading));
        OnPropertyChanged(nameof(ShowPreviewImage));
        OnPropertyChanged(nameof(ShowOpenFolderPrompt));
        OnPropertyChanged(nameof(ShowPhotoWorkspace));
        OnPropertyChanged(nameof(ShowCommandBar));

        if (mode == "compare")
        {
            EnsureComparePair();
        }
        else
        {
            ComparePhoto = null;
            ComparePreviewImage = null;
        }
    }

    [RelayCommand]
    private void ActivateCompareLeft()
    {
        CompareLeftActive = true;
        if (SelectedPhoto is not null)
        {
            // Инспектор уже на SelectedPhoto.
        }
    }

    [RelayCommand]
    private void ActivateCompareRight()
    {
        if (ComparePhoto is null)
        {
            return;
        }

        CompareLeftActive = false;
        // Временно делаем правый кадр «текущим» для оценок/инспектора.
        SelectedPhoto = ComparePhoto;
    }

    [RelayCommand]
    private void OpenPhotoFromGrid(PhotoItemViewModel? photo)
    {
        if (photo is null)
        {
            return;
        }

        SelectedPhoto = photo;
        SetViewMode("single");
    }

    private void EnsureComparePair()
    {
        if (SelectedPhoto is null || VisiblePhotos.Count < 2)
        {
            ComparePhoto = null;
            ComparePreviewImage = null;
            return;
        }

        var index = VisiblePhotos.IndexOf(SelectedPhoto);
        PhotoItemViewModel? other = null;
        if (index >= 0 && index + 1 < VisiblePhotos.Count)
        {
            other = VisiblePhotos[index + 1];
        }
        else if (index > 0)
        {
            other = VisiblePhotos[index - 1];
        }

        if (other is null || ReferenceEquals(other, SelectedPhoto))
        {
            other = VisiblePhotos.FirstOrDefault(p => !ReferenceEquals(p, SelectedPhoto));
        }

        _compareLeftPhoto = SelectedPhoto;
        CompareLeftImage = PreviewImage;
        ComparePhoto = other;
        CompareLeftActive = true;
        _ = LoadComparePreviewAsync(other);
    }

    private async Task LoadComparePreviewAsync(PhotoItemViewModel? photo)
    {
        if (photo is null)
        {
            ComparePreviewImage = null;
            return;
        }

        try
        {
            var jpeg = await Task.Run(() =>
            {
                var baseBytes = _previewCache.GetOrCreate(photo.Path, "preview-screen", ScreenPreviewEdge,
                    () => RawDecoder.LoadBasePreviewJpeg(photo.Path, ScreenPreviewEdge));
                return ColorCorrectionService.ApplyToJpeg(baseBytes, photo.Edit, quality: 92);
            });

            await Dispatcher.UIThread.InvokeAsync(() =>
            {
                if (!ReferenceEquals(ComparePhoto, photo))
                {
                    return;
                }

                using var stream = new MemoryStream(jpeg);
                ComparePreviewImage = new Bitmap(stream);
            });
        }
        catch
        {
            ComparePreviewImage = null;
        }
    }

    [RelayCommand]
    private void SetFitZoom() => IsFitZoom = true;

    [RelayCommand]
    private void SetHundredZoom() => IsFitZoom = false;

    [RelayCommand]
    private void ToggleQuality() => IsQualityExpanded = !IsQualityExpanded;

    [RelayCommand]
    private void ToggleCorrection() => IsCorrectionExpanded = !IsCorrectionExpanded;

    [RelayCommand]
    private void ToggleColor() => IsColorExpanded = !IsColorExpanded;

    public void SetHoverRating(int rating)
    {
        HoverRating = Math.Clamp(rating, 0, 5);
        OnPropertyChanged(nameof(EffectiveRating));
    }

    [RelayCommand]
    private async Task Export()
    {
        if (_allPhotos.Count == 0)
        {
            StatusText = "Сначала откройте папку со снимками.";
            return;
        }

        if (ShowExportDialogAsync is null)
        {
            return;
        }

        var destination = string.IsNullOrWhiteSpace(FolderPath)
            ? ""
            : Path.Combine(FolderPath, "JPEG");
        var dialog = new ExportDialogViewModel(destination, CountExportFiles);
        await ShowExportDialogAsync(dialog);
    }

    [RelayCommand]
    private async Task DeleteCurrent()
    {
        if (SelectedPhoto is null)
        {
            return;
        }

        var photo = SelectedPhoto;
        if (ConfirmAsync is not null)
        {
            var ok = await ConfirmAsync($"Удалить файл «{photo.FileName}» с диска без возможности отмены?");
            if (!ok)
            {
                return;
            }
        }

        await DeletePhotosAsync([photo]);
    }

    [RelayCommand]
    private async Task DeleteMarked()
    {
        var marked = _allPhotos.Where(p => p.IsSelected).ToList();
        if (marked.Count == 0)
        {
            StatusText = "Нет отмеченных кадров для удаления.";
            return;
        }

        if (ConfirmAsync is not null)
        {
            var ok = await ConfirmAsync(
                $"Удалить {marked.Count} отмеченных RAW с диска?\nИсходные файлы будут удалены безвозвратно.");
            if (!ok)
            {
                return;
            }
        }

        await DeletePhotosAsync(marked);
    }

    [RelayCommand]
    private async Task DeleteSoftRejects()
    {
        var soft = _allPhotos.Where(p => p.IsSoftReject).ToList();
        if (soft.Count == 0)
        {
            StatusText = "Мягких кадров для удаления нет.";
            return;
        }

        if (ConfirmAsync is not null)
        {
            var ok = await ConfirmAsync(
                $"Удалить {soft.Count} мягких/нерезких кадров с диска?\nИсходные RAW будут удалены безвозвратно.");
            if (!ok)
            {
                return;
            }
        }

        await DeletePhotosAsync(soft);
    }

    [RelayCommand]
    private void ShowSoftRejects()
    {
        SelectedTriageStage = TriageStages.First(s => s.Id == "soft");
    }

    [RelayCommand]
    private void ShowReadyToRate()
    {
        SelectedTriageStage = TriageStages.First(s => s.Id == "rate");
    }

    [RelayCommand]
    private void ResetEdit()
    {
        if (SelectedPhoto is null)
        {
            return;
        }

        SelectedPhoto.Edit.Reset();
        PushEditToUi(SelectedPhoto.Edit);
        PersistEdit(SelectedPhoto);
        HasActiveEdit = false;
        _ = RefreshCorrectedPreviewAsync(SelectedPhoto, forceReloadBase: false);
        StatusText = $"Коррекция сброшена: {SelectedPhoto.FileName}";
    }

    public Task LoadFolderAsync(string folder)
    {
        _loadCts?.Cancel();
        _loadCts = new CancellationTokenSource();
        var token = _loadCts.Token;

        FolderPath = folder;
        OnPropertyChanged(nameof(WindowTitle));
        OnPropertyChanged(nameof(FolderDisplayName));
        StatusText = "Чтение папки…";
        IsBusy = true;
        IsAnalyzing = false;
        AnalysisProgress = 0;
        AnalysisStatus = "";
        SoftRejectCount = 0;
        TriageSummary = "";
        PreviewImage = null;
        _cachedPreviewPath = null;
        _cachedBasePreview = null;
        ClearQualityUi();
        ClearEditUi();
        VisiblePhotos.Clear();
        _allPhotos.Clear();

        _ratings.Load(folder);
        _seriesStore.Load(folder);
        _seriesCache.Clear();
        _undo.Clear();
        _redo.Clear();
        EmbeddedJpegStore.Clear();
        _previewCache.BindFolder(folder);
        _firstPreviewReady = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var files = PhotoScanner.FindRawFiles(folder);
        foreach (var file in files)
        {
            var item = new PhotoItemViewModel(file);
            var record = _ratings.Get(item.FileName);
            item.Rating = record.Rating;
            item.IsSelected = record.Selected;
            item.IsRejected = record.Rejected;
            if (record.Edit is not null)
            {
                item.Edit.CopyFrom(record.Edit);
            }

            _allPhotos.Add(item);
        }

        SelectedTriageStage = TriageStages[0];
        SelectedFilter = Filters[0];
        SelectedSort = SortModes[0];
        ApplyFilterAndSort(keepSelection: false);
        IsBusy = false;

        if (_allPhotos.Count == 0)
        {
            StatusText = "В папке нет файлов RW2/RAW.";
            return Task.CompletedTask;
        }

        StatusText = $"Найдено {_allPhotos.Count} снимков. Идёт предразбор качества…";
        _ = LoadThumbnailsAsync(token);
        _ = AnalyzeFolderAsync(token);
        return Task.CompletedTask;
    }

    public void ApplyRating(int rating)
    {
        if (SelectedPhoto is null)
        {
            return;
        }

        var next = Math.Clamp(rating, 0, 5);
        if (SelectedPhoto.Rating == next)
        {
            return;
        }

        var before = Capture(SelectedPhoto);
        SelectedPhoto.Rating = next;
        PushUndo(before);
        Persist(SelectedPhoto);
        RefreshCaption();

        if (SelectedFilter?.Id is "unrated" or "rated" or "min3" or "min4" or "five" or "rejected" or "selected")
        {
            ApplyFilterAndSort(keepSelection: true);
        }
    }

    partial void OnSelectedFilterChanged(FilterOption? value)
    {
        OnPropertyChanged(nameof(FilterTitle));
        if (value is null)
        {
            return;
        }

        // Не перетирать осознанный этап триажа при программной синхронизации.
        ApplyFilterAndSort(keepSelection: true);
        UpdateTriageSummary();
    }

    partial void OnSelectedSortChanged(SortOption? value)
    {
        ApplyFilterAndSort(keepSelection: true);
    }

    partial void OnSelectedTriageStageChanged(TriageStageOption? value)
    {
        if (value is null)
        {
            return;
        }

        var filterId = value.Id switch
        {
            "soft" => "soft",
            "clipped" => "clipped",
            "highiso" => "highiso",
            "rate" => "ready",
            _ => "all"
        };

        var match = Filters.FirstOrDefault(f => f.Id == filterId);
        if (match is not null && !ReferenceEquals(SelectedFilter, match))
        {
            SelectedFilter = match;
        }
        else
        {
            ApplyFilterAndSort(keepSelection: true);
        }

        var sortId = value.Id switch
        {
            "soft" => "sharp",
            "clipped" => "clip",
            "highiso" => "iso",
            _ => SelectedSort?.Id ?? "name"
        };
        var sort = SortModes.FirstOrDefault(s => s.Id == sortId);
        if (sort is not null && (value.Id is "soft" or "clipped" or "highiso"))
        {
            SelectedSort = sort;
        }

        UpdateTriageSummary();
    }

    partial void OnSelectedPhotoChanged(PhotoItemViewModel? value)
    {
        RefreshCaption();
        OnPropertyChanged(nameof(CanGoPrevious));
        OnPropertyChanged(nameof(CanGoNext));
        OnPropertyChanged(nameof(ShowOpenFolderPrompt));
        OnPropertyChanged(nameof(ShowPhotoWorkspace));
        OnPropertyChanged(nameof(ShowCommandBar));
        UpdateQualityUi(value);
        PushEditToUi(value?.Edit);
        _ = LoadPreviewAsync(value);
    }

    partial void OnSoftRejectCountChanged(int value)
    {
        OnPropertyChanged(nameof(CanDeleteSoftRejects));
        OnPropertyChanged(nameof(CanSelectSoftRejects));
    }

    partial void OnEditExposureChanged(double value)
    {
        OnPropertyChanged(nameof(ExposureValueText));
        OnEditSliderChanged();
    }

    partial void OnEditContrastChanged(double value)
    {
        OnPropertyChanged(nameof(ContrastValueText));
        OnEditSliderChanged();
    }

    partial void OnEditHighlightsChanged(double value)
    {
        OnPropertyChanged(nameof(HighlightsValueText));
        OnEditSliderChanged();
    }

    partial void OnEditShadowsChanged(double value)
    {
        OnPropertyChanged(nameof(ShadowsValueText));
        OnEditSliderChanged();
    }

    partial void OnEditTemperatureChanged(double value) => OnEditSliderChanged();
    partial void OnEditTintChanged(double value) => OnEditSliderChanged();
    partial void OnEditSaturationChanged(double value) => OnEditSliderChanged();
    partial void OnEditVibranceChanged(double value) => OnEditSliderChanged();
    partial void OnEditSharpenChanged(double value) => OnEditSliderChanged();
    partial void OnEditDenoiseChanged(double value) => OnEditSliderChanged();

    private async Task AnalyzeFolderAsync(CancellationToken token)
    {
        if (_allPhotos.Count == 0)
        {
            return;
        }

        try
        {
            if (_firstPreviewReady is not null)
            {
                await Task.WhenAny(_firstPreviewReady.Task, Task.Delay(700, token));
            }
        }
        catch (OperationCanceledException)
        {
            IsAnalyzing = false;
            return;
        }

        IsAnalyzing = true;
        AnalysisProgress = 0;
        AnalysisStatus = $"Анализ 0 / {_allPhotos.Count}";

        var done = 0;
        var total = _allPhotos.Count;
        var tasks = _allPhotos.Select(photo => AnalyzeOneAsync(photo, token, () =>
        {
            var current = Interlocked.Increment(ref done);
            var progress = 100.0 * current / total;
            Dispatcher.UIThread.Post(() =>
            {
                if (token.IsCancellationRequested)
                {
                    return;
                }

                AnalysisProgress = progress;
                AnalysisStatus = $"Анализ {current} / {total}";
            });
        })).ToArray();

        try
        {
            await Task.WhenAll(tasks);
        }
        catch (OperationCanceledException)
        {
            IsAnalyzing = false;
            return;
        }

        if (token.IsCancellationRequested)
        {
            IsAnalyzing = false;
            return;
        }

        var metrics = _allPhotos
            .Select(p => p.Quality)
            .Where(q => q is not null)
            .Cast<PhotoQualityMetrics>()
            .ToList();
        _folderQuality.RankFolder(metrics);

        await Dispatcher.UIThread.InvokeAsync(() =>
        {
            foreach (var photo in _allPhotos)
            {
                // Ранжирование мутирует тот же объект — принудительно обновляем привязки.
                var metrics = photo.Quality;
                photo.Quality = null;
                photo.Quality = metrics;
            }

            SoftRejectCount = _allPhotos.Count(p => p.IsSoftReject);
            OnPropertyChanged(nameof(CanSelectSoftRejects));
            IsAnalyzing = false;
            AnalysisProgress = 100;
            AnalysisStatus = $"Готово: мягких {SoftRejectCount}, пересвет {_allPhotos.Count(p => p.HasClippedHighlights)}, ISO↑ {_allPhotos.Count(p => p.IsHighIso)}";
            StatusText = $"Папка разобрана. Сначала просмотрите мягкие кадры ({SoftRejectCount}), затем пересвет/ISO, оценку ставьте в конце.";
            UpdateTriageSummary();
            ApplyFilterAndSort(keepSelection: true);
            UpdateQualityUi(SelectedPhoto);
        });

        _ = DetectSeriesAsync(token);
    }

    private async Task AnalyzeOneAsync(PhotoItemViewModel photo, CancellationToken token, Action onDone)
    {
        await _analyzeGate.WaitAsync(token);
        try
        {
            token.ThrowIfCancellationRequested();
            var metrics = await Task.Run(() => QualityAnalyzer.Analyze(photo.Path), token);
            _folderQuality.ApplyAbsolute(metrics);
            await Dispatcher.UIThread.InvokeAsync(() =>
            {
                if (!token.IsCancellationRequested)
                {
                    photo.Quality = metrics;
                    photo.DateTaken = metrics.DateTaken;
                    SoftRejectCount = _allPhotos.Count(p => p.IsSoftReject);
                    if (ReferenceEquals(SelectedPhoto, photo))
                    {
                        UpdateQualityUi(photo);
                    }
                }
            });
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch
        {
            await Dispatcher.UIThread.InvokeAsync(() =>
            {
                photo.Quality = new PhotoQualityMetrics { Analyzed = false };
            });
        }
        finally
        {
            _analyzeGate.Release();
            onDone();
        }
    }

    private async Task DeletePhotosAsync(IReadOnlyList<PhotoItemViewModel> photos)
    {
        IsBusy = true;
        var deleted = 0;
        var errors = new List<string>();

        foreach (var photo in photos.ToList())
        {
            try
            {
                if (File.Exists(photo.Path))
                {
                    File.Delete(photo.Path);
                }

                _allPhotos.Remove(photo);
                _ratings.Set(photo.FileName, 0, false, false);
                deleted++;
            }
            catch (Exception ex)
            {
                errors.Add($"{photo.FileName}: {ex.Message}");
            }
        }

        SoftRejectCount = _allPhotos.Count(p => p.IsSoftReject);
        ApplyFilterAndSort(keepSelection: false);
        UpdateTriageSummary();
        IsBusy = false;

        StatusText = errors.Count == 0
            ? $"Удалено файлов: {deleted}"
            : $"Удалено {deleted}, ошибок {errors.Count}. {errors[0]}";
        await Task.CompletedTask;
    }

    private void Persist(PhotoItemViewModel photo)
    {
        _ratings.Set(photo.FileName, photo.Rating, photo.IsSelected, photo.IsRejected);
    }

    private void PersistEdit(PhotoItemViewModel photo)
    {
        _ratings.SetEdit(photo.FileName, photo.Edit.IsDefault ? null : photo.Edit);
    }

    private void OnEditSliderChanged()
    {
        if (_editUiLock > 0 || SelectedPhoto is null)
        {
            return;
        }

        RememberEditOrigin();
        PullEditFromUi(SelectedPhoto.Edit);
        PersistEdit(SelectedPhoto);
        HasActiveEdit = !SelectedPhoto.Edit.IsDefault;
        ScheduleEditPreview(SelectedPhoto);
    }

    private void PullEditFromUi(ColorCorrectionSettings target)
    {
        target.Exposure = EditExposure;
        target.Contrast = EditContrast;
        target.Highlights = EditHighlights;
        target.Shadows = EditShadows;
        target.Temperature = EditTemperature;
        target.Tint = EditTint;
        target.Saturation = EditSaturation;
        target.Vibrance = EditVibrance;
        target.Sharpen = EditSharpen;
        target.Denoise = EditDenoise;
        target.Clamp();
    }

    private void PushEditToUi(ColorCorrectionSettings? source)
    {
        _editOrigin = null;
        _editUndoCts?.Cancel();
        _editUiLock++;
        try
        {
            var edit = source ?? new ColorCorrectionSettings();
            EditExposure = edit.Exposure;
            EditContrast = edit.Contrast;
            EditHighlights = edit.Highlights;
            EditShadows = edit.Shadows;
            EditTemperature = edit.Temperature;
            EditTint = edit.Tint;
            EditSaturation = edit.Saturation;
            EditVibrance = edit.Vibrance;
            EditSharpen = edit.Sharpen;
            EditDenoise = edit.Denoise;
            HasActiveEdit = !edit.IsDefault;
        }
        finally
        {
            _editUiLock--;
        }
    }

    private void ClearEditUi()
    {
        PushEditToUi(new ColorCorrectionSettings());
        HasActiveEdit = false;
    }

    private void ScheduleEditPreview(PhotoItemViewModel photo)
    {
        _editPreviewCts?.Cancel();
        _editPreviewCts = new CancellationTokenSource();
        var token = _editPreviewCts.Token;
        _ = DebouncedEditPreviewAsync(photo, token);
    }

    private async Task DebouncedEditPreviewAsync(PhotoItemViewModel photo, CancellationToken token)
    {
        try
        {
            await Task.Delay(120, token);
            if (token.IsCancellationRequested || !ReferenceEquals(SelectedPhoto, photo))
            {
                return;
            }

            await RefreshCorrectedPreviewAsync(photo, forceReloadBase: false);
        }
        catch (OperationCanceledException)
        {
        }
    }

    private void ApplyFilterAndSort(bool keepSelection)
    {
        var previous = keepSelection ? SelectedPhoto : null;
        var previousIndex = previous is null ? 0 : Math.Max(0, VisiblePhotos.IndexOf(previous));
        List<PhotoItemViewModel> list;
        if (!string.IsNullOrEmpty(OpenSeriesId))
        {
            list = _allPhotos.Where(photo => photo.SeriesId == OpenSeriesId).OrderBy(photo => photo.SeriesIndex).ToList();
        }
        else
        {
            list = ApplySort(_allPhotos.Where(MatchesFilter)).ToList();
            if (CollapseSeries)
            {
                list = CollapseCovers(list);
            }
        }

        VisiblePhotos.Clear();
        foreach (var photo in list)
        {
            VisiblePhotos.Add(photo);
        }

        if (previous is not null && VisiblePhotos.Contains(previous))
        {
            SelectedPhoto = previous;
        }
        else if (!keepSelection || VisiblePhotos.Count == 0)
        {
            SelectedPhoto = VisiblePhotos.FirstOrDefault();
        }
        else
        {
            SelectedPhoto = VisiblePhotos[Math.Min(previousIndex, VisiblePhotos.Count - 1)];
        }

        RefreshCaption();
        UpdateTriageSummary();
    }

    private IEnumerable<PhotoItemViewModel> ApplySort(IEnumerable<PhotoItemViewModel> photos)
    {
        return SelectedSort?.Id switch
        {
            "sharp" => photos
                .OrderByDescending(p => p.IsAnalyzed)
                .ThenByDescending(p => p.Quality?.SharpnessReliable == true)
                .ThenByDescending(p => p.AbsoluteSharpness)
                .ThenBy(p => p.FileName, StringComparer.OrdinalIgnoreCase),
            "clip" => photos
                .OrderByDescending(p => p.IsAnalyzed)
                .ThenByDescending(p => p.HighlightClipPercent)
                .ThenBy(p => p.FileName, StringComparer.OrdinalIgnoreCase),
            "iso" => photos
                .OrderByDescending(p => p.IsAnalyzed)
                .ThenByDescending(p => p.IsoValue)
                .ThenBy(p => p.FileName, StringComparer.OrdinalIgnoreCase),
            _ => photos.OrderBy(p => p.FileName, StringComparer.OrdinalIgnoreCase)
        };
    }

    private bool MatchesFilter(PhotoItemViewModel photo)
    {
        return SelectedFilter?.Id switch
        {
            "soft" => photo.IsSoftReject,
            "faces" => photo.HasFaces,
            "nofaces" => photo.FacesAnalyzed && !photo.HasFaces,
            "clipped" => photo.HasClippedHighlights,
            "highiso" => photo.IsHighIso,
            "ready" => photo.IsAnalyzed && !photo.IsSoftReject,
            "unrated" => photo.Rating == 0,
            "rated" => photo.Rating > 0,
            "min3" => photo.Rating >= 3,
            "min4" => photo.Rating >= 4,
            "five" => photo.Rating == 5,
            "selected" => photo.IsSelected,
            "rejected" => photo.IsRejected,
            "series" => !string.IsNullOrEmpty(photo.SeriesId),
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
            IsPreviewLoading = false;
            PreviewImage = null;
            _cachedPreviewPath = null;
            _cachedBasePreview = null;
            return;
        }

        PreviewImage = photo.Thumbnail;
        IsPreviewLoading = photo.Thumbnail is null;
        try
        {
            await RefreshCorrectedPreviewAsync(photo, forceReloadBase: true, generation, ScreenPreviewEdge);
            if (generation != _previewGeneration)
            {
                return;
            }

            _firstPreviewReady?.TrySetResult();
            _ = UpgradePreviewAsync(photo, generation);
            PrefetchNeighborPreviews(photo);
        }
        catch (Exception ex)
        {
            if (generation == _previewGeneration)
            {
                StatusText = $"Не удалось открыть {photo.FileName}: {ex.Message}";
                IsPreviewLoading = false;
                _firstPreviewReady?.TrySetResult();
            }
        }
    }

    private async Task UpgradePreviewAsync(PhotoItemViewModel photo, int generation)
    {
        try
        {
            await RefreshCorrectedPreviewAsync(photo, forceReloadBase: true, generation, maxEdge: 0, showSpinner: false);
        }
        catch
        {
            // Экранного превью достаточно, полный кадр можно догрузить позже.
        }
    }

    private void PrefetchNeighborPreviews(PhotoItemViewModel photo)
    {
        var index = VisiblePhotos.IndexOf(photo);
        if (index < 0)
        {
            return;
        }

        foreach (var neighbor in new[] { index - 1, index + 1 })
        {
            if (neighbor < 0 || neighbor >= VisiblePhotos.Count)
            {
                continue;
            }

            var path = VisiblePhotos[neighbor].Path;
            _ = Task.Run(() =>
            {
                try
                {
                    _previewCache.GetOrCreate(path, "preview-screen", ScreenPreviewEdge,
                        () => RawDecoder.LoadBasePreviewJpeg(path, ScreenPreviewEdge));
                }
                catch
                {
                    // Соседний кадр не обязан открыться заранее.
                }
            });
        }
    }

    partial void OnIsPreviewLoadingChanged(bool value)
    {
        OnPropertyChanged(nameof(ShowPreviewLoading));
        OnPropertyChanged(nameof(ShowPreviewImage));
        OnPropertyChanged(nameof(ShowOpenFolderPrompt));
        OnPropertyChanged(nameof(ShowPhotoWorkspace));
        OnPropertyChanged(nameof(ShowCommandBar));
    }

    partial void OnPreviewImageChanged(Bitmap? value)
    {
        OnPropertyChanged(nameof(ShowPreviewImage));
        OnPropertyChanged(nameof(ShowPreviewLoading));
        OnPropertyChanged(nameof(ShowOpenFolderPrompt));
        OnPropertyChanged(nameof(ShowPhotoWorkspace));
        OnPropertyChanged(nameof(ShowCommandBar));
    }

    private async Task RefreshCorrectedPreviewAsync(
        PhotoItemViewModel photo,
        bool forceReloadBase,
        int? generation = null,
        int maxEdge = ScreenPreviewEdge,
        bool showSpinner = true)
    {
        var gen = generation ?? ++_previewGeneration;
        var path = photo.Path;
        var edit = photo.Edit.Clone();
        if (showSpinner && PreviewImage is null)
        {
            IsPreviewLoading = true;
        }

        byte[]? cached;
        string? cachedPath;
        lock (this)
        {
            cached = _cachedBasePreview;
            cachedPath = _cachedPreviewPath;
        }

        var reuseCache = !forceReloadBase &&
                         cached is not null &&
                         cachedPath is not null &&
                         string.Equals(cachedPath, path, StringComparison.OrdinalIgnoreCase);

        try
        {
            var (baseJpeg, corrected) = await Task.Run(() =>
            {
                var kind = maxEdge <= 0 ? "preview-full" : "preview-screen";
                var baseBytes = reuseCache
                    ? cached!
                    : _previewCache.GetOrCreate(path, kind, maxEdge,
                        () => RawDecoder.LoadBasePreviewJpeg(path, maxEdge));
                var jpeg = ColorCorrectionService.ApplyToJpeg(baseBytes, edit, quality: 92);
                return (baseBytes, jpeg);
            });

            if (gen != _previewGeneration)
            {
                return;
            }

            lock (this)
            {
                _cachedPreviewPath = path;
                _cachedBasePreview = baseJpeg;
            }

            await Dispatcher.UIThread.InvokeAsync(() =>
            {
                if (gen != _previewGeneration)
                {
                    return;
                }

            using var stream = new MemoryStream(corrected);
            var bitmap = new Bitmap(stream);
            PreviewImage = bitmap;
            if (ReferenceEquals(photo, _compareLeftPhoto))
            {
                CompareLeftImage = bitmap;
            }

            if (ReferenceEquals(photo, ComparePhoto))
            {
                ComparePreviewImage = bitmap;
            }
                IsPreviewLoading = false;
            });
        }
        catch
        {
            if (gen == _previewGeneration)
            {
                IsPreviewLoading = false;
            }

            throw;
        }
    }

    private async Task LoadThumbnailsAsync(CancellationToken token)
    {
        var origin = SelectedPhoto is null ? 0 : Math.Max(0, _allPhotos.IndexOf(SelectedPhoto));
        var ordered = _allPhotos
            .Select((photo, index) => (photo, distance: Math.Abs(index - origin)))
            .OrderBy(item => item.distance)
            .Select(item => item.photo);

        foreach (var photo in ordered)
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

            var bytes = await Task.Run(() =>
                _previewCache.GetOrCreate(photo.Path, "thumb", 240,
                    () => RawDecoder.LoadBasePreviewJpeg(photo.Path, maxEdge: 240)), token);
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

    private void UpdateQualityUi(PhotoItemViewModel? photo)
    {
        var generation = ++_qualityUiGeneration;
        CurrentHistogram.Clear();
        SelectedFileName = photo?.FileName ?? "";
        OnPropertyChanged(nameof(HasSelectedFile));
        OnPropertyChanged(nameof(WindowTitle));
        CameraModel = photo?.Quality?.CameraLine ?? "";
        HoverRating = 0;
        OnPropertyChanged(nameof(EffectiveRating));

        if (photo?.Quality is not { Analyzed: true } quality)
        {
            QualitySharpnessText = photo is null ? "Резкость: —" : "Резкость: анализ…";
            QualityBadgeText = "—";
            QualityExifText = photo?.ExifLine ?? "EXIF недоступен";
            QualityClipText = "";
            SharpnessStatus = photo is null ? "Нет данных" : "Анализ…";
            ClipStatus = photo is null ? "Нет данных" : "Анализ…";
            NoiseStatus = photo is null ? "Нет данных" : "Анализ…";
            FaceStatus = photo is null ? "Нет данных" : "Анализ…";
            FaceIconBrush = Avalonia.Media.Brush.Parse("#C5C9CC");
            SharpnessOk = false;
            ClipOk = false;
            NoiseOk = false;
            return;
        }

        if (generation != _qualityUiGeneration)
        {
            return;
        }

        QualitySharpnessText = quality.SharpnessLine;
        QualityBadgeText = PhotoQualityMetrics.BadgeLabel(quality.Badge);
        QualityExifText = quality.ExifLine;
        QualityClipText = quality.ClipLine;
        CameraModel = quality.CameraLine;

        SharpnessStatus = quality.Badge switch
        {
            SharpnessBadge.Soft when quality.IsSoftReject => "Брак",
            SharpnessBadge.Soft => "Под вопросом",
            SharpnessBadge.Unknown => "Мало текстуры",
            SharpnessBadge.Sharp => "Хорошая",
            _ => "Норма"
        };
        SharpnessOk = quality.Badge is SharpnessBadge.Normal or SharpnessBadge.Sharp;

        ClipStatus = quality.HasClippedHighlights ? "Есть" : "Нет";
        ClipOk = !quality.HasClippedHighlights;

        if (quality.Iso is { } iso)
        {
            NoiseStatus = $"ISO {iso}";
            NoiseOk = iso < 1600;
        }
        else
        {
            NoiseStatus = "Нет данных";
            NoiseOk = false;
        }

        if (!quality.FacesAnalyzed)
        {
            FaceStatus = "Нет данных";
            FaceIconBrush = Avalonia.Media.Brush.Parse("#C5C9CC");
        }
        else if (quality.HasFaces)
        {
            FaceStatus = quality.FaceCount == 1 ? "Есть" : $"Есть · {quality.FaceCount}";
            FaceIconBrush = Avalonia.Media.Brush.Parse("#A0F5C3");
        }
        else
        {
            FaceStatus = "Нет";
            FaceIconBrush = Avalonia.Media.Brush.Parse("#C5C9CC");
        }

        foreach (var bar in photo.HistogramBars)
        {
            CurrentHistogram.Add(bar);
        }

        OnPropertyChanged(nameof(AutoRating));
        OnPropertyChanged(nameof(HasAutoRating));
        OnPropertyChanged(nameof(IsSelectedSoftReject));
        OnPropertyChanged(nameof(AutoRatingLabel));
    }

    private void ClearQualityUi()
    {
        QualitySharpnessText = "Резкость: —";
        QualityBadgeText = "—";
        QualityExifText = "EXIF: —";
        QualityClipText = "";
        SharpnessStatus = "Нет данных";
        ClipStatus = "Нет данных";
        NoiseStatus = "Нет данных";
        FaceStatus = "Нет данных";
        FaceIconBrush = Avalonia.Media.Brush.Parse("#C5C9CC");
        SharpnessOk = false;
        ClipOk = false;
        NoiseOk = false;
        SelectedFileName = "";
        CameraModel = "";
        CurrentHistogram.Clear();
    }

    private static string FormatSigned(double value, int decimals)
    {
        if (Math.Abs(value) < 0.0001)
        {
            return decimals == 0 ? "0" : "0," + new string('0', decimals);
        }

        var formatted = value.ToString($"0.{new string('0', decimals)}", System.Globalization.CultureInfo.GetCultureInfo("ru-RU"));
        return value > 0 ? "+" + formatted : formatted;
    }

    private void UpdateTriageSummary()
    {
        if (_allPhotos.Count == 0)
        {
            TriageSummary = "";
            return;
        }

        var soft = _allPhotos.Count(p => p.IsSoftReject);
        var clipped = _allPhotos.Count(p => p.HasClippedHighlights);
        var highIso = _allPhotos.Count(p => p.IsHighIso);
        var ready = _allPhotos.Count(p => p.IsAnalyzed && !p.IsSoftReject);
        SoftRejectCount = soft;
        TriageSummary = $"Триаж: мягких {soft} · пересвет {clipped} · ISO↑ {highIso} · к оценке {ready} · всего {_allPhotos.Count}";
        OnPropertyChanged(nameof(CanDeleteSoftRejects));
    }

    private void RefreshCaption()
    {
        OnPropertyChanged(nameof(CurrentCaption));
        OnPropertyChanged(nameof(WindowTitle));
        OnPropertyChanged(nameof(HasSelectedFile));
        OnPropertyChanged(nameof(CanGoPrevious));
        OnPropertyChanged(nameof(CanGoNext));
        OnPropertyChanged(nameof(FlaggedCountText));
        OnPropertyChanged(nameof(MarkedCount));
        OnPropertyChanged(nameof(CanSelectSoftRejects));
        OnPropertyChanged(nameof(CanClearMarks));
        OnPropertyChanged(nameof(CanDeleteMarked));
        OnPropertyChanged(nameof(AnalysisLabel));
        OnPropertyChanged(nameof(ShowAnalysisProgress));
        OnPropertyChanged(nameof(FilterTitle));
        OnPropertyChanged(nameof(EffectiveRating));
        OnPropertyChanged(nameof(AutoRating));
        OnPropertyChanged(nameof(HasAutoRating));
        OnPropertyChanged(nameof(IsSelectedSoftReject));
        OnPropertyChanged(nameof(AutoRatingLabel));
    }

    partial void OnIsAnalyzingChanged(bool value)
    {
        OnPropertyChanged(nameof(AnalysisLabel));
        OnPropertyChanged(nameof(ShowAnalysisProgress));
    }

    partial void OnAnalysisProgressChanged(double value) => OnPropertyChanged(nameof(AnalysisLabel));
}

public sealed record FilterOption(string Id, string Title);

public sealed record SortOption(string Id, string Title);

public sealed record TriageStageOption(string Id, string Title);

public sealed record ExportModeOption(string Id, string Title);
