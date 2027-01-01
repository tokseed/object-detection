using System.IO;
using System.Windows;
using Serilog;

namespace TokenDetection.App;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        var path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "TokenDetection", "logs", "analysis-.log");
        Log.Logger = new LoggerConfiguration().WriteTo.File(path, rollingInterval: RollingInterval.Day,
            rollOnFileSizeLimit: true, fileSizeLimitBytes: 5_000_000, retainedFileCountLimit: 10).CreateLogger();
        base.OnStartup(e);
    }

    protected override void OnExit(ExitEventArgs e)
    {
        Log.CloseAndFlush();
        base.OnExit(e);
    }
}
