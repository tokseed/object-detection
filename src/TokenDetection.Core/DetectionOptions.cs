using System.Text.Json;

namespace TokenDetection.Core;

public sealed record DetectionOptions
{
    public double Threshold { get; init; } = 0.88;
    public double Overlap { get; init; } = 0.30;
    public double[] Scales { get; init; } = [0.75, 0.9, 1, 1.15, 1.35, 1.6];
    public int MaxResults { get; init; } = 64;
    public int CaptureIntervalMs { get; init; } = 250;

    public static DetectionOptions Load(string path, out string? warning)
    {
        try
        {
            using var stream = File.OpenRead(path);
            var options = JsonSerializer.Deserialize<DetectionOptions>(stream)
                ?? throw new JsonException("Пустая конфигурация.");
            options.Validate();
            warning = null;
            return options;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or ArgumentException)
        {
            warning = $"Используются настройки по умолчанию. {ex.Message}";
            return new();
        }
    }

    public void Validate()
    {
        if (!(Threshold > 0 && Threshold <= 1) || !(Overlap > 0 && Overlap < 1)
            || Scales is null || Scales.Length is < 1 or > 24
            || Scales.Any(scale => !(scale >= 0.25 && scale <= 4))
            || MaxResults is < 1 or > 256 || CaptureIntervalMs is < 50 or > 10000)
            throw new ArgumentException("Параметры распознавания вне допустимого диапазона.");
    }
}
