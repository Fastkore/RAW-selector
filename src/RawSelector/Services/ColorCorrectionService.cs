using ImageMagick;
using RawSelector.Models;

namespace RawSelector.Services;

/// <summary>
/// Применяет простую коррекцию к уже декодированному изображению (Magick.NET).
/// Порядок: ББ → экспозиция → света/тени → контраст → насыщенность/вибрация → шумодав → резкость.
/// </summary>
public static class ColorCorrectionService
{
    public static void Apply(IMagickImage<byte> image, ColorCorrectionSettings? settings)
    {
        if (settings is null || settings.IsDefault)
        {
            return;
        }

        settings.Clamp();

        ApplyWhiteBalance(image, settings.Temperature, settings.Tint);
        ApplyExposure(image, settings.Exposure);
        ApplyHighlightsShadows(image, settings.Highlights, settings.Shadows);
        ApplyContrast(image, settings.Contrast);
        ApplySaturationVibrance(image, settings.Saturation, settings.Vibrance);
        ApplyDenoise(image, settings.Denoise);
        ApplySharpen(image, settings.Sharpen);
    }

    public static byte[] ApplyToJpeg(byte[] jpeg, ColorCorrectionSettings? settings, int quality = 90)
    {
        if (settings is null || settings.IsDefault)
        {
            return jpeg;
        }

        using var image = new MagickImage(jpeg);
        Apply(image, settings);
        image.Format = MagickFormat.Jpeg;
        image.Quality = (uint)Math.Clamp(quality, 60, 100);
        return image.ToByteArray();
    }

    private static void ApplyWhiteBalance(IMagickImage<byte> image, double temperature, double tint)
    {
        if (NearlyZero(temperature) && NearlyZero(tint))
        {
            return;
        }

        // temperature: −100 холоднее (больше синего), +100 теплее (больше красного)
        var warm = temperature / 100.0;
        var t = tint / 100.0;

        var r = 1.0 + 0.18 * warm - 0.06 * t;
        var g = 1.0 - 0.04 * warm + 0.14 * t;
        var b = 1.0 - 0.18 * warm - 0.06 * t;

        // Нормализуем, чтобы средняя яркость не прыгала.
        var mean = (r + g + b) / 3.0;
        if (mean > 0)
        {
            r /= mean;
            g /= mean;
            b /= mean;
        }

        var matrix = new MagickColorMatrix(3,
        [
            r, 0, 0,
            0, g, 0,
            0, 0, b
        ]);
        image.ColorMatrix(matrix);
    }

    private static void ApplyExposure(IMagickImage<byte> image, double exposureEv)
    {
        if (NearlyZero(exposureEv))
        {
            return;
        }

        var factor = Math.Pow(2.0, exposureEv);
        image.Evaluate(Channels.RGB, EvaluateOperator.Multiply, factor);
    }

    private static void ApplyHighlightsShadows(IMagickImage<byte> image, double highlights, double shadows)
    {
        if (NearlyZero(highlights) && NearlyZero(shadows))
        {
            return;
        }

        // Света: отрицательные значения приглушают яркие области (u^2).
        // Тени: положительные поднимают тёмные ( (1-u)^2 ).
        var h = highlights / 100.0;
        var s = shadows / 100.0;

        // Fx по яркости канала: u' = u + s*(1-u)^2 - h*u^2  (с лёгким масштабом)
        var expr = FormattableString.Invariant($"u+({s:0.####})*pow(1-u,2)-({h:0.####})*pow(u,2)");
        image.Fx(expr, Channels.RGB);
    }

    private static void ApplyContrast(IMagickImage<byte> image, double contrast)
    {
        if (NearlyZero(contrast))
        {
            return;
        }

        // Magick BrightnessContrast: contrast в процентах (−100…100).
        image.BrightnessContrast(new Percentage(0), new Percentage(contrast));
    }

    private static void ApplySaturationVibrance(IMagickImage<byte> image, double saturation, double vibrance)
    {
        if (NearlyZero(saturation) && NearlyZero(vibrance))
        {
            return;
        }

        // Насыщенность — прямое Modulate.
        // Вибрация — более мягкий сдвиг насыщенности (~55% от силы), без трогания яркости/тона.
        var satFactor = 100.0 + saturation + 0.55 * vibrance;
        satFactor = Math.Clamp(satFactor, 0, 250);
        image.Modulate(new Percentage(100), new Percentage(satFactor), new Percentage(100));
    }

    private static void ApplyDenoise(IMagickImage<byte> image, double denoise)
    {
        if (denoise <= 0.5)
        {
            return;
        }

        // Мягкое размытие: радиус растёт медленно, чтобы не «мылить» кадр.
        var sigma = 0.35 + denoise / 100.0 * 1.15;
        var radius = Math.Max(1.0, sigma * 1.6);
        image.GaussianBlur(radius, sigma);
    }

    private static void ApplySharpen(IMagickImage<byte> image, double sharpen)
    {
        if (sharpen <= 0.5)
        {
            return;
        }

        var amount = sharpen / 100.0 * 1.4;
        var radius = 0.8 + sharpen / 100.0 * 0.7;
        var sigma = 0.6 + sharpen / 100.0 * 0.5;
        var threshold = 0.02;
        image.UnsharpMask(radius, sigma, amount, threshold);
    }

    private static bool NearlyZero(double value) => Math.Abs(value) < 0.0001;
}
