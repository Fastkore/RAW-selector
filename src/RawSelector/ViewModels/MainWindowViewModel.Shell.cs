using Avalonia.Media.Imaging;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using RawSelector.Models;
using RawSelector.Services;

namespace RawSelector.ViewModels;

public partial class MainWindowViewModel
{
    private readonly SeriesStore _seriesStore = new();
    private readonly List<SeriesCacheEntry> _seriesCache = new();
    private readonly Stack<UndoShot> _undo = new();
    private readonly Stack<UndoShot> _redo = new();
    private readonly SemaphoreSlim _seriesGate = new(2);
    private PhotoItemViewModel? _compareLeftPhoto;
    private UndoShot? _editOrigin;
    private CancellationTokenSource? _editUndoCts;

    [ObservableProperty]
    private Bitmap? _compareLeftImage;

    [ObservableProperty]
    private bool _collapseSeries;

    [ObservableProperty]
    private string? _openSeriesId;

    [ObservableProperty]
    private string _seriesBanner = "";

    [ObservableProperty]
    private bool _isChromeVisible = true;

    public bool IsSeriesOpen => !string.IsNullOrEmpty(OpenSeriesId);

    public Func<ExportDialogViewModel, Task>? ShowExportDialogAsync { get; set; }

    partial void OnOpenSeriesIdChanged(string? value)
    {
        OnPropertyChanged(nameof(IsSeriesOpen));
        RefreshCaption();
    }

    partial void OnCollapseSeriesChanged(bool value) => ApplyFilterAndSort(true);

    public void Undo()
    {
        CommitPendingEdit();
        if (_undo.Count == 0)
        {
            return;
        }

        var shot = _undo.Pop();
        var photo = FindPhoto(shot.FileName);
        if (photo is not null)
        {
            _redo.Push(Capture(photo));
            ApplyShot(shot);
        }
    }

    public void Redo()
    {
        if (_redo.Count == 0)
        {
            return;
        }

        var shot = _redo.Pop();
        var photo = FindPhoto(shot.FileName);
        if (photo is not null)
        {
            _undo.Push(Capture(photo));
            ApplyShot(shot);
        }
    }

    public void OpenSeries(PhotoItemViewModel photo)
    {
        if (string.IsNullOrEmpty(photo.SeriesId))
        {
            return;
        }

        OpenSeriesId = photo.SeriesId;
        SeriesBanner = $"Серия · {photo.SeriesCount}";
        ApplyFilterAndSort(true);
        if (VisiblePhotos.Contains(photo))
        {
            SelectedPhoto = photo;
        }
    }

    [RelayCommand]
    private void CloseSeries()
    {
        OpenSeriesId = null;
        SeriesBanner = "";
        ApplyFilterAndSort(true);
    }

    [RelayCommand]
    private void ToggleCollapseSeries()
    {
        CollapseSeries = !CollapseSeries;
    }

    [RelayCommand]
    private void CompareBest()
    {
        var seriesId = OpenSeriesId ?? SelectedPhoto?.SeriesId;
        if (string.IsNullOrEmpty(seriesId))
        {
            return;
        }

        var members = _seriesCache.Where(entry => entry.SeriesId == seriesId).Select(entry => entry.Photo).ToList();
        var ranked = SeriesDetector.RecommendCandidates(members.Select(ToSeriesPhoto));
        var first = FindPhoto(ranked.ElementAtOrDefault(0) ?? "") ?? members.FirstOrDefault();
        var second = FindPhoto(ranked.ElementAtOrDefault(1) ?? "") ?? members.FirstOrDefault(photo => !ReferenceEquals(photo, first));
        if (first is null || second is null)
        {
            return;
        }

        SelectedPhoto = first;
        _compareLeftPhoto = first;
        CompareLeftImage = PreviewImage;
        ComparePhoto = second;
        CompareLeftActive = true;
        ViewMode = "compare";
        OnPropertyChanged(nameof(IsGridMode));
        OnPropertyChanged(nameof(IsSingleMode));
        OnPropertyChanged(nameof(IsCompareMode));
        OnPropertyChanged(nameof(ShowCommandBar));
        _ = LoadComparePreviewAsync(second);
    }

