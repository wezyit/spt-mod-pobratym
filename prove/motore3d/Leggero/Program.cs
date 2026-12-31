using Avalonia;
using Prova;
using Prova.Leggero;

internal static class Program
{
    [STAThread]
    private static void Main(string[] args)
    {
        if (Tray.Resta(args))
        {
            return;
        }

        Apri(args);
    }

    // Apart, so that the icon by the clock doesn't even load Avalonia
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static void Apri(string[] args)
    {
        Programma.Motore = banco => new MotoreLeggero(banco);
        Programma.Argomenti = args;
        MotoreLeggero.PassoFisso = Array.IndexOf(args, "--passo") is >= 0 and var i && i + 1 < args.Length ? int.Parse(args[i + 1]) / 1000f : null;
        if (Array.IndexOf(args, "--senza-finestra") is >= 0 and var s && s + 1 < args.Length)
        {
            SenzaFinestra.Prova(args[s + 1], args[Array.IndexOf(args, "--spt") + 1]);
            return;
        }

        AppDomain.CurrentDomain.UnhandledException += (_, e) => Programma.Annota(e.ExceptionObject);
        // Normally Direct3D 11 through ANGLE; --wgl uses the card's own OpenGL, --es tries on Linux the same language that ANGLE speaks
        AppBuilder.Configure<Programma>().UsePlatformDetect()
            .With(new Win32PlatformOptions { RenderingMode = args.Contains("--wgl") ? [Win32RenderingMode.Wgl] : [Win32RenderingMode.AngleEgl, Win32RenderingMode.Wgl, Win32RenderingMode.Software] })
            .With(new X11PlatformOptions { GlxRendererBlacklist = [], RenderingMode = args.Contains("--es") ? [X11RenderingMode.Egl] : [X11RenderingMode.Glx] })
            .WithInterFont().StartWithClassicDesktopLifetime(args);
    }
}
