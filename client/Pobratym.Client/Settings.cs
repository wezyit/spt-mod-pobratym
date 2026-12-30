using BepInEx.Configuration;
using UnityEngine;

namespace Pobratym.Client;

/// <summary>Settings shown in the in-game F12 menu.</summary>
public sealed class Settings(ConfigFile file)
{
    private const string Voice = "1. Voce";
    private const string Scavs = "2. Scav";
    private const string Team = "3. Compagni";

    public readonly ConfigEntry<bool> OpenMic = file.Bind(Voice, "Microfono sempre attivo", false,
        "Parli senza premere tasti. Ti sente chi ti sta vicino; tieni premuto il tasto della radio per parlare ai compagni.");

    public readonly ConfigEntry<float> OpenMicThreshold = file.Bind(Voice, "Soglia del microfono", 0.02f,
        new ConfigDescription("Solo col microfono sempre attivo: alzala se si attiva con i rumori.", new AcceptableValueRange<float>(0.002f, 0.2f)));

    public readonly ConfigEntry<bool> UseAi = file.Bind(Voice, "Usa AI per capire le frasi", true,
        "Se è spento, gli scav capiscono solo le frasi più comuni in italiano e inglese.");

    public readonly ConfigEntry<bool> GamePhrases = file.Bind(Voice, "Usa anche le frasi del gioco", true,
        "Anche le frasi del menu del gioco (cessate il fuoco, collaborazione, fermo...) trattano con gli scav.");

    public readonly ConfigEntry<bool> Voices = file.Bind(Voice, "Voce dei personaggi", true,
        "I personaggi dicono le battute ad alta voce nella tua lingua. Se è spento, usano solo le frasi del gioco.");

    public readonly ConfigEntry<float> VoiceVolume = file.Bind(Voice, "Volume della voce", 1f,
        new ConfigDescription("Volume delle battute dei personaggi. Al massimo sono forti come le voci del gioco.", new AcceptableValueRange<float>(0f, 1f)));

    public readonly ConfigEntry<bool> LipSync = file.Bind(Voice, "Labiale", true,
        "La bocca degli scav si muove mentre parlano, se non hanno il viso coperto.");

    public readonly ConfigEntry<float> HearingRange = file.Bind(Scavs, "Distanza di ascolto", 40f,
        new ConfigDescription("Metri entro cui ti sente chi ti sta intorno.", new AcceptableValueRange<float>(5f, 100f)));

    public readonly ConfigEntry<float> Leniency = file.Bind(Scavs, "Disponibilità", 0f,
        new ConfigDescription("Da -1 (quasi mai d'accordo) a 1 (quasi sempre).", new AcceptableValueRange<float>(-1f, 1f)));

    public readonly ConfigEntry<bool> TheyOpen = file.Bind(Scavs, "Possono chiedere loro di trattare", true,
        "Quando siete entrambi al riparo e nessuno spara, uno scav o un PMC può gridarti di non sparare.");

    public readonly ConfigEntry<bool> TheyChallenge = file.Bind(Scavs, "Possono intimarti di fermarti", true,
        "Chi ti vede può ordinarti di abbassare l'arma prima di sparare. Quanto spesso succede dipende dall'aggressività scelta nel pannello.");

    public readonly ConfigEntry<bool> SurrenderToOthers = file.Bind(Scavs, "Si arrendono anche agli altri PMC", true,
        "Vicino a te, uno scav rimasto solo può arrendersi a un PMC che non sei tu. Il PMC può risparmiarlo, mandarlo via o sparargli.");

    public readonly ConfigEntry<bool> Gestures = file.Bind(Scavs, "Reagiscono ai tuoi gesti", true,
        "Chi vede il saluto, il dito medio o gli altri gesti del gioco risponde, e i compagni li prendono come ordini.");

    public readonly ConfigEntry<bool> Teammates = file.Bind(Team, "Compagni in raid", true,
        "I compagni attivi entrano in raid con te, sia col tuo PMC sia da scav. Vale dal raid successivo.");

    public readonly ConfigEntry<bool> TheySummon = file.Bind(Team, "Intimano la resa da soli", true,
        "I compagni che vedono un nemico vicino possono gridargli di arrendersi senza aspettare te. Chi lo fa e chi preferisce sparare dipende dal carattere.");

    public readonly ConfigEntry<bool> TheySlip = file.Bind(Team, "Grilletto facile", true,
        "Un compagno molto testa calda a volte spara anche se hai detto di non sparare, o a chi si è già arreso. Gli altri lo sgridano e lui trova una scusa.");
}
