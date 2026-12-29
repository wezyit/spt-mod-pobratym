namespace Pobratym.Client.Talks;

/// <summary>Who the player is speaking to, aloud.</summary>
public enum Addressee
{
    Stranger,
    Team,
    /// <summary>Words for an enemy, and no enemy near enough to hear them.</summary>
    Nobody,
}

/// <summary>
/// A stranger who can hear comes before the team, which is always there and has the radio.
/// The team answers when it is called, when it gets a clear order, or when there is nobody else.
/// </summary>
public static class AddresseeReader
{
    /// <summary>Longer sentences are talk, even with the words of an order in them.</summary>
    private const int MostWordsInOrder = 6;

    private static readonly HashSet<string> TeamWords = ["ragazzi", "squadra", "team", "compagni", "fratelli", "guys", "squad", "boys"];

    /// <summary>"Abbassa", to one person only: "abbassate le armi" is for the team when no one else is there.</summary>
    private static readonly string[] Lower = ["abbassa l arma", "abbassa larma", "abbassa il fucile", "abbassa la pistola", "abbassa quel", "lower your weapon", "lower your gun", "lower the gun"];

    /// <summary>Orders with words that nobody would say to a stranger.</summary>
    private static readonly HashSet<Order> ForTeam =
        [Order.Follow, Order.Fire, Order.OpenFire, Order.Contact, Order.Drill, Order.Flank, Order.Right, Order.Left, Order.Grenade, Order.Heal, Order.Cover, Order.Help];

    /// <summary>The others are, when said to several: "fermo" and "vieni" may be for a scav.</summary>
    private static readonly string[] ToSeveral =
        ["venite", "tornate", "raggrupp", "raggiungetemi", "avvicinatevi", "restate", "rimanete", "aspettatemi", "state li", "posizione", "andate avanti", "regroup", "on me", "hold position"];

    /// <summary>"Parla con me" is not "con me".</summary>
    private static readonly string[] Talk = ["parla", "parliam", "dimmi", "ascolta", "talk", "speak", "listen"];

    /// <param name="called">Whether a teammate was called by name, nickname or number.</param>
    /// <param name="stranger">Whether a stranger can hear.</param>
    /// <param name="lookingAtMate">The player has a teammate in front of them, and the stranger elsewhere.</param>
    public static Addressee Read(string text, Order order, bool called, bool stranger, bool lookingAtMate = false)
    {
        var plain = IntentReader.Normalize(text);
        var words = plain.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        // "Buttate una granata" isn't "buttate le armi"
        if (called || words.Any(TeamWords.Contains) || order == Order.Grenade)
        {
            return Addressee.Team;
        }

        if (IsForEnemy(text))
        {
            return stranger ? Addressee.Stranger : Addressee.Nobody;
        }

        if (!stranger || lookingAtMate || order == Order.Quiet)
        {
            return Addressee.Team;
        }

        if (words.Length > MostWordsInOrder || Has(plain, Talk) || IntentReader.Read(text) != Intent.None)
        {
            return Addressee.Stranger;
        }

        return ForTeam.Contains(order) || (order != Order.None && Has(plain, ToSeveral)) ? Addressee.Team : Addressee.Stranger;
    }

    /// <summary>"Non sparate", said to several, is for whoever hears it: the stranger answers, and the team obeys too. "Non sparare" is for one person.</summary>
    public static bool AlsoHoldsTeam(string text, Order order) =>
        order == Order.HoldFire && IntentReader.Normalize(text) is var plain
        && (Has(plain, ["hold fire", "hold your fire", "cease fire", "ceasefire", "weapons down", "weapons hold"])
            || plain.Split(' ').Any(word => word.EndsWith("ate", StringComparison.Ordinal) || word.EndsWith("ete", StringComparison.Ordinal) || word.EndsWith("ite", StringComparison.Ordinal)));

    /// <summary>"Drop your weapon", "hands up", "go away": nobody says that to their own team.</summary>
    public static bool IsForEnemy(string text)
    {
        var plain = IntentReader.Normalize(text);
        if (Has(plain, Lower))
        {
            return true;
        }

        return IntentReader.Read(text) switch
        {
            // "A terra!" alone is also a warning to the team
            Intent.Surrender => plain is not ("a terra" or "tutti a terra" or "get on the ground"),
            Intent.Leave => true,
            _ => false,
        };
    }

    private static bool Has(string plain, string[] phrases) => phrases.Any(phrase => (" " + plain + " ").Contains(" " + phrase, StringComparison.Ordinal));
}
