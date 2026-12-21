using CommunityToolkit.Mvvm.ComponentModel;
using RawSelector.Services;

namespace RawSelector.ViewModels;

public partial class ExportDialogViewModel : ObservableObject
{
    private readonly Func<string, int, bool, int> _count;

    public ExportDialogViewModel(string destination, Func<string, int, bool, int> count)
    {
        _destination = destination;
        _count = count;
        _selectedMode = Modes.First(mode => mode.Id == "either");
        RefreshCount();
    }

    public bool CanExport => !IsExporting;

    partial void OnIsExportingChanged(bool value) => OnPropertyChanged(nameof(CanExport));

    partial void OnSelectedModeChanged(ExportModeOption? value)
    {
        if (value is not null && Mode != value.Id)
        {
            Mode = value.Id;
        }
    }

    public IReadOnlyList<ExportModeOption> Modes { get; } =
    [
        new("current", "Текущий кадр"),
        new("selected", "Отмеченные"),
        new("threshold", "По рейтингу"),
        new("either", "Отмеченные или по рейтингу"),
        new("visible", "Все видимые")
    ];

    [ObservableProperty]
    private string _destination;

    [ObservableProperty]
    private string _mode = "either";

    [ObservableProperty]
    private ExportModeOption? _selectedMode;

    [ObservableProperty]
    private int _minRating = 4;

    [ObservableProperty]
    private bool _excludeRejected = true;

    [ObservableProperty]
    private bool _replaceExisting;

    [ObservableProperty]
    private int _quality = 92;

    [ObservableProperty]
    private int _fileCount;

    [ObservableProperty]
    private string _scopeText = "";

    [ObservableProperty]
    private bool _isExporting;

    [ObservableProperty]
    private double _progress;

    [ObservableProperty]
    private string _progressText = "";

    [ObservableProperty]
    private string _resultText = "";

    public bool ShowMinRating => Mode is "threshold" or "either";

    public bool IsBatch => Mode != "current";

    public ExportSet ExportSet => Mode switch
    {
        "current" => ExportSet.Current,
        "selected" => ExportSet.Flagged,
        "threshold" => ExportSet.Rating,
        "visible" => ExportSet.Visible,
        _ => ExportSet.Either
    };

    partial void OnModeChanged(string value)
    {
        if (value == "current")
        {
            ExcludeRejected = false;
        }

        OnPropertyChanged(nameof(ShowMinRating));
        OnPropertyChanged(nameof(IsBatch));
        RefreshCount();
    }

    partial void OnMinRatingChanged(int value) => RefreshCount();

    partial void OnExcludeRejectedChanged(bool value) => RefreshCount();

    public void RefreshCount()
    {
        FileCount = _count(Mode, MinRating, ExcludeRejected && Mode != "current");
        var scope = Mode == "visible" ? "Текущая выборка" : Mode == "current" ? "Текущий кадр" : "Вся папка";
        var reject = Mode == "current"
            ? "Брак спрашивается отдельно"
            : ExcludeRejected ? "Брак исключён" : "Брак включён";
        ScopeText = $"{scope} · {reject} · файлов {FileCount}";
    }
}
