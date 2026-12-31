using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;

namespace Prova;

/// <summary>What a part can do, next to where it was clicked: its modes, the sight to look through, the brightness of the dot, and taking it off.</summary>
public sealed class Riquadro : Border
{
    private readonly Banco _banco;
    private readonly Action<Mira?> _mira;
    private readonly StackPanel _dentro = new() { Spacing = 8 };
    private int? _pezzo;
    private string? _scritto;
    private Point _dove;

    public Riquadro(Banco banco, Action<Mira?> mira)
    {
        (_banco, _mira) = (banco, mira);
        (Background, BorderBrush, BorderThickness, CornerRadius, Padding) = (Brush.Parse("#F01D1B17"), Brush.Parse("#5A5440"), new(1), new(6), new(14, 12));
        (HorizontalAlignment, VerticalAlignment, Width, IsVisible) = (HorizontalAlignment.Left, VerticalAlignment.Top, 290, false);
        Child = _dentro;
        banco.Cambiato += Riscrivi;
        SizeChanged += (_, _) => Metti();
        banco.MiraCambiata += () =>
        {
            // Out of the way of the sights
            if (banco.Mirando is not null)
            {
                _dove = new(0, 90);
                Metti();
            }
        };
    }

    public bool Aperto => _pezzo is not null;

    public void Apri(int pezzo, Point dove)
    {
        if (_banco.Arma?.Pezzi.FirstOrDefault(p => p.Id == pezzo) is not { Padre: not null })
        {
            Chiudi();
            return;
        }

        (_pezzo, _dove, _scritto) = (pezzo, dove, null);
        _banco.Aperto = pezzo;
        IsVisible = true;
        Riscrivi();
        Metti();
    }

    public void Chiudi()
    {
        if (_pezzo is not null)
        {
            (_pezzo, IsVisible) = (null, false);
            _banco.Aperto = null;
        }
    }

    // Beside the click and never out of the view
    private void Metti()
    {
        if (Parent is Control { Bounds: var b })
        {
            var x = _dove.X + 24 + Width < b.Width ? _dove.X + 24 : Math.Max(8, _dove.X - 24 - Width);
            Margin = new(x, Math.Clamp(_dove.Y - 30, 8, Math.Max(8, b.Height - Bounds.Height - 8)), 0, 0);
        }
    }

