using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using OpenCvSharp;

namespace TokenDetection.Core;

public sealed record TemplateEntry(string Id, string Name, string Image, string Category,
    string Source, string UsageTerms);

public sealed partial class TemplateCatalog(string directory)
{
    public IReadOnlyList<TemplateEntry> Read()
    {
        using var stream = File.OpenRead(Path.Combine(directory, "catalog.json"));
        var entries = JsonSerializer.Deserialize<TemplateEntry[]>(stream)
            ?? throw new InvalidDataException("Пустой каталог.");
        if (entries.Length == 0)
            throw new InvalidDataException("Добавьте изображения токенов в Assets/Tokens.");

        var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var entry in entries)
        {
            if (entry is null || string.IsNullOrWhiteSpace(entry.Id) || !TokenId().IsMatch(entry.Id)
                || string.IsNullOrWhiteSpace(entry.Name) || string.IsNullOrWhiteSpace(entry.Category)
                || string.IsNullOrWhiteSpace(entry.Source) || string.IsNullOrWhiteSpace(entry.UsageTerms)
                || string.IsNullOrWhiteSpace(entry.Image) || entry.Image.IndexOfAny(['/', '\\', ':']) >= 0
                || entry.Image != Path.GetFileName(entry.Image) || entry.Image is "." or "..")
                throw new InvalidDataException("Запись каталога должна содержать Id, Name, Image, Category, Source и UsageTerms. Image должен быть именем файла.");
            if (!ids.Add(entry.Id))
                throw new InvalidDataException($"Повторяющийся идентификатор токена {entry.Id}.");
        }
        return entries;
    }

    [GeneratedRegex(@"\A[a-z0-9]+(?:-[a-z0-9]+)*\z", RegexOptions.CultureInvariant)]
    private static partial Regex TokenId();

    public Mat Load(TemplateEntry entry) => LoadImage(Path.Combine(directory, entry.Image));

    internal static string PixelFingerprint(Mat image)
    {
        // Re-encoding the decoded pixels removes differences in source metadata and compression.
        if (!Cv2.ImEncode(".png", image, out var bytes))
            throw new InvalidDataException("Не удалось проверить пиксели шаблона.");
        return Convert.ToHexString(SHA256.HashData(bytes));
    }

    public static Mat LoadImage(string path)
    {
        var image = Cv2.ImDecode(File.ReadAllBytes(path), ImreadModes.Color);
        if (!image.Empty())
            return image;
        image.Dispose();
        throw new InvalidDataException($"Не удалось декодировать изображение {Path.GetFileName(path)}.");
    }
}
