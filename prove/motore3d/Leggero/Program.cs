using Avalonia;
using Prova;
using Prova.Leggero;

internal static class Program
{
    [STAThread]
    private static void Main(string[] args)
    {
        Programma.Motore = banco => new MotoreLeggero(banco);
        Programma.Argomenti = args;
        AppDomain.CurrentDomain.UnhandledException += (_, e) => Programma.Annota(e.ExceptionObject);
        // Normally Direct3D 11 through ANGLE; --wgl uses the card's own OpenGL, --es tries on Linux the same language that ANGLE speaks
        AppBuilder.Configure<Programma>().UsePlatformDetect()
            .With(new Win32PlatformOptions { RenderingMode = args.Contains("--wgl") ? [Win32RenderingMode.Wgl] : [Win32RenderingMode.AngleEgl, Win32RenderingMode.Wgl, Win32RenderingMode.Software] })
            .With(new X11PlatformOptions { GlxRendererBlacklist = [], RenderingMode = args.Contains("--es") ? [X11RenderingMode.Egl] : [X11RenderingMode.Glx] })
            .WithInterFont().StartWithClassicDesktopLifetime(args);
    }
}
