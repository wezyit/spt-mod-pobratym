using System.Diagnostics;
using System.Globalization;
using System.Numerics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.Styling;
using Avalonia.Themes.Fluent;
using Avalonia.Threading;

namespace Prova;

public sealed class Programma : Application
{
    public static Func<Banco, IMotore> Motore { get; set; } = null!;
    public static string[] Argomenti { get; set; } = [];

    /// <summary>What went wrong goes in a file next to the reports, so that it can be sent.</summary>
    public static void Annota(object errore)
    {
        Console.Error.WriteLine(errore);
        try
        {
            File.AppendAllText(Path.Combine(AppContext.BaseDirectory, "..", "errori.txt"), $"{DateTime.Now:yyyy-MM-dd HH:mm} {Path.GetFileName(Environment.ProcessPath)}\n{errore}\n\n");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
        }
    }

    public override void Initialize()
    {
        var tema = new FluentTheme();
        tema.Palettes[ThemeVariant.Dark] = new ColorPaletteResources { Accent = Color.Parse("#A39B6B") };
        Styles.Add(tema);
        RequestedThemeVariant = ThemeVariant.Dark;
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime d)
        {
            d.MainWindow = new Finestra(Motore, Argomenti);
        }

        base.OnFrameworkInitializationCompleted();
    }
}

/// <summary>The bench in a window of its own, the same for both engines.</summary>
public sealed class Finestra : Window
{
    private static readonly IBrush Fondo = Brush.Parse("#141310"), Pannello = Brush.Parse("#1D1B17"), Riga = Brush.Parse("#35322A"),
        Testo = Brush.Parse("#E4DFD0"), Spento = Brush.Parse("#A29C8A"), Cachi = Brush.Parse("#C2B87E");

