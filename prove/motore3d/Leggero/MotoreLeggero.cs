using System.Diagnostics;
using System.Numerics;
using System.Runtime.InteropServices;
using Avalonia.Controls;
using Avalonia.OpenGL;
using Avalonia.OpenGL.Controls;
using Silk.NET.OpenGL;

namespace Prova.Leggero;

/// <summary>Our own small engine: OpenGL ES 3, which Avalonia turns into Direct3D 11 on Windows. Draws only when something changes.</summary>
public sealed unsafe class MotoreLeggero : OpenGlControlBase, IMotore
{
    private const int LatoAmbiente = 128, Sfumature = 7;

    [StructLayout(LayoutKind.Sequential)]
    private readonly record struct Vertice(Vector3 Punto, Vector3 Normale, Vector4 Tangente, Vector2 Uv);

    private sealed record Programma(uint Id, Dictionary<string, int> Posti)
    {
        public int this[string nome] => Posti.GetValueOrDefault(nome, -1);
    }

    private readonly Banco _banco;
    private GL _gl = null!;
    private bool _es, _daCaricare;
    private Programma _arma = null!, _soloOmbra = null!, _fondo = null!, _copia = null!, _suolo = null!, _soffio = null!, _ottica = null!, _punto = null!, _scia = null!, _alone = null!;
    private uint _vuoto, _telaOmbra, _ombra, _ambiente, _diffusa, _telaMolti, _colori, _profondo, _telaUna, _foto;
    private readonly (uint Tela, uint Foto)[] _aloni = new (uint, uint)[2];
    private int _larga, _alta, _campioni, _massimi;
    private Qualita _adatta = Qualita.Media;
    private Qualita? _scelta;
    private bool _nuovaQualita, _inAttesa;
    private Qualita Usata => _scelta ?? _adatta;
    private readonly Dictionary<Maglia, (uint Vao, uint Punti, uint Indici)> _maglie = [];
    private readonly Dictionary<string, uint> _immagini = [];
    private readonly HashSet<int> _senzaFormato = [];
    private readonly HashSet<string> _segnalati = [];
    private string _note = "";
    private long _prima, _occupa;
    private bool _inMoto, _pronto;
    private int? _improntaOmbra;

    public MotoreLeggero(Banco banco)
    {
        _banco = banco;
        banco.Cambiato += Chiedi;
    }

    public string Nome => "Motore leggero";
    public Control Vista => this;
    public bool Completo => true;

    /// <summary>Every picture is this many seconds after the one before: to look at fast things on a slow computer.</summary>
    public static float? PassoFisso { get; set; }
    public string Dettagli
    {
        get => $"{field}{_note}, memoria video contata dal motore {(_occupa + (long)_larga * _alta * (8 * _campioni + 4) + Usata.Ombra * Usata.Ombra * 4 + LatoAmbiente * LatoAmbiente * 64) / 1048576} MB";
        private set;
    } = "";
    public event Action? Disegnato;
    public event Action<string>? Tappa;
    public Qualita? InUso => _pronto ? Usata : null;

    /// <summary>To see the new one, show the weapon again.</summary>
    public Qualita? Scelta
    {
        get => _scelta;
        set => (_scelta, _nuovaQualita) = (value, true);
    }

    // The next picture, but not before its time
    private void Chiedi()
    {
        var attesa = 1000.0 / Usata.Fotogrammi - 6 - Stopwatch.GetElapsedTime(_prima).TotalMilliseconds;
        if (Usata.Fotogrammi >= 60 || attesa <= 0)
        {
            RequestNextFrameRendering();
        }
        else if (!_inAttesa)
        {
            _inAttesa = true;
            Avalonia.Threading.DispatcherTimer.RunOnce(() =>
            {
                _inAttesa = false;
                RequestNextFrameRendering();
            }, TimeSpan.FromMilliseconds(attesa));
        }
    }

    public void Avvia() { }

    public void Mostra(Arma arma)
    {
        _daCaricare = true;
        RequestNextFrameRendering();
    }

    public void Dispose() => _banco.Cambiato -= Chiedi;

    /// <summary>The page is closed: everything on the graphics card goes back. Avalonia throws away only what is its own.</summary>
    protected override void OnOpenGlDeinit(GlInterface gl)
    {
        if (!_pronto)
        {
            return;
        }

        _pronto = false;
        ButtaArma();
        ButtaTele();
        _telaMolti = 0;
        _gl.DeleteTextures([_ombra, _ambiente, _diffusa]);
        _gl.DeleteFramebuffer(_telaOmbra);
        _gl.DeleteVertexArray(_vuoto);
        foreach (var p in new[] { _arma, _soloOmbra, _fondo, _copia, _suolo, _soffio, _ottica, _punto, _scia })
        {
            _gl.DeleteProgram(p.Id);
        }

        _gl.Finish();
        _gl.Dispose();
    }

    protected override void OnOpenGlInit(GlInterface gl)
    {
        try
        {
            Tappa?.Invoke("finestra");
            Prepara(gl, GlVersion);
            _pronto = true;
            Tappa?.Invoke("motore pronto");
        }
        catch (Exception e)
        {
            Prova.Programma.Annota(e);
        }
    }

    // For SenzaFinestra: start and draw without Avalonia
    internal void Accendi(GlInterface gl)
    {
        Prepara(gl, new(GlProfileType.OpenGLES, 3, 0));
        _pronto = true;
        _daCaricare = true;
    }

    internal void Fotogramma(int fb, (int Larga, int Alta) intera)
    {
        Tele(intera.Larga, intera.Alta);
        if (_daCaricare)
        {
            _daCaricare = false;
            Carica(_banco.Arma!);
        }

        Disegna(fb, intera);
    }

