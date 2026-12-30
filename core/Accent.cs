using System.Text;
using System.Text.RegularExpressions;

namespace Pobratym;

/// <summary>
/// Italian as a Russian or a Ukrainian pronounces it, in phonetic signs between slashes. ElevenLabs speaks every language like a
/// native, also with a Russian voice and when asked for an accent: only the sounds themselves make it.
/// A stress in the wrong place now and then does no harm: a foreigner misses some too.
/// </summary>
public static partial class Accent
{
    private const string Vowels = "aeiou";

    /// <summary>Words stressed on the third vowel from the end that no ending gives away.</summary>
    private static readonly HashSet<string> Early =
    [
        "subito", "ultimo", "ultima", "ultimi", "ultime", "prossimo", "prossima", "prossimi", "prossime", "anima", "numero", "numeri", "pericolo", "pericoli",
        "albero", "alberi", "macchina", "macchine", "piccolo", "piccola", "piccoli", "giovane", "giovani", "uomini", "ordine", "ordini", "massimo", "minimo",
        "stupido", "stupida", "stupidi", "rapido", "rapidi", "povero", "poveri", "libero", "libera", "liberi", "attimo", "attimi", "camera", "popolo", "credito",
        "debito", "sabato", "angolo", "angoli", "ostacolo", "centesimi", "semplice", "codice", "vittima", "vittime", "termine", "fegato", "stomaco", "polvere",
        "cenere", "cadavere", "cadaveri", "carcere", "lacrime", "essere", "prendere", "vivere", "correre", "chiudere", "uccidere", "rispondere", "scendere",
        "mettere", "muovere", "perdere", "credere", "ridere", "piangere", "vincere", "crescere", "smettere", "chiedere", "decidere", "difendere", "nascondere",
        "raccogliere", "scegliere", "togliere", "leggere", "scrivere", "stringere", "spingere", "accendere", "spegnere", "rompere", "battere", "combattere",
        "attendere", "discutere", "permettere", "promettere", "succedere", "vendere", "spendere", "arrendere", "lurido", "sporcati", "fradicio", "umido", "timido",
        "solito", "solita", "soliti", "merito", "merita", "meriti", "limite", "visita", "abito", "abiti", "dubito", "esito", "gomito", "spirito",
        "arrenditi", "muoviti", "fermati", "calmati", "alzati", "girati", "sbrigati", "voltati", "levati", "spostati", "fidati", "abbassati",
        "dollari", "zucchero", "maschera", "tessera", "lettera", "opera", "genere", "tenebre", "scatola", "scatole", "bussola", "regola", "regole", "favola", "isola",
        "vattene", "ricordati", "fegati", "spasimo", "nuvole", "scheletro", "chilometro", "chilometri", "millimetro",
    ];

    /// <summary>Words that end like those of <see cref="EarlyEnding"/> but follow the common rule.</summary>
    private static readonly HashSet<string> Late =
    [
        "amico", "amici", "amica", "amiche", "nemico", "nemici", "nemica", "nemiche", "antico", "antica", "fatica", "mendico", "formica", "vescica", "ortica", "lontano",
        "umano", "umana", "italiano", "americano", "ucraino", "sovrano", "villano", "metano", "vulcano", "divano", "gabbiano", "capitano", "anziano", "regala", "regalo", "problemi", "sistemi", "felici", "radici", "asilo", "abbandono", "perdono",
    ];

    /// <summary>Written like "Italia", said like "via".</summary>
    private static readonly HashSet<string> OpenI = ["polizia", "compagnia", "fantasia", "allegria", "follia", "energia", "batteria", "fanteria", "artiglieria", "agonia", "farmacia", "bugia", "bugie", "malattia", "magia"];

    [GeneratedRegex("(?:[aeiou][^aeiou]+(?:ano|ono)|ic[ao]|ici|iche|issim[aoei]|[aiu]bil[ei]|[aei]mi|iamo(?:ci|vi|ne|lo|la|li|le)|ate(?:mi|ci|lo|la|li|le)|[ai]l[oa])$")]
    private static partial Regex EarlyEnding();

