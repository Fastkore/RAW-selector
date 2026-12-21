using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;

namespace RawSelector.ViewModels;

public partial class PhotoItemViewModel : ViewModelBase
{
    public PhotoItemViewModel(string path)
    {
        Path = path;
        FileName = System.IO.Path.GetFileName(path);
    }

    public string Path { get; }
    public string FileName { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(RatingText))]
    [NotifyPropertyChangedFor(nameof(HasRating))]
    [NotifyPropertyChangedFor(nameof(Stars))]
    private int _rating;

    [ObservableProperty]
    private bool _isSelected;

    [ObservableProperty]
    private Bitmap? _thumbnail;

    public bool HasRating => Rating > 0;

    public string RatingText => Rating > 0 ? new string('★', Rating) : "—";

    public string Stars => RatingText;
}