    private readonly Banco _banco = new();
    private readonly IMotore _motore;
    private readonly Misure _misure = new();
    private readonly string[] _argomenti;
    private readonly ListBox _lista = new() { Background = Brushes.Transparent, Padding = new(0) };
    private readonly Slider _smonta = new() { Minimum = 0, Maximum = 100, Width = 240, VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock _nome = new() { FontSize = 16, FontWeight = FontWeight.SemiBold, Foreground = Cachi }, _numeri = new() { FontSize = 14, Foreground = Testo, LineHeight = 22 };
    private readonly TextBlock _avviso = new() { FontSize = 16, Foreground = Testo, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, TextAlignment = TextAlignment.Center };
    private readonly Button _misura = new() { Content = "Misura (15 secondi)" }, _cartella = new() { Content = "Cartella di SPT…" };
    private readonly ComboBox _armi = new() { MinWidth = 200 };
    private readonly Border _comandi = new() { Background = Brushes.Transparent, Focusable = true };
    private readonly List<double> _tempi = [];
    private readonly Stopwatch _orologio = Stopwatch.StartNew();
    private long _ultimo;
    private int _disegnati, _contati;
    private TimeSpan _aperta, _pronta;
    private double _lettura;
    private bool _daSegnare, _listaInCorso, _misurando;
    private string? _spt;
    private Point? _giu, _prima;
    private bool _mosso;

    private static TimeSpan DaAvvio => DateTime.Now - Process.GetCurrentProcess().StartTime;
    private static string Impostazioni => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ProvaMotore3D.txt");

    public Finestra(Func<Banco, IMotore> crea, string[] argomenti)
    {
        _argomenti = argomenti;
        _motore = crea(_banco);
        Title = $"Prova 3D: {_motore.Nome}";
        (Width, Height, MinWidth, MinHeight) = (1440, 860, 900, 560);
        Background = Fondo;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;

        _lista.ItemTemplate = new FuncDataTemplate<Pezzo>((p, _) => new TextBlock { Text = p?.Nome, FontSize = 15, Foreground = Testo });
        _armi.ItemTemplate = new FuncDataTemplate<Arma.Voce>((v, _) => new TextBlock { Text = v?.Nome });
        _armi.ItemsSource = Arma.Elenco();
        var tutto = new Button { Content = "Rimonta" };
        var casa = new Button { Content = "Inquadra" };
        ToolTip.SetTip(casa, "Tasto F");
        ToolTip.SetTip(tutto, "Tasto R");
        tutto.Click += (_, _) => Rimonta();
        casa.Click += (_, _) => _banco.Inquadra();
        _misura.Click += async (_, _) => await Misurazione();
        _cartella.Click += async (_, _) => await ScegliCartella();

        var alto = new DockPanel { Margin = new(16, 10), LastChildFill = false };
        void Metti(Control c, Dock dove)
        {
            c.Margin = new(0, 0, 10, 0);
            c.VerticalAlignment = VerticalAlignment.Center;
            DockPanel.SetDock(c, dove);
            alto.Children.Add(c);
        }

        Metti(new TextBlock { Text = _motore.Nome, FontSize = 18, FontWeight = FontWeight.Bold, Foreground = Testo }, Dock.Left);
        Metti(_armi, Dock.Left);
        Metti(_cartella, Dock.Right);
        Metti(_misura, Dock.Right);

        var basso = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12, Margin = new(16, 10), HorizontalAlignment = HorizontalAlignment.Center };
        basso.Children.AddRange([new TextBlock { Text = "Smonta", FontSize = 15, Foreground = Testo, VerticalAlignment = VerticalAlignment.Center }, _smonta, tutto, casa]);

        var numeri = new Border { Background = Brush.Parse("#D01D1B17"), BorderBrush = Riga, BorderThickness = new(1), CornerRadius = new(4), Padding = new(14, 10), Margin = new(14),
            HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, IsHitTestVisible = false,
            Child = new StackPanel { Spacing = 6, Children = { _nome, _numeri } } };
        var aiuto = new TextBlock { FontSize = 14, Foreground = Spento, Margin = new(16, 12), VerticalAlignment = VerticalAlignment.Bottom, IsHitTestVisible = false,
            Text = "Trascina: gira   ·   Tasto destro: sposta   ·   Rotella: ingrandisci   ·   Clic: scegli   ·   Trascina il pezzo scelto: staccalo   ·   Doppio clic: stacca o rimetti" };

        var fianco = new Border { Background = Pannello, BorderBrush = Riga, BorderThickness = new(0, 1, 1, 1), Width = 230, Child = _lista };
        var griglia = new Grid { RowDefinitions = new("Auto,*,Auto"), ColumnDefinitions = new("Auto,*") };
        var centro = new Panel { ClipToBounds = true, Children = { _motore.Vista, _comandi, aiuto, numeri, _avviso } };
        foreach (var (c, r, col, span) in new (Control, int, int, int)[] { (alto, 0, 0, 2), (fianco, 1, 0, 1), (centro, 1, 1, 1), (basso, 2, 0, 2) })
        {
            Grid.SetRow(c, r);
            Grid.SetColumn(c, col);
            Grid.SetColumnSpan(c, span);
            griglia.Children.Add(c);
        }

        Content = griglia;
        Ascolta();
        _motore.Disegnato += Disegnato;
        _smonta.PropertyChanged += (_, e) =>
        {
            if (e.Property == Slider.ValueProperty)
            {
                _banco.Smonta((float)_smonta.Value / 100);
            }
        };
        _lista.SelectionChanged += (_, _) =>
        {
            if (!_listaInCorso)
            {
                _banco.Scegli((_lista.SelectedItem as Pezzo)?.Id);
            }
        };
        _banco.Scelta += () =>
        {
            _listaInCorso = true;
            _lista.SelectedItem = _banco.Arma?.Pezzi.FirstOrDefault(p => p.Id == _banco.Scelto);
            _listaInCorso = false;
            Scrivi();
        };
        _armi.SelectionChanged += async (_, _) => await Carica();
        _comandi.SizeChanged += (_, e) => _banco.Finestra(e.NewSize.Width, e.NewSize.Height);
        DispatcherTimer.Run(() => { Scrivi(); return true; }, TimeSpan.FromSeconds(1));
    }