    /// <summary>A word, whatever its apostrophes: "l'arma" is said as one.</summary>
    [GeneratedRegex(@"\[[^\]]*\]|[\p{L}\p{M}]+(?:['’][\p{L}\p{M}]+)*['’]?|\s+|.", RegexOptions.Singleline)]
    private static partial Regex Piece();

    /// <summary>Whether there are rules for someone of that nation who speaks that language.</summary>
    public static bool Has(string native, string language) => language == "it" && native is ("ru" or "uk");

    /// <summary>The same line with the sounds in place of the words. Directions in square brackets, numbers and foreign words stay as they are.</summary>
    /// <param name="native">"ru" or "uk": only the first swallows the vowels without stress.</param>
    public static string Italian(string line, string native)
    {
        var said = new StringBuilder();
        var sounds = new StringBuilder();
        var isShouted = !line.Any(char.IsLower);
        var space = "";
        void Close()
        {
            if (sounds.Length > 0)
            {
                said.Append('/').Append(sounds).Append('/');
                sounds.Clear();
            }

            said.Append(space);
            space = "";
        }

        foreach (Match piece in Piece().Matches(line))
        {
            var text = piece.Value;
            if (string.IsNullOrWhiteSpace(text))
            {
                space += text;
            }
            else if (char.IsLetter(text[0]) && !IsForeign(text, isShouted))
            {
                if (sounds.Length > 0)
                {
                    sounds.Append(' ');
                    space = "";
                }
                else
                {
                    Close();
                }

                sounds.Append(Word(text, native == "ru"));
            }
            else
            {
                Close();
                // A lone slash would turn the sounds and the words around
                said.Append(text == "/" ? "," : text);
            }
        }

        Close();
        return said.ToString();
    }

    private static bool IsForeign(string word, bool isShouted) =>
        word.ToLowerInvariant().Any(letter => letter is 'k' or 'w' or 'x' or 'y' or 'j' || (char.IsLetter(letter) && !"abcdefghilmnopqrstuvzàèéìíòóùú".Contains(letter)))
        || (!isShouted && word.Length > 1 && word.All(char.IsUpper));

    /// <param name="swallows">True to weaken the vowels without stress, as Russians do.</param>
    private static string Word(string written, bool swallows)
    {
        var word = written.ToLowerInvariant().Replace("'", "").Replace("’", "");
        switch (word)
        {
            case "e" when swallows: return "i";
            case "la" or "lo" or "a" or "o" or "da" or "ma" when swallows: return Sounds(word)[..^1] + "ə";
            case "non": return "nʲon";
        }

        return Sounds(word, swallows);
    }

