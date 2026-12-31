using System.Diagnostics;
using System.Globalization;
using System.Numerics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Controls.Primitives;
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
    private readonly Suoni _suoni = new();
    private readonly CheckBox _muto = new() { Content = "Suoni", IsChecked = true, Focusable = false };
    private readonly RadioButton _usa = new() { Content = "Usa l'arma", IsChecked = true, GroupName = "modo" }, _apri = new() { Content = "Smonta", GroupName = "modo" };
    private readonly ComboBox _velocita = new() { ItemsSource = new[] { "Velocità vera", "Rallentata 5 volte", "Rallentata 25 volte" }, SelectedIndex = 0, MinWidth = 180 };
    private readonly ComboBox _guasto = new() { ItemsSource = new[] { "Nessuno", "Colpo difettoso", "Caricatore non agganciato", "Bossolo incastrato", "Doppia alimentazione", "Bossolo incollato in canna", "A caso, ogni tanto" }, SelectedIndex = 0, MinWidth = 200 };
    private readonly TextBlock _racconto = new() { FontSize = 18, Foreground = Testo, TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock _suggerimento = new() { FontSize = 16, Foreground = Cachi, HorizontalAlignment = HorizontalAlignment.Center };
    private readonly TextBlock _passi = new() { FontSize = 16, FontWeight = FontWeight.SemiBold, Foreground = Testo, HorizontalAlignment = HorizontalAlignment.Center };
    private readonly ComboBox _qualita = new() { ItemsSource = new[] { "Qualità automatica", "Alta", "Media", "Leggera" }, SelectedIndex = 0, MinWidth = 190 };
    private readonly List<string> _tappe = [];
    private readonly WrapPanel _mire = new() { ItemSpacing = 8, LineSpacing = 8, Margin = new(0, 0, 0, 12) };
    private readonly WrapPanel _accessori = new() { ItemSpacing = 8, LineSpacing = 8, Margin = new(0, 0, 0, 12) };
    private readonly ToggleButton _buio = new() { Content = "Luci spente", Focusable = false, FontSize = 15 }, _notte = new() { Content = "Visore notturno", Focusable = false, FontSize = 15 },
        _corridoio = new() { Content = "Corridoio di prova", Focusable = false, FontSize = 15 };
    private readonly Riquadro _riquadro;
    private readonly CheckBox _aiuta = new() { Content = "Suggerimenti", IsChecked = true, Focusable = false };
    private readonly TextBlock _colpi = new() { FontSize = 16, FontWeight = FontWeight.SemiBold, Foreground = Testo, VerticalAlignment = VerticalAlignment.Center, Width = 420 };
    private readonly List<double> _tempi = [];
    private readonly Stopwatch _orologio = Stopwatch.StartNew();
    private long _ultimo;
    private int _disegnati, _contati;
    private TimeSpan _aperta, _pronta;
    private double _lettura;
    private bool _daSegnare, _listaInCorso, _misurando, _guastoInCorso;
    private string? _spt;
    private Point? _giu, _prima;
    private int? _ultimaMira;
    private bool _mosso, _spazio, _tiene, _doppio;
    private Action _caricata = () => { };
    private readonly IDisposable _ognuno;

    private static TimeSpan DaAvvio => DateTime.Now - Process.GetCurrentProcess().StartTime;
    private static string Impostazioni => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ProvaMotore3D.txt");

    public Finestra(Func<Banco, IMotore> crea, string[] argomenti)
    {
        _argomenti = argomenti;
        _motore = crea(_banco);
        _riquadro = new(_banco, Mira);
        Title = $"Prova 3D: {_motore.Nome}";
        (Width, Height, MinWidth, MinHeight) = (1440, 860, 900, 560);
        if (argomenti.Contains("--piccola"))
        {
            (Width, Height) = (900, 560);
        }

        Background = Fondo;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;

        _lista.ItemTemplate = new FuncDataTemplate<Pezzo>((p, _) => new TextBlock { Text = p?.Nome, FontSize = 15, Foreground = Testo });
        _armi.ItemTemplate = new FuncDataTemplate<Arma.Voce>((v, _) => new TextBlock { Text = v?.Nome });
        _armi.ItemsSource = Arma.Elenco();
        var tutto = new Button { Content = "Rimonta" };
        var casa = new Button { Content = "Inquadra" };
        ToolTip.SetTip(casa, Tasto.Di(Azione.Inquadra));
        ToolTip.SetTip(tutto, Tasto.Di(Azione.Rimonta));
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
        Metti(_usa, Dock.Left);
        Metti(_apri, Dock.Left);
        ToolTip.SetTip(_aiuta, "Spento: l'inceppamento lo riconosci e lo risolvi da te");
        Metti(_muto, Dock.Right);
        Metti(_aiuta, Dock.Right);
        var tray = new Button { Content = "Chiudi nel tray", Focusable = false };
        ToolTip.SetTip(tray, "Toglie dalla memoria la finestra e l'arma. Per riaprire: l'icona vicino all'orologio");
        tray.Click += (_, _) => NelTray();
        Metti(tray, Dock.Right);
        Metti(_cartella, Dock.Right);
        Metti(_misura, Dock.Right);
        Metti(_qualita, Dock.Right);

        TextBlock Etichetta(string testo) => new() { Text = testo, FontSize = 15, Foreground = Testo, VerticalAlignment = VerticalAlignment.Center };
        WrapPanel Fila(params Control[] cose)
        {
            var fila = new WrapPanel { ItemSpacing = 12, LineSpacing = 8, Margin = new(16, 10), HorizontalAlignment = HorizontalAlignment.Center };
            fila.Children.AddRange(cose);
            return fila;
        }

        Button Pulsante(string testo, string? tasto, Action cosa)
        {
            var b = new Button { Content = testo, Focusable = false };
            b.Click += (_, _) => cosa();
            ToolTip.SetTip(b, tasto);
            return b;
        }

        var perSmontare = Fila(Etichetta("Smonta"), _smonta, tutto, casa);
        ToolTip.SetTip(_guasto, Tasto.Di(Azione.Inceppa));
        var perUsare = Fila(_colpi, Pulsante("Da capo", "Rimonta tutto e ricarica", _banco.DaCapo), Pulsante("Pulisci i bossoli", Tasto.Di(Azione.Bossoli), _banco.PulisciBossoli), Etichetta("Inceppa al prossimo colpo"), _guasto, _velocita);
        ToolTip.SetTip(_buio, Tasto.Di(Azione.Luci));
        ToolTip.SetTip(_notte, $"{Tasto.Di(Azione.Visore)}. Si vedono anche laser e luci infrarosse");
        ToolTip.SetTip(_corridoio, $"{Tasto.Di(Azione.Corridoio)}. L'arma vista da dietro, con le sagome a 10, 25, 50 e 100 metri");
        _corridoio.Click += (_, _) => VaiInCorridoio();
        _banco.Cambiato += () =>
        {
            // The night vision can be put on also from the box of a laser
            (_notte.IsChecked, _buio.IsChecked) = (_banco.Notturno, _banco.Buio);
        };
        _buio.IsCheckedChanged += (_, _) => _banco.Buio = _buio.IsChecked == true;
        _notte.IsCheckedChanged += (_, _) => _banco.Notturno = _notte.IsChecked == true;
        var basso = new Panel { Children = { perSmontare, perUsare } };

        // What there is to use, then what each control does and its key
        var guida = new StackPanel { Margin = new(16, 14), Spacing = 4 };
        void Titolo(string testo) => guida.Children.Add(new TextBlock { Text = testo, FontSize = 15, FontWeight = FontWeight.SemiBold, Foreground = Cachi, Margin = new(0, 0, 0, 4) });
        Titolo("Accessori");
        guida.Children.Add(_accessori);
        Titolo("Mira con");
        guida.Children.Add(_mire);
        Titolo("Guarda da");
        guida.Children.Add(new WrapPanel
        {
            ItemSpacing = 8, LineSpacing = 8, Margin = new(0, 0, 0, 12),
            Children =
            {
                Pulsante("Finestra di espulsione", Tasto.Di(Azione.Espulsione), () => _banco.Guarda(true, true)), Pulsante("Selettore e fermo", Tasto.Di(Azione.LatoSelettore), () => _banco.Guarda(false, true)),
                Pulsante("Destra", Tasto.Di(Azione.Destra), () => _banco.Guarda(true, false)), Pulsante("Sinistra", Tasto.Di(Azione.Sinistra), () => _banco.Guarda(false, false)),
            },
        });
        Titolo("Con il mouse");
        void Frase(string testo) => guida.Children.Add(new TextBlock { Text = testo, FontSize = 14, Foreground = Testo, TextWrapping = TextWrapping.Wrap, Margin = new(0, 0, 0, 8) });
        Frase("Clic su un accessorio: cosa sa fare");
        Frase("Doppio clic: stacca o rimonta");
        Frase("Clic destro: mira, e di nuovo per tornare al banco");
        Frase("Clic destro con la leva tirata: blocca l'otturatore aperto, o batte il calcio a terra");
        Titolo("Tasti");
        foreach (var t in Tasto.Tutti.Where(t => t.Usando && t.Azione < Azione.Espulsione))
        {
            guida.Children.Add(new TextBlock { Text = $"{t.Scritto}   {t.Nome}", FontSize = 14, FontWeight = FontWeight.SemiBold, Foreground = Testo, TextWrapping = TextWrapping.Wrap });
            if (t.Mouse is { } mouse)
            {
                Frase(mouse);
            }
        }

        var parole = new Border { Background = Pannello, BorderBrush = Riga, BorderThickness = new(0, 1, 0, 1), Padding = new(16, 8), Child = new StackPanel { Spacing = 2, Children = { _racconto, _passi, _suggerimento } } };

        var numeri = new Border { Background = Brush.Parse("#D01D1B17"), BorderBrush = Riga, BorderThickness = new(1), CornerRadius = new(4), Padding = new(14, 10), Margin = new(14),
            HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, IsHitTestVisible = false,
            Child = new StackPanel { Spacing = 6, Children = { _nome, _numeri } } };
        var aiuto = new TextBlock { FontSize = 14, Foreground = Spento, Margin = new(16, 12), VerticalAlignment = VerticalAlignment.Bottom, IsHitTestVisible = false,
            Text = "" };
        const string AiutoSmonta = "Trascina: gira   ·   Tasto destro: sposta   ·   Rotella: ingrandisci   ·   Clic: scegli   ·   Trascina il pezzo scelto: staccalo   ·   Doppio clic: stacca o rimetti", AiutoUsa = "Trascina: gira   ·   Tasto destro: sposta   ·   Rotella: ingrandisci   ·   Clic su un accessorio: cosa sa fare   ·   Clic destro: mira",
            AiutoMira = "Trascina: punta   ·   Tasto destro: sposta l'occhio   ·   Rotella: avvicina o allontana l'occhio   ·   Spazio: spara   ·   Clic destro o Esc: torna al banco";

        var alto3D = new WrapPanel { ItemSpacing = 8, LineSpacing = 8, Margin = new(14, 14, 240, 0), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, Children = { _notte, _buio, _corridoio } };
        var fianco = new Border { Background = Pannello, BorderBrush = Riga, BorderThickness = new(0, 1, 1, 1), Width = 230, Child = new Panel { Children = { _lista, new ScrollViewer { Content = guida } } } };
        var scorri = (Control)((Panel)fianco.Child!).Children[1];
        var griglia = new Grid { RowDefinitions = new("Auto,Auto,*,Auto"), ColumnDefinitions = new("Auto,*") };
        var centro = new Panel { ClipToBounds = true, Children = { _motore.Vista, _comandi, aiuto, numeri, alto3D, _avviso, _riquadro } };
        foreach (var (c, r, col, span) in new (Control, int, int, int)[] { (alto, 0, 0, 2), (parole, 1, 0, 2), (fianco, 2, 0, 1), (centro, 2, 1, 1), (basso, 3, 0, 2) })
        {
            Grid.SetRow(c, r);
            Grid.SetColumn(c, col);
            Grid.SetColumnSpan(c, span);
            griglia.Children.Add(c);
        }

        Content = griglia;
        void Aggiorna()
        {
            var usa = _banco.Usa;
            (_lista.IsVisible, scorri.IsVisible, perSmontare.IsVisible, perUsare.IsVisible, parole.IsVisible) = (!usa, usa, !usa, usa, usa);
            numeri.IsVisible = _banco.Mirando is null;
            alto3D.IsVisible = usa;
            _corridoio.IsChecked = _banco.Mirando is not null;
            _corridoio.Content = _banco.Mirando is null ? "Corridoio di prova" : "Torna al banco";
            aiuto.Text = _banco.Mirando is not null ? AiutoMira : usa ? AiutoUsa : AiutoSmonta;
            _usa.IsEnabled = _motore.Completo && _banco.Arma?.Congegno is not null;
        }

        void Cambia(bool usa)
        {
            _banco.Modo(usa && _motore.Completo);
            _guasto.SelectedIndex = 0;
            Aggiorna();
        }

        _banco.MiraCambiata += Aggiorna;
        _usa.IsCheckedChanged += (_, _) => Cambia(_usa.IsChecked == true);
        _caricata = () =>
        {
            Cambia(_usa.IsChecked == true);
            _riquadro.Chiudi();
            _accessori.Children.Clear();
            foreach (var p in _banco.Arma?.Pezzi.Where(p => _banco.Arma.Modi.ContainsKey(p.Id) || _banco.Arma.Aperture.ContainsKey(p.Id) || _banco.Arma.Scatti.ContainsKey(p.Id) || _banco.Arma.Mire.Any(m => m.Pezzo == p.Id && m.Segno is not null)) ?? [])
            {
                _accessori.Children.Add(Pulsante(p.Nome, "Cosa sa fare", () => _riquadro.Apri(p.Id, new(0, 90))));
            }

            _mire.Children.Clear();
            var tasto = 5;
            foreach (var mira in (_banco.Arma?.Mire ?? []).Append(_banco.DaDietro).OfType<Mira>())
            {
                _mire.Children.Add(Pulsante(mira.Nome, $"Tasto {tasto++}", () => Mira(mira)));
            }

            if (_banco.Usa)
            {
                _banco.Guarda(true, false);
            }
        };
        _velocita.SelectionChanged += (_, _) => _banco.Velocita = _velocita.SelectedIndex switch { 1 => 0.2f, 2 => 0.04f, _ => 1 };
        _guasto.SelectionChanged += (_, _) =>
        {
            if (!_guastoInCorso)
            {
                _banco.Fai(m => (m.ACaso, m.Prossimo) = _guasto.SelectedIndex == 6 ? (true, Guasto.Nessuno) : (false, (Guasto)_guasto.SelectedIndex));
                _comandi.Focus();
            }
        };
        _motore.Tappa += nome =>
        {
            var l = _misure.Leggi();
            _tappe.Add($"{nome}: memoria {Misure.Lettura.Mb(l.Privata)}, video {Misure.Lettura.Mb(l.Video)}");
        };
        _qualita.SelectionChanged += async (_, _) =>
        {
            _motore.Scelta = _qualita.SelectedIndex > 0 ? Qualita.Tutte[_qualita.SelectedIndex - 1] : null;
            await Carica();
        };
        _muto.IsCheckedChanged += (_, _) => _suoni.Silenzio = _muto.IsChecked != true;
        _banco.Suona += (cosa, forte) => _suoni.Suona(cosa, _banco.Velocita, forte);
        Aggiorna();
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
        _ognuno = DispatcherTimer.Run(() => { Scrivi(); return true; }, TimeSpan.FromSeconds(1));
    }

    // A second time goes back to the bench
    private void Mira(Mira? quale)
    {
        if (quale is not null && _banco.Mirando?.Nome != quale.Nome && (quale.Pezzo < 0 || _banco.MirePronte.Any(m => m.Pezzo == quale.Pezzo)))
        {
            _banco.Mirate(quale);
            _ultimaMira = quale.Pezzo >= 0 ? quale.Pezzo : _ultimaMira;
        }
        else
        {
            _banco.Mirate(null);
        }
    }

    private void VaiInCorridoio() => Mira(_banco.Mirando ?? _banco.DaDietro);

    // As the right button does in the game: up to the eye, and down again
    private void MiraConLUltima()
    {
        var pronte = _banco.MirePronte.ToArray();
        Mira(_banco.Mirando ?? pronte.FirstOrDefault(m => m.Pezzo == _ultimaMira) ?? pronte.FirstOrDefault() ?? _banco.DaDietro);
    }

    private Vector2 Dove(Point p) => new((float)(p.X / _comandi.Bounds.Width * 2 - 1), (float)(1 - p.Y / _comandi.Bounds.Height * 2));

    private void Ascolta()
    {
        _comandi.PointerPressed += (_, e) =>
        {
            var punto = e.GetCurrentPoint(_comandi);
            if (_banco.ManoOccupata)
            {
                if (punto.Properties.PointerUpdateKind == PointerUpdateKind.RightButtonPressed)
                {
                    _banco.AltraMano();
                }

                return;
            }

            (_giu, _prima, _mosso, _doppio) = (punto.Position, punto.Position, false, e.ClickCount == 2);
            _comandi.Focus();
            e.Pointer.Capture(_comandi);
            if (_banco.Usa)
            {
                if (punto.Properties.IsLeftButtonPressed)
                {
                    if (!_banco.Premi(Dove(punto.Position)) && e.ClickCount == 2 && _banco.Tocca(Dove(punto.Position)) is var (quale, _, _))
                    {
                        _riquadro.Chiudi();
                        _banco.Stacca(quale);
                    }
                }
            }
            else if (e.ClickCount == 2 && _banco.Tocca(Dove(punto.Position)) is var (id, _, _))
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
            // With one button already down, Avalonia tells of the second as a movement
            if (_banco.ManoOccupata && punto.Properties.PointerUpdateKind == PointerUpdateKind.RightButtonPressed)
            {
                _banco.AltraMano();
                return;
            }

            if (_giu is not { } giu || _prima is not { } prima)
            {
                _banco.Passa(Dove(punto.Position));
                _comandi.Cursor = new(_banco.Sotto is null && _banco.SottoComando is null ? StandardCursorType.Arrow : StandardCursorType.Hand);
                return;
            }

            var passo = punto.Position - prima;
            _mosso |= Math.Abs(punto.Position.X - giu.X) + Math.Abs(punto.Position.Y - giu.Y) > 4;
            _prima = punto.Position;
            if (!_mosso)
            {
                return;
            }

            if (_banco.ManoOccupata)
            {
                _banco.Muovi(Dove(punto.Position));
            }
            else if (_banco.Trascina)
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
            if (_banco.ManoOccupata && e.GetCurrentPoint(_comandi).Properties.IsLeftButtonPressed)
            {
                // Only the other hand let go. Avalonia frees the mouse at any button: the first one still holds
                _tiene = true;
                return;
            }

            if (_banco.ManoOccupata)
            {
                _banco.Molla(_mosso);
            }
            else if (_banco.Usa)
            {
                // A click without dragging: the box of that part, or the sights
                if (_giu is { } qui && !_mosso && !_doppio)
                {
                    if (e.InitialPressMouseButton == MouseButton.Left)
                    {
                        if (_banco.Tocca(Dove(qui)) is var (quale, _, _))
                        {
                            _riquadro.Apri(quale, qui);
                        }
                        else
                        {
                            _riquadro.Chiudi();
                        }
                    }
                    else if (e.InitialPressMouseButton == MouseButton.Right && e.KeyModifiers.HasFlag(KeyModifiers.Alt))
                    {
                        Esegui(Azione.Ingrandimento);
                    }
                    else if (e.InitialPressMouseButton == MouseButton.Right)
                    {
                        MiraConLUltima();
                    }
                }
            }
            else if (_banco.Trascina)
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
        _comandi.PointerCaptureLost += (_, e) =>
        {
            if (_tiene)
            {
                _tiene = false;
                var mouse = e.Pointer;
                Dispatcher.UIThread.Post(() => mouse.Capture(_comandi));
                return;
            }

            _banco.Molla(true);
            if (_banco.Trascina)
            {
                _banco.Lascia();
            }

            (_giu, _prima) = (null, null);
        };
        _comandi.PointerExited += (_, _) => _banco.Passa(null);
        _comandi.PointerWheelChanged += (_, e) => _banco.Ingrandisci((float)e.Delta.Y, Dove(e.GetPosition(_comandi)));
        KeyUp += (_, e) =>
        {
            if (_spazio && e.Key == Tasto.Tutti.First(t => t.Azione == Azione.Spara).Quale)
            {
                _spazio = false;
                _banco.Fai(m => m.LasciaGrilletto());
                e.Handled = true;
            }
        };
        _comandi.KeyDown += (_, e) =>
        {
            if (Tasto.Trova(e, _banco.Usa) is { } azione)
            {
                Esegui(azione);
                e.Handled = true;
                return;
            }

            switch (e.Key)
            {
                case >= Key.D5 and <= Key.D9 when _banco.Usa: Mira((_banco.Arma?.Mire ?? []).Append(_banco.DaDietro).ElementAtOrDefault(e.Key - Key.D5)); break;
                case Key.Escape when _riquadro.Aperto: _riquadro.Chiudi(); break;
                case Key.Escape when _banco.Mirando is not null: _banco.Mirate(null); break;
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

    private void Esegui(Azione cosa)
    {
        switch (cosa)
        {
            case Azione.Spara:
                if (!_spazio)
                {
                    _spazio = true;
                    _banco.Fai(m => m.PremiGrilletto());
                }

                break;
            case Azione.Selettore: _banco.Fai(m => m.CambiaSelettore()); break;
            case Azione.Caricatore: _banco.Fai(m => { if (m.Inserito) { m.SganciaCaricatore(); } else { m.RimettiCaricatore(); } }); break;
            case Azione.Leva: _banco.Scarrella(); break;
            case Azione.Fermo: _banco.Fai(m => m.PremiFermo()); break;
            case Azione.Colpo: _banco.Fai(m => m.Batti()); break;
            case Azione.Libera: _banco.Fai(m => m.TogliIncastro()); break;
            case Azione.Dispositivi: _banco.AccendiSpegni(); break;
            case Azione.ModoDispositivo: _banco.ModoSuccessivo(); break;
            case Azione.Bipiede when _banco.Arma?.Aperture.Keys.Cast<int?>().FirstOrDefault() is { } gambe: _banco.Apri(gambe, !_banco.EAperto(gambe)); break;
            case Azione.Calcio when _banco.Arma?.Scatti.Keys.Cast<int?>().FirstOrDefault() is { } calcio: _banco.Allunga(calcio, (_banco.Scatto(calcio) + 1) % _banco.Arma.Scatti[calcio].Length); break;
            case Azione.Visore: _banco.Notturno = !_banco.Notturno; break;
            case Azione.Ingrandimento when _banco.Ingrandimenti is { } ottica: _banco.CambiaModo(ottica); break;
            case Azione.Corridoio: VaiInCorridoio(); break;
            case Azione.Luci: _banco.Buio = !_banco.Buio; break;
            case Azione.Inceppa: _guasto.SelectedIndex = (_guasto.SelectedIndex + 1) % _guasto.ItemCount; break;
            case Azione.Bossoli: _banco.PulisciBossoli(); break;
            case Azione.Espulsione: _banco.Guarda(true, true); break;
            case Azione.LatoSelettore: _banco.Guarda(false, true); break;
            case Azione.Destra: _banco.Guarda(true, false); break;
            case Azione.Sinistra: _banco.Guarda(false, false); break;
            case Azione.Inquadra: _banco.Inquadra(); break;
            case Azione.Rimonta: Rimonta(); break;
        }
    }

    /// <summary>
    /// Only a small process stays by the clock and this one ends. Hiding or closing the window isn't enough: the graphics driver
    /// and Avalonia keep most of what they took for as long as the process lives.
    /// </summary>
    private void NelTray()
    {
        var l = _misure.Leggi();
        var chiusa = $"{Misure.Lettura.Mb(l.Privata)} (in uso {Misure.Lettura.Mb(l.Memoria)}), memoria video {Misure.Lettura.Mb(l.Video)}";
        using var _ = Process.Start(new ProcessStartInfo(Environment.ProcessPath!, [Tray.Parola, chiusa, .. _argomenti]) { UseShellExecute = false });
        Close();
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
        _qualita.SelectedIndex = int.TryParse(Argomento("--qualita"), out var q) ? q : 0;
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
            _caricata();
            _ = Task.Run(() => _suoni.Leggi(spt));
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
        Dispatcher.UIThread.Post(Racconta, DispatcherPriority.Default);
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

    private void Racconta()
    {
        if (!_banco.Usa || _banco.Meccanica is not { } m)
        {
            return;
        }

        // Only when something changes: writing the same words would redraw the window
        static void Metti(TextBlock dove, string testo)
        {
            if (dove.Text != testo)
            {
                dove.Text = testo;
            }
        }

        var aiuta = _aiuta.IsChecked == true;
        Metti(_racconto, aiuta || !m.Procedura.Any() ? m.Racconto : "Non spara. Guarda l'arma e risolvi.");
        Metti(_passi, aiuta ? string.Join("     ", m.Procedura.Select(p => (p.Fatto ? "✓ " : "○ ") + p.Passo)) is { Length: > 0 } passi ? passi : " " : " ");
        Metti(_suggerimento, _banco.Aiuto ?? " ");
        Metti(_colpi, $"Caricatore {(m.Inserito ? m.Colpi.ToString(CultureInfo.InvariantCulture) : "fuori")}   ·   Canna {(m.Camera switch { _ when !m.Assetto.Canna => "smontata", Camera.Vuota => "vuota", Camera.Bossolo => "bossolo", _ => "1" })}   ·   {(m.Selettore switch { Selettore.Sicura => "In sicura", Selettore.Singolo => "Colpo singolo", _ => "Raffica" })}");
        if (!m.ACaso && _guasto.SelectedIndex != (int)m.Prossimo)
        {
            _guastoInCorso = true;
            _guasto.SelectedIndex = (int)m.Prossimo;
            _guastoInCorso = false;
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
        _nome.IsVisible = !_banco.Usa;
        _nome.Text = _banco.Arma?.Pezzi.FirstOrDefault(p => p.Id == _banco.Scelto)?.Nome ?? "Nessun pezzo scelto";
        _numeri.Text = $"Qualità: {_motore.InUso?.Nome}\nFotogrammi al secondo: {fps:0}\nMemoria: {Misure.Lettura.Mb(l.Privata)}\nMemoria video: {Misure.Lettura.Mb(l.Video)}\n" +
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
        var usava = _banco.Usa;
        _apri.IsChecked = true;
        _misurando = true;
        _numeri.Text = "Misuro: non toccare\nil mouse per 15 secondi";
        var testo = new List<string>
        {
            $"{_motore.Nome}, {DateTime.Now:yyyy-MM-dd HH:mm}", _motore.Dettagli, $"Qualità: {_motore.InUso?.Nome}{(_motore.Scelta is null ? " (scelta da sola)" : "")}", $"Arma: {_banco.Arma.Nome}, {_banco.Triangoli} triangoli, {_banco.Arma.Disegni.Count} disegni",
            $"Finestra: {_comandi.Bounds.Width * RenderScaling:0} x {_comandi.Bounds.Height * RenderScaling:0}",
            $"Tarkov aperto: {(Process.GetProcessesByName("EscapeFromTarkov").Length > 0 ? "sì" : "no")}",
            string.Create(CultureInfo.InvariantCulture, $"Finestra aperta in {_aperta.TotalSeconds:0.00} s, arma pronta in {_pronta.TotalSeconds:0.00} s"),
        };
        testo.AddRange(_tappe);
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
        _usa.IsChecked = usava;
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

        _tappe.Clear();
        Console.WriteLine(string.Join("\n", testo));
    }

    protected override void OnClosing(WindowClosingEventArgs e)
    {
        base.OnClosing(e);
        if (!e.Cancel)
        {
            _ognuno.Dispose();
            _motore.Dispose();
            _suoni.Dispose();
            _misure.Dispose();
        }
    }
}
