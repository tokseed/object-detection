using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Win32;
using OpenCvSharp;
using Serilog;
using TokenDetection.Core;

namespace TokenDetection.App;

public partial class MainViewModel(System.Windows.Window owner) : ObservableObject
{
    [ObservableProperty] private string? screenshot;
    [ObservableProperty] private bool liveCapture;
    [ObservableProperty] private string status = "Готово";
    [ObservableProperty] private string? error;
    [ObservableProperty] private string? diagnostics;
    [ObservableProperty] private ImageSource? preview;
    [ObservableProperty] private IReadOnlyList<Detection> detections = [];

    [RelayCommand]
    private void SelectScreenshot()
    {
        var dialog = new OpenFileDialog { Filter = "Изображения|*.png;*.jpg;*.jpeg;*.bmp" };
        if (dialog.ShowDialog(owner) == true)
        {
            Screenshot = dialog.FileName;
            LiveCapture = false;
        }
    }

    [RelayCommand(IncludeCancelCommand = true)]
    private async Task AnalyzeAsync(CancellationToken token)
    {
        Error = null;
        Preview = null;
        Detections = [];
        Diagnostics = null;
        Status = "Загрузка шаблонов";
        var capture = LiveCapture;
        var path = Screenshot;
        Log.Information("Analysis started. Live capture {LiveCapture}", capture);
        try
        {
            var directory = AppContext.BaseDirectory;
            var options = DetectionOptions.Load(Path.Combine(directory, "recognition.json"), out var warning);
            Error = warning;
            if (warning is not null)
                Log.Warning("Configuration fallback {Reason}", warning);
            using var detector = await Task.Run(() => new TokenDetector(
                new TemplateCatalog(Path.Combine(directory, "Assets", "Tokens")), options), token);
            Log.Information("Loaded {TemplateCount} scaled templates", detector.TemplateCount);
            Status = capture ? "Выберите окно в системном диалоге" : "Обработка снимка";
            if (capture)
                await WindowCapture.RunAsync(owner, options.CaptureIntervalMs,
                    frame => AnalyzeFrameAsync(detector, frame, token), token);
            else
            {
                if (path is null)
                    throw new InvalidOperationException("Выберите локальный снимок.");
                await Task.Run(async () =>
                {
                    using var frame = TemplateCatalog.LoadImage(path);
                    await AnalyzeFrameAsync(detector, frame, token);
                }, token);
                Status = "Анализ завершён";
            }
        }
        catch (OperationCanceledException ex)
        {
            Status = token.IsCancellationRequested ? "Остановлено" : ex.Message;
        }
        catch (Exception ex)
        {
            Error = ex.Message;
            Status = "Анализ остановлен из-за ошибки";
            Log.Error(ex, "Analysis failed");
        }
        finally
        {
            Log.Information("Analysis stopped. Status {Status}", Status);
        }
    }

    private async Task AnalyzeFrameAsync(TokenDetector detector, Mat frame, CancellationToken token)
    {
        using var process = Process.GetCurrentProcess();
        var cpuBefore = process.TotalProcessorTime;
        var timer = Stopwatch.StartNew();
        var results = detector.Analyze(frame, token);
        timer.Stop();
        process.Refresh();
        var cpu = 100 * (process.TotalProcessorTime - cpuBefore).TotalMilliseconds /
            Math.Max(0.001, timer.Elapsed.TotalMilliseconds * Environment.ProcessorCount);
        var metrics = $"{frame.Width} × {frame.Height} px   ·   {timer.Elapsed.TotalMilliseconds:F1} мс   ·   " +
            $"CPU {Math.Clamp(cpu, 0, 100):F1}%   ·   RAM {process.WorkingSet64 / 1048576.0:F1} МиБ";

        var stride = checked(frame.Width * 3);
        var pixels = new byte[checked(stride * frame.Height)];
        for (var y = 0; y < frame.Height; y++)
            Marshal.Copy(frame.Ptr(y), pixels, y * stride, stride);
        var bitmap = BitmapSource.Create(frame.Width, frame.Height, 96, 96, PixelFormats.Bgr24, null, pixels, stride);
        bitmap.Freeze();

        var drawing = new DrawingGroup();
        using (var context = drawing.Open())
        {
            context.DrawImage(bitmap, new System.Windows.Rect(0, 0, frame.Width, frame.Height));
            var pen = new Pen(Brushes.Gold, 2);
            foreach (var result in results)
            {
                var box = result.Bounds;
                context.DrawRectangle(null, pen, new System.Windows.Rect(box.X, box.Y, box.Width, box.Height));
            }
        }

        var image = new DrawingImage(drawing);
        image.Freeze();
        await owner.Dispatcher.InvokeAsync(() =>
        {
            Preview = image;
            Detections = results;
            Diagnostics = metrics;
            Status = results.Count == 0 ? "Известные токены не обнаружены" : $"Обнаружено токенов: {results.Count}";
        }, System.Windows.Threading.DispatcherPriority.Background, token);
    }
}
