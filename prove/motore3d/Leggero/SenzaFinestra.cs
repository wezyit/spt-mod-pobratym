using System.Numerics;
using System.Runtime.InteropServices;
using Avalonia.OpenGL;
using Silk.NET.OpenGL;

namespace Prova.Leggero;

/// <summary>
/// The engine without a window, through ANGLE and Direct3D 11 as on Windows: ProvaLeggera.exe --senza-finestra folder --spt folder.
/// Avalonia can't hand its pictures to the window under Wine, so this is the only way to see there what Direct3D makes of our shaders.
/// </summary>
public static unsafe partial class SenzaFinestra
{
    private const string Angle = "av_libglesv2";

    [LibraryImport(Angle, StringMarshalling = StringMarshalling.Utf8)] private static partial nint EGL_GetProcAddress(string nome);
    [LibraryImport(Angle)] private static partial nint EGL_GetPlatformDisplayEXT(int tipo, nint suo, int* come);
    [LibraryImport(Angle)] private static partial int EGL_Initialize(nint schermo, int* a, int* b);
    [LibraryImport(Angle)] private static partial int EGL_ChooseConfig(nint schermo, int* come, nint* scelte, int quante, int* trovate);
    [LibraryImport(Angle)] private static partial nint EGL_CreateContext(nint schermo, nint scelta, nint altro, int* come);
    [LibraryImport(Angle)] private static partial int EGL_MakeCurrent(nint schermo, nint a, nint b, nint contesto);
    [LibraryImport(Angle)] private static partial int EGL_GetError();

