using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Threading;

namespace RawSelector.Controls;

/// <summary>
/// Индикатор как в Windows 11: по кольцу бежит короткий кусочек дуги, не залитый диск.
/// </summary>
public partial class LoadingSpinner : UserControl
{
    private readonly RotateTransform _spin = new();
    private readonly DispatcherTimer _timer;
    private double _angle;

    public LoadingSpinner()
    {
        InitializeComponent();
        SpinCanvas.RenderTransform = _spin;

        _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(16) };
        _timer.Tick += (_, _) =>
        {
            // ~1 оборот в 0.75 с
            _angle = (_angle + 7.5) % 360;
            _spin.Angle = _angle;
        };

        AttachedToVisualTree += (_, _) =>
        {
            if (IsVisible)
            {
                Start();
            }
        };
        DetachedFromVisualTree += (_, _) => Stop();
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property != IsVisibleProperty)
        {
            return;
        }

        if (IsVisible)
        {
            Start();
        }
        else
        {
            Stop();
        }
    }

    private void Start()
    {
        _angle = 0;
        _spin.Angle = 0;
        if (!_timer.IsEnabled)
        {
            _timer.Start();
        }
    }

    private void Stop() => _timer.Stop();
}
