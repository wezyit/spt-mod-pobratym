using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Prova;

/// <summary>The icon by the clock, in a process with no window and no graphics: Windows' own calls and nothing else.</summary>
public static unsafe partial class Tray
{
    public const string Parola = "--tray";
    private const int Avviso = 0x8001;
    private static string[] _argomenti = [];
    private static nint _finestra;
    private static Icona _icona;

    /// <summary>True when this process was only the icon: the caller has nothing left to do.</summary>
    public static bool Resta(string[] args)
    {
        if (args is not [Parola, var chiusa, .. var altri])
        {
            return false;
        }

        _argomenti = altri;
        new Thread(() => Misura(chiusa)) { IsBackground = true }.Start();
        if (OperatingSystem.IsWindows())
        {
            Aspetta();
        }
        else
        {
            Thread.Sleep(6000);
        }

        return true;
    }

    private static void Misura(string chiusa)
    {
        Thread.Sleep(3000);
        GC.Collect(2, GCCollectionMode.Aggressive, true, true);
        using var m = new Misure();
        var l = m.Leggi();
        var testo = $"Nel tray, {DateTime.Now:yyyy-MM-dd HH:mm}\n  con la finestra: memoria {chiusa}\n  nel tray: memoria {Misure.Lettura.Mb(l.Privata)} (in uso {Misure.Lettura.Mb(l.Memoria)}), memoria video {Misure.Lettura.Mb(l.Video)}, altri processi della prova: {Altri()}\n\n";
        Console.WriteLine(testo);
        try
        {
            File.AppendAllText(Path.Combine(AppContext.BaseDirectory, "..", "misure.txt"), testo);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
        }
    }

    private static int Altri() => Process.GetProcessesByName(Path.GetFileNameWithoutExtension(Environment.ProcessPath)).Length - 1;

    private static void Aspetta()
    {
        fixed (char* nome = "ProvaTray")
        {
            var classe = new Classe { Lunga = sizeof(Classe), Chi = &Ricevi, Modulo = GetModuleHandleW(0), Nome = nome };
            RegisterClassExW(in classe);
            _finestra = CreateWindowExW(0, nome, nome, 0, 0, 0, 0, 0, 0, 0, classe.Modulo, 0);
        }

        _icona = new() { Lunga = sizeof(Icona), Finestra = _finestra, Numero = 1, Cosa = 1 | 2 | 4, Avviso = Avviso, Disegno = LoadIconW(0, 32512) };
        fixed (char* testo = _icona.Testo)
        {
            "Prova 3D: clic per riaprire".CopyTo(new Span<char>(testo, 128));
        }

        if (Shell_NotifyIconW(0, in _icona) == 0)
        {
            // No icon means no way back in: better the window
            Programma.Annota($"Icona vicino all'orologio non riuscita, {sizeof(Icona)} byte");
            Riapri();
            return;
        }

        while (GetMessageW(out var m, 0, 0, 0) > 0)
        {
            TranslateMessage(in m);
            DispatchMessageW(in m);
        }

        Shell_NotifyIconW(2, in _icona);
        // Nothing to save, and it must be gone for sure: under Wine a normal exit stayed hanging
        Process.GetCurrentProcess().Kill();
    }

    private static void Riapri()
    {
        using var _ = Process.Start(new ProcessStartInfo(Environment.ProcessPath!, _argomenti) { UseShellExecute = false });
    }

    [UnmanagedCallersOnly]
    private static nint Ricevi(nint finestra, uint cosa, nint w, nint l)
    {
        if (cosa == Avviso && (int)l is 0x202 or 0x205)
        {
            var scelta = 1;
            if ((int)l == 0x205)
            {
                var menu = CreatePopupMenu();
                AppendMenuW(menu, 0, 1, "Apri");
                AppendMenuW(menu, 0, 2, "Esci");
                GetCursorPos(out var dove);
                SetForegroundWindow(finestra);
                scelta = TrackPopupMenu(menu, 0x100, dove.X, dove.Y, 0, finestra, 0);
                DestroyMenu(menu);
            }

            if (scelta == 1)
            {
                Riapri();
            }

            if (scelta != 0)
            {
                PostQuitMessage(0);
            }

            return 0;
        }

        return DefWindowProcW(finestra, cosa, w, l);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Classe
    {
        public int Lunga, Stile;
        public delegate* unmanaged<nint, uint, nint, nint, nint> Chi;
        public int Extra, ExtraFinestra;
        public nint Modulo, Disegno, Freccia, Fondo;
        public char* Menu, Nome;
        public nint Piccolo;
    }

    // NOTIFYICONDATAW
    [StructLayout(LayoutKind.Sequential)]
    private struct Icona
    {
        public int Lunga;
        public nint Finestra;
        public int Numero, Cosa, Avviso;
        public nint Disegno;
        public fixed char Testo[128];
        public int Stato, Maschera;
        public fixed char Fumetto[256];
        public int Versione;
        public fixed char Titolo[64];
        public int Segni;
        public Guid Codice;
        public nint Grande;
    }

    private struct Punto
    {
        public int X, Y;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Messaggio
    {
        public nint Finestra;
        public uint Cosa;
        public nint W, L;
        public uint Quando;
        public Punto Dove;
    }

    [LibraryImport("kernel32")] private static partial nint GetModuleHandleW(nint nome);
    [LibraryImport("user32")] private static partial ushort RegisterClassExW(in Classe c);
    [LibraryImport("user32")] private static partial nint CreateWindowExW(int ex, char* classe, char* nome, int stile, int x, int y, int w, int h, nint sopra, nint menu, nint modulo, nint dato);
    [LibraryImport("user32")] private static partial nint DefWindowProcW(nint f, uint m, nint w, nint l);
    [LibraryImport("user32")] private static partial int GetMessageW(out Messaggio m, nint f, uint da, uint a);
    [LibraryImport("user32")] private static partial int TranslateMessage(in Messaggio m);
    [LibraryImport("user32")] private static partial nint DispatchMessageW(in Messaggio m);
    [LibraryImport("user32")] private static partial void PostQuitMessage(int codice);
    [LibraryImport("user32")] private static partial nint LoadIconW(nint modulo, nint quale);
    [LibraryImport("user32")] private static partial nint CreatePopupMenu();
    [LibraryImport("user32", StringMarshalling = StringMarshalling.Utf16)] private static partial int AppendMenuW(nint menu, int segni, nint id, string testo);
    [LibraryImport("user32")] private static partial int TrackPopupMenu(nint menu, int segni, int x, int y, int zero, nint f, nint r);
    [LibraryImport("user32")] private static partial int DestroyMenu(nint menu);
    [LibraryImport("user32")] private static partial int GetCursorPos(out Punto p);
    [LibraryImport("user32")] private static partial int SetForegroundWindow(nint f);
    [LibraryImport("shell32")] private static partial int Shell_NotifyIconW(int cosa, in Icona i);
}