    public static void Prova(string cartella, string spt)
    {
        const int larga = 1200, alta = 680;
        nint schermo, scelta;
        int trovate, a, b;
        // ANGLE's platform, asking for Direct3D 11
        fixed (int* c = new[] { 0x3203, 0x3208, 0x3038 })
        {
            schermo = EGL_GetPlatformDisplayEXT(0x3202, 0, c);
        }

        _ = EGL_Initialize(schermo, &a, &b);
        fixed (int* c = new[] { 0x3024, 8, 0x3023, 8, 0x3022, 8, 0x3021, 8, 0x3040, 0x40, 0x3033, 1, 0x3038 })
        {
            _ = EGL_ChooseConfig(schermo, c, &scelta, 1, &trovate);
        }

        nint contesto;
        fixed (int* c = new[] { 0x3098, 3, 0x30FB, 0, 0x31B0, 1, 0x3038 })
        {
            contesto = EGL_CreateContext(schermo, scelta, 0, c);
        }

        if (EGL_MakeCurrent(schermo, 0, 0, contesto) == 0)
        {
            throw new InvalidOperationException($"EGL {EGL_GetError():x}");
        }

        Directory.CreateDirectory(cartella);
        using var note = new StreamWriter(Path.Combine(cartella, "note.txt")) { AutoFlush = true };
        var gl = GL.GetApi(EGL_GetProcAddress);
        gl.Enable(EnableCap.DebugOutput);
        gl.Enable(EnableCap.DebugOutputSynchronous);
        DebugProc ascolta = (_, tipo, _, quanto, lungo, testo, _) => note.WriteLine($"{tipo} {quanto}: {Marshal.PtrToStringUTF8(testo, lungo)}");
        gl.DebugMessageCallback(ascolta, null);

        // No surface: under Wine ANGLE can't make one
        var tela = gl.GenFramebuffer();
        var foglio = gl.GenTexture();
        gl.BindTexture(TextureTarget.Texture2D, foglio);
        gl.TexStorage2D(TextureTarget.Texture2D, 1, SizedInternalFormat.Rgba8, larga, alta);
        gl.BindFramebuffer(FramebufferTarget.Framebuffer, tela);
        gl.FramebufferTexture2D(FramebufferTarget.Framebuffer, FramebufferAttachment.ColorAttachment0, TextureTarget.Texture2D, foglio, 0);

        while (gl.GetError() is not GLEnum.NoError and var e)
        {
            note.WriteLine($"Before the engine: {e}");
        }

        var banco = new Banco();
        var motore = new MotoreLeggero(banco) { Scelta = Qualita.Alta };
        motore.Accendi(new GlInterface(new(GlProfileType.OpenGLES, 3, 0), EGL_GetProcAddress));
        note.WriteLine(motore.Dettagli);
        banco.Finestra(larga, alta);
        banco.Mostra(Arma.Leggi(spt, Arma.Elenco()[1]));
        banco.Guarda(true, false);
        var fermo = false;
        void Foto(string nome, Action prima)
        {
            prima();
            note.WriteLine("== " + nome);
            // Twice, from two sides: what isn't redrawn stays from the first one
            for (var i = 0; i < 2 && !fermo; i++)
            {
                banco.Gira(i == 0 ? 40 : -40, 0);
                banco.Avanza(1);
                motore.Fotogramma((int)tela, (larga, alta));
            }

            gl.BindFramebuffer(FramebufferTarget.Framebuffer, tela);
            var punti = new byte[larga * alta * 4];
            gl.ReadPixels<byte>(0, 0, larga, alta, PixelFormat.Rgba, PixelType.UnsignedByte, punti);
            File.WriteAllBytes(Path.Combine(cartella, nome + ".rgba"), punti);
        }

        Foto("banco", () => { });
        // What slides and what opens: a third of the way, then all of it
        var (calcio, gambe) = (banco.Arma!.Scatti.Keys.First(), banco.Arma.Aperture.Keys.First());
        void Muovi(string nome, bool fuori, float dopo) => Foto(nome, () =>
        {
            banco.Allunga(calcio, fuori ? banco.Arma.Scatti[calcio].Length - 1 : 0);
            banco.Apri(gambe, fuori);
            banco.Avanza(dopo);
            motore.Fotogramma((int)tela, (larga, alta));
            fermo = dopo < 1;
        });
        Muovi("parti-a-meta", true, 0.4f);
        fermo = false;
        Muovi("parti-fuori", true, 2);
        Muovi("parti-dentro", false, 2);
        note.WriteLine($"Stock: {banco.Arma.Scatti[calcio].Length} places, bipod: {banco.Arma.Aperture[gambe].Nodi.Count} nodes, {string.Join("; ", banco.Arma.Problemi)}");

        // A burst while the weapon turns: cases, smoke and flash, and nothing left behind them
        Foto("sparo", () =>
        {
            banco.Fai(m => m.PremiGrilletto());
            for (var i = 0; i < 40; i++)
            {
                banco.Gira(3, 0);
                banco.Avanza(0.016f);
                motore.Fotogramma((int)tela, (larga, alta));
            }

            fermo = true;
        });
        fermo = false;
        banco.Fai(m => m.LasciaGrilletto());
        Foto("ottica", () => banco.Mirate(banco.Arma!.Mire[0]));
        Foto("punto", () => banco.Mirate(banco.Arma!.Mire[1]));
        Foto("buio", () =>
        {
            banco.Mirate(banco.DaDietro);
            banco.Buio = true;
            banco.CambiaModo(banco.Chi(TipoFonte.Torcia)!.Value);
            banco.CambiaModo(banco.Chi(TipoFonte.Laser)!.Value);
        });
        Foto("notte", () => banco.Notturno = true);

        // Infrared only, from the bench and from behind; then shots, with and without the suppressor
        var (torcia, laser) = (banco.Chi(TipoFonte.Torcia)!.Value, banco.Chi(TipoFonte.Laser)!.Value);
        void Infrarossi()
        {
            banco.ImpostaModo(torcia, 0);
            banco.ImpostaModo(laser, Enumerable.Range(0, banco.Arma!.Modi[laser]).MaxBy(m => banco.NomeModo(laser, m).Split("infraross").Length));
            note.WriteLine(string.Join(", ", Enumerable.Range(0, banco.Arma.Modi[laser]).Select(m => banco.NomeModo(laser, m))) + " -> " + banco.NomeModo(laser, banco.Modo(laser)));
        }

        void Colpo(string nome, float dopo)
        {
            fermo = false;
            Foto(nome, () =>
            {
                for (var i = 0; i < 100; i++)
                {
                    banco.Avanza(0.1f);
                }

                banco.Fai(m => m.PremiGrilletto());
                for (var i = 0; i < 40 && banco.Abbaglio.Forza == 0; i++)
                {
                    banco.Avanza(0.004f);
                }

                banco.Avanza(dopo);
                motore.Fotogramma((int)tela, (larga, alta));
                banco.Fai(m => m.LasciaGrilletto());
                fermo = true;
            });
            fermo = false;
        }

        Foto("ir-dietro", Infrarossi);
        Colpo("ir-colpo-silenziato", 0.004f);
        Foto("ir-banco", () => banco.Mirate(null));
        banco.Stacca(banco.Arma!.Pezzi.First(p => p.Nome.Contains("ilenziatore")).Id);
        Colpo("ir-banco-colpo", 0.004f);
        banco.Mirate(banco.DaDietro);
        Colpo("ir-colpo", 0.004f);
        Colpo("ir-dopo", 0.06f);
        banco.Notturno = false;
        Colpo("buio-colpo", 0.004f);
        GC.KeepAlive(ascolta);
    }
}
