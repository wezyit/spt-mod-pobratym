namespace Pobratym.Client.Talks;

/// <summary>What the player can tell their teammates to do.</summary>
public enum Order
{
    None,
    /// <summary>Stay close to the player.</summary>
    Follow,
    /// <summary>Come right up to the player, then stay close.</summary>
    Come,
    /// <summary>Stay where they are.</summary>
    Hold,
    /// <summary>Go to the point the player is looking at, and stay there.</summary>
    Go,
    /// <summary>Don't shoot for the rest of the raid, except at whoever fires at the team.</summary>
    HoldFire,
    /// <summary>Shoot now, until this fight is over. An order not to shoot counts again afterwards.</summary>
    Fire,
    /// <summary>Free to shoot for the rest of the raid: it ends an order not to.</summary>
    OpenFire,
    /// <summary>The player reports an enemy. It wakes everyone up, and changes neither who they may shoot at nor where they stand.</summary>
    Contact,
    /// <summary>The instant reaction to contact: some fire, one goes around. They also do it by themselves when fired at.</summary>
    Drill,
    /// <summary>Go around the enemy, on the side that suits.</summary>
    Flank,
    /// <summary>Go around on the player's right; without an enemy, take that side and watch it.</summary>
    Right,
    /// <summary>The same on the left.</summary>
    Left,
    /// <summary>Whoever has a clean throw at the enemy uses a grenade.</summary>
    Grenade,
    /// <summary>Stop arguing and insulting while the player negotiates.</summary>
    Quiet,
    /// <summary>Come and treat the player's wounds. Only for medics.</summary>
    Heal,
    /// <summary>Go behind the nearest cover and stay there.</summary>
    Cover,
    /// <summary>The player is being shot at: come and fight next to them.</summary>
    Help,
    /// <summary>Watch all the sides around the player, until they move off.</summary>
    Guard,
    /// <summary>Everyone back to their place in the formation.</summary>
    FormUp,
    /// <summary>In formation one after the other.</summary>
    Column,
    /// <summary>In formation side by side.</summary>
    Line,
    /// <summary>In formation with the player as the tip.</summary>
    Wedge,
    /// <summary>No formation any more: they follow each at their own distance.</summary>
    Loose,
    /// <summary>Clear the room behind the door the player looks at.</summary>
    Clear,
    /// <summary>Get ready beside that door, and wait.</summary>
    Stack,
    /// <summary>Go in, after getting ready.</summary>
    Enter,
    /// <summary>One of them walks last and looks back.</summary>
    Rear,
    /// <summary>Past an open door or a corridor one at a time, while one covers.</summary>
    Cross,
    /// <summary>One keeps the stairs covered, the others go first.</summary>
    Stairs,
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
            "non spar", "nonspar", "non spalat", "non si spar",
            // How "non sparate" is often transcribed
            "non parat", "nos parat", "no parat", "non para ", "non separat",
            "non aprite il fuoco", "non aprire il fuoco", "non apri il fuoco", "non aprite fuoco", "non aprire fuoco", "niente fuoco", "non uccid", "non ammazz",
            "abbassate le arm", "abbassa l arm", "abbassa le arm", "abbassate l arm", "giu le armi", "armi giu", "lower your weapon", "weapons down",
            "non fate fuoco", "cessate il fuoco", "cessa il fuoco", "tenete il fuoco", "tieni il fuoco", "fermate il fuoco", "fuoco sospeso", "smett",
            "hold fire", "hold your fire", "cease fire", "ceasefire", "don t shoot", "do not shoot", "stop shooting", "weapons hold",
        ]),
        // With a verb: "granata!" alone is a warning. Before the wounds: "tirate le granate, sono ferito" asks for both, and this can't wait
        (Order.Grenade,
        [
            "tira la granat", "tira le granat", "tira una granat", "tirate la granat", "tirate le granat", "tirate una granat", "tirate granat", "tira granat",
            "lancia la granat", "lancia le granat", "lancia una granat", "lanciate la granat", "lanciate le granat", "lanciate una granat", "lanciate granat", "lancia granat",
            "usa le granat", "usa una granat", "usate le granat", "usate una granat", "usate granat", "butta una granat", "buttate una granat", "buttate le granat",
            "throw a grenade", "throw grenades", "throw your grenade", "throw the grenade", "use grenades", "use your grenade", "use a grenade", "frag them", "frag him", "frag out",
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
        (Order.Hold, ["non entra", "non attravers", "don t go in", "do not go in"]),
        (Order.Stairs,
        [
            "coprite le scale", "copri le scale", "coprite la scala", "copri la scala", "coprite la rampa", "copri la rampa", "scale coperte", "ripulite le scale", "sulle scale", "cover the stairs", "take the stairs", "clear the stairs",
        ]),
        // Before "controlla la", which is about a place, and "copri", which is about the player
        (Order.Clear,
        [
            "ripuli", "ripulite", "pulite la", "pulisci la", "pulite quella", "pulisci quella", "bonifica", "libera la stanza", "liberate la stanza", "libera quella stanza", "liberate quella stanza",
            "controlla la stanza", "controllate la stanza", "controlla quella stanza", "controllate quella stanza", "clear the room", "clear that room", "clear this room", "clear it", "room clear",
        ]),
        (Order.Stack,
        [
            "alla porta", "sulla porta", "preparatevi a entrare", "preparatevi ad entrare", "pronti a entrare", "pronti ad entrare", "stack up", "stack on", "on the door", "to the door",
        ]),
        (Order.Cross,
        [
            "attraversa", "attraversiamo", "uno alla volta", "uno per volta", "cross ", "cross over", "one at a time", "one by one",
        ]),
        (Order.Rear,
        [
            "copri dietro", "coprite dietro", "copri il retro", "coprite il retro", "guarda dietro", "guardate dietro", "retroguardia", "copri la coda", "chiudi la fila", "chiudi la colonna",
            "watch the rear", "cover the rear", "rear guard", "rear security", "watch our six", "watch behind",
        ]),
        // "Copri a destra" is a place, while "coprimi" is about the player
        (Order.Right,
        [
            "copri a destra", "copria destra", "coprite a destra", "copri la destra", "coprite la destra", "copri il fianco destr", "coprite il fianco destr", "vai a destra", "andate a destra",
            "aggira a destra", "aggirate a destra", "agirate a destra", "agirate da destra", "aggiralo a destra", "aggiralo da destra", "aggira da destra", "aggirate da destra", "gira a destra", "girate a destra", "gira da destra", "girate da destra", "passa a destra", "passate a destra",
            "cover right", "cover the right", "go right", "flank right", "take the right", "on the right flank",
        ]),
        (Order.Left,
        [
            "copri a sinistra", "copria sinistra", "coprite a sinistra", "copri la sinistra", "coprite la sinistra", "copri il fianco sinistr", "coprite il fianco sinistr", "vai a sinistra", "andate a sinistra",
            "aggira a sinistra", "aggirate a sinistra", "agirate a sinistra", "agirate da sinistra", "aggiralo a sinistra", "aggiralo da sinistra", "aggira da sinistra", "aggirate da sinistra", "gira a sinistra", "girate a sinistra", "gira da sinistra", "girate da sinistra", "passa a sinistra", "passate a sinistra",
            "cover left", "cover the left", "go left", "flank left", "take the left", "on the left flank",
        ]),
        (Order.Flank, ["aggir", "agirate", "accerchia", "fiancheggia", "prendilo di fianco", "prendetelo di fianco", "prendeteli di fianco", "flank", "go around him", "go around them"]),
        (Order.Drill, ["rai ", "r a i ", "reazione automatica", "reazione immediata", "reazione istantanea", "contact drill", "battle drill"]),
        (Order.OpenFire,
        [
            "fuoco libero", "cuoco libero", "cuapolibero", "cuapo libero", "fuoco a volonta", "liberi di spar", "libero di spar", "potete spar", "puoi spar", "fire at will", "weapons free", "free to shoot", "free to fire",
        ]),
        // A space at the end asks for the whole word: "chi sta sparando" is only a question
        (Order.Fire,
        [
            "spara ", "sparate ", "parate ", "spariamo ", "sparagli ", "sparategli ", "sparatelo ", "sparalo ", "fuoco ", "aprite il fuoco", "apri il fuoco",
            // How "fuoco" is often transcribed
            "spalate ", "fokko ", "foko ", "foco ", "fuogo ", "fuocco ",
            "uccidi ", "uccidilo ", "uccidili ", "uccidetelo ", "uccideteli ", "ammazzalo ", "ammazzatelo ", "ammazzateli ", "abbattilo ", "abbattetelo ", "abbatteteli ",
            "open fire", "shoot ", "light them up", "light him up", "kill him ", "kill them ", "take him out", "take them out",
        ]),
        // Not the plural: in "due nemici a nord" the number calls nobody
        (Order.Contact,
        [
            "contatto ", "contatti ", "contact ", "contacts ", "tango a ", "tango ore ", "tango at ",
            .. new[] { "obiettivo", "bersaglio", "nemico" }.SelectMany(who => new[] { "a destra", "a sinistra", "a ore", "ore", "davanti", "dietro", "a nord", "a sud", "a est", "a ovest" }.Select(where => $"{who} {where} ")),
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
        // Before "tornate": in formation each one has a place
        (Order.Loose, ["rompete la formazione", "rompi la formazione", "sciogliete la formazione", "sciogli la formazione", "formazione libera", "niente formazione", "senza formazione", "rompete le righe", "break formation", "no formation"]),
        (Order.Column, ["in colonna", "a colonna", "formazione colonna", "fila indiana", "in fila ", "column", "single file"]),
        (Order.Wedge, ["a cuneo", "in cuneo", "formazione cuneo", "wedge"]),
        (Order.Line, ["in linea ", "formazione a linea", "formazione linea", "in riga ", "fianco a fianco", "line formation", "form a line", "line up", "side by side"]),
        (Order.FormUp, ["formazione", "in informazione", "tornate informazione", "torna informazione", "form up", "back in formation", "in formation", "get in formation"]),
        // "Entrate in copertura" and "entrate in formazione" are further up
        (Order.Enter, ["entrate", "entra ", "entriamo", "irrompete", "irruzione", "go in ", "breach", "get in there"]),
        // "Copriti" is further up: it is about themselves
        (Order.Guard,
        [
            "copri", "cover me", "cover us", "guardami le spalle", "guardatemi le spalle", "guardateci le spalle", "guardami la schiena", "fate la guardia", "fai la guardia", "fate da guardia", "montate la guardia",
            "watch my back", "watch our back", "guard me", "stand guard",
        ]),
        // "Vieni con me" is about coming too: whoever is far has to arrive first
        (Order.Come,
        [
            "vieni", "venite", "da me ", "torna qui", "torna indietro", "tornate", "tornaate", "raggiung", "raggrupp", "avvicina", "qui da me",
            "to me ", "come here", "come back", "come to", "get over here", "over here", "regroup", "get back here",
        ]),
        (Order.Follow,
        [
            "segui", "segum", "con me", "andiamo", "muovetevi",
            // "All'estrazione" as it is also transcribed
            "tutti all estrazione", "tutti all esfiltrazione", "tutti all uscita", "tutti alle sue trazioni", "tutti alle estrazioni",
            "follow", "on me", "with me", "let s go",
        ]),
        (Order.Hold,
        [
            "fermo", "fermi", "fermat", "aspett", "resta", "restate", "rimani", "rimanete", "stai li", "state li",
            "tieni la posizione", "tenete la posizione", "non muover", "non vi muov", "non ti muov",
            "hold position", "hold here", "hold up", "stay", "wait", "stop", "don t move", "stand still",
        ]),
    ];

    /// <summary>Words about shooting that are no order to: "no, che si spara?", or "lower it or we shoot", a threat to an enemy.</summary>
    private static readonly string[] NoFire =
    [
        "si spara ", "se spara ", "chi spara ", "che spara ", "perche spara ", "tu spariamo ", "abbassal", "abbassa ",
        "o spar", "o ti spar", "o vi spar", "senno spar", "altrimenti spar", "se no spar", "or we shoot", "or i shoot", "or i ll shoot", "or we ll shoot",
    ];

    private static readonly string[] NoContact = ["contatti abbattut", "contatto abbattut", "contatti e battut", "contatto e battut", "nessun contatto", "in contatto", "contatto con ", "contatti con ", "no contact", "eye contact", "in contact"];

    public static HeardOrder Read(string text, IEnumerable<string> names)
    {
        var plain = IntentReader.Normalize(text);
        var spoken = plain.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var name = names.FirstOrDefault(name => IntentReader.Normalize(name) is { Length: > 0 } wanted && spoken.Any(word => SoundsLike(word, wanted)));
        var padded = " " + plain + " ";
        foreach (var (order, phrases) in Rules)
        {
            if (order == Order.Contact && NoContact.Any(phrase => padded.Contains(" " + phrase, StringComparison.Ordinal)))
            {
                continue;
            }

            if (order == Order.Fire && NoFire.Any(phrase => padded.Contains(" " + phrase, StringComparison.Ordinal)))
            {
                continue;
            }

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
