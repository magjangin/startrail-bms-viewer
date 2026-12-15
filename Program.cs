using Avalonia;

namespace RhythmBmsViewer;

internal sealed class Program
{
    [STAThread]
    public static void Main(string[] args)
    {
        App.FixedGame = RhythmBmsViewer.Core.Models.GameKind.Startrail;
        BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
    }

    public static AppBuilder BuildAvaloniaApp()
        => AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .WithInterFont()
            .LogToTrace();
}