    private static string Sounds(string word, bool swallows = false)
    {
        var accented = -1;
        var plain = new StringBuilder();
        foreach (var letter in word)
        {
            var bare = letter switch { 'à' => 'a', 'è' or 'é' => 'e', 'ì' or 'í' => 'i', 'ò' or 'ó' => 'o', 'ù' or 'ú' => 'u', _ => letter };
            if (bare != letter)
            {
                accented = plain.Length;
            }

            plain.Append(bare);
        }

        var w = plain.ToString();
        // Where each sound comes from tells the vowels that count from those that only glide
        var sounds = new List<(string Sound, bool IsVowel, bool IsAccented)>();
        for (var i = 0; i < w.Length; i++)
        {
            var c = w[i];
            var next = i + 1 < w.Length ? w[i + 1] : '\0';
            var after = i + 2 < w.Length ? w[i + 2] : '\0';
            var isSoft = next is 'e' or 'i';
            if (Vowels.Contains(c))
            {
                var before = i > 0 ? w[i - 1] : '\0';
                var isGlide = c is ('i' or 'u') && i != accented
                    && ((Vowels.Contains(next) && (accented >= 0 || !IsOpen(w, i))) || (Vowels.Contains(before) && !Vowels.Contains(next) && sounds is [.., { IsVowel: true }]));
                sounds.Add(isGlide ? (c == 'i' ? "j" : "w", false, false) : (c.ToString(), true, i == accented));
                continue;
            }

            // Double letters are lost on them
            if (next == c)
            {
                continue;
            }

            // An "i" that only softens the letter before it is not said
            int Softening(int at) => at + 1 < w.Length && w[at] == 'i' && at != accented && Vowels.Contains(w[at + 1]) && (accented >= 0 || !IsOpen(w, at)) ? 1 : 0;
            switch (c)
            {
                case 'h': break;
                case 'q': sounds.Add(("k", false, false)); if (next == 'u') { sounds.Add(("v", false, false)); i++; } break;
                case 'g' when next == 'l' && after == 'i': sounds.Add(("lʲ", false, false)); i += 1 + Softening(i + 2); break;
                case 'g' when next == 'n': sounds.Add(("nʲ", false, false)); i++; break;
                case 'g' when next == 'u' && Vowels.Contains(after): sounds.Add(("ɡ", false, false)); sounds.Add(("v", false, false)); i++; break;
                case 'g' when isSoft: sounds.Add(("dʒ", false, false)); i += Softening(i + 1); break;
                case 'g': sounds.Add(("ɡ", false, false)); break;
                case 's' when next == 'c' && after is ('e' or 'i'): sounds.Add((swallows ? "ʂ" : "ʃ", false, false)); i += 1 + Softening(i + 2); break;
                case 'c' when isSoft: sounds.Add(("tɕ", false, false)); i += Softening(i + 1); break;
                case 'c': sounds.Add(("k", false, false)); break;
                case 'z': sounds.Add(("ts", false, false)); break;
                case 's' when (i > 0 && Vowels.Contains(w[i - 1]) && Vowels.Contains(next)) || next is ('b' or 'd' or 'g' or 'l' or 'm' or 'n' or 'r' or 'v'): sounds.Add(("z", false, false)); break;
                default: sounds.Add((c.ToString(), false, false)); break;
            }
        }

        // Consonants go soft before "e" and "i": what gives them away the most
        for (var i = 0; i + 1 < sounds.Count; i++)
        {
            if (sounds[i].Sound is { Length: 1 } hard && "pbtdkɡfvmnlrsz".Contains(hard) && sounds[i + 1].Sound is ("e" or "i" or "j"))
            {
                sounds[i] = sounds[i] with { Sound = sounds[i].Sound + "ʲ" };
            }
        }

        var vowels = Enumerable.Range(0, sounds.Count).Where(i => sounds[i].IsVowel).ToArray();
        if (vowels.Length < 2)
        {
            return string.Concat(sounds.Select(sound => sound.Sound));
        }

        var given = sounds.FindIndex(sound => sound.IsAccented);
        var isEarly = vowels.Length > 2 && (Early.Contains(w) || (!Late.Contains(w) && EarlyEnding().IsMatch(w)));
        // "Vorrei" and "ormai" end on their stress
        var isLast = sounds[^1].Sound == "j";
        var stressed = given >= 0 ? given : vowels[^(isEarly ? 3 : isLast ? 1 : 2)];
        var start = stressed;
        if (start > 0 && !sounds[start - 1].IsVowel)
        {
            start--;
            while (start > 0 && !sounds[start - 1].IsVowel && (sounds[start].Sound[0] is 'r' or 'l' or 'j' or 'w' or 'v' || sounds[start - 1].Sound is "s" or "z")
                && (sounds[start].Sound is "j" or "w" || sounds[start - 1].Sound[0] is not ('r' or 'l' or 'n' or 'm')))
            {
                start--;
            }
        }

        var result = new StringBuilder();
        for (var i = 0; i < sounds.Count; i++)
        {
            if (i == start)
            {
                result.Append('ˈ');
            }

            var isWeak = swallows && sounds[i].IsVowel && i != stressed;
            var isNear = i == 0 || Array.IndexOf(vowels, i) == Array.IndexOf(vowels, stressed) - 1;
            result.Append(!isWeak ? sounds[i].Sound : sounds[i].Sound switch { "a" or "o" => isNear ? "ɐ" : "ə", "e" => "ɪ", var same => same });
        }

        return result.ToString();
    }

    /// <summary>Whether an "i" or a "u" before a vowel is said in full, as in "mio" and "due".</summary>
    private static bool IsOpen(string word, int at) =>
        at == word.Length - 2 && (OpenI.Contains(word) || (!word[..at].Any(Vowels.Contains) && !word[..at].EndsWith('q') && word is not ("qui" or "qua")));
}
