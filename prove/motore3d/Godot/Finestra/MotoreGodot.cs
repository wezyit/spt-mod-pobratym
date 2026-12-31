using System.Diagnostics;
using Godot;
using twodog;

namespace Prova.Godotto;

/// <summary>Godot inside the Avalonia window, through 2dog. The scene is made here in C#: the Godot project is empty.</summary>
public sealed class MotoreGodot : IMotore
{
    private readonly Banco _banco;
    private readonly GodotControl _vista = new();
    private readonly GodotSession _sessione;
    private readonly string _metodo;
    private readonly bool _sempre;
    private readonly List<(MeshInstance3D Nodo, Disegno Disegno)> _nodi = [];
    private readonly Dictionary<string, Shader> _ombre = [];
    private Node3D _arma = null!;
    private Camera3D _camera = null!;
    private Arma? _daCaricare;
    private long _prima = Stopwatch.GetTimestamp();
    private bool _cambiato = true, _acceso = true;
    private int _fermi;

    public MotoreGodot(Banco banco, string[] argomenti)
    {
        _banco = banco;
        _metodo = argomenti.Contains("--mobile") ? "mobile" : "forward_plus";
        _sempre = argomenti.Contains("--sempre");
        banco.Cambiato += () => _cambiato = true;
        _sessione = new(new GodotSessionOptions { Project = "ProvaScena", ExtraArgs = ["--rendering-method", _metodo] });
        _sessione.FrameAdvanced += (_, _) => Fotogramma();
    }

    public string Nome => _metodo == "mobile" ? "Godot (mobile)" : "Godot";
    public Avalonia.Controls.Control Vista => _vista;
    public string Dettagli => _sessione.IsStarted
        ? $"Godot {Godot.Engine.GetVersionInfo()["string"]}, {_metodo}, {RenderingServer.GetVideoAdapterName()}, immagine alla finestra: {_sessione.ActiveMode}, memoria video contata da Godot {RenderingServer.GetRenderingInfo(RenderingServer.RenderingInfo.VideoMemUsed) / 1048576} MB"
        : "Godot non avviato";
    public event Action? Disegnato;

    public void Avvia()
    {
        _vista.Session = _sessione;
        _sessione.Start();
        FaiScena();
    }

    public void Mostra(Arma arma) => (_daCaricare, _cambiato) = (arma, true);

    public void Dispose() => _sessione.Dispose();

    private Shader Ombra(string nome)
    {
        if (!_ombre.TryGetValue(nome, out var ombra))
        {
            using var testo = new StreamReader(typeof(MotoreGodot).Assembly.GetManifestResourceStream(nome)!);
            _ombre[nome] = ombra = new Shader { Code = testo.ReadToEnd() };
        }

        return ombra;
    }

    private void FaiScena()
    {
        var radice = _sessione.Engine.Tree.Root;
        radice.Msaa3D = Viewport.Msaa.Msaa4X;
        var ambiente = new Godot.Environment
        {
            BackgroundMode = Godot.Environment.BGMode.Canvas,
            BackgroundCanvasMaxLayer = -1,
            Sky = new Sky { SkyMaterial = new ShaderMaterial { Shader = Ombra("studio") }, RadianceSize = Sky.RadianceSizeEnum.Size256, ProcessMode = Sky.ProcessModeEnum.Quality },
            AmbientLightSource = Godot.Environment.AmbientSource.Sky,
            ReflectedLightSource = Godot.Environment.ReflectionSource.Sky,
            TonemapMode = Godot.Environment.ToneMapper.Linear,
            TonemapExposure = 1.75f,
            SsaoEnabled = _metodo != "mobile",
            SsaoRadius = 0.03f,
            SsaoIntensity = 1.5f,
        };
        radice.AddChild(new WorldEnvironment { Environment = ambiente });
        var strato = new CanvasLayer { Layer = -1 };
        var fondo = new ColorRect { Material = new ShaderMaterial { Shader = Ombra("fondo") } };
        fondo.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        strato.AddChild(fondo);
        radice.AddChild(strato);
        DirectionalLight3D Luce(string colore, float forza, Vector3 da, bool ombre)
        {
            var luce = new DirectionalLight3D
            {
                LightColor = new Color(colore), LightEnergy = forza / Mathf.Pi, ShadowEnabled = ombre, DirectionalShadowMode = DirectionalLight3D.ShadowMode.Orthogonal,
                DirectionalShadowMaxDistance = 6, ShadowBias = 0.01f, ShadowNormalBias = 0.6f,
            };
            radice.AddChild(luce);
            luce.LookAtFromPosition(da, Vector3.Zero);
            return luce;
        }

        Luce("#ffe9cf", 2.6f, new(0.45f, 0.75f, 0.6f), true);
        Luce("#b7c9dd", 1.8f, new(-3, 2.5f, -3), false);
        _camera = new Camera3D { Fov = Banco.Lente, Current = true };
        radice.AddChild(_camera);
        _arma = new Node3D();
        radice.AddChild(_arma);
    }

    private static Vector3 V(System.Numerics.Vector3 v) => new(v.X, v.Y, v.Z);

