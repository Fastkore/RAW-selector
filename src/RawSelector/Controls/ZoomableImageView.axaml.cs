using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;

namespace RawSelector.Controls;

public partial class ZoomableImageView : UserControl
{
    public static readonly StyledProperty<Bitmap?> SourceProperty =
        AvaloniaProperty.Register<ZoomableImageView, Bitmap?>(nameof(Source));

    public static readonly StyledProperty<bool> IsFitProperty =
        AvaloniaProperty.Register<ZoomableImageView, bool>(nameof(IsFit), defaultValue: true);

    private readonly ScaleTransform _scale = new(1, 1);
    private readonly TranslateTransform _translate = new();
    private readonly TransformGroup _zoomTransform = new();
    private bool _panning;
    private Point _panStart;
    private double _translateStartX;
    private double _translateStartY;
    private double _fitScale = 1;
    private double _userScale = 1;
    private bool _suppressFitCallback;
    private double _imageW;
    private double _imageH;

    public ZoomableImageView()
    {
        InitializeComponent();
        _zoomTransform.Children.Add(_scale);
        _zoomTransform.Children.Add(_translate);

        AttachedToVisualTree += (_, _) => ApplyMode();
        Host.SizeChanged += (_, _) => ApplyMode();

        PointerWheelChanged += OnWheel;
        PointerPressed += OnPressed;
        PointerMoved += OnMoved;
        PointerReleased += OnReleased;
        PointerCaptureLost += (_, _) => EndPan();
        DoubleTapped += (_, _) =>
        {
            if (IsFit) SetHundredPercent();
            else SetFit();
        };
    }

    public Bitmap? Source
    {
        get => GetValue(SourceProperty);
        set => SetValue(SourceProperty, value);
    }

    public bool IsFit
    {
        get => GetValue(IsFitProperty);
        set => SetValue(IsFitProperty, value);
    }

    private double ViewW => Host.Bounds.Width;
    private double ViewH => Host.Bounds.Height;
    private double CenterX => ViewW / 2;
    private double CenterY => ViewH / 2;

    public void SetFit()
    {
        _suppressFitCallback = true;
        IsFit = true;
        _suppressFitCallback = false;
        ApplyMode();
    }

    public void SetHundredPercent()
    {
        _suppressFitCallback = true;
        IsFit = false;
        _suppressFitCallback = false;
        EnterZoomMode(GetHundredScale());
    }

