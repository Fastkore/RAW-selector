namespace RawSelector.Services;

/// <summary>
/// Перцептивная оценка резкости: повторное размытие (Crete), карта фокуса по плиткам
/// и раздельная проверка горизонтали/вертикали для смаза движения.
/// </summary>
public static class SharpnessEstimator
{
    public const int TileSize = 32;
    private const int ReblurRadius = 2;
    private const double MinTexture = 0.008;
    private const int MinUsableTiles = 2;
    private const double MinUsableFraction = 0.01;
    private const double EnergyReference = 0.022;

    public static SharpnessEstimate Estimate(ReadOnlySpan<float> luma, int width, int height)
    {
        if (width < 16 || height < 16 || luma.Length < width * height)
        {
            return SharpnessEstimate.Unreliable;
        }

        const double noise = 0;
        var blurH = BoxBlur(luma, width, height, ReblurRadius, horizontal: true);
        var blurV = BoxBlur(luma, width, height, ReblurRadius, horizontal: false);

        var tilesX = Math.Max(1, (width + TileSize - 1) / TileSize);
        var tilesY = Math.Max(1, (height + TileSize - 1) / TileSize);
        var scores = new List<double>(tilesX * tilesY);
        var details = new List<double>(tilesX * tilesY);
        var totalTiles = 0;

        for (var tileY = 0; tileY < tilesY; tileY++)
        {
            var y0 = tileY * TileSize;
            var y1 = Math.Min(height, y0 + TileSize);
            for (var tileX = 0; tileX < tilesX; tileX++)
            {
                var x0 = tileX * TileSize;
                var x1 = Math.Min(width, x0 + TileSize);
                totalTiles++;
                if (!TryTileSharpness(luma, blurH, blurV, width, height, x0, y0, x1, y1, noise, out var score))
                {
                    continue;
                }

                scores.Add(score);
                details.Add(TileLaplacianRms(luma, width, height, x0, y0, x1, y1, noise));
            }
        }

        var coverage = totalTiles == 0 ? 0 : (double)scores.Count / totalTiles;
        if (scores.Count < MinUsableTiles || scores.Count < MinUsableFraction * totalTiles)
        {
            return new SharpnessEstimate(0, 0, coverage, false, 0);
        }

        scores.Sort();
        var mean = scores.Average();
        var peak = PercentileSorted(scores, 0.90);
        details.Sort();
        var fine = details.Count == 0 ? 0 : PercentileSorted(details, 0.75);
        var noiseSigma = EstimateNoiseSigma(luma, width, height);
        if (noiseSigma >= 0.008 && fine < 0.15 && peak < 0.60)
        {
            return new SharpnessEstimate(0, 0, coverage, false, 0);
        }

        return new SharpnessEstimate(mean, peak, coverage, true, fine);
    }

    public static double EstimateNoiseSigma(ReadOnlySpan<float> luma, int width, int height)
    {
        if (width < 8 || height < 8 || luma.Length < width * height)
        {
            return 0;
        }

        var residuals = new List<double>();
        for (var y = 3; y < height - 3; y++)
        {
            var row = y * width;
            for (var x = 3; x < width - 3; x++)
            {
                var i = row + x;
                var lum = luma[i];
                if (lum is < 0.05f or > 0.95f)
                {
                    continue;
                }

                var min = lum;
                var max = lum;
                double sum = 0;
                for (var yy = y - 3; yy <= y + 3; yy++)
                {
                    var r = yy * width;
                    for (var xx = x - 3; xx <= x + 3; xx++)
                    {
                        var v = luma[r + xx];
                        sum += v;
                        if (v < min) min = v;
                        if (v > max) max = v;
                    }
                }

                if (max - min > 0.045f)
                {
                    continue;
                }

                residuals.Add(Math.Abs(lum - (sum / 49.0)));
            }
        }

        if (residuals.Count < 64)
        {
            return 0;
        }

        residuals.Sort();
        return 1.4826 * PercentileSorted(residuals, 0.50);
    }

    public static double ToScore(SharpnessEstimate estimate)
    {
        if (!estimate.Reliable)
        {
            return 0;
        }

        var blended = (0.70 * estimate.Peak) + (0.30 * estimate.Mean);
        var score = blended * 100.0;
        // Мелкие детали отличают смаз от кадра, где Crete ещё видит контрастные края.
        // Порог откалиброван по реальным RW2 на стороне анализа 1280.
        var detailGate = Math.Clamp(estimate.FineDetail / 0.14, 0.22, 1.0);
        score *= detailGate;
        return Math.Clamp(score, 0, 100);
    }

    public static double RankValue(SharpnessEstimate estimate) =>
        estimate.Reliable ? estimate.FineDetail * (0.20 + (0.80 * estimate.Peak)) : 0;

