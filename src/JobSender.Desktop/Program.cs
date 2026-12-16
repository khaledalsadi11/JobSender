using Avalonia;
using JobSenderApp = JobSender.App.App;

namespace JobSender.Desktop;

internal static class Program
{
    [STAThread]
    public static void Main(string[] args) => BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);

    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<JobSenderApp>()
            .UsePlatformDetect()
            .WithInterFont()
            .LogToTrace();
}
