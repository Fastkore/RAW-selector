using ImageMagick;
using OpenCvSharp;
using OpenCvSharp.Dnn;
using RawSelector.Models;

namespace RawSelector.Services;

/// <summary>
/// Поиск лиц YuNet по уже уменьшенному кадру анализа.
/// Нужен только факт «есть лицо / нет лица», рамки на фото не рисуем.
/// </summary>
public static class FaceDetector
{
    public const string ModelFileName = "face_detection_yunet_2023mar.onnx";
    private const float ScoreThreshold = 0.72f;
    private const float NmsThreshold = 0.3f;
    private const int TopK = 50;
    private const int MinFaceSide = 14;
    private const int MaxEdge = 640;

    private static readonly object Gate = new();
    private static FaceDetectorYN? _detector;
    private static Size _detectorSize;
    private static bool _unavailable;

    public static void Apply(PhotoQualityMetrics metrics, MagickImage image)
    {
        if (!TryCount(image, out var count))
        {
            metrics.FacesAnalyzed = false;
            metrics.FaceCount = 0;
            return;
        }

        metrics.FacesAnalyzed = true;
        metrics.FaceCount = count;
    }

    public static bool TryCount(MagickImage image, out int count)
    {
        count = 0;
        if (image.Width < 32 || image.Height < 32)
        {
            return false;
        }

        lock (Gate)
        {
            try
            {
                using var prepared = Prepare(image);
                using var bgr = ToBgr(prepared);
                if (!EnsureDetector(bgr.Size()))
                {
                    return false;
                }

                using var faces = new Mat();
                _detector!.Detect(bgr, faces);
                if (faces.Empty())
                {
                    return true;
                }

                var rows = faces.Rows;
                for (var row = 0; row < rows; row++)
                {
                    var width = faces.At<float>(row, 2);
                    var height = faces.At<float>(row, 3);
                    var score = faces.Cols > 14 ? faces.At<float>(row, 14) : 1f;
                    if (score >= ScoreThreshold && width >= MinFaceSide && height >= MinFaceSide)
                    {
                        count++;
                    }
                }

                return true;
            }
            catch
            {
                return false;
            }
        }
    }

    private static bool EnsureDetector(Size size)
    {
        if (_unavailable)
        {
            return false;
        }

        if (_detector is not null && _detectorSize.Width == size.Width && _detectorSize.Height == size.Height)
        {
            return true;
        }

        var model = ResolveModelPath();
        if (model is null)
        {
            _unavailable = true;
            return false;
        }

        try
        {
            _detector?.Dispose();
            _detector = FaceDetectorYN.Create(
                model,
                string.Empty,
                size,
                ScoreThreshold,
                NmsThreshold,
                TopK,
                Backend.OPENCV,
                Target.CPU);
            _detectorSize = size;
            return _detector is not null;
        }
        catch
        {
            _detector = null;
            _unavailable = true;
            return false;
        }
    }

    private static string? ResolveModelPath()
    {
        var candidates = new[]
        {
            Path.Combine(AppContext.BaseDirectory, "Models", ModelFileName),
            Path.Combine(AppContext.BaseDirectory, "Assets", "Models", ModelFileName)
        };

        return candidates.FirstOrDefault(File.Exists);
    }

    private static MagickImage Prepare(MagickImage image)
    {
        var clone = (MagickImage)image.Clone();
        if (clone.Width > MaxEdge || clone.Height > MaxEdge)
        {
            clone.FilterType = FilterType.Lanczos;
            clone.Resize(new MagickGeometry((uint)MaxEdge, (uint)MaxEdge)
            {
                Greater = true,
                Less = false
            });
        }

        return clone;
    }

    private static Mat ToBgr(MagickImage image)
    {
        image.ColorSpace = ColorSpace.sRGB;
        image.Alpha(AlphaOption.Remove);
        var bytes = image.ToByteArray(MagickFormat.Bmp);
        return Cv2.ImDecode(bytes, ImreadModes.Color);
    }
}