    private Vector2 Dove(Point p) => new((float)(p.X / _comandi.Bounds.Width * 2 - 1), (float)(1 - p.Y / _comandi.Bounds.Height * 2));

    private void Ascolta()
    {
        _comandi.PointerPressed += (_, e) =>
        {
            var punto = e.GetCurrentPoint(_comandi);
            (_giu, _prima, _mosso) = (punto.Position, punto.Position, false);
            _comandi.Focus();
            e.Pointer.Capture(_comandi);
            if (e.ClickCount == 2 && _banco.Tocca(Dove(punto.Position)) is var (id, _))
            {
                _banco.Stacca(id);
                _giu = null;
            }
            else if (punto.Properties.IsLeftButtonPressed && _banco.Afferra(Dove(punto.Position)))
            {
                _comandi.Cursor = new(StandardCursorType.DragMove);
            }
        };
        _comandi.PointerMoved += (_, e) =>
        {
            var punto = e.GetCurrentPoint(_comandi);
            if (_giu is not { } giu || _prima is not { } prima)
            {
                _banco.Passa(Dove(punto.Position));
                _comandi.Cursor = new(_banco.Sotto is null ? StandardCursorType.Arrow : StandardCursorType.Hand);
                return;
            }

            var passo = punto.Position - prima;
            _mosso |= Math.Abs(punto.Position.X - giu.X) + Math.Abs(punto.Position.Y - giu.Y) > 4;
            _prima = punto.Position;
            if (!_mosso)
            {
                return;
            }

            if (_banco.Trascina)
            {
                _banco.Porta(Dove(punto.Position));
            }
            else if (punto.Properties.IsLeftButtonPressed)
            {
                _banco.Gira((float)passo.X, (float)passo.Y);
            }
            else
            {
                _banco.Sposta((float)passo.X, (float)passo.Y, (float)_comandi.Bounds.Height);
            }
        };
        _comandi.PointerReleased += (_, e) =>
        {
            if (_banco.Trascina)
            {
                _banco.Lascia();
            }
            else if (_giu is { } giu && !_mosso && e.InitialPressMouseButton == MouseButton.Left)
            {
                _banco.Scegli(_banco.Tocca(Dove(giu))?.Id);
            }

            (_giu, _prima) = (null, null);
            _comandi.Cursor = Cursor.Default;
        };
        _comandi.PointerCaptureLost += (_, _) =>
        {
            if (_banco.Trascina)
            {
                _banco.Lascia();
            }

            (_giu, _prima) = (null, null);
        };
        _comandi.PointerExited += (_, _) => _banco.Passa(null);
        _comandi.PointerWheelChanged += (_, e) => _banco.Ingrandisci((float)e.Delta.Y, Dove(e.GetPosition(_comandi)));
        _comandi.KeyDown += (_, e) =>
        {
            switch (e.Key)
            {
                case Key.R: Rimonta(); break;
                case Key.F: _banco.Inquadra(); break;
                case Key.Left: _banco.Gira(20, 0); break;
                case Key.Right: _banco.Gira(-20, 0); break;
                case Key.Up: _banco.Gira(0, 20); break;
                case Key.Down: _banco.Gira(0, -20); break;
                case Key.Delete when _banco.Scelto is { } id: _banco.Stacca(id); break;
                case Key.Escape: _banco.Scegli(null); break;
                default: return;
            }

            e.Handled = true;
        };
    }

    private void Rimonta()
    {
        _smonta.Value = 0;
        _banco.Smonta(0);
    }

    private string? Argomento(string nome) => Array.IndexOf(_argomenti, nome) is >= 0 and var i && i + 1 < _argomenti.Length ? _argomenti[i + 1] : null;