    public int CountExportFiles(string mode, int minRating, bool excludeRejected) =>
        ChooseExportFiles(mode, minRating, excludeRejected).Count;

    public async Task RunExportAsync(ExportDialogViewModel dialog, CancellationToken token)
    {
        var files = ChooseExportFiles(dialog.Mode, dialog.MinRating, dialog.ExcludeRejected && dialog.Mode != "current");
        if (dialog.Mode == "current" && files.Count == 1 && files[0].IsRejected && ConfirmAsync is not null)
        {
            var ok = await ConfirmAsync($"«{files[0].FileName}» отмечен как брак. Экспортировать этот кадр?");
            if (!ok)
            {
                return;
            }
        }

        dialog.IsExporting = true;
        dialog.ResultText = "";
        var done = 0;
        var skipped = 0;
        var errors = 0;
        Directory.CreateDirectory(dialog.Destination);

        try
        {
            foreach (var photo in files)
            {
                token.ThrowIfCancellationRequested();
                var dest = Path.Combine(dialog.Destination, Path.GetFileNameWithoutExtension(photo.FileName) + ".jpg");
                if (File.Exists(dest) && !dialog.ReplaceExisting)
                {
                    skipped++;
                }
                else
                {
                    var partial = dest + ".partial";
                    try
                    {
                        var edit = photo.Edit.IsDefault ? null : photo.Edit.Clone();
                        var quality = dialog.Quality;
                        await Task.Run(() =>
                        {
                            RawDecoder.ExportJpeg(photo.Path, partial, quality, edit);
                            if (token.IsCancellationRequested)
                            {
                                return;
                            }

                            File.Move(partial, dest, overwrite: true);
                        }, token);

                        if (token.IsCancellationRequested)
                        {
                            TryDelete(partial);
                            token.ThrowIfCancellationRequested();
                        }

                        done++;
                    }
                    catch (OperationCanceledException)
                    {
                        TryDelete(partial);
                        throw;
                    }
                    catch
                    {
                        TryDelete(partial);
                        errors++;
                    }
                }

                dialog.Progress = 100.0 * (done + skipped + errors) / Math.Max(1, files.Count);
                dialog.ProgressText = $"Экспорт {done + skipped + errors} из {files.Count}";
            }
        }
        finally
        {
            dialog.IsExporting = false;
        }

        var message = $"Готово: {done}, пропущено {skipped}, ошибок {errors}";
        dialog.ResultText = errors == 0 && skipped == 0 ? "" : message;
        StatusText = message;
        RefreshCaption();
    }

    private List<PhotoItemViewModel> ChooseExportFiles(string mode, int minRating, bool excludeRejected)
    {
        var visible = _allPhotos.Where(MatchesFilter).ToList();
        var set = mode switch
        {
            "current" => ExportSet.Current,
            "selected" => ExportSet.Flagged,
            "threshold" => ExportSet.Rating,
            "visible" => ExportSet.Visible,
            _ => ExportSet.Either
        };

        return ExportPlanner.Choose(
            _allPhotos,
            visible,
            SelectedPhoto,
            set,
            minRating,
            excludeRejected,
            photo => photo.Rating,
            photo => photo.IsSelected,
            photo => photo.IsRejected,
            photo => photo.FileName);
    }

