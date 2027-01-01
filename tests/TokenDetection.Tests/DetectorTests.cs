using OpenCvSharp;
using TokenDetection.Core;
using Xunit;

namespace TokenDetection.Tests;

public sealed class DetectorTests : IDisposable
{
    private readonly string directory = Directory.CreateTempSubdirectory("token-tests-").FullName;

    [Fact]
    public void MissingCatalogFails()
    {
        Assert.Throws<FileNotFoundException>(() => new TokenDetector(new(directory), new()));
    }

    [Fact]
    public void BrokenImageFails()
    {
        var path = Path.Combine(directory, "broken.png");
        File.WriteAllText(path, "invalid image");
        Assert.Throws<InvalidDataException>(() => TemplateCatalog.LoadImage(path));
    }

    [Fact]
    public void BrokenConfigurationFallsBack()
    {
        var path = Path.Combine(directory, "settings.json");
        File.WriteAllText(path, """{"Threshold":9}""");
        Assert.Equal(0.88, DetectionOptions.Load(path, out var warning).Threshold);
        Assert.NotNull(warning);
    }

    [Theory]
    [InlineData(320, 200, 1.0, 0)]
    [InlineData(640, 480, 1.5, 2)]
    [InlineData(1280, 720, 1.0, 2)]
    public void DetectsDistinctInstances(int width, int height, double scale, int count)
    {
        using var template = CreateTemplate();
        using var detector = CreateDetector();
        using var frame = new Mat(height, width, MatType.CV_8UC3, new Scalar(70, 38, 21));
        Cv2.Circle(frame, new Point(35, 40), 15, new Scalar(245, 100, 8), -1);
        using var scaled = new Mat();
        Cv2.Resize(template, scaled, new Size(0, 0), scale, scale);
        var expected = new List<Rect>();
        for (var index = 0; index < count; index++)
        {
            var box = new Rect(100 + index * 90, 85 + index * 25, scaled.Width, scaled.Height);
            using var target = new Mat(frame, box);
            scaled.ConvertTo(target, MatType.CV_8UC3, 0.8, 15);
            expected.Add(box);
        }
        var actual = detector.Analyze(frame);
        Assert.Equal(count, actual.Count);
        Assert.All(expected, box => Assert.Contains(actual, result =>
            result.Name == "Fixture" && TokenDetector.IntersectionOverUnion(box, result.Bounds) > 0.8));
    }

    [Fact]
    public void RejectsEmptyFrame()
    {
        using var detector = CreateDetector();
        using var empty = new Mat();
        Assert.Throws<ArgumentException>(() => detector.Analyze(empty));
    }

    private Mat CreateTemplate()
    {
        var image = new Mat(24, 24, MatType.CV_8UC3, new Scalar(20, 38, 64));
        Cv2.Circle(image, new Point(10, 10), 8, new Scalar(70, 210, 230), -1);
        Cv2.Line(image, new Point(3, 18), new Point(19, 6), new Scalar(170, 20, 75), 3);
        Cv2.ImWrite(Path.Combine(directory, "fixture.png"), image);
        return image;
    }

    private TokenDetector CreateDetector()
    {
        using var template = CreateTemplate();
        File.WriteAllText(Path.Combine(directory, "catalog.json"), """[{"Id":"fixture","Name":"Fixture","Image":"fixture.png","Category":"test","Source":"Generated in test","UsageTerms":"Test fixture"}]""");
        return new TokenDetector(new(directory), new DetectionOptions { Scales = [1, 1.5] });
    }

    public void Dispose() => Directory.Delete(directory, recursive: true);
}
