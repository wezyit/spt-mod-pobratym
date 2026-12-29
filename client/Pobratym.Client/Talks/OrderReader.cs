namespace Pobratym.Client.Talks;

/// <summary>What the player can tell their teammates to do.</summary>
public enum Order
{
    None,
    /// <summary>Stay close to the player.</summary>
    Follow,
    /// <summary>Stay where they are.</summary>
    Hold,
    /// <summary>Go to the point the player is looking at, and stay there.</summary>
    Go,
    /// <summary>Don't shoot, until told otherwise or until the shooting starts: the player fires, or someone fires at the team.</summary>
    HoldFire,
    /// <summary>Shoot as usual.</summary>
    OpenFire,
    /// <summary>Stop arguing and insulting while the player negotiates.</summary>
    Quiet,
    /// <summary>Come and treat the player's wounds. Only for medics.</summary>
    Heal,
    /// <summary>Go behind the nearest cover and stay there.</summary>
    Cover,
    /// <summary>The player is being shot at: come and fight next to them.</summary>
    Help,
}

/// <summary>An order and the teammate it is for; no name means everyone.</summary>
public readonly record struct HeardOrder(Order Order, string? Name);

/// <summary>Understands orders without any AI, so that they work at once. Italian and English only: the AI covers the rest.</summary>
public static class OrderReader
{
    // Order matters: "resta con me" is about following, "non seguirmi" is not
    private static readonly (Order Order, string[] Phrases)[] Rules =
    [
        (Order.Quiet,
        [
            "zitt", "stai zitt", "silenzio", "smettila di insult", "smettetela di insult", "basta insult", "non insult", "lascialo parlare", "lasciami parlare",
            "lasciamo parlare", "fammi parlare", "chiudi la bocca", "chiudi il becco", "datti una calmata",
            "quiet", "be quiet", "shut up", "shut it", "silence", "let me talk", "let him talk", "stop insulting", "cut it out",
        ]),
        // "Fermi, non sparate" is above all about the weapons
        (Order.HoldFire,
        [
            "non spar",
            // How "non sparate" is often transcribed
            "non parat", "nos parat", "no parat", "non para ", "non separat",
            "non fate fuoco", "cessate il fuoco", "cessa il fuoco", "tenete il fuoco", "tieni il fuoco", "fermate il fuoco", "fuoco sospeso", "smett",
            "hold fire", "hold your fire", "cease fire", "ceasefire", "don t shoot", "do not shoot", "stop shooting", "weapons hold",
        ]),
        // Before "vieni": they may ask to come and do it. A medikit is something to ask a stranger for, so it is not here
        (Order.Heal,
        [
            "curami", "curarmi", "curatemi", "mi curi", "curaci", "medicami", "medicarmi", "rattopp", "ricuci", "sono ferit", "serve un medico", "serve un dottore", "bisogno di un medico",
            "heal me", "heal us", "patch me", "fix me up", "i m wounded", "i m hurt", "need a medic", "need a doctor",
        ]),
        // Before "spara": "mi stanno sparando" asks for help, it doesn't give permission to shoot
        (Order.Help,
        [
            "aiut", "mi spara", "ci spara", "mi stanno spara", "ci stanno spara", "mi sta spara", "ci sta spara", "sotto tiro", "sotto attacco", "sotto il fuoco", "sotto fuoco",
            "difend", "help", "under fire", "taking fire", "shooting at me", "shooting at us", "being shot", "getting shot", "defend me", "back me up",
        ]),
        // A space at the end asks for the whole word: "chi sta sparando" is only a question
        (Order.OpenFire,
        [
            "spara ", "sparate ", "parate ", "spariamo ", "sparagli ", "sparategli ", "fuoco ", "aprite il fuoco", "apri il fuoco",
            "open fire", "fire at will", "weapons free", "shoot ", "light them up", "light him up",
        ]),
        // "Copritemi" is about staying with the player: that is further down
        (Order.Cover,
        [
            "al riparo", "in copertura", "copriti", "copritevi", "riparati", "riparatevi", "nasconditi", "nascondetevi", "trova riparo", "trovate riparo", "trova un riparo",
            "take cover", "get in cover", "get to cover", "find cover", "get behind cover", "hide",
        ]),
        (Order.Hold, ["non segui", "non venire", "non venite", "don t follow", "do not follow", "don t come"]),
        (Order.Go,
        [
            "vai avanti", "andate avanti", "vai li", "vai la", "vai laggiu", "andate li", "andate la", "andate laggiu", "avanza",
            "controlla li", "controlla la", "controlla laggiu",
            "go there", "go over there", "go ahead", "go forward", "move up", "move forward", "move there", "check over there", "advance", "push",
        ]),
        (Order.Follow,
        [
            "segui", "segum", "vieni", "venite", "con me", "da me", "torna qui", "tornate", "raggiung", "raggrupp", "copri", "andiamo",
            "follow", "on me", "with me", "to me", "come here", "come back", "over here", "regroup", "cover me", "let s go",
        ]),
        (Order.Hold,
        [
            "fermo", "fermi", "fermat", "aspett", "resta", "restate", "rimani", "rimanete", "stai li", "state li",
            "tieni la posizione", "tenete la posizione", "non muover", "non vi muov", "non ti muov",
            "hold position", "hold here", "hold up", "stay", "wait", "stop", "don t move", "stand still",
        ]),
    ];

    public static HeardOrder Read(string text, IEnumerable<string> names)
    {
        var plain = IntentReader.Normalize(text);
        var spoken = plain.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var name = names.FirstOrDefault(name => IntentReader.Normalize(name) is { Length: > 0 } wanted && spoken.Any(word => SoundsLike(word, wanted)));
        var padded = " " + plain + " ";
        foreach (var (order, phrases) in Rules)
        {
            if (phrases.Any(phrase => padded.Contains(" " + phrase, StringComparison.Ordinal)))
            {
                return new HeardOrder(order, name);
            }
        }

        return new HeardOrder(Order.None, name);
    }

    /// <summary>Whether the very first words are an order.</summary>
    internal static bool StartsWithOrder(string plain) => Rules.Any(rule => rule.Phrases.Any(phrase => (plain + " ").StartsWith(phrase, StringComparison.Ordinal)));

    /// <summary>Transcription often misses one letter of a name it doesn't know.</summary>
    internal static bool SoundsLike(string word, string name)
    {
        if (word == name)
        {
            return true;
        }

        if (name.Length < 3 || Math.Abs(word.Length - name.Length) > 1 || (name.Length == 3 && word[0] != name[0]))
        {
            return false;
        }

        // At most one letter changed, added or missing: what is left after the common start and end tells
        var start = 0;
        while (start < word.Length && start < name.Length && word[start] == name[start])
        {
            start++;
        }

        var end = 0;
        while (end < word.Length - start && end < name.Length - start && word[^(end + 1)] == name[^(end + 1)])
        {
            end++;
        }

        // A short word is only the name when it is as long: "vu" and "vuoi" are not "Vuk"
        return word.Length - start - end <= 1 && name.Length - start - end <= 1 && (name.Length > 3 || word.Length == name.Length);
    }
}