    private static bool TryTileSharpness(
        ReadOnlySpan<float> luma,
        float[] blurH,
        float[] blurV,
        int width,
        int height,
        int x0,
        int y0,
        int x1,
        int y1,
        double noise,
        out double score)
    {
        score = 0;
        var xStart = Math.Max(1, x0);
        var yStart = Math.Max(1, y0);
        var xEnd = Math.Min(width, x1);
        var yEnd = Math.Min(height, y1);
        if (xEnd - xStart < 4 || yEnd - yStart < 4)
        {
            return false;
        }

        double sumHor = 0;
        double sumVer = 0;
        double lostHor = 0;
        double lostVer = 0;
        var countHor = 0;
        var countVer = 0;
        var floor = (float)(1.5 * noise);

        for (var y = yStart; y < yEnd; y++)
        {
            var row = y * width;
            for (var x = xStart; x < xEnd; x++)
            {
                var i = row + x;
                if (x > 0)
                {
                    var d = Math.Max(0f, Math.Abs(luma[i] - luma[i - 1]) - floor);
                    var b = Math.Max(0f, Math.Abs(blurH[i] - blurH[i - 1]) - floor);
                    sumHor += d;
                    lostHor += Math.Max(0f, d - b);
                    countHor++;
                }

                if (y > 0)
                {
                    var d = Math.Max(0f, Math.Abs(luma[i] - luma[i - width]) - floor);
                    var b = Math.Max(0f, Math.Abs(blurV[i] - blurV[i - width]) - floor);
                    sumVer += d;
                    lostVer += Math.Max(0f, d - b);
                    countVer++;
                }
            }
        }

        if (countHor == 0 || countVer == 0)
        {
            return false;
        }

        var energyHor = sumHor / countHor;
        var energyVer = sumVer / countVer;
        var texture = (energyHor + energyVer) * 0.5;
        if (texture < MinTexture)
        {
            return false;
        }

        var sharpHor = sumHor <= 1e-9 ? 0 : lostHor / sumHor;
        var sharpVer = sumVer <= 1e-9 ? 0 : lostVer / sumVer;
        var hasHor = energyHor >= MinTexture;
        var hasVer = energyVer >= MinTexture;
        var stronger = Math.Max(energyHor, energyVer);
        var weaker = Math.Min(energyHor, energyVer);
        var anisotropic = hasHor && hasVer && weaker / stronger < 0.42;
        double crete;
        if (anisotropic)
        {
            // Смаз движения бьёт одно направление: берём более слабую ось.
            crete = Math.Min(sharpHor, sharpVer);
        }
        else if (hasHor && hasVer)
        {
            crete = (sharpHor + sharpVer) * 0.5;
        }
        else
        {
            crete = Math.Max(sharpHor, sharpVer);
        }

        var energyGate = Math.Clamp(texture / EnergyReference, 0, 1);
        score = crete * energyGate;
        return true;
    }

    private static float[] BoxBlur(ReadOnlySpan<float> luma, int width, int height, int radius, bool horizontal)
    {
        var output = new float[width * height];
        var window = (radius * 2) + 1;
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                double sum = 0;
                for (var k = -radius; k <= radius; k++)
                {
                    var xx = horizontal ? Math.Clamp(x + k, 0, width - 1) : x;
                    var yy = horizontal ? y : Math.Clamp(y + k, 0, height - 1);
                    sum += luma[(yy * width) + xx];
                }

                output[(y * width) + x] = (float)(sum / window);
            }
        }

        return output;
    }

    private static bool TryTileStd(
        ReadOnlySpan<float> luma,
        int width,
        int x0,
        int y0,
        int x1,
        int y1,
        out double mean,
        out double std)
    {
        mean = 0;
        std = 0;
        double sum = 0;
        double sumSq = 0;
        var n = 0;
        for (var y = y0; y < y1; y++)
        {
            var row = y * width;
            for (var x = x0; x < x1; x++)
            {
                var v = luma[row + x];
                sum += v;
                sumSq += v * v;
                n++;
            }
        }

        if (n < 16)
        {
            return false;
        }

        mean = sum / n;
        std = Math.Sqrt(Math.Max(0, (sumSq / n) - (mean * mean)));
        return true;
    }

    private static double TileLaplacianRms(
        ReadOnlySpan<float> luma,
        int width,
        int height,
        int x0,
        int y0,
        int x1,
        int y1,
        double noise)
    {
        double sumSq = 0;
        var count = 0;
        var floor = 4.0 * noise;
        var xStart = Math.Max(1, x0);
        var yStart = Math.Max(1, y0);
        var xEnd = Math.Min(width - 1, x1);
        var yEnd = Math.Min(height - 1, y1);
        for (var y = yStart; y < yEnd; y++)
        {
            var row = y * width;
            for (var x = xStart; x < xEnd; x++)
            {
                var i = row + x;
                var lap = luma[i - width] + luma[i + width] + luma[i - 1] + luma[i + 1] - (4f * luma[i]);
                var mag = Math.Max(0, Math.Abs(lap) - floor);
                sumSq += mag * mag;
                count++;
            }
        }

        return count == 0 ? 0 : Math.Sqrt(sumSq / count);
    }

    private static double PercentileSorted(List<double> sorted, double percentile)
    {
        if (sorted.Count == 0)
        {
            return 0;
        }

        if (sorted.Count == 1)
        {
            return sorted[0];
        }

        var index = Math.Clamp(percentile, 0, 1) * (sorted.Count - 1);
        var lo = (int)Math.Floor(index);
        var hi = (int)Math.Ceiling(index);
        if (lo == hi)
        {
            return sorted[lo];
        }

        var t = index - lo;
        return sorted[lo] + ((sorted[hi] - sorted[lo]) * t);
    }
}

public readonly record struct SharpnessEstimate(
    double Mean,
    double Peak,
    double Coverage,
    bool Reliable,
    double FineDetail)
{
    public static SharpnessEstimate Unreliable { get; } = new(0, 0, 0, false, 0);
}
