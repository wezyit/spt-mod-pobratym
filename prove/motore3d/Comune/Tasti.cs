using Avalonia.Input;

namespace Prova;

public enum Azione
{
    Spara, Selettore, Caricatore, Leva, Fermo, Colpo, Libera, Dispositivi, ModoDispositivo, Visore, Bipiede, Calcio, Ingrandimento, Corridoio, Luci, Inceppa, Bossoli,
    Espulsione, LatoSelettore, Destra, Sinistra, Inquadra, Rimonta,
}

/// <summary>
/// Every key in one place: the guide, the tips and the window all read it from here, so letting people choose their own is a matter of changing this table.
/// </summary>
/// <param name="NelGioco">The game's own name for the same thing, as in its Control.ini: null when the game has nothing like it.</param>
/// <param name="Usando">True only with the weapon in use, false only taking it apart.</param>
public sealed record Tasto(Azione Azione, string Nome, Key Quale, KeyModifiers Con = KeyModifiers.None, string? NelGioco = null, string? Mouse = null, bool Usando = true)
{
    public static List<Tasto> Tutti { get; } =
    [
        // Same keys as the game's
        new(Azione.Selettore, "Selettore", Key.B, NelGioco: "ShootingMode", Mouse: "clic: sicura, singolo, raffica"),
        new(Azione.Caricatore, "Caricatore", Key.R, NelGioco: "ReloadWeapon", Mouse: "clic sullo sgancio, o trascinalo in giù. Clic per metterne uno pieno"),
        new(Azione.Dispositivi, "Accendi o spegni torce e laser", Key.T, NelGioco: "Tactical"),
        new(Azione.ModoDispositivo, "Modo successivo", Key.T, KeyModifiers.Control, "NextTacticalDevice"),
        new(Azione.Visore, "Visore notturno", Key.N, NelGioco: "ToggleGoggles"),
        new(Azione.Bipiede, "Apri o chiudi il bipiede", Key.V, KeyModifiers.Control, "ToggleBipods"),
        new(Azione.Calcio, "Calcio: posizione successiva", Key.L, KeyModifiers.Alt, "FoldStock"),
        // In the game these are on the mouse, or are not there at all
        new(Azione.Spara, "Grilletto", Key.Space, Mouse: "premi, o tieni premuto"),
        new(Azione.Ingrandimento, "Ingrandimento dell'ottica", Key.Z, Mouse: "Alt e tasto destro, come nel gioco"),
        new(Azione.Leva, "Leva di armamento (rack)", Key.C, Mouse: "trascinala indietro e lasciala"),
        new(Azione.Fermo, "Fermo dell'otturatore", Key.V, Mouse: "clic, lato sinistro"),
        new(Azione.Colpo, "Colpo al caricatore (tap)", Key.G, Mouse: "clic sul caricatore"),
        new(Azione.Libera, "Togli il pezzo incastrato", Key.X, Mouse: "clic, a otturatore bloccato e caricatore fuori"),
        new(Azione.Corridoio, "Corridoio di prova", Key.D0),
        new(Azione.Luci, "Luci spente", Key.U),
        new(Azione.Inceppa, "Inceppamento successivo", Key.I),
        new(Azione.Bossoli, "Pulisci i bossoli", Key.P),
        new(Azione.Espulsione, "Vista: finestra di espulsione", Key.D1),
        new(Azione.LatoSelettore, "Vista: selettore e fermo", Key.D2),
        new(Azione.Destra, "Vista: destra", Key.D3),
        new(Azione.Sinistra, "Vista: sinistra", Key.D4),
        new(Azione.Inquadra, "Inquadra", Key.F),
        new(Azione.Inquadra, "Inquadra", Key.F, Usando: false),
        new(Azione.Rimonta, "Rimonta", Key.R, Usando: false),
    ];

    public string Scritto => (Con == KeyModifiers.Control ? "Ctrl+" : Con == KeyModifiers.Alt ? "Alt+" : "") + (Quale switch
    {
        Key.Space => "Barra spaziatrice", >= Key.D0 and <= Key.D9 => ((char)('0' + (Quale - Key.D0))).ToString(), _ => Quale.ToString(),
    });

    public static string Di(Azione cosa) => "Tasto " + Tutti.First(t => t.Azione == cosa).Scritto;

    public static Azione? Trova(KeyEventArgs e, bool usando)
    {
        var tasto = e.Key is >= Key.NumPad0 and <= Key.NumPad9 ? Key.D0 + (e.Key - Key.NumPad0) : e.Key;
        return Tutti.FirstOrDefault(t => t.Quale == tasto && t.Con == (e.KeyModifiers & (KeyModifiers.Control | KeyModifiers.Alt)) && t.Usando == usando)?.Azione;
    }
}
