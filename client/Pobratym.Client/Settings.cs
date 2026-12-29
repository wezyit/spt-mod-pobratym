using System.Globalization;
using BepInEx.Configuration;
using UnityEngine;

namespace Pobratym.Client;

/// <summary>Settings shown in the in-game F12 menu.</summary>
public sealed class Settings(ConfigFile file)
{
    private const string Voice = "1. Voce";
    private const string Scavs = "2. Scav";
    private const string Team = "3. Compagni";

    public readonly ConfigEntry<KeyCode> TalkKey = file.Bind(Voice, "Tasto per parlare", KeyCode.J,
        "Tienilo premuto mentre parli a uno scav o ai compagni.");

    public readonly ConfigEntry<bool> OpenMic = file.Bind(Voice, "Microfono sempre attivo", false,
        "Parli senza premere tasti. Il microfono si apre solo quando c'è qualcuno che può sentirti: uno scav vicino o un compagno.");

    public readonly ConfigEntry<float> OpenMicThreshold = file.Bind(Voice, "Soglia del microfono", 0.02f,
        new ConfigDescription("Solo col microfono sempre attivo: alzala se si attiva con i rumori.", new AcceptableValueRange<float>(0.002f, 0.2f)));

    public readonly ConfigEntry<string> Language = file.Bind(Voice, "Lingua", CultureInfo.InstalledUICulture.TwoLetterISOLanguageName,
        "Lingua in cui parli, con due lettere: it, en, de...");

    public readonly ConfigEntry<bool> UseAi = file.Bind(Voice, "Usa l'AI per capire le frasi", true,
        "Se è spento, gli scav capiscono solo le frasi più comuni in italiano e inglese.");

    public readonly ConfigEntry<bool> GamePhrases = file.Bind(Voice, "Usa anche le frasi del gioco", true,
        "Anche le frasi del menu del gioco (cessate il fuoco, collaborazione, fermo...) trattano con gli scav.");

    public readonly ConfigEntry<bool> Voices = file.Bind(Voice, "Voce degli scav", true,
        "Gli scav dicono le battute ad alta voce nella tua lingua. Se è spento, usano solo le frasi del gioco.");

    public readonly ConfigEntry<float> VoiceVolume = file.Bind(Voice, "Volume della voce", 1f,
        new ConfigDescription("Volume delle battute dette dagli scav.", new AcceptableValueRange<float>(0f, 1f)));

    public readonly ConfigEntry<bool> LipSync = file.Bind(Voice, "Labiale", true,
        "La bocca degli scav si muove mentre parlano, se non hanno il viso coperto.");

    public readonly ConfigEntry<float> HearingRange = file.Bind(Scavs, "Distanza di ascolto", 40f,
        new ConfigDescription("Metri entro cui uno scav ti sente parlare.", new AcceptableValueRange<float>(5f, 100f)));

    public readonly ConfigEntry<float> Leniency = file.Bind(Scavs, "Disponibilità", 0f,
        new ConfigDescription("Da -1 (quasi mai d'accordo) a 1 (quasi sempre).", new AcceptableValueRange<float>(-1f, 1f)));

    public readonly ConfigEntry<bool> Teammates = file.Bind(Team, "Compagni in raid", true,
        "I compagni attivi entrano in raid con te, quando giochi col tuo PMC. Vale dal raid successivo.");
}
