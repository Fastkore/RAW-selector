using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using RawSelector.Models;

namespace RawSelector.Controls;

public class RgbHistogramView : Control
{
    public static readonly StyledProperty<RgbHistogram?> HistogramProperty =
        AvaloniaProperty.Register<RgbHistogramView, RgbHistogram?>(nameof(Histogram));

    private static readonly IBrush Fill = new SolidColorBrush(Color.Parse("#0A0C0D"));
    private static readonly IPen BorderPen = new Pen(new SolidColorBrush(Color.Parse("#414447")), 1);
    private static readonly IBrush Red = new SolidColorBrush(Color.FromArgb(150, 244, 129, 129));
    private static readonly IBrush Green = new SolidColorBrush(Color.FromArgb(150, 160, 245, 195));
    private static readonly IBrush Blue = new SolidColorBrush(Color.FromArgb(150, 120, 176, 245));

    static RgbHistogramView()
    {
        AffectsRender<RgbHistogramView>(HistogramProperty);
    }

    public RgbHistogram? Histogram
    {
        get => GetValue(HistogramProperty);
        set => SetValue(HistogramProperty, value);
    }

    public override void Render(DrawingContext context)
    {
        var bounds = new Rect(Bounds.Size);
        context.FillRectangle(Fill, bounds);
        context.DrawRectangle(null, BorderPen, bounds.Deflate(0.5));

        var histogram = Histogram;
        if (histogram is null)
        {
            return;
        }

        var area = bounds.Deflate(6);
        if (area.Width < 4 || area.Height < 4)
        {
            return;
        }

        var max = Peak(histogram.Red, histogram.Green, histogram.Blue);
        Draw(context, histogram.Red, Red, area, max);
        Draw(context, histogram.Green, Green, area, max);
        Draw(context, histogram.Blue, Blue, area, max);
    }

    private static double Peak(params double[][] channels)
    {
        var max = 0.0;
        foreach (var channel in channels)
        {
            foreach (var value in channel)
            {
                if (value > max)
                {
                    max = value;
                }
            }
        }

        return max <= 0 ? 1 : max;
    }

    private static void Draw(DrawingContext context, double[] bins, IBrush brush, Rect area, double max)
    {
        if (bins.Length == 0)
        {
            return;
        }

        var geometry = new StreamGeometry();
        using (var g = geometry.Open())
        {
            var step = area.Width / Math.Max(1, bins.Length - 1);
            g.BeginFigure(new Point(area.Left, area.Bottom), true);
            for (var i = 0; i < bins.Length; i++)
            {
                var x = area.Left + (i * step);
                var y = area.Bottom - (area.Height * (bins[i] / max));
                g.LineTo(new Point(x, y));
            }

            g.LineTo(new Point(area.Right, area.Bottom));
            g.EndFigure(true);
        }

        context.DrawGeometry(brush, null, geometry);
    }
}
