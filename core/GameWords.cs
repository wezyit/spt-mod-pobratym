namespace Pobratym;

/// <summary>
/// What a player is likely to say in a raid. The services that understand speech are told, because short shouted orders give them
/// little else to go by: "non sparate" came out as "Nos parate", "buttate le armi" as "butalearmi".
/// </summary>
public static class GameWords
{
    // Deepgram advises 20 to 50 terms, and none so common that it would be heard everywhere
    private static readonly Dictionary<string, string[]> Phrases = new()
    {
        ["it"] =
        [
            // The first ones are all that Whisper gets: without "arrenditi" among them it came out as "arediti", and "getta l'arma" as "c'è talarma"
            "non sparate", "non sparare", "sparate", "arrenditi", "getta l'arma", "butta l'arma", "mani in alto", "in ginocchio", "seguitemi", "due, seguimi", "tre e quattro, con me", "copritemi", "seguimi", "abbassate le armi",
            "fuoco libero", "coprimi", "aggirate", "copri a destra", "reazione immediata", "buttate le armi", "cessate il fuoco", "in formazione", "a cuneo", "andate avanti", "al riparo", "venite qui",
            "mi stanno sparando", "sono ferito", "curami", "medikit", "ripulite la stanza", "coprite le scale", "scav", "USEC",
        ],
        ["en"] =
        [
            "hold fire", "cease fire", "don't shoot", "follow me", "two, follow me", "three and four, on me", "cover me", "lower your weapon", "drop your weapon", "surrender", "hands up", "open fire",
            "hold position", "move up", "take cover", "come here", "contact", "enemy ahead", "I'm taking fire", "I'm wounded", "patch me up", "medkit", "magazine", "grenade", "clear the room", "stack up", "watch the rear", "scav", "USEC",
        ],
        ["es"] =
        [
            "no disparéis", "no dispares", "sígueme", "seguidme", "dos, sígueme", "tres y cuatro, conmigo", "cúbreme", "cubridme", "baja el arma", "tira el arma", "soltad las armas", "ríndete", "manos arriba",
            "alto el fuego", "abrid fuego", "quietos", "esperad", "avanzad", "a cubierto", "venid aquí", "contacto", "me están disparando", "estoy herido", "cúrame", "botiquín", "cargador", "granada", "scav", "USEC",
        ],
        ["fr"] =
        [
            "ne tirez pas", "ne tire pas", "suivez-moi", "suis-moi", "deux, suis-moi", "trois et quatre, avec moi", "couvrez-moi", "couvre-moi", "baisse ton arme", "lâche ton arme", "jetez vos armes", "rends-toi", "mains en l'air",
            "cessez le feu", "ouvrez le feu", "attendez", "avancez", "à couvert", "venez ici", "contact", "on me tire dessus", "je suis blessé", "soigne-moi", "chargeur", "grenade", "scav", "USEC",
        ],
        ["pt"] =
        [
            "não atirem", "não atire", "me sigam", "me siga", "dois, me siga", "três e quatro, comigo", "me cubram", "me cubra", "abaixa a arma", "larga a arma", "larguem as armas", "se renda", "mãos para cima",
            "cessar fogo", "abram fogo", "parados", "esperem", "avancem", "se protejam", "venham aqui", "contato", "estão atirando em mim", "estou ferido", "me cura", "carregador", "granada", "scav", "USEC",
        ],
    };

    // Whisper reads them all again for every sentence, and the player is waiting
    private const int MostInPrompt = 18;
    // However many the names are, some orders must be there too
    private const int LeastPhrases = 14;
    // Four in a PMC's raid and four in a scav's, each with a nickname
    private const int MostNames = 16;

    /// <summary>One by one, the names first: for services that take a list of terms.</summary>
    /// <param name="names">Of the teammates.</param>
    public static IReadOnlyList<string> Terms(string? language, IEnumerable<string> names) =>
        [.. Clean(names), .. Phrases.GetValueOrDefault(language ?? "") ?? []];

    /// <summary>As something already said, for Whisper, which goes on in the same style and spelling.</summary>
    public static string Prompt(string? language, IEnumerable<string> names)
    {
        var clean = Clean(names);
        return string.Join(" ", Terms(language, clean).Take(Math.Max(MostInPrompt, clean.Count + LeastPhrases)).Select(term => char.ToUpperInvariant(term[0]) + term[1..] + "."));
    }

    private static List<string> Clean(IEnumerable<string> names) =>
        [.. names.Select(name => name.Trim()).Where(name => name.Length > 1).Distinct().Take(MostNames)];
}