    protected override async void OnOpened(EventArgs e)
    {
        base.OnOpened(e);
        _aperta = DaAvvio;
        _motore.Avvia();
        _spt = new[] { Argomento("--spt"), File.Exists(Impostazioni) ? File.ReadAllText(Impostazioni).Trim() : null, @"F:\SPT", @"C:\SPT", @"D:\SPT" }.FirstOrDefault(Buona);
        _armi.SelectedIndex = int.TryParse(Argomento("--arma"), out var quale) ? quale : 1;
        if (_argomenti.Contains("--misura"))
        {
            while (_pronta == default)
            {
                await Task.Delay(100);
            }

            await Misurazione();
            Close();
        }
    }

    private static bool Buona(string? cartella) => cartella is not null && File.Exists(Path.Combine(cartella, "EscapeFromTarkov_Data", "StreamingAssets", "Windows", "Windows.json"));

    private async Task ScegliCartella()
    {
        var scelte = await StorageProvider.OpenFolderPickerAsync(new() { Title = "La cartella di SPT 5, quella che contiene EscapeFromTarkov_Data" });
        if (scelte.Count > 0 && scelte[0].TryGetLocalPath() is { } via)
        {
            if (Buona(via))
            {
                _spt = via;
                await File.WriteAllTextAsync(Impostazioni, via);
                await Carica();
            }
            else
            {
                Avvisa("In questa cartella non c'è SPT: serve quella che contiene EscapeFromTarkov_Data.");
            }
        }
    }

    private void Avvisa(string? testo) => (_avviso.Text, _avviso.IsVisible) = (testo, testo is not null);