    private void Fotogramma()
    {
        var ora = Stopwatch.GetTimestamp();
        var passato = Math.Min((float)Stopwatch.GetElapsedTime(_prima, ora).TotalSeconds, 0.05f);
        _prima = ora;
        if (_daCaricare is { } nuova)
        {
            _daCaricare = null;
            Carica(nuova);
        }

        var mosso = _banco.Avanza(passato);
        if (mosso || _cambiato)
        {
            _cambiato = false;
            _fermi = 0;
            var (vicino, lontano) = _banco.Piani;
            _camera.Near = vicino;
            _camera.Far = lontano;
            _camera.LookAtFromPosition(V(_banco.Occhio), V(_banco.Centro));
            foreach (var (nodo, d) in _nodi)
            {
                var m = _banco.Mondo(d);
                nodo.Transform = new(new(new(m.M11, m.M12, m.M13), new(m.M21, m.M22, m.M23), new(m.M31, m.M32, m.M33)), V(m.Translation + _banco.Spostamento(d.Pezzo)));
                nodo.SetInstanceShaderParameter("acceso", d.Pezzo == _banco.Scelto ? 1f : d.Pezzo == _banco.Sotto ? 0.45f : 0f);
            }
        }

        // A few more pictures after the last movement, then Godot stops drawing. Its loop goes on: 2dog has no way to sleep
        var acceso = _sempre || _fermi++ < 8;
        if (acceso != _acceso)
        {
            RenderingServer.RenderLoopEnabled = _acceso = acceso;
        }

        if (acceso)
        {
            Disegnato?.Invoke();
        }
    }

    private void Carica(Arma arma)
    {
        foreach (var (nodo, _) in _nodi)
        {
            nodo.QueueFree();
        }

        _nodi.Clear();
        var immagini = new Dictionary<string, ImageTexture?>();
        var vernici = new Dictionary<Vernice, ShaderMaterial>();
        ImageTexture? Figura(Immagine? i)
        {
            if (i is null)
            {
                return null;
            }

            if (!immagini.TryGetValue(i.Chiave, out var figura))
            {
                Image.Format? formato = i.Formato switch
                {
                    4 => Image.Format.Rgba8, 10 => Image.Format.Dxt1, 12 => Image.Format.Dxt5, 25 => Image.Format.BptcRgba, 26 => Image.Format.RgtcR, 27 => Image.Format.RgtcRg, _ => null,
                };
                if (formato is { } f)
                {
                    using var dati = Image.CreateFromData(i.Larghezza, i.Altezza, i.Livelli > 1, f, i.Dati);
                    if (i.Formato == 4)
                    {
                        dati.GenerateMipmaps();
                    }

                    figura = dati.IsEmpty() ? null : ImageTexture.CreateFromImage(dati);
                }

                immagini[i.Chiave] = figura;
            }

            return figura;
        }

        foreach (var d in arma.Disegni)
        {
            if (!vernici.TryGetValue(d.Vernice, out var vernice))
            {
                var v = d.Vernice;
                vernici[v] = vernice = new ShaderMaterial { Shader = Ombra(v.Vetro ? "vetro" : "arma") };
                foreach (var (nome, immagine) in new[] { ("mappa", v.Mappa), ("rilievo", v.Rilievo), ("lucido", v.Lucido) })
                {
                    if (Figura(immagine) is { } figura)
                    {
                        vernice.SetShaderParameter(nome, figura);
                        vernice.SetShaderParameter("ha_" + nome, true);
                    }
                }

                vernice.SetShaderParameter("colore", new Color(v.Colore.X, v.Colore.Y, v.Colore.Z));
                vernice.SetShaderParameter("compatto", v.RilievoCompatto);
                vernice.SetShaderParameter("ritaglio", v.Ritaglio);
                vernice.SetShaderParameter("soglia", v.Soglia);
                vernice.SetShaderParameter("forza", v.Forza);
                vernice.SetShaderParameter("nitidezza", v.Nitidezza);
                vernice.SetShaderParameter("opaco", Math.Clamp(v.Colore.W, 0.15f, 0.6f));
            }

            var nodo = new MeshInstance3D
            {
                Mesh = FaiMaglia(d), MaterialOverride = vernice,
                CastShadow = d.Vernice.Vetro ? GeometryInstance3D.ShadowCastingSetting.Off : GeometryInstance3D.ShadowCastingSetting.On,
            };
            _arma.AddChild(nodo);
            _nodi.Add((nodo, d));
        }
    }

    // Only the points that this piece uses, with triangles turned the way Godot wants them
    private static ArrayMesh FaiMaglia(Disegno d)
    {
        var m = d.Maglia;
        var nuovi = new Dictionary<int, int>();
        var indici = new int[d.Quanti];
        for (var i = 0; i < d.Quanti; i++)
        {
            var vecchio = m.Indici[d.Inizio + (i % 3) switch { 1 => i + 1, 2 => i - 1, _ => i }];
            if (!nuovi.TryGetValue(vecchio, out var n))
            {
                nuovi[vecchio] = n = nuovi.Count;
            }

            indici[i] = n;
        }

        var (punti, normali, tangenti, uv) = (new Vector3[nuovi.Count], new Vector3[nuovi.Count], new float[nuovi.Count * 4], new Vector2[nuovi.Count]);
        foreach (var (da, a) in nuovi)
        {
            punti[a] = V(m.Punti[da]);
            normali[a] = V(m.Normali[da]);
            var t = m.Tangenti?[da] ?? new(1, 0, 0, 1);
            (tangenti[a * 4], tangenti[a * 4 + 1], tangenti[a * 4 + 2], tangenti[a * 4 + 3]) = (t.X, t.Y, t.Z, t.W);
            uv[a] = m.Uv is { } u ? new(u[da].X, u[da].Y) : default;
        }

        var dati = new Godot.Collections.Array();
        dati.Resize((int)Mesh.ArrayType.Max);
        dati[(int)Mesh.ArrayType.Vertex] = punti;
        dati[(int)Mesh.ArrayType.Normal] = normali;
        dati[(int)Mesh.ArrayType.Tangent] = tangenti;
        dati[(int)Mesh.ArrayType.TexUV] = uv;
        dati[(int)Mesh.ArrayType.Index] = indici;
        var maglia = new ArrayMesh();
        maglia.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, dati);
        return maglia;
    }
}
