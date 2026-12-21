namespace RawSelector.Models;

public sealed class RgbHistogram
{
    public RgbHistogram(double[] red, double[] green, double[] blue)
    {
        Red = red;
        Green = green;
        Blue = blue;
    }

    public double[] Red { get; }

    public double[] Green { get; }

    public double[] Blue { get; }
}