    private async Task Carica()
    {
        if (_armi.SelectedItem is not Arma.Voce voce)
        {
            return;
        }

        if (_spt is not { } spt)
        {
            Avvisa("Non trovo SPT 5. Premi «Cartella di SPT…» in alto a destra.");
            return;
        }

        Avvisa("Leggo l'arma dalla tua copia del gioco…");
        try
        {
            var arma = await Task.Run(() => Arma.Leggi(spt, voce));
            _listaInCorso = true;
            _lista.ItemsSource = arma.Pezzi;
            _listaInCorso = false;
            _smonta.Value = 0;
            _banco.Mostra(arma);
            _daSegnare = true;
            _motore.Mostra(arma);
            Avvisa(arma.Disegni.Count == 0 ? "Non sono riuscito a leggere i modelli:\n" + string.Join("\n", arma.Problemi.Take(5)) : null);
            if (arma.Problemi.Count > 0)
            {
                Programma.Annota(string.Join("\n", arma.Problemi));
            }

            await Task.Delay(8000);
            if (_pronta == default)
            {
                Avvisa("Il disegno 3D non è partito su questa scheda video.\nMandami il file errori.txt che trovi nella cartella della prova.");
                Programma.Annota("Nessun fotogramma. " + _motore.Dettagli);
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException or InvalidOperationException or System.Text.Json.JsonException)
        {
            Avvisa("Non sono riuscito a leggere l'arma:\n" + e.Message);
        }
    }

    private void Disegnato()
    {
        var ora = _orologio.ElapsedTicks;
        _disegnati++;
        if (_misurando)
        {
            _tempi.Add((ora - _ultimo) * 1000.0 / Stopwatch.Frequency);
        }

        _ultimo = ora;
        if (_daSegnare && _banco.Arma is not null)
        {
            _daSegnare = false;
            if (_pronta == default)
            {
                _pronta = DaAvvio;
            }

            // After this frame: the engine has taken what it needs
            Dispatcher.UIThread.Post(() => _banco.Arma?.Libera(), DispatcherPriority.Background);
        }
    }

    private void Scrivi()
    {
        var ora = _orologio.Elapsed.TotalSeconds;
        if (ora - _lettura < 0.9 || _misurando)
        {
            return;
        }

        var fps = (_disegnati - _contati) / (ora - _lettura);
        (_contati, _lettura) = (_disegnati, ora);
        var l = _misure.Leggi();
        _nome.Text = _banco.Arma?.Pezzi.FirstOrDefault(p => p.Id == _banco.Scelto)?.Nome ?? "Nessun pezzo scelto";
        _numeri.Text = $"Fotogrammi al secondo: {fps:0}\nMemoria: {Misure.Lettura.Mb(l.Privata)}\nMemoria video: {Misure.Lettura.Mb(l.Video)}\n" +
            $"Scheda video: {Misure.Lettura.Per(l.Scheda)}\nProcessore: {Misure.Lettura.Per(l.Cpu)}\nArma pronta in: {_pronta.TotalSeconds:0.0} s";
    }

    /// <summary>Five seconds still, five turning, five taking it apart and back: the numbers go in a file next to the program.</summary>
    private async Task Misurazione()
    {
        if (_banco.Arma is null)
        {
            return;
        }

        _misura.IsEnabled = false;
        _misurando = true;
        _numeri.Text = "Misuro: non toccare\nil mouse per 15 secondi";
        var testo = new List<string>
        {
            $"{_motore.Nome}, {DateTime.Now:yyyy-MM-dd HH:mm}", _motore.Dettagli, $"Arma: {_banco.Arma.Nome}, {_banco.Triangoli} triangoli, {_banco.Arma.Disegni.Count} disegni",
            $"Finestra: {_comandi.Bounds.Width * RenderScaling:0} x {_comandi.Bounds.Height * RenderScaling:0}",
            $"Tarkov aperto: {(Process.GetProcessesByName("EscapeFromTarkov").Length > 0 ? "sì" : "no")}",
            string.Create(CultureInfo.InvariantCulture, $"Finestra aperta in {_aperta.TotalSeconds:0.00} s, arma pronta in {_pronta.TotalSeconds:0.00} s"),
        };
        await Task.Delay(1500);
        foreach (var (nome, passo) in new (string, Action<double>?)[] { ("Fermo", null), ("Gira", _ => _banco.Gira(-4, 0)), ("Smonta e rimonta", t => _smonta.Value = 50 - 50 * Math.Cos(t * Math.PI * 0.8)) })
        {
            _tempi.Clear();
            _misure.Leggi();
            var inizio = _orologio.Elapsed;
            while ((_orologio.Elapsed - inizio).TotalSeconds < 5)
            {
                passo?.Invoke((_orologio.Elapsed - inizio).TotalSeconds);
                await Task.Delay(8);
            }

            var l = _misure.Leggi();
            var ordinati = _tempi.Skip(1).Order().ToArray();
            testo.Add(string.Create(CultureInfo.InvariantCulture, $"{nome}: {_tempi.Count / 5.0:0} fotogrammi/s, mediano {(ordinati.Length > 0 ? ordinati[ordinati.Length / 2] : 0):0.0} ms, peggiore 1% {(ordinati.Length > 0 ? ordinati[(int)(ordinati.Length * 0.99)] : 0):0.0} ms, ") +
                $"memoria {Misure.Lettura.Mb(l.Privata)} (in uso {Misure.Lettura.Mb(l.Memoria)}), video {Misure.Lettura.Mb(l.Video)}, scheda {Misure.Lettura.Per(l.Scheda)}, scheda in tutto il PC {Misure.Lettura.Per(l.SchedaTutti)}, processore {Misure.Lettura.Per(l.Cpu)}");
        }

        Rimonta();
        _misurando = false;
        _misura.IsEnabled = true;
        testo.Add("");
        var file = Path.Combine(AppContext.BaseDirectory, "..", "misure.txt");
        try
        {
            await File.AppendAllLinesAsync(file, testo);
            _misura.Content = "Misurato: vedi misure.txt";
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            _misura.Content = "Non riesco a scrivere misure.txt";
        }

        Console.WriteLine(string.Join("\n", testo));
    }

    protected override void OnClosing(WindowClosingEventArgs e)
    {
        base.OnClosing(e);
        if (!e.Cancel)
        {
            _motore.Dispose();
            _misure.Dispose();
        }
    }
}