    public void TemporaryHundredPercent(Point? _ = null) => SetHundredPercent();

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == SourceProperty)
        {
            ImageElement.Source = Source;
            if (Source is not null)
            {
                _imageW = Source.PixelSize.Width;
                _imageH = Source.PixelSize.Height;
            }
            else
            {
                _imageW = _imageH = 0;
            }

            _suppressFitCallback = true;
            IsFit = true;
            _suppressFitCallback = false;
            ApplyMode();
        }
        else if (change.Property == IsFitProperty && !_suppressFitCallback)
        {
            ApplyMode();
        }
    }

    private void ApplyMode()
    {
        if (Source is null || _imageW <= 0)
        {
            return;
        }

        if (IsFit)
        {
            EnterFitMode();
        }
        else
        {
            EnterZoomMode(_userScale <= 0 ? GetHundredScale() : _userScale);
        }
    }

    /// <summary>
    /// Вписать: системный Stretch=Uniform + Center. Без ручных сдвигов.
    /// </summary>
    private void EnterFitMode()
    {
        EndPan();
        ImageElement.RenderTransform = null;
        ImageElement.Width = double.NaN;
        ImageElement.Height = double.NaN;
        ImageElement.Stretch = Stretch.Uniform;
        ImageElement.HorizontalAlignment = HorizontalAlignment.Center;
        ImageElement.VerticalAlignment = VerticalAlignment.Center;

        if (ViewW > 1 && ViewH > 1)
        {
            _fitScale = Math.Min(ViewW / _imageW, ViewH / _imageH);
            _userScale = _fitScale;
        }
    }

    private void EnterZoomMode(double scale)
    {
        ImageElement.Stretch = Stretch.None;
        ImageElement.HorizontalAlignment = HorizontalAlignment.Left;
        ImageElement.VerticalAlignment = VerticalAlignment.Top;
        ImageElement.Width = _imageW;
        ImageElement.Height = _imageH;
        ImageElement.RenderTransform = _zoomTransform;
        ImageElement.RenderTransformOrigin = new RelativePoint(0, 0, RelativeUnit.Relative);

        if (ViewW <= 1 || ViewH <= 1)
        {
            Dispatcher.UIThread.Post(ApplyMode, DispatcherPriority.Loaded);
            return;
        }

        _fitScale = Math.Min(ViewW / _imageW, ViewH / _imageH);
        _userScale = scale;
        _scale.ScaleX = _userScale;
        _scale.ScaleY = _userScale;
        _translate.X = (ViewW - _imageW * _userScale) / 2.0;
        _translate.Y = (ViewH - _imageH * _userScale) / 2.0;
        ClampTranslate();
    }

    private double GetHundredScale()
    {
        var scaling = TopLevel.GetTopLevel(this)?.RenderScaling ?? 1.0;
        if (scaling <= 0) scaling = 1.0;
        return 1.0 / scaling;
    }

    private void OnWheel(object? sender, PointerWheelEventArgs e)
    {
        if (Source is null || ViewW <= 1) return;
        var delta = e.Delta.Y;
        if (Math.Abs(delta) < 0.001) return;

        var factor = delta > 0 ? 1.12 : 1 / 1.12;
        var hundred = GetHundredScale();
        if (IsFit)
        {
            _fitScale = Math.Min(ViewW / _imageW, ViewH / _imageH);
            _userScale = _fitScale;
            _suppressFitCallback = true;
            IsFit = false;
            _suppressFitCallback = false;
            EnterZoomMode(_userScale);
        }

        var min = Math.Min(_fitScale, hundred * 0.25);
        var max = Math.Max(hundred * 4, _fitScale * 8);
        ZoomTo(Math.Clamp(_userScale * factor, min, max));
        e.Handled = true;
    }

    private void ZoomTo(double targetScale)
    {
        if (Source is null || _imageW <= 0 || ViewW <= 1) return;

        var pivotX = CenterX;
        var pivotY = CenterY;
        var imgX = (pivotX - _translate.X) / _userScale;
        var imgY = (pivotY - _translate.Y) / _userScale;

        _userScale = targetScale;
        _scale.ScaleX = _userScale;
        _scale.ScaleY = _userScale;
        _translate.X = pivotX - imgX * _userScale;
        _translate.Y = pivotY - imgY * _userScale;
        ClampTranslate();
    }

    private void OnPressed(object? sender, PointerPressedEventArgs e)
    {
        if (IsFit || Source is null || ViewW <= 1) return;
        if (_imageW * _userScale <= ViewW && _imageH * _userScale <= ViewH) return;
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;

        _panning = true;
        _panStart = e.GetPosition(Host);
        _translateStartX = _translate.X;
        _translateStartY = _translate.Y;
        e.Pointer.Capture(this);
        Cursor = new Cursor(StandardCursorType.SizeAll);
        e.Handled = true;
    }

    private void OnMoved(object? sender, PointerEventArgs e)
    {
        if (!_panning) return;
        var pos = e.GetPosition(Host);
        _translate.X = _translateStartX + (pos.X - _panStart.X);
        _translate.Y = _translateStartY + (pos.Y - _panStart.Y);
        ClampTranslate();
        e.Handled = true;
    }

    private void OnReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (!_panning) return;
        EndPan();
        e.Pointer.Capture(null);
        e.Handled = true;
    }

    private void EndPan()
    {
        _panning = false;
        Cursor = Cursor.Default;
    }

    private void ClampTranslate()
    {
        if (Source is null || _imageW <= 0 || ViewW <= 1 || ViewH <= 1) return;
        var drawnW = _imageW * _userScale;
        var drawnH = _imageH * _userScale;

        _translate.X = drawnW <= ViewW
            ? (ViewW - drawnW) / 2.0
            : Math.Clamp(_translate.X, ViewW - drawnW, 0);

        _translate.Y = drawnH <= ViewH
            ? (ViewH - drawnH) / 2.0
            : Math.Clamp(_translate.Y, ViewH - drawnH, 0);
    }
}