    private async Task DetectSeriesAsync(CancellationToken token)
    {
        _seriesCache.Clear();
        var entries = new List<SeriesCacheEntry>();
        foreach (var photo in _allPhotos.ToList())
        {
            token.ThrowIfCancellationRequested();
            await _seriesGate.WaitAsync(token);
            ImageHashFeatures? features = null;
            try
            {
                var jpeg = await Task.Run(() => RawDecoder.LoadBasePreviewJpeg(photo.Path, 320), token);
                features = ImageHashFeatures.TryFromJpeg(jpeg);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch
            {
                features = null;
            }
            finally
            {
                _seriesGate.Release();
            }

            entries.Add(new SeriesCacheEntry(photo, features));
        }

        if (token.IsCancellationRequested)
        {
            return;
        }

        var manual = _seriesStore.Folder is null ? null : _seriesStore.GetAdjustments();
        var detected = SeriesDetector.Detect(entries.Select(entry => entry.ToSeriesPhoto()).ToList(), manual: manual);
        await Dispatcher.UIThread.InvokeAsync(() =>
        {
            if (token.IsCancellationRequested)
            {
                return;
            }

            foreach (var photo in _allPhotos)
            {
                photo.SeriesId = null;
                photo.SeriesCount = 0;
                photo.SeriesIndex = 0;
                photo.IsSeriesCover = false;
            }

            foreach (var series in detected)
            {
                for (var i = 0; i < series.Members.Count; i++)
                {
                    var photo = FindPhoto(series.Members[i]);
                    if (photo is null)
                    {
                        continue;
                    }

                    photo.SeriesId = series.Id;
                    photo.SeriesCount = series.Members.Count;
                    photo.SeriesIndex = i;
                    photo.IsSeriesCover = string.Equals(photo.FileName, series.CoverFileName, StringComparison.OrdinalIgnoreCase);
                }
            }

            foreach (var entry in entries)
            {
                entry.SeriesId = entry.Photo.SeriesId;
            }

            _seriesCache.Clear();
            _seriesCache.AddRange(entries);
            ApplyFilterAndSort(true);
        });
    }

    private void RememberEditOrigin()
    {
        if (SelectedPhoto is null || _editOrigin is not null)
        {
            return;
        }

        _editOrigin = Capture(SelectedPhoto);
        _editUndoCts?.Cancel();
        _editUndoCts = new CancellationTokenSource();
        var token = _editUndoCts.Token;
        var origin = _editOrigin;
        _ = CommitEditLater(origin, token);
    }

    private async Task CommitEditLater(UndoShot origin, CancellationToken token)
    {
        try
        {
            await Task.Delay(400, token);
            var photo = FindPhoto(origin.FileName);
            if (photo is null || !ReferenceEquals(_editOrigin, origin))
            {
                return;
            }

            if (!origin.SamePhotoState(Capture(photo)))
            {
                _undo.Push(origin);
                _redo.Clear();
            }

            _editOrigin = null;
        }
        catch (OperationCanceledException)
        {
        }
    }

    private void CommitPendingEdit()
    {
        _editUndoCts?.Cancel();
        if (_editOrigin is null)
        {
            return;
        }

        var origin = _editOrigin;
        _editOrigin = null;
        var photo = FindPhoto(origin.FileName);
        if (photo is not null && !origin.SamePhotoState(Capture(photo)))
        {
            _undo.Push(origin);
            _redo.Clear();
        }
    }

    private void PushUndo(UndoShot before)
    {
        _undo.Push(before);
        _redo.Clear();
    }

    private UndoShot Capture(PhotoItemViewModel photo) => new(
        photo.FileName,
        photo.Rating,
        photo.IsSelected,
        photo.IsRejected,
        photo.Edit.Clone());

    private void ApplyShot(UndoShot shot)
    {
        var photo = FindPhoto(shot.FileName);
        if (photo is null)
        {
            return;
        }

        photo.Rating = shot.Rating;
        photo.IsSelected = shot.Selected;
        photo.IsRejected = shot.Rejected;
        photo.Edit.CopyFrom(shot.Edit);
        Persist(photo);
        PersistEdit(photo);
        SelectedPhoto = photo;
        PushEditToUi(photo.Edit);
        ApplyFilterAndSort(true);
        if (VisiblePhotos.Contains(photo))
        {
            SelectedPhoto = photo;
        }

        RefreshCaption();
        _ = RefreshCorrectedPreviewAsync(photo, false);
    }

    private PhotoItemViewModel? FindPhoto(string fileName) =>
        _allPhotos.FirstOrDefault(photo => photo.FileName.Equals(fileName, StringComparison.OrdinalIgnoreCase));

    private List<PhotoItemViewModel> CollapseCovers(List<PhotoItemViewModel> photos)
    {
        var result = new List<PhotoItemViewModel>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var photo in photos)
        {
            if (string.IsNullOrEmpty(photo.SeriesId))
            {
                result.Add(photo);
                continue;
            }

            if (!seen.Add(photo.SeriesId))
            {
                continue;
            }

            var members = photos.Where(item => item.SeriesId == photo.SeriesId).ToList();
            var chosen = SelectedPhoto is not null && members.Contains(SelectedPhoto)
                ? SelectedPhoto
                : members.FirstOrDefault(item => item.IsSeriesCover) ?? members[0];
            result.Add(chosen);
        }

        return result;
    }

