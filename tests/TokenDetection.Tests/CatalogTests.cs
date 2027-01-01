using System.Text.Json;
using OpenCvSharp;
using TokenDetection.Core;
using Xunit;

namespace TokenDetection.Tests;

public sealed class CatalogTests : IDisposable
{
    private readonly string directory = Directory.CreateTempSubdirectory("token-catalog-").FullName;

    [Fact]
    public void ReadsProvenanceAndUsageTerms()
    {
        var entry = Entry("fixture", "fixture.png");
        WriteCatalog(entry);
        Assert.Equal(entry, Assert.Single(new TemplateCatalog(directory).Read()));
    }

    [Fact]
    public void RejectsDuplicateTokenIds()
    {
        WriteCatalog(Entry("fixture", "first.png"), Entry("fixture", "second.png"));
        Assert.Throws<InvalidDataException>(() => new TemplateCatalog(directory).Read());
    }

    [Theory]
    [InlineData("../outside.png")]
    [InlineData("other\\outside.png")]
    [InlineData("C:outside.png")]
    public void RejectsPathsOutsideCatalog(string image)
    {
        WriteCatalog(Entry("fixture", image));
        Assert.Throws<InvalidDataException>(() => new TemplateCatalog(directory).Read());
    }

    [Fact]
    public void RejectsMissingUsageTerms()
    {
        WriteCatalog(Entry("fixture", "fixture.png") with { UsageTerms = "" });
        Assert.Throws<InvalidDataException>(() => new TemplateCatalog(directory).Read());
    }

    [Fact]
    public void RejectsIdenticalPixelsInDifferentlyEncodedFiles()
    {
        using var image = new Mat(16, 16, MatType.CV_8UC3, Scalar.Black);
        Cv2.Circle(image, new Point(8, 8), 4, Scalar.White, -1);
        Assert.True(Cv2.ImWrite(Path.Combine(directory, "fixture.png"), image));
        Assert.True(Cv2.ImWrite(Path.Combine(directory, "fixture.bmp"), image));
        WriteCatalog(Entry("fixture", "fixture.png"), Entry("duplicate", "fixture.bmp"));
        var error = Assert.Throws<InvalidDataException>(() => new TokenDetector(new(directory), new()));
        Assert.Contains("fixture.bmp", error.Message);
    }

    private static TemplateEntry Entry(string id, string image) =>
        new(id, "Fixture", image, "test", "Generated in test", "Test fixture");

    private void WriteCatalog(params TemplateEntry[] entries) =>
        File.WriteAllText(Path.Combine(directory, "catalog.json"), JsonSerializer.Serialize(entries));

    public void Dispose() => Directory.Delete(directory, recursive: true);
}
