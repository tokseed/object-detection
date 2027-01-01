using OpenCvSharp;

namespace TokenDetection.Core;

public sealed record Detection(string Name, Rect Bounds, double Confidence);

public sealed class TokenDetector : IDisposable
{
    private readonly List<(string Name, Mat Image)> templates = [];
    private readonly DetectionOptions options;
    private bool disposed;

    public int TemplateCount => templates.Count;

    public TokenDetector(TemplateCatalog catalog, DetectionOptions options)
    {
        options.Validate();
        this.options = options with { Scales = options.Scales.Distinct().ToArray() };
        try
        {
            var fingerprints = new HashSet<string>(StringComparer.Ordinal);
            foreach (var entry in catalog.Read())
            {
                using var original = catalog.Load(entry);
                if (!fingerprints.Add(TemplateCatalog.PixelFingerprint(original)))
                    throw new InvalidDataException($"Повторяющееся изображение шаблона {entry.Image}.");
                foreach (var scale in this.options.Scales)
                {
                    var width = (int)Math.Round(original.Width * scale);
                    var height = (int)Math.Round(original.Height * scale);
                    if (width < 4 || height < 4)
                        continue;
                    using var resized = new Mat();
                    Cv2.Resize(original, resized, new Size(width, height), interpolation:
                        scale < 1 ? InterpolationFlags.Area : InterpolationFlags.Linear);
                    Cv2.MeanStdDev(resized, out _, out var deviation);
                    if (deviation.Val0 + deviation.Val1 + deviation.Val2 < 2)
                        continue;
                    templates.Add((entry.Name, resized.Clone()));
                }
            }

            if (templates.Count == 0)
                throw new InvalidDataException("В каталоге отсутствуют пригодные шаблоны.");
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    public IReadOnlyList<Detection> Analyze(Mat frame, CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        if (frame.Empty() || frame.Type() != MatType.CV_8UC3)
            throw new ArgumentException("Ожидается непустой кадр BGR24.", nameof(frame));

        var candidates = new List<Detection>();
        using var scores = new Mat();
        foreach (var (name, image) in templates)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (image.Width > frame.Width || image.Height > frame.Height)
                continue;
            Cv2.MatchTemplate(frame, image, scores, TemplateMatchModes.CCoeffNormed);
            for (var index = 0; index < options.MaxResults; index++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                Cv2.MinMaxLoc(scores, out _, out var score, out _, out var point);
                if (!double.IsFinite(score) || score < options.Threshold)
                    break;
                candidates.Add(new(name, new(point.X, point.Y, image.Width, image.Height), score));

                var radiusX = Math.Max(1, image.Width / 4);
                var radiusY = Math.Max(1, image.Height / 4);
                Cv2.Rectangle(scores, new Point(Math.Max(0, point.X - radiusX), Math.Max(0, point.Y - radiusY)),
                    new Point(Math.Min(scores.Width - 1, point.X + radiusX), Math.Min(scores.Height - 1, point.Y + radiusY)),
                    Scalar.All(-1), -1);
            }
        }

        var results = new List<Detection>();
        foreach (var candidate in candidates.OrderByDescending(candidate => candidate.Confidence))
        {
            if (results.Any(result => IntersectionOverUnion(result.Bounds, candidate.Bounds) >= options.Overlap))
                continue;
            results.Add(candidate);
            if (results.Count == options.MaxResults)
                break;
        }
        return results;
    }

    public static double IntersectionOverUnion(Rect first, Rect second)
    {
        var intersection = first & second;
        var area = (double)intersection.Width * intersection.Height;
        var union = (double)first.Width * first.Height + (double)second.Width * second.Height - area;
        return union > 0 ? area / union : 0;
    }

    public void Dispose()
    {
        if (disposed)
            return;
        disposed = true;
        foreach (var template in templates)
            template.Image.Dispose();
        templates.Clear();
    }
}