    private static SeriesPhoto ToSeriesPhoto(PhotoItemViewModel photo) => new()
    {
        FileName = photo.FileName,
        DateTaken = photo.DateTaken ?? photo.Quality?.DateTaken,
        CameraId = photo.Quality?.CameraId,
        Features = null,
        Sharpness = photo.Quality is { Analyzed: true, SharpnessReliable: true } ? photo.Quality.AbsoluteSharpness : null,
        HighlightClipPercent = photo.HighlightClipPercent,
        Rejected = photo.IsRejected
    };

    private static void TryDelete(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch
        {
            // Незавершённый JPEG не должен остаться, но сбой удаления не роняет отбор.
        }
    }

    private sealed class SeriesCacheEntry
    {
        public SeriesCacheEntry(PhotoItemViewModel photo, ImageHashFeatures? features)
        {
            Photo = photo;
            Features = features;
        }

        public PhotoItemViewModel Photo { get; }
        public ImageHashFeatures? Features { get; }
        public string? SeriesId { get; set; }

        public SeriesPhoto ToSeriesPhoto() => new()
        {
            FileName = Photo.FileName,
            DateTaken = Photo.DateTaken ?? Photo.Quality?.DateTaken,
            CameraId = Photo.Quality?.CameraId,
            Features = Features,
            Sharpness = Photo.Quality is { Analyzed: true, SharpnessReliable: true } ? Photo.Quality.AbsoluteSharpness : null,
            HighlightClipPercent = Photo.HighlightClipPercent,
            Rejected = Photo.IsRejected
        };
    }

    private sealed record UndoShot(string FileName, int Rating, bool Selected, bool Rejected, ColorCorrectionSettings Edit)
    {
        public bool SamePhotoState(UndoShot other) =>
            Rating == other.Rating &&
            Selected == other.Selected &&
            Rejected == other.Rejected &&
            Math.Abs(Edit.Exposure - other.Edit.Exposure) < 0.0001 &&
            Math.Abs(Edit.Contrast - other.Edit.Contrast) < 0.0001 &&
            Math.Abs(Edit.Highlights - other.Edit.Highlights) < 0.0001 &&
            Math.Abs(Edit.Shadows - other.Edit.Shadows) < 0.0001 &&
            Math.Abs(Edit.Temperature - other.Edit.Temperature) < 0.0001 &&
            Math.Abs(Edit.Tint - other.Edit.Tint) < 0.0001 &&
            Math.Abs(Edit.Saturation - other.Edit.Saturation) < 0.0001 &&
            Math.Abs(Edit.Vibrance - other.Edit.Vibrance) < 0.0001 &&
            Math.Abs(Edit.Sharpen - other.Edit.Sharpen) < 0.0001 &&
            Math.Abs(Edit.Denoise - other.Edit.Denoise) < 0.0001;
    }
}