    private void Prepara(GlInterface gl, GlVersion versione)
    {
        _gl = GL.GetApi(gl.GetProcAddress);
        _es = versione.Type == GlProfileType.OpenGLES;
        Dettagli = $"{_gl.GetStringS(StringName.Renderer)}, {_gl.GetStringS(StringName.Version)}";
        _arma = Compila("arma_v", "arma_f");
        _soloOmbra = Compila("ombra_v", "ombra_f");
        _fondo = Compila("schermo_v", "fondo_f");
        _copia = Compila("schermo_v", "copia_f");
        _suolo = Compila("suolo_v", "suolo_f");
        _soffio = Compila("soffio_v", "soffio_f");
        _ottica = Compila("arma_v", "ottica_f");
        _punto = Compila("arma_v", "punto_f");
        _scia = Compila("scia_v", "scia_f");
        _alone = Compila("schermo_v", "alone_f");
        _vuoto = _gl.GenVertexArray();

        _adatta = Qualita.Per(_gl.GetStringS(StringName.Renderer), Qualita.Memoria(_gl.GetStringS(StringName.Renderer)));
        FaiOmbra();
        FaiStudio();
        _gl.GetInternalformat(TextureTarget.Renderbuffer, InternalFormat.Rgba8, InternalFormatPName.Samples, 1, out _campioni);
        _massimi = Math.Max(0, _campioni);
        _campioni = Math.Min(_massimi, Usata.Bordi);
        Controlla("preparazione");
    }

