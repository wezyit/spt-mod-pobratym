namespace Pobratym.Client.Talks;

public enum Craving { None, Thirst, Hunger }

/// <summary>
/// When a teammate gets thirsty or hungry in a long raid. Only talk and habits: nobody grows weaker or dies of it.
/// No game object here, so it can be tested.
/// </summary>
/// <param name="luck">From 0 to 1, different for each: they must not all ask for water together.</param>
public sealed class Appetite(float start, float luck)
{
    /// <summary>Seconds between two complaints about the same thing, and how many before they give up.</summary>
    public const float Again = 300f;
    public const int Patience = 3;

    private readonly Need _thirst = new(start + 600f + 360f * luck);
    private readonly Need _hunger = new(start + 1080f + 480f * (1f - luck));

    /// <summary>What they need now; thirst comes first.</summary>
    public Craving Now(float now) => now >= _thirst.From ? Craving.Thirst : now >= _hunger.From ? Craving.Hunger : Craving.None;

    /// <summary>What they have asked the player for, and have not had yet.</summary>
    public bool HasAsked(Craving craving) => Of(craving) is { Asked: > 0 };

    /// <summary>Whether to complain now. It counts as done.</summary>
    public bool Complains(Craving craving, float now)
    {
        if (Of(craving) is not { } need || now < need.From || need.Asked >= Patience || now < need.Next)
        {
            return false;
        }

        need.Asked++;
        need.Next = now + Again;
        return true;
    }

    public void Satisfy(Craving craving, float now)
    {
        if (Of(craving) is { } need)
        {
            need.From = now + (craving == Craving.Thirst ? 900f : 1500f);
            need.Asked = 0;
            need.Next = 0f;
        }
    }

    private Need? Of(Craving craving) => craving switch { Craving.Thirst => _thirst, Craving.Hunger => _hunger, _ => null };

    private sealed class Need(float from)
    {
        public float From { get; set; } = from;
        public float Next { get; set; }
        public int Asked { get; set; }
    }
}

/// <summary>What they say about it. Null for the languages that have none: a phrase of the game does.</summary>
public static class AppetiteLines
{
    public static string? Asks(Craving craving, string language) => craving == Craving.Thirst
        ? Pick(language,
            ["Ho la gola secca. Hai qualcosa da bere?", "Cazzo che sete. Qualcuno ha dell'acqua?", "Se trovi una bottiglia, ricordati di me."],
            ["My throat's dry. Got anything to drink?", "Damn, I'm thirsty. Anyone got water?", "If you find a bottle, think of me."])
        : Pick(language,
            ["Ho una fame che mangerei gli stivali.", "Hai qualcosa da mettere sotto i denti?", "Lo stomaco mi brontola più della radio."],
            ["I'm so hungry I'd eat my boots.", "Got anything to eat?", "My stomach's louder than the radio."]);

    /// <summary>With something of their own.</summary>
    public static string? Helps(Craving craving, string language) => craving == Craving.Thirst
        ? Pick(language, ["Un attimo, bevo un sorso.", "Mi fermo a bere, due secondi."], ["One moment, taking a sip.", "Stopping for a drink, two seconds."])
        : Pick(language, ["Mangio qualcosa, tu guarda in giro.", "Due morsi e sono con te."], ["Grabbing a bite, keep an eye out.", "Two bites and I'm with you."]);

    /// <summary>After what the player has given them.</summary>
    public static string? Thanks(Craving craving, string language) => craving == Craving.Thirst
        ? Pick(language, ["Ci voleva. Grazie, fratello.", "Ah, adesso ragiono."], ["Needed that. Thanks, brother.", "Ah, now I can think."])
        : Pick(language, ["Buono. Beh, quasi. Grazie.", "Mi hai salvato la vita. O almeno la pancia."], ["Good. Well, almost. Thanks.", "You saved my life. My belly, at least."]);

    private static string? Pick(string language, string[] italian, string[] english)
    {
        var lines = language.ToLowerInvariant() switch { "it" => italian, "en" => english, _ => [] };
        return lines.Length == 0 ? null : lines[Random.Shared.Next(lines.Length)];
    }
}
