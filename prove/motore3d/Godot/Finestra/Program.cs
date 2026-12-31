using Avalonia;
using Prova;
using Prova.Godotto;

internal static class Program
{
    [STAThread]
    private static void Main(string[] args)
    {
        Programma.Motore = banco => new MotoreGodot(banco, args);
        Programma.Argomenti = args;
        AppDomain.CurrentDomain.UnhandledException += (_, e) => Programma.Annota(e.ExceptionObject);
        AppBuilder.Configure<Programma>().UsePlatformDetect().With(new Win32PlatformOptions { RenderingMode = args.Contains("--wgl") ? [Win32RenderingMode.Wgl] : [Win32RenderingMode.AngleEgl, Win32RenderingMode.Wgl, Win32RenderingMode.Software] })
            .With(new X11PlatformOptions { GlxRendererBlacklist = [] }).WithInterFont().StartWithClassicDesktopLifetime(args);
    }
}
