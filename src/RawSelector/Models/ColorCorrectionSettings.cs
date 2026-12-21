namespace RawSelector.Models;

/// <summary>
/// Простая коррекция кадра (подмножество идей RawTherapee).
/// Все значения — относительные слайдеры; 0 = без изменений.
/// </summary>
public sealed class ColorCorrectionSettings
{
    /// <summary>Экспозиция, EV (−2…+2).</summary>
    public double Exposure { get; set; }

    /// <summary>Контраст (−100…+100).</summary>
    public double Contrast { get; set; }

    /// <summary>Света (−100…+100). Отрицательные — приглушить пересвет.</summary>
    public double Highlights { get; set; }

    /// <summary>Тени (−100…+100). Положительные — поднять тени.</summary>
    public double Shadows { get; set; }

    /// <summary>Температура (−100…+100). Холоднее → теплее.</summary>
    public double Temperature { get; set; }

    /// <summary>Оттенок (−100…+100). Зелень → пурпур.</summary>
    public double Tint { get; set; }

    /// <summary>Насыщенность (−100…+100).</summary>
    public double Saturation { get; set; }

    /// <summary>Вибрация (−100…+100). Мягче насыщенности.</summary>
    public double Vibrance { get; set; }

    /// <summary>Резкость (0…100).</summary>
    public double Sharpen { get; set; }

    /// <summary>Мягкий шумодав (0…100).</summary>
    public double Denoise { get; set; }

    public bool IsDefault =>
        NearlyZero(Exposure) &&
        NearlyZero(Contrast) &&
        NearlyZero(Highlights) &&
        NearlyZero(Shadows) &&
        NearlyZero(Temperature) &&
        NearlyZero(Tint) &&
        NearlyZero(Saturation) &&
        NearlyZero(Vibrance) &&
        NearlyZero(Sharpen) &&
        NearlyZero(Denoise);

    public ColorCorrectionSettings Clone() => new()
    {
        Exposure = Exposure,
        Contrast = Contrast,
        Highlights = Highlights,
        Shadows = Shadows,
        Temperature = Temperature,
        Tint = Tint,
        Saturation = Saturation,
        Vibrance = Vibrance,
        Sharpen = Sharpen,
        Denoise = Denoise
    };

    public void Reset()
    {
        Exposure = 0;
        Contrast = 0;
        Highlights = 0;
        Shadows = 0;
        Temperature = 0;
        Tint = 0;
        Saturation = 0;
        Vibrance = 0;
        Sharpen = 0;
        Denoise = 0;
    }

    public void CopyFrom(ColorCorrectionSettings other)
    {
        Exposure = other.Exposure;
        Contrast = other.Contrast;
        Highlights = other.Highlights;
        Shadows = other.Shadows;
        Temperature = other.Temperature;
        Tint = other.Tint;
        Saturation = other.Saturation;
        Vibrance = other.Vibrance;
        Sharpen = other.Sharpen;
        Denoise = other.Denoise;
    }

    public void Clamp()
    {
        Exposure = Math.Clamp(Exposure, -2, 2);
        Contrast = Math.Clamp(Contrast, -100, 100);
        Highlights = Math.Clamp(Highlights, -100, 100);
        Shadows = Math.Clamp(Shadows, -100, 100);
        Temperature = Math.Clamp(Temperature, -100, 100);
        Tint = Math.Clamp(Tint, -100, 100);
        Saturation = Math.Clamp(Saturation, -100, 100);
        Vibrance = Math.Clamp(Vibrance, -100, 100);
        Sharpen = Math.Clamp(Sharpen, 0, 100);
        Denoise = Math.Clamp(Denoise, 0, 100);
    }

    private static bool NearlyZero(double value) => Math.Abs(value) < 0.0001;
}