    private void Riscrivi()
    {
        if (_pezzo is not { } id)
        {
            return;
        }

        if (!_banco.Usa || _banco.Arma?.Pezzi.FirstOrDefault(p => p.Id == id) is not { } pezzo)
        {
            Chiudi();
            return;
        }

        var staccato = _banco.Staccato(id);
        var mira = _banco.Arma.Mire.FirstOrDefault(m => m.Pezzo == id);
        // The brightness is left out: rewriting would take the slider away from the hand
        var ora = $"{id} {staccato} {_banco.Modo(id)} {_banco.EAperto(id)} {_banco.Scatto(id)} {_banco.Mirando?.Pezzo} {_banco.Notturno} {_banco.MirePronte.Any(m => m.Pezzo == id)}";
        if (ora == _scritto)
        {
            return;
        }

        _scritto = ora;
        _dentro.Children.Clear();
        var chiudi = new Button { Content = "✕", Focusable = false, Background = Brushes.Transparent, Padding = new(8, 2), HorizontalAlignment = HorizontalAlignment.Right };
        ToolTip.SetTip(chiudi, "Chiudi (Esc)");
        chiudi.Click += (_, _) => Chiudi();
        DockPanel.SetDock(chiudi, Dock.Right);
        _dentro.Children.Add(new DockPanel { Children = { chiudi, Scritta(pezzo.Nome, 17, "#C2B87E", true) } });
        if (!staccato && _banco.Arma.Modi.TryGetValue(id, out var quanti) && quanti > 1)
        {
            var infrarossi = _banco.HaInfrarossi(id);
            _dentro.Children.Add(Scritta(mira is not null ? "Ingrandimento" : "Cosa accende", 14, "#A29C8A"));
            _dentro.Children.Add(Scelte(Enumerable.Range(0, quanti).Select(m => _banco.NomeModo(id, m)), _banco.Modo(id), m => _banco.ImpostaModo(id, m)));
            if (infrarossi)
            {
                _dentro.Children.Add(Scritta(_banco.Notturno ? "Laser e luce infrarossi adesso si vedono." : "Laser e luce infrarossi si vedono solo col visore notturno.", 14, "#E4DFD0"));
                _dentro.Children.Add(Pulsante(_banco.Notturno ? "Togli il visore notturno" : "Metti il visore notturno", () => _banco.Notturno = !_banco.Notturno));
            }
        }

        if (!staccato && _banco.Arma.Aperture.ContainsKey(id))
        {
            _dentro.Children.Add(Scritta("Gambe", 14, "#A29C8A"));
            _dentro.Children.Add(Scelte(["chiuse", "aperte"], _banco.EAperto(id) ? 1 : 0, m => _banco.Apri(id, m == 1)));
        }

        if (!staccato && _banco.Arma.Scatti.TryGetValue(id, out var scatti))
        {
            _dentro.Children.Add(Scritta("Lunghezza", 14, "#A29C8A"));
            _dentro.Children.Add(Scelte(scatti.Select((_, n) => n == 0 ? "tutto chiuso" : n == scatti.Length - 1 ? "tutto fuori" : $"{n + 1}"), _banco.Scatto(id), m => _banco.Allunga(id, m)));
        }

        if (!staccato && mira is { Segno: not null })
        {
            var quanto = Scritta("", 14, "#A29C8A");
            void Scrivi() => quanto.Text = _banco.Luminosita(id) is > 0 and var l ? $"Luminosità del punto: {l} di {Banco.LuminositaMassima}" : "Luminosità del punto: spento";
            Scrivi();
            var cursore = new Slider { Minimum = 0, Maximum = Banco.LuminositaMassima, TickFrequency = 1, IsSnapToTickEnabled = true, Value = _banco.Luminosita(id), Focusable = false };
            cursore.PropertyChanged += (_, e) =>
            {
                if (e.Property == RangeBase.ValueProperty)
                {
                    _banco.ImpostaLuminosita(id, (int)Math.Round(cursore.Value));
                    Scrivi();
                }
            };
            _dentro.Children.Add(quanto);
            _dentro.Children.Add(cursore);
        }

        var fila = new WrapPanel { ItemSpacing = 6, LineSpacing = 6, Margin = new(0, 4, 0, 0) };
        if (mira is not null && _banco.MirePronte.Contains(mira))
        {
            fila.Children.Add(Pulsante(_banco.Mirando?.Pezzo == id ? "Torna al banco" : "Guarda dentro", () => _mira(mira)));
        }
        else if (!staccato && _banco.Arma.Fonti.Any(f => f.Pezzo == id) && _banco.Mirando is null)
        {
            fila.Children.Add(Pulsante("Prova nel corridoio", () => _mira(_banco.DaDietro)));
        }

        fila.Children.Add(Pulsante(staccato ? "Rimonta" : "Stacca", () => { _banco.Stacca(id); Chiudi(); }));
        _dentro.Children.Add(fila);
    }

    // One of several, with the one in use lit
    private static WrapPanel Scelte(IEnumerable<string> nomi, int adesso, Action<int> cosa)
    {
        var fila = new WrapPanel { ItemSpacing = 6, LineSpacing = 6 };
        foreach (var (nome, m) in nomi.Select((n, m) => (n, m)))
        {
            var b = new ToggleButton { Content = char.ToUpper(nome[0]) + nome[1..], IsChecked = m == adesso, Focusable = false };
            b.Click += (_, _) => { b.IsChecked = m == adesso; cosa(m); };
            fila.Children.Add(b);
        }

        return fila;
    }

    private static TextBlock Scritta(string testo, double grande, string colore, bool forte = false) => new()
    {
        Text = testo, FontSize = grande, Foreground = Brush.Parse(colore), FontWeight = forte ? FontWeight.SemiBold : FontWeight.Normal, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center,
    };

    private static Button Pulsante(string testo, Action cosa)
    {
        var b = new Button { Content = testo, Focusable = false };
        b.Click += (_, _) => cosa();
        return b;
    }
}
