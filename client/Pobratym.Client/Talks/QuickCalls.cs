namespace Pobratym.Client.Talks;

public enum QuickCall
{
    None,
    /// <summary>"Contatto!", without saying where.</summary>
    Contact,
    /// <summary>"Contatto a sinistra!"</summary>
    ContactThere,
    Grenade,
    /// <summary>"Ehi", "mi sentite?"</summary>
    Hail,
}

/// <summary>
/// The few words that players shout to their team in every raid. They have ready-made answers, which are recorded once per voice,
/// so neither the AI nor the voice is paid for them each time. Italian and English only: the AI answers the rest.
/// </summary>
public static class QuickCalls
{
    private static readonly HashSet<string> Contacts = ["contatto", "contatti", "nemico", "nemici", "contact", "contacts", "enemy", "enemies"];

    private static readonly HashSet<string> Directions =
    [
        "davanti", "fronte", "sinistra", "destra", "dietro", "spalle", "sopra", "sotto", "nord", "sud", "est", "ovest",
        "front", "ahead", "left", "right", "behind", "above", "below", "north", "south", "east", "west", "northeast", "northwest", "southeast", "southwest",
    ];

    private static readonly HashSet<string> Grenades = ["granata", "granate", "grenade", "grenades"];
    private static readonly HashSet<string> Hails = ["ehi", "hey", "ehila", "sentite", "senti", "sentito"];

    /// <summary>Words that change nothing. With any other word in it, the sentence is for the AI: "hai una granata?" is not a warning.</summary>
    private static readonly HashSet<string> Fillers =
    [
        "a", "al", "alla", "alle", "di", "da", "in", "su", "sul", "sulla", "la", "li", "metri", "ragazzi", "squadra", "team", "guys", "metres", "meters",
        "the", "on", "to", "at", "our", "us", "from", "up", "uno", "due", "tre", "quattro", "one", "two", "three", "four",
    ];

    private static readonly HashSet<string> GrenadeFillers = ["attenti", "attento", "attenzione", "occhio", "via", "giu", "watch", "out", "down"];
    private static readonly HashSet<string> HailFillers = ["mi", "ci", "siete", "sei", "can", "you", "hear", "me"];

    /// <param name="names">What the teammates are called by.</param>
    public static QuickCall Read(string text, IEnumerable<string> names)
    {
        var called = names.Select(IntentReader.Normalize).Where(name => name.Length > 0).ToArray();
        var words = IntentReader.Normalize(text).Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Where(word => !Fillers.Contains(word) && !word.All(char.IsAsciiDigit) && !called.Any(name => OrderReader.SoundsLike(word, name))).ToArray();
        if (words.Any(Contacts.Contains) && words.All(word => Contacts.Contains(word) || Directions.Contains(word)))
        {
            return words.Any(Directions.Contains) ? QuickCall.ContactThere : QuickCall.Contact;
        }

        if (words.Any(Grenades.Contains) && words.All(word => Grenades.Contains(word) || GrenadeFillers.Contains(word)))
        {
            return QuickCall.Grenade;
        }

        return words.Any(Hails.Contains) && words.All(word => Hails.Contains(word) || HailFillers.Contains(word)) ? QuickCall.Hail : QuickCall.None;
    }

    private static readonly Dictionary<string, string> Styles = Enum.GetValues<QuickCall>()
        .SelectMany(call => new[] { "it", "en" }.SelectMany(language => Answers(call, language)).Select(line => (Line: line, Style: call == QuickCall.Grenade ? "shouting, panicked" : "low voice, focused")))
        .ToDictionary(row => row.Line, row => row.Style);

    /// <summary>How one of the answers is said. Null when it isn't one of them.</summary>
    public static string? StyleOf(string line) => Styles.GetValueOrDefault(line);

    /// <summary>What the team does about it.</summary>
    public static Order OrderFor(QuickCall call) => call switch
    {
        QuickCall.Contact or QuickCall.ContactThere => Order.Contact,
        QuickCall.Grenade => Order.Cover,
        _ => Order.None,
    };

    /// <summary>
    /// Empty for the languages that have none. A contact moves nobody and they may be far away, so nobody says that they are coming or that they are there.
    /// </summary>
    public static string[] Answers(QuickCall call, string language) => (call, language.ToLowerInvariant()) switch
    {
        (QuickCall.Contact, "it") => ["Dove? Dammi una direzione!", "Contatto dove? Non lo vedo!", "Da che parte?"],
        (QuickCall.Contact, "en") => ["Where? Give me a direction!", "Contact where? I don't see him!", "Which way?"],
        (QuickCall.ContactThere, "it") => ["Ricevuto, contatto!", "Occhi aperti!", "Ricevuto, tieni la testa bassa!"],
        (QuickCall.ContactThere, "en") => ["Copy, contact!", "Eyes open!", "Copy, keep your head down!"],
        (QuickCall.Grenade, "it") => ["Granata! Giù!", "Cazzo, al riparo!", "Via, via, via!"],
        (QuickCall.Grenade, "en") => ["Grenade! Get down!", "Shit, take cover!", "Move, move, move!"],
        (QuickCall.Hail, "it") => ["Ti sento, dimmi.", "Ti ascolto. Che c'è?", "Dimmi."],
        (QuickCall.Hail, "en") => ["I hear you, go ahead.", "Listening. What is it?", "Talk to me."],
        _ => [],
    };
}
