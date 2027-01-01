using System.Text.Json;
using OpenCvSharp;

namespace TokenDetection.Core;

public sealed record TemplateEntry(string Name, string Image);

public sealed class TemplateCatalog(string directory)
{
    public IReadOnlyList<TemplateEntry> Read()
    {
        using var stream = File.OpenRead(Path.Combine(directory, "catalog.json"));
        var entries = JsonSerializer.Deserialize<TemplateEntry[]>(stream)
            ?? throw new InvalidDataException("Пустой каталог.");
        if (entries.Length == 0)
            throw new InvalidDataException("Добавьте изображения токенов в каталог шаблонов.");
        if (entries.Any(entry => entry is null || string.IsNullOrWhiteSpace(entry.Name)
            || string.IsNullOrWhiteSpace(entry.Image) || entry.Image != Path.GetFileName(entry.Image)
            || entry.Image is "." or ".."))
            throw new InvalidDataException("Запись каталога должна содержать имя токена и имя файла.");
        return entries;
    }

    public Mat Load(TemplateEntry entry) => LoadImage(Path.Combine(directory, entry.Image));

    public static Mat LoadImage(string path)
    {
        var image = Cv2.ImDecode(File.ReadAllBytes(path), ImreadModes.Color);
        if (!image.Empty())
            return image;
        image.Dispose();
        throw new InvalidDataException($"Не удалось декодировать изображение {Path.GetFileName(path)}.");
    }
}