    private void FaiOmbra()
    {
        _ombra = _gl.GenTexture();
        _gl.BindTexture(TextureTarget.Texture2D, _ombra);
        _gl.TexStorage2D(TextureTarget.Texture2D, 1, SizedInternalFormat.DepthComponent24, (uint)Usata.Ombra, (uint)Usata.Ombra);
        Filtro(TextureTarget.Texture2D, TextureMinFilter.Linear, TextureWrapMode.ClampToEdge);
        _gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureCompareMode, (int)TextureCompareMode.CompareRefToTexture);
        _gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureCompareFunc, (int)DepthFunction.Lequal);
        _telaOmbra = _gl.GenFramebuffer();
        _gl.BindFramebuffer(FramebufferTarget.Framebuffer, _telaOmbra);
        _gl.FramebufferTexture2D(FramebufferTarget.Framebuffer, FramebufferAttachment.DepthAttachment, TextureTarget.Texture2D, _ombra, 0);
        _gl.DrawBuffers([DrawBufferMode.None]);
        _gl.ReadBuffer(ReadBufferMode.None);
    }

    private void Controlla(string dove)
    {
        for (var e = _gl.GetError(); e != GLEnum.NoError; e = _gl.GetError())
        {
            if (_segnalati.Add(dove))
            {
                Prova.Programma.Annota($"OpenGL, {dove}: {e}");
                _note += $" [{dove}: {e}]";
            }
        }
    }

    private void Filtro(TextureTarget dove, TextureMinFilter piccolo, TextureWrapMode bordo)
    {
        _gl.TexParameter(dove, TextureParameterName.TextureMinFilter, (int)piccolo);
        _gl.TexParameter(dove, TextureParameterName.TextureMagFilter, (int)TextureMagFilter.Linear);
        _gl.TexParameter(dove, TextureParameterName.TextureWrapS, (int)bordo);
        _gl.TexParameter(dove, TextureParameterName.TextureWrapT, (int)bordo);
    }

    // GLSL has no way to share a piece between shaders: a line "#include name" becomes that file
    private static string Testo(string nome)
    {
        using var file = new StreamReader(typeof(MotoreLeggero).Assembly.GetManifestResourceStream(nome)!);
        return string.Join('\n', file.ReadToEnd().Split('\n').Select(r => r.StartsWith("#include ", StringComparison.Ordinal) ? Testo(r[9..].Trim()) : r));
    }

    private Programma Compila(string punti, string colori)
    {
        var id = _gl.CreateProgram();
        foreach (var (nome, tipo) in new[] { (punti, ShaderType.VertexShader), (colori, ShaderType.FragmentShader) })
        {
            var pezzo = _gl.CreateShader(tipo);
            _gl.ShaderSource(pezzo, (_es ? "#version 300 es\nprecision highp float; precision highp int;\n" : "#version 330 core\n") + Testo(nome));
            _gl.CompileShader(pezzo);
            if (_gl.GetShader(pezzo, ShaderParameterName.CompileStatus) == 0)
            {
                throw new InvalidOperationException($"{nome}: {_gl.GetShaderInfoLog(pezzo)}");
            }

            _gl.AttachShader(id, pezzo);
            _gl.DeleteShader(pezzo);
        }

        _gl.LinkProgram(id);
        if (_gl.GetProgram(id, ProgramPropertyARB.LinkStatus) == 0)
        {
            throw new InvalidOperationException(_gl.GetProgramInfoLog(id));
        }

        var posti = new Dictionary<string, int>();
        for (uint i = 0; i < _gl.GetProgram(id, ProgramPropertyARB.ActiveUniforms); i++)
        {
            var nome = _gl.GetActiveUniform(id, i, out _, out _);
            posti[nome.Replace("[0]", "")] = _gl.GetUniformLocation(id, nome);
        }

        return new(id, posti);
    }

    // The lights of the studio, once: sharp for shiny things, more and more blurred for dull ones
    private void FaiStudio()
    {
        var programma = Compila("schermo_v", "studio_f");
        var tela = _gl.GenFramebuffer();
        _gl.UseProgram(programma.Id);
        _gl.BindVertexArray(_vuoto);
        _gl.Disable(EnableCap.DepthTest);
        _gl.BindFramebuffer(FramebufferTarget.Framebuffer, tela);
        uint Cubo(int lato, int livelli, bool diffusa)
        {
            var cubo = _gl.GenTexture();
            _gl.BindTexture(TextureTarget.TextureCubeMap, cubo);
            _gl.TexStorage2D(TextureTarget.TextureCubeMap, (uint)livelli, SizedInternalFormat.Rgba16f, (uint)lato, (uint)lato);
            Filtro(TextureTarget.TextureCubeMap, livelli > 1 ? TextureMinFilter.LinearMipmapLinear : TextureMinFilter.Linear, TextureWrapMode.ClampToEdge);
            _gl.Uniform1(programma["diffusa"], diffusa ? 1 : 0);
            for (var l = 0; l < livelli; l++)
            {
                _gl.Viewport(0, 0, (uint)(lato >> l), (uint)(lato >> l));
                _gl.Uniform1(programma["ruvido"], l / (float)Math.Max(1, livelli - 1));
                for (var f = 0; f < 6; f++)
                {
                    _gl.FramebufferTexture2D(FramebufferTarget.Framebuffer, FramebufferAttachment.ColorAttachment0, TextureTarget.TextureCubeMapPositiveX + f, cubo, l);
                    _gl.Uniform1(programma["faccia"], f);
                    _gl.DrawArrays(PrimitiveType.Triangles, 0, 3);
                }
            }

            return cubo;
        }

        _ambiente = Cubo(LatoAmbiente, Sfumature, false);
        _diffusa = Cubo(16, 1, true);
        _gl.DeleteFramebuffer(tela);
        _gl.DeleteProgram(programma.Id);
        if (!_es)
        {
            _gl.Enable(EnableCap.TextureCubeMapSeamless);
        }
    }

    private void ButtaArma()
    {
        foreach (var (vao, punti, indici) in _maglie.Values)
        {
            _gl.DeleteVertexArray(vao);
            _gl.DeleteBuffers([punti, indici]);
        }

        _gl.DeleteTextures(_immagini.Values.ToArray());
        _maglie.Clear();
        _immagini.Clear();
        _occupa = 0;
    }

    private void Carica(Arma arma)
    {
        ButtaArma();
        _improntaOmbra = null;
        foreach (var d in arma.Disegni.Concat(arma.Congegno?.Colpo ?? []).Concat(arma.Congegno?.Bossolo ?? []))
        {
            if (!_maglie.ContainsKey(d.Maglia))
            {
                _maglie[d.Maglia] = Metti(d.Maglia);
            }

            foreach (var i in new[] { d.Vernice.Mappa, d.Vernice.Rilievo, d.Vernice.Lucido })
            {
                if (i is not null && !_immagini.ContainsKey(i.Chiave) && Metti(i) is { } id)
                {
                    _immagini[i.Chiave] = id;
                }
            }
        }

        foreach (var i in arma.Figure)
        {
            if (!_immagini.ContainsKey(i.Chiave) && Metti(i) is { } id)
            {
                _immagini[i.Chiave] = id;
                Filtro(TextureTarget.Texture2D, TextureMinFilter.Linear, TextureWrapMode.ClampToEdge);
            }
        }

        Controlla("caricamento");
    }

    private (uint, uint, uint) Metti(Maglia m)
    {
        var vertici = new Vertice[m.Punti.Length];
        for (var i = 0; i < vertici.Length; i++)
        {
            vertici[i] = new(m.Punti[i], m.Normali[i], m.Tangenti?[i] ?? new(1, 0, 0, 1), m.Uv?[i] ?? default);
        }

        var vao = _gl.GenVertexArray();
        _gl.BindVertexArray(vao);
        var punti = _gl.GenBuffer();
        _gl.BindBuffer(BufferTargetARB.ArrayBuffer, punti);
        _gl.BufferData<Vertice>(BufferTargetARB.ArrayBuffer, vertici, BufferUsageARB.StaticDraw);
        var indici = _gl.GenBuffer();
        _gl.BindBuffer(BufferTargetARB.ElementArrayBuffer, indici);
        _gl.BufferData<int>(BufferTargetARB.ElementArrayBuffer, m.Indici, BufferUsageARB.StaticDraw);
        _occupa += vertici.Length * sizeof(Vertice) + m.Indici.Length * 4;
        uint quale = 0;
        var da = 0;
        foreach (var numeri in new[] { 3, 3, 4, 2 })
        {
            _gl.EnableVertexAttribArray(quale);
            _gl.VertexAttribPointer(quale++, numeri, VertexAttribPointerType.Float, false, (uint)sizeof(Vertice), (void*)da);
            da += numeri * 4;
        }

        return (vao, punti, indici);
    }

    private uint? Metti(Immagine i)
    {
        // The numbers of the compressed formats of the graphics cards: DXT1, DXT5, BC7, BC4, BC5
        InternalFormat? formato = (i.Formato, i.Colore) switch
        {
            (4, true) => InternalFormat.Srgb8Alpha8, (4, false) => InternalFormat.Rgba8,
            (10, true) => (InternalFormat)0x8C4D, (10, false) => (InternalFormat)0x83F1,
            (12, true) => (InternalFormat)0x8C4F, (12, false) => (InternalFormat)0x83F3,
            (25, true) => (InternalFormat)0x8E8D, (25, false) => (InternalFormat)0x8E8C,
            (26, _) => (InternalFormat)0x8DBB, (27, _) => (InternalFormat)0x8DBD, _ => null,
        };
        if (formato is not { } f)
        {
            return null;
        }

        var id = _gl.GenTexture();
        _gl.BindTexture(TextureTarget.Texture2D, id);
        var (larga, alta, salta) = (i.Larghezza, i.Altezza, 0);
        var dati = i.Dati;
        // Small textures stay as they are
        for (; salta < Usata.Salta && Math.Max(larga, alta) > 512 && (i.Formato == 4 || i.Livelli > salta + 1); salta++)
        {
            dati = i.Formato == 4 ? Meta(dati, larga, alta) : dati;
            (larga, alta) = (Math.Max(1, larga / 2), Math.Max(1, alta / 2));
        }

        var livelli = i.Formato == 4 ? BitOperations.Log2((uint)Math.Max(larga, alta)) + 1 : i.Livelli - salta;
        _gl.TexStorage2D(TextureTarget.Texture2D, (uint)livelli, (SizedInternalFormat)f, (uint)larga, (uint)alta);
        Filtro(TextureTarget.Texture2D, livelli > 1 ? TextureMinFilter.LinearMipmapLinear : TextureMinFilter.Linear, TextureWrapMode.Repeat);
        // Anisotropic: sharp also where the surface is seen from the side
        _gl.TexParameter(TextureTarget.Texture2D, (TextureParameterName)0x84FE, Usata.Nitide);
        if (i.Formato == 4)
        {
            _gl.TexSubImage2D<byte>(TextureTarget.Texture2D, 0, 0, 0, (uint)larga, (uint)alta, PixelFormat.Rgba, PixelType.UnsignedByte, dati);
            _gl.GenerateMipmap(TextureTarget.Texture2D);
        }
        else
        {
            var da = 0;
            for (int l = 0, w = i.Larghezza, h = i.Altezza; l < salta; l++, w = Math.Max(1, w / 2), h = Math.Max(1, h / 2))
            {
                da += Immagini.Lungo(i.Formato, w, h);
            }

            var saltati = da;
            for (int l = 0, w = larga, h = alta; l < livelli; l++, w = Math.Max(1, w / 2), h = Math.Max(1, h / 2))
            {
                var lungo = Immagini.Lungo(i.Formato, w, h);
                _gl.CompressedTexSubImage2D<byte>(TextureTarget.Texture2D, l, 0, 0, (uint)w, (uint)h, f, (uint)lungo, i.Dati.AsSpan(da, lungo));
                da += lungo;
            }

            _occupa += da - saltati;
        }

        if (_gl.GetError() is not GLEnum.NoError and var errore)
        {
            _gl.DeleteTexture(id);
            if (_senzaFormato.Add(i.Formato))
            {
                _note += $" [formato {i.Formato} non accettato: {errore}]";
            }

            return null;
        }

        _occupa += i.Formato == 4 ? dati.Length * 4L / 3 : 0;
        return id;
    }

    // Half as wide and half as high, four pixels into one
    private static byte[] Meta(byte[] da, int larga, int alta)
    {
        var (w, h) = (Math.Max(1, larga / 2), Math.Max(1, alta / 2));
        var a = new byte[w * h * 4];
        for (var y = 0; y < h; y++)
        {
            for (var x = 0; x < w * 4; x++)
            {
                var (su, sinistra) = (y * 2 * larga * 4, x / 4 * 8 + x % 4);
                var (destra, giu) = (larga > 1 ? 4 : 0, alta > 1 ? larga * 4 : 0);
                a[y * w * 4 + x] = (byte)((da[su + sinistra] + da[su + sinistra + destra] + da[su + giu + sinistra] + da[su + giu + sinistra + destra] + 2) / 4);
            }
        }

        return a;
    }

    private void Tele(int larga, int alta)
    {
        if (larga == _larga && alta == _alta)
        {
            return;
        }

        (_larga, _alta) = (larga, alta);
        ButtaTele();
        _colori = _gl.GenRenderbuffer();
        _gl.BindRenderbuffer(RenderbufferTarget.Renderbuffer, _colori);
        _gl.RenderbufferStorageMultisample(RenderbufferTarget.Renderbuffer, (uint)_campioni, InternalFormat.Rgba8, (uint)larga, (uint)alta);
        _profondo = _gl.GenRenderbuffer();
        _gl.BindRenderbuffer(RenderbufferTarget.Renderbuffer, _profondo);
        _gl.RenderbufferStorageMultisample(RenderbufferTarget.Renderbuffer, (uint)_campioni, InternalFormat.DepthComponent24, (uint)larga, (uint)alta);
        _telaMolti = _gl.GenFramebuffer();
        _gl.BindFramebuffer(FramebufferTarget.Framebuffer, _telaMolti);
        _gl.FramebufferRenderbuffer(FramebufferTarget.Framebuffer, FramebufferAttachment.ColorAttachment0, RenderbufferTarget.Renderbuffer, _colori);
        _gl.FramebufferRenderbuffer(FramebufferTarget.Framebuffer, FramebufferAttachment.DepthAttachment, RenderbufferTarget.Renderbuffer, _profondo);
        _foto = _gl.GenTexture();
        _gl.BindTexture(TextureTarget.Texture2D, _foto);
        _gl.TexStorage2D(TextureTarget.Texture2D, 1, SizedInternalFormat.Rgba8, (uint)larga, (uint)alta);
        Filtro(TextureTarget.Texture2D, TextureMinFilter.Linear, TextureWrapMode.ClampToEdge);
        _telaUna = _gl.GenFramebuffer();
        _gl.BindFramebuffer(FramebufferTarget.Framebuffer, _telaUna);
        _gl.FramebufferTexture2D(FramebufferTarget.Framebuffer, FramebufferAttachment.ColorAttachment0, TextureTarget.Texture2D, _foto, 0);
        // The glow of the night vision, a quarter as large. Not in the light mode
        if (Usata != Qualita.Leggera)
        {
            for (var i = 0; i < 2; i++)
            {
                var foto = _gl.GenTexture();
                _gl.BindTexture(TextureTarget.Texture2D, foto);
                _gl.TexStorage2D(TextureTarget.Texture2D, 1, SizedInternalFormat.Rgba8, (uint)Math.Max(1, larga / 4), (uint)Math.Max(1, alta / 4));
                Filtro(TextureTarget.Texture2D, TextureMinFilter.Linear, TextureWrapMode.ClampToEdge);
                var tela = _gl.GenFramebuffer();
                _gl.BindFramebuffer(FramebufferTarget.Framebuffer, tela);
                _gl.FramebufferTexture2D(FramebufferTarget.Framebuffer, FramebufferAttachment.ColorAttachment0, TextureTarget.Texture2D, foto, 0);
                _aloni[i] = (tela, foto);
            }
        }

        Controlla("tele");
    }

    private void ButtaTele()
    {
        if (_telaMolti != 0)
        {
            _gl.DeleteFramebuffers([_telaMolti, _telaUna]);
            _gl.DeleteRenderbuffers([_colori, _profondo]);
            _gl.DeleteTexture(_foto);
            foreach (var (tela, foto) in _aloni)
            {
                _gl.DeleteFramebuffer(tela);
                _gl.DeleteTexture(foto);
            }

            Array.Clear(_aloni);
        }
    }

    protected override void OnOpenGlRender(GlInterface gl, int fb)
    {
        if (!_pronto)
        {
            return;
        }

        var ora = Stopwatch.GetTimestamp();
        // After a pause the first step counts as one normal frame
        var passato = _inMoto ? Math.Min((float)Stopwatch.GetElapsedTime(_prima, ora).TotalSeconds, 0.05f) : 1 / 60f;
        passato = PassoFisso ?? passato;
        _prima = ora;
        _inMoto = _banco.Avanza(passato, PassoFisso is null ? null : 1);
        var scala = TopLevel.GetTopLevel(this)?.RenderScaling ?? 1;
        if (_nuovaQualita)
        {
            _nuovaQualita = false;
            _gl.DeleteFramebuffer(_telaOmbra);
            _gl.DeleteTexture(_ombra);
            FaiOmbra();
            _improntaOmbra = null;
            _campioni = Math.Min(_massimi, Usata.Bordi);
            _larga = 0;
        }

        var intera = ((int)Math.Max(1, Bounds.Width * scala), (int)Math.Max(1, Bounds.Height * scala));
        Tele(Math.Max(1, (int)(intera.Item1 * Usata.Scala)), Math.Max(1, (int)(intera.Item2 * Usata.Scala)));
        if (_daCaricare && _banco.Arma is { } nuova)
        {
            _daCaricare = false;
            Carica(nuova);
            Tappa?.Invoke("arma caricata");
        }

        Disegna(fb, intera);
        Disegnato?.Invoke();
        if (_inMoto)
        {
            Chiedi();
        }
    }

    private void Matrice(int dove, Matrix4x4 m) => _gl.UniformMatrix4(dove, 1, false, (float*)&m);

    private void Disegna(int fb, (int Larga, int Alta) intera)
    {
        _gl.Disable(EnableCap.Blend);
        _gl.Disable(EnableCap.CullFace);
        _gl.Disable(EnableCap.ScissorTest);
        _gl.Disable(EnableCap.StencilTest);
        _gl.ColorMask(true, true, true, true);
        _gl.DepthMask(true);
        var sole = Vector3.Normalize(new(0.45f, 0.75f, 0.6f));
        var raggio = MathF.Max(0.1f, _banco.Raggio);
        var lontano = Matrix4x4.CreateLookAt(_banco.Centro + sole * raggio * 3, _banco.Centro, Vector3.UnitY) * Matrix4x4.CreateOrthographic(raggio * 2.4f, raggio * 2.4f, raggio, raggio * 5);
        // From 0..1 deep, as .NET makes it, to OpenGL's -1..1
        var piano = new Matrix4x4(1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 2, 0, 0, 0, -1, 1);
        lontano *= piano;
        List<(Disegno D, Matrix4x4 Mondo, float Luce)> disegni = [];
        if (_banco.Arma is { } arma && _maglie.Count > 0)
        {
            disegni.AddRange(arma.Disegni.Where(_banco.SiVede).Select(d => (d, _banco.Mondo(d), _banco.Luce(d))));
            disegni.AddRange(_banco.Sciolti().Select(s => (s.Disegno, s.Mondo, s.Acceso ? 0.9f : 0)));
        }

        // Turning the view doesn't move the shadow: it is drawn again only when a part moves
        var impronta = new HashCode();
        impronta.Add(lontano);
        foreach (var (d, mondo, _) in disegni)
        {
            impronta.Add(d);
            impronta.Add(mondo);
        }

        if (impronta.ToHashCode() is var nuova && nuova != _improntaOmbra)
        {
            _improntaOmbra = nuova;
            _gl.BindFramebuffer(FramebufferTarget.Framebuffer, _telaOmbra);
            _gl.Viewport(0, 0, (uint)Usata.Ombra, (uint)Usata.Ombra);
            _gl.Enable(EnableCap.DepthTest);
            _gl.DepthFunc(DepthFunction.Lequal);
            _gl.Clear(ClearBufferMask.DepthBufferBit);
            _gl.Enable(EnableCap.PolygonOffsetFill);
            _gl.PolygonOffset(1.5f, 2);
            _gl.UseProgram(_soloOmbra.Id);
            Matrice(_soloOmbra["vista"], lontano);
            for (var i = 0; i < disegni.Count; i++)
            {
                if (!disegni[i].D.Vernice.Vetro)
                {
                    Matrice(_soloOmbra["mondo"], disegni[i].Mondo);
                    Triangoli(disegni[i].D);
                }
            }

            _gl.Disable(EnableCap.PolygonOffsetFill);
        }

        _gl.BindFramebuffer(FramebufferTarget.Framebuffer, _telaMolti);
        _gl.Viewport(0, 0, (uint)_larga, (uint)_alta);
        // The background covers everything, but if a card refuses it the old picture must not stay underneath
        _gl.ClearColor(0.1f, 0.097f, 0.085f, 1);
        _gl.Clear(ClearBufferMask.ColorBufferBit | ClearBufferMask.DepthBufferBit);
        _gl.Disable(EnableCap.DepthTest);
        var ripresa = _banco.Ripresa;
        var inStanza = _banco.InStanza;
        var tangente = MathF.Tan(ripresa.Lente * MathF.PI / 360);
        var pixel = tangente * 2 / _alta;
        // The eye gets used to the dark; the intensifier does it by itself, and also when there is light
        var guadagno = _banco.Notturno ? 0.62f / _banco.Luci : 1;
        var fari = _banco.Fari().Take(2).ToArray();
        var punti = _banco.Punti().Take(2).ToArray();
        var lampo = _banco.Lampo;
        _gl.UseProgram(_fondo.Id);
        Luci(_fondo);
        _gl.Uniform1(_fondo["dentro"], _banco.Dentro);
        _gl.Uniform1(_fondo["tangente"], tangente);
        _gl.Uniform1(_fondo["aspetto"], _larga / (float)_alta);
        _gl.Uniform1(_fondo["pixel"], pixel);
        _gl.Uniform3(_fondo["occhio"], Vector3.Transform(ripresa.Occhio, inStanza));
        _gl.Uniform3(_fondo["destra"], Vector3.TransformNormal(ripresa.Destra, inStanza));
        _gl.Uniform3(_fondo["su"], Vector3.TransformNormal(ripresa.Su, inStanza));
        _gl.Uniform3(_fondo["avanti"], Vector3.TransformNormal(ripresa.Avanti, inStanza));
        _gl.BindVertexArray(_vuoto);
        _gl.DrawArrays(PrimitiveType.Triangles, 0, 3);

        _gl.Enable(EnableCap.DepthTest);
        var (vicino, fine) = _banco.Piani;
        var p = _arma;
        _gl.UseProgram(p.Id);
        var vista = _banco.Vista * Matrix4x4.CreatePerspectiveFieldOfView(ripresa.Lente * MathF.PI / 180, _larga / (float)_alta, vicino, fine) * piano;
        Luci(p);
        Matrice(p["vista"], vista);
        _gl.Uniform4(p["lampo"], lampo.Dove.X, lampo.Dove.Y, lampo.Dove.Z, lampo.Forza);
        Matrice(p["ombraVista"], lontano);
        _gl.Uniform3(p["occhio"], _banco.Occhio);
        _gl.Uniform3(p["sole"], sole);
        foreach (var (nome, posto, dove, cosa) in new[] { ("ambiente", 3, TextureTarget.TextureCubeMap, _ambiente), ("diffusa", 4, TextureTarget.TextureCubeMap, _diffusa), ("ombra", 5, TextureTarget.Texture2D, _ombra) })
        {
            _gl.ActiveTexture(TextureUnit.Texture0 + posto);
            _gl.BindTexture(dove, cosa);
            _gl.Uniform1(p[nome], posto);
        }

        // What the room and the lamps are, for every shader that shows them
        void Luci(Programma q)
        {
            _gl.Uniform1(q["luci"], _banco.Luci);
            _gl.Uniform1(q["guadagno"], guadagno);
            Matrice(q["inStanza"], inStanza);
            _gl.Uniform3(q["scatola"], new Vector3(Stanza.Largo, Stanza.Alto, 0));
            _gl.Uniform2(q["capi"], Stanza.Indietro, Stanza.Fondo);
            _gl.Uniform4(q["tavole"], MemoryMarshal.Cast<Vector4, float>(Stanza.Tavole));
            _gl.Uniform1(q["quantiFari"], fari.Length);
            _gl.Uniform1(q["quantiPunti"], punti.Length);
            var vampa = Vector3.Transform(lampo.Dove, inStanza);
            _gl.Uniform4(q["vampa"], vampa.X, vampa.Y, vampa.Z, lampo.Forza * (_banco.Notturno ? 2.5f : 1));
            void Tre(string nome, IEnumerable<Vector3> cosa)
            {
                if (cosa.ToArray() is { Length: > 0 } numeri)
                {
                    _gl.Uniform3(q[nome], MemoryMarshal.Cast<Vector3, float>(numeri));
                }
            }

            Tre("faroDove", fari.Select(f => f.Dove));
            Tre("faroVerso", fari.Select(f => f.Verso));
            Tre("faroColore", fari.Select(f => f.Colore));
            Tre("puntoColore", punti.Select(f => f.Colore));
            if (fari.Length > 0)
            {
                _gl.Uniform2(q["faroCome"], MemoryMarshal.Cast<Vector2, float>(fari.Select(f => new Vector2(f.Portata, MathF.Tan(f.Angolo * MathF.PI / 360))).ToArray()));
            }

            if (punti.Length > 0)
            {
                _gl.Uniform4(q["puntoDove"], MemoryMarshal.Cast<Vector4, float>(punti.Select(f => new Vector4(f.Dove, f.Largo)).ToArray()));
            }

            for (var i = 0; i < 2; i++)
            {
                _gl.ActiveTexture(TextureUnit.Texture6 + i);
                _gl.BindTexture(TextureTarget.Texture2D, i < fari.Length ? Figura(fari[i].Fascio) : 0);
                _gl.Uniform1(q["fascio" + i], 6 + i);
            }
        }

        // The glass one looks through
        void Vetro(Disegno d, Matrix4x4 mondo)
        {
            var mira = _banco.Arma!.Mire.First(m => m.Pezzo == d.Pezzo);
            var q = d.Lente == TipoMira.Ottica ? _ottica : _punto;
            Matrix4x4.Invert(d.Posto, out var via);
            var moto = via * mondo;
            _gl.UseProgram(q.Id);
            Luci(q);
            Matrice(q["vista"], vista);
            Matrice(q["mondo"], mondo);
            Matrice(q["ombraVista"], lontano);
            _gl.Uniform3(q["occhio"], ripresa.Occhio);
            _gl.Uniform3(q["centro"], Vector3.Transform(mira.Lente, moto));
            var (avanti, su) = (Vector3.TransformNormal(mira.Avanti, moto), Vector3.TransformNormal(mira.Su, moto));
            _gl.Uniform3(q["avanti"], avanti);
            _gl.Uniform3(q["su"], su);
            _gl.Uniform3(q["destra"], Vector3.Cross(avanti, su));
            _gl.Uniform1(q["raggio"], mira.RaggioLente);
            _gl.Uniform1(q["pixel"], pixel);
            // Each step of the knob is about one and a half times the one before; 7 is the one it was drawn for
            var acceso = _banco.Luminosita(d.Pezzo);
            _gl.Uniform1(q["acceso"], acceso == 0 ? 0f : MathF.Pow(1.45f, acceso - 7));
            _gl.ActiveTexture(TextureUnit.Texture8);
            _gl.BindTexture(TextureTarget.Texture2D, Figura(mira.Segno));
            _gl.Uniform1(q["segno"], 8);
            _gl.Uniform1(q["haSegno"], Figura(mira.Segno) != 0 ? 1 : 0);
            if (mira.Campi is { Count: > 0 } campi)
            {
                var campo = campi[_banco.Modo(d.Pezzo)];
                _gl.Uniform1(q["campo"], MathF.Tan(campo * MathF.PI / 360));
                _gl.Uniform1(q["distanza"], (mira.Lente - mira.Occhio).Length());
                // A 32 mm front lens divided by the enlargement, but never more than the glass behind lets out
                _gl.Uniform1(q["pupilla"], MathF.Min(0.009f, 0.016f * campo / campi.Max()));
                _gl.Uniform1(q["dentro"], _banco.Mirando?.Pezzo == d.Pezzo ? _banco.Dentro : 0);
                _gl.Uniform1(q["notte"], _banco.Notturno ? 1f : 0);
            }
            else
            {
                // The dot is 6.5 of the 128 pixels of its picture and covers 2 minutes of angle. On a screen it would be less than a pixel: never under four
                _gl.Uniform1(q["larga"], MathF.Max(2 * MathF.PI / 10800, 4 * pixel) * 128 / 6.5f);
                _gl.Uniform3(q["colore"], _banco.Notturno ? new(1) : mira.Colore);
            }

            Triangoli(d);
            _gl.UseProgram(p.Id);
        }

        uint Figura(Immagine? i) => i is not null && _immagini.TryGetValue(i.Chiave, out var id) ? id : 0;

        void Uno(int i)
        {
            var (d, mondo, luce) = disegni[i];
            if (d.Lente is not null)
            {
                Vetro(d, mondo);
                return;
            }

            // The outer glass of the sight in use would only fog the picture
            if (d.Vernice.Vetro && _banco.Mirando?.Pezzo == d.Pezzo)
            {
                return;
            }

            var v = d.Vernice;
            bool Lega(string nome, string ha, int posto, Immagine? immagine)
            {
                var c = immagine is not null && _immagini.TryGetValue(immagine.Chiave, out var id) ? id : 0;
                _gl.ActiveTexture(TextureUnit.Texture0 + posto);
                _gl.BindTexture(TextureTarget.Texture2D, c);
                _gl.Uniform1(p[nome], posto);
                _gl.Uniform1(p[ha], c != 0 ? 1 : 0);
                return c != 0;
            }

            Lega("mappa", "haMappa", 0, v.Mappa);
            Lega("rilievo", "haRilievo", 1, v.Rilievo);
            Lega("lucido", "haLucido", 2, v.Lucido);
            static float Lineare(float c) => c <= 0.04045f ? c / 12.92f : MathF.Pow((c + 0.055f) / 1.055f, 2.4f);
            _gl.Uniform4(p["colore"], Lineare(v.Colore.X), Lineare(v.Colore.Y), Lineare(v.Colore.Z), v.Colore.W);
            _gl.Uniform1(p["compatto"], v.RilievoCompatto ? 1 : 0);
            _gl.Uniform1(p["vetro"], v.Vetro ? 1 : 0);
            _gl.Uniform1(p["ritaglio"], v.Ritaglio ? 1 : 0);
            _gl.Uniform1(p["soglia"], v.Soglia);
            _gl.Uniform1(p["forza"], v.Forza);
            _gl.Uniform1(p["nitidezza"], v.Nitidezza);
            _gl.Uniform1(p["acceso"], luce);
            Matrice(p["mondo"], mondo);
            Triangoli(d);
        }

        for (var i = 0; i < disegni.Count; i++)
        {
            if (!disegni[i].D.Vernice.Vetro || disegni[i].D.Lente == TipoMira.Ottica)
            {
                Uno(i);
            }
        }

        _gl.Enable(EnableCap.Blend);
        _gl.BlendFunc(BlendingFactor.One, BlendingFactor.OneMinusSrcAlpha);
        _gl.DepthMask(false);
        var notte = _banco.Notturno ? 1f : 0;
        if (_banco.Usa && _banco.Occhio.Y > _banco.Pavimento)
        {
            _gl.UseProgram(_suolo.Id);
            Matrice(_suolo["vista"], vista);
            Matrice(_suolo["ombraVista"], lontano);
            _gl.Uniform3(_suolo["centro"], _banco.Centro with { Y = _banco.Pavimento });
            _gl.Uniform1(_suolo["largo"], raggio * 1.6f);
            _gl.Uniform1(_suolo["lampo"], lampo.Forza);
            _gl.Uniform1(_suolo["ombra"], 5);
            _gl.Uniform1(_suolo["resta"], (1 - _banco.Dentro) * _banco.Luci);
            _gl.BindVertexArray(_vuoto);
            _gl.DrawArrays(PrimitiveType.TriangleStrip, 0, 4);
            _gl.UseProgram(p.Id);
        }

        for (var i = 0; i < disegni.Count; i++)
        {
            if (disegni[i].D.Vernice.Vetro && disegni[i].D.Lente != TipoMira.Ottica)
            {
                Uno(i);
            }
        }

        _gl.BindVertexArray(_vuoto);
        _gl.UseProgram(_scia.Id);
        Matrice(_scia["vista"], vista);
        _gl.Uniform3(_scia["occhio"], ripresa.Occhio);
        _gl.Uniform1(_scia["pixel"], pixel);
        _gl.Uniform1(_scia["notte"], notte);
        foreach (var s in _banco.Scie())
        {
            _gl.Uniform3(_scia["da"], s.Da);
            _gl.Uniform3(_scia["a"], s.A);
            _gl.Uniform2(_scia["larghe"], s.LargoDa, s.LargoA);
            _gl.Uniform3(_scia["colore"], s.Colore);
            _gl.Uniform1(_scia["cono"], s.Cono ? 1 : 0);
            _gl.DrawArrays(PrimitiveType.TriangleStrip, 0, 66);
        }

        _gl.UseProgram(_soffio.Id);
        Matrice(_soffio["vista"], vista);
        _gl.Uniform1(_soffio["notte"], notte);
        _gl.Uniform3(_soffio["destra"], ripresa.Destra);
        _gl.Uniform3(_soffio["su"], ripresa.Su);
        foreach (var s in _banco.Soffi())
        {
            _gl.Uniform3(_soffio["dove"], s.Dove);
            _gl.Uniform1(_soffio["largo"], s.Largo);
            _gl.Uniform1(_soffio["forza"], s.Forza);
            _gl.Uniform1(_soffio["fiamma"], s.Fiamma ? 1 : 0);
            _gl.Uniform1(_soffio["tinta"], s.Tinta is null ? 0 : 1);
            _gl.Uniform3(_soffio["colore"], s.Tinta ?? default);
            _gl.DrawArrays(PrimitiveType.TriangleStrip, 0, 4);
        }

        _gl.DepthMask(true);
        _gl.Disable(EnableCap.Blend);
        _gl.Disable(EnableCap.DepthTest);
        _gl.BindFramebuffer(FramebufferTarget.ReadFramebuffer, _telaMolti);
        _gl.BindFramebuffer(FramebufferTarget.DrawFramebuffer, _telaUna);
        _gl.BlitFramebuffer(0, 0, _larga, _alta, 0, 0, _larga, _alta, ClearBufferMask.ColorBufferBit, BlitFramebufferFilter.Nearest);
        var alone = _banco.Notturno && _aloni[0].Tela != 0;
        if (alone)
        {
            Alone();
        }

        _gl.BindFramebuffer(FramebufferTarget.Framebuffer, (uint)fb);
        _gl.Viewport(0, 0, (uint)intera.Larga, (uint)intera.Alta);
        _gl.UseProgram(_copia.Id);
        _gl.ActiveTexture(TextureUnit.Texture0);
        _gl.BindTexture(TextureTarget.Texture2D, _foto);
        _gl.Uniform1(_copia["foto"], 0);
        _gl.ActiveTexture(TextureUnit.Texture1);
        _gl.BindTexture(TextureTarget.Texture2D, alone ? _aloni[1].Foto : 0);
        _gl.Uniform1(_copia["alone"], 1);
        _gl.Uniform1(_copia["haAlone"], alone ? 1 : 0);
        var (bocca, abbaglio, tubo) = _banco.Abbaglio;
        var suSchermo = Vector4.Transform(new Vector4(bocca, 1), vista);
        // With the muzzle behind the eye only the veil is left
        var davanti = suSchermo.W > 0.01f;
        _gl.Uniform3(_copia["abbaglio"], davanti ? suSchermo.X / suSchermo.W : 9, davanti ? suSchermo.Y / suSchermo.W : 9, abbaglio);
        _gl.Uniform1(_copia["tubo"], tubo);
        _gl.Uniform1(_copia["notte"], notte);
        _gl.Uniform1(_copia["caso"], (float)Random.Shared.Next(97));
        _gl.Uniform1(_copia["aspetto"], _larga / (float)_alta);
        _gl.BindVertexArray(_vuoto);
        _gl.DrawArrays(PrimitiveType.Triangles, 0, 3);
        _gl.BindVertexArray(0);
        Controlla("disegno");
    }

    private void Alone()
    {
        var (larga, alta) = (Math.Max(1, _larga / 4), Math.Max(1, _alta / 4));
        _gl.UseProgram(_alone.Id);
        _gl.BindVertexArray(_vuoto);
        _gl.Viewport(0, 0, (uint)larga, (uint)alta);
        _gl.ActiveTexture(TextureUnit.Texture0);
        _gl.Uniform1(_alone["foto"], 0);
        for (var i = 0; i < 2; i++)
        {
            _gl.BindFramebuffer(FramebufferTarget.Framebuffer, _aloni[i].Tela);
            _gl.BindTexture(TextureTarget.Texture2D, i == 0 ? _foto : _aloni[0].Foto);
            _gl.Uniform1(_alone["primo"], i == 0 ? 1 : 0);
            _gl.Uniform2(_alone["passo"], i == 0 ? 1f / larga : 0, i == 0 ? 0 : 1f / alta);
            _gl.DrawArrays(PrimitiveType.Triangles, 0, 3);
        }
    }

    private void Triangoli(Disegno d)
    {
        _gl.BindVertexArray(_maglie[d.Maglia].Vao);
        _gl.DrawElements(PrimitiveType.Triangles, (uint)d.Quanti, DrawElementsType.UnsignedInt, (void*)(d.Inizio * 4));
    }
}
