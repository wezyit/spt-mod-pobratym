using System.Globalization;
using System.Text;

namespace Pobratym.Client.Talks;

/// <summary>What the player is asking of a scav.</summary>
public enum Intent
{
    None,
    /// <summary>Let's not shoot each other.</summary>
    Peace,
    /// <summary>Drop the weapon, hands up.</summary>
    Surrender,
    /// <summary>Hand over your stuff.</summary>
    GiveLoot,
    /// <summary>Asked nicely: could you spare something?</summary>
    Gift,
    /// <summary>The player offers something of theirs to end it.</summary>
    Trade,
    /// <summary>Go away.</summary>
    Leave,
    Insult,
}

/// <summary>
/// Understands the most common sentences without any AI. It is the fallback when the AI is off or slow,
/// so it only needs to cover Italian and English; the AI covers every other language.
/// </summary>
public static class IntentReader
{
    // Order matters: "non sparare" must win over a generic word, and a demand to disarm over an insult next to it
    private static readonly (Intent Intent, string[] Phrases)[] Rules =
    [
        (Intent.Surrender,
        [
            "arrend", "mani in alto", "alza le mani", "mani in vista", "getta l arma", "getta il fucile", "getta le armi",
            "butta l arma", "butta larma", "butta il fucile", "butta le armi", "butta giu", "butti l arma", "butti il fucile", "butto l arma", "butto il fucile",
            "buttate", "gettate", "mollate", "posate", "mettete giu", "lasciate le armi", "molla l arma", "molla il fucile", "lascia l arma",
            "posa l arma", "posa il fucile", "metti giu", "in ginocchio", "a terra",
            "surrender", "hands up", "drop your weapon", "drop the weapon", "drop your gun", "drop the gun", "drop it",
            "put it down", "give up", "on your knees", "get on the ground",
        ]),
        (Intent.Trade,
        [
            "facciamo uno scambio", "scambiamo", "uno scambio", "in cambio", "ti offro", "vi offro", "ti do ", "vi do ", "te lo do", "ve lo do",
            "ti lascio il mio", "ti lascio la mia", "ti lascio lo zaino", "ti lascio l arma", "ti lascio tutto", "ti pago", "vi pago", "facciamo un affare",
            "let s trade", "trade you", "in exchange", "i ll give you", "i can give you", "i offer you", "i ll pay you", "take my", "let s make a deal",
        ]),
        (Intent.Gift,
        [
            "hai qualcosa", "avete qualcosa", "hai da mangiare", "hai da bere", "hai delle", "hai dei", "mi serve", "mi servono", "mi servirebbe", "ho bisogno",
            "puoi darmi", "potresti darmi", "mi dai", "mi daresti", "mi regali", "un regalo", "mi presti",
            "can you give", "could you give", "can you spare", "could you spare", "do you have any", "got any", "i need", "a gift",
        ]),
        (Intent.GiveLoot,
        [
            "dammi", "consegna", "svuota", "lascia lo zaino", "molla lo zaino", "butta lo zaino", "la tua roba", "i soldi",
            "give me", "hand over", "drop your bag", "drop the bag", "your stuff", "your backpack", "empty your",
        ]),
        (Intent.Peace,
        [
            "non spar", "non ti sparo", "non voglio spar", "non farmi", "non voglio problemi", "non cerco guai", "non ti faccio",
            "cessate il fuoco", "cessa il fuoco", "smetti di spar", "smettila di spar", "smettete di spar", "tregua", "pace",
            "sono amico", "siamo amici", "amichevole", "in pace", "calma", "tranquill", "parliamo", "mettiamoci d accordo",
            "don t shoot", "dont shoot", "do not shoot", "hold fire", "hold your fire", "cease fire", "ceasefire", "stop shooting",
            "friendly", "i m a friend", "truce", "peace", "calm down", "let s talk", "no trouble",
        ]),
        (Intent.Leave,
        [
            "vattene", "vai via", "va via", "andate via", "andatevene", "sparisci", "sparite", "levati", "puoi andare", "sei libero",
            "go away", "get lost", "get out", "leave", "walk away", "you can go", "you re free",
        ]),
        (Intent.Insult,
        [
            "stronz", "bastard", "idiota", "cretino", "coglion", "merda", "vaffanculo", "figlio di",
            "asshole", "fuck you", "idiot", "moron", "piece of shit", "son of a",
        ]),
    ];

    public static Intent Read(string text)
    {
        var plain = " " + Normalize(text) + " ";
        foreach (var (intent, phrases) in Rules)
        {
            // Each phrase must start at the start of a word; it may be the stem of a longer one
            if (phrases.Any(phrase => plain.Contains(" " + phrase, StringComparison.Ordinal)))
            {
                return intent;
            }
        }

        return Intent.None;
    }

    /// <summary>Lower case, no accents, and every run of punctuation or spaces turned into one space.</summary>
    internal static string Normalize(string text)
    {
        var result = new StringBuilder(text.Length);
        foreach (var c in text.ToLowerInvariant().Normalize(NormalizationForm.FormD))
        {
            if (char.IsLetterOrDigit(c))
            {
                result.Append(c);
            }
            else if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark && result.Length > 0 && result[^1] != ' ')
            {
                result.Append(' ');
            }
        }

        return result.ToString().Trim();
    }
}
