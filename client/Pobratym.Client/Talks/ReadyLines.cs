using System.Globalization;
using System.Text.RegularExpressions;

namespace Pobratym.Client.Talks;

/// <summary>What a ready-made line is an answer to.</summary>
public enum Moment
{
    // Of a teammate
    Yes, No, DontKnow, Repeat, Welcome, Praise, Encourage, Fine, Hurt, Alert, Fighting, Joke, Offended, Sorry, Forgive, KeepsWeapon, Loot, Dead, Home, Enemy, Greeting, Think,
    // Of a stranger who agrees
    Peace, Surrender, GiveLoot, Gift, Trade, Leave,
    // Of a stranger who only answers
    Hello, WhoAreYou, Unclear, SmallTalk, Prisoner, Taunt,
    // Of a stranger who refuses
    Refuse, Insulted,
    /// <summary>They want something first: the lines are those of <see cref="ParleyLines"/>.</summary>
    Condition,
}

/// <summary>How much the recorded lines take the place of new ones.</summary>
public enum Thrift
{
    /// <summary>The AI writes every answer of a conversation.</summary>
    Never,
    /// <summary>The AI takes a ready line when one fits.</summary>
    WhenTheyFit,
    /// <summary>New words only when a precise question has no other answer.</summary>
    NearlyAlways,
}

/// <summary>
/// About 500 lines written once for all, by kind of character and by moment. The AI answers with the number of one of them when it fits:
/// each is paid to the voice service the first time that somebody says it, and never again. Italian and English only: in the other languages the AI writes.
/// </summary>
public static partial class ReadyLines
{
    private const int ForEachMoment = 4;

    private static readonly Dictionary<Moment, string[][]> OfMates = Read(Mates), OfScavs = Read(Scavs), OfSoldiers = Read(Soldiers), OfGangsters = Read(Gangsters);

    private static readonly Dictionary<string, string> Styles = new[] { OfMates, OfScavs, OfSoldiers, OfGangsters }
        .SelectMany(table => table).SelectMany(row => row.Value.SelectMany(lines => lines).Select(line => (Line: line, Style: StyleOf(row.Key))))
        .GroupBy(row => row.Line).ToDictionary(same => same.Key, same => same.First().Style);

    private static readonly Dictionary<string, string> Plain = Styles.Keys.GroupBy(IntentReader.Normalize).ToDictionary(same => same.Key, same => same.First());

    /// <summary>All the lines of a kind of character in a language, by moment. Empty for the languages that have none.</summary>
    /// <param name="character">As in <see cref="Characters.VoiceRole"/>, or "mate" for a teammate.</param>
    public static IReadOnlyDictionary<Moment, string[]> Of(string character, string language)
    {
        var column = language.ToLowerInvariant() switch { "it" => 0, "en" => 1, _ => -1 };
        return column < 0 ? new Dictionary<Moment, string[]>()
            : (character == "mate" ? OfMates : Characters.KindOf(character) == Kind.Scav ? OfScavs : Characters.IsSoldier(character) ? OfSoldiers : OfGangsters)
                .ToDictionary(row => row.Key, row => row.Value[column]);
    }

    /// <summary>How one of these lines is said. Null when it isn't one of them.</summary>
    public static string? StyleOf(string line) => Styles.GetValueOrDefault(line);

    /// <summary>The ready line with the same words as one that the AI has written. Null when there is none.</summary>
    public static string? SameAs(string line) => Plain.GetValueOrDefault(IntentReader.Normalize(Delivery.Strip(line)));

    private static readonly string[] Repeats =
    [
        "non ho capito", "non capisco", "non ti capisco", "non ti ho capito", "ripeti", "puoi ripetere", "didn t get that", "didn t catch that", "don t understand", "say again", "say that again", "repeat that",
    ];

    /// <summary>Whether a sentence only says that they didn't understand.</summary>
    public static bool AsksToRepeat(string line)
    {
        var plain = $" {IntentReader.Normalize(Delivery.Strip(line))} ";
        return Repeats.Any(phrase => plain.Contains($" {phrase} ", StringComparison.Ordinal));
    }

    /// <summary>What may fit now for a teammate.</summary>
    public static Moment[] MomentsOf(in MateSituation s)
    {
        var body = s.Health < 0.5f ? Moment.Hurt : Moment.Fine;
        return s.Fighting
            ? [Moment.Fighting, Moment.Yes, Moment.No, Moment.DontKnow, Moment.Repeat, Moment.Praise, Moment.Encourage, Moment.KeepsWeapon, body]
            : [Moment.Greeting, Moment.Yes, Moment.No, Moment.DontKnow, Moment.Repeat, Moment.Think, Moment.Welcome, Moment.Praise, Moment.Encourage, body, Moment.Alert, Moment.Joke,
                Moment.Offended, Moment.Sorry, Moment.Forgive, Moment.KeepsWeapon, Moment.Loot, Moment.Dead, Moment.Home, Moment.Enemy];
    }

    /// <summary>What may fit now for a stranger.</summary>
    public static Moment[] MomentsOf(in Situation s) =>
        s.Disarmed ? [Moment.Prisoner, Moment.Leave, Moment.GiveLoot, Moment.Gift, Moment.Unclear]
        : s.InFight ? [Moment.Peace, Moment.Surrender, Moment.GiveLoot, Moment.Trade, Moment.Leave, Moment.Taunt, Moment.Refuse, Moment.Insulted, Moment.Condition]
        : [Moment.Peace, Moment.Surrender, Moment.GiveLoot, Moment.Gift, Moment.Trade, Moment.Leave, Moment.Hello, Moment.WhoAreYou, Moment.Unclear, Moment.SmallTalk, Moment.Refuse, Moment.Insulted, Moment.Condition];

    /// <param name="condition">What this character would want first.</param>
    /// <param name="isRecorded">Whether a line has already been spoken in this voice.</param>
    /// <param name="recent">What has been heard lately, the oldest first.</param>
    public static ReadyChoice Offer(string character, string language, IEnumerable<Moment> moments, Remark condition, Thrift thrift, Func<string, bool> isRecorded, IReadOnlyList<string> recent, Random random)
    {
        var all = Of(character, language);
        if (thrift == Thrift.Never || all.Count == 0)
        {
            return ReadyChoice.None;
        }

        // With this many already recorded there is no need to pay for others
        var enough = thrift == Thrift.NearlyAlways ? 2 : ForEachMoment;
        var chosen = new List<(Moment, string)>();
        foreach (var moment in moments)
        {
            var lines = moment switch
            {
                Moment.Condition => ParleyLines.For(condition, language),
                Moment.Taunt => ParleyLines.For(Remark.Taunt, language),
                _ => all.GetValueOrDefault(moment) ?? [],
            };
            var fresh = lines.Where(line => !recent.Contains(line)).OrderBy(_ => random.Next()).ToArray();
            // Asking to repeat is needed again and again, and has nothing new to say
            if (fresh.Length == 0 && lines.Length > 0 && (thrift == Thrift.NearlyAlways || moment is Moment.Repeat or Moment.Unclear))
            {
                fresh = [lines.MinBy(line => LastIndexOf(recent, line))!];
            }

            var recorded = fresh.Where(isRecorded).ToArray();
            var offered = recorded.Length >= enough ? recorded : recorded.Concat(fresh.Except(recorded));
            chosen.AddRange(offered.Take(ForEachMoment).Select(line => (moment, line)));
        }

        return new ReadyChoice(chosen, thrift);
    }

    private static int LastIndexOf(IReadOnlyList<string> recent, string line)
    {
        for (var i = recent.Count - 1; i >= 0; i--)
        {
            if (recent[i] == line)
            {
                return i;
            }
        }

        return -1;
    }

    private static string StyleOf(Moment moment) => moment switch
    {
        Moment.Praise or Moment.Encourage => "fired up, rough",
        Moment.Fighting => "shouting over gunfire",
        Moment.Hurt => "in pain, strained",
        Moment.Alert or Moment.Think => "low voice, alert",
        Moment.Joke => "dry, amused",
        Moment.Offended or Moment.KeepsWeapon => "irritated",
        Moment.Dead => "low voice, grim",
        Moment.Surrender or Moment.GiveLoot => "scared, tense",
        Moment.Prisoner => "low voice, scared",
        Moment.Refuse => "angry, contemptuous",
        Moment.Insulted => "shouting, furious",
        Moment.Hello or Moment.WhoAreYou or Moment.Unclear or Moment.SmallTalk => "wary, tense",
        Moment.Peace or Moment.Gift or Moment.Trade or Moment.Leave => "tense, relieved",
        _ => "calm, tired",
    };

    private static Dictionary<Moment, string[][]> Read((Moment Moment, string Lines)[] table) => table.ToDictionary(row => row.Moment, row =>
    {
        var lines = row.Lines.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(line => line.Split(" | ")).ToArray();
        return new[] { lines.Select(line => line[0].Trim()).ToArray(), lines.Select(line => line[1].Trim()).ToArray() };
    });
}

/// <summary>The ready lines that the AI may answer with this time, each with its number.</summary>
public sealed partial class ReadyChoice(IReadOnlyList<(Moment Moment, string Text)> lines, Thrift thrift)
{
    public static readonly ReadyChoice None = new([], Thrift.Never);

    /// <summary>The number that stands for the usual answer to an order, which the plugin already has.</summary>
    private const string Usual = "#0";

    public IReadOnlyList<(Moment Moment, string Text)> Lines => lines;

    /// <summary>For the AI. Empty when there are none.</summary>
    /// <param name="mate">True for a teammate, who has one field to fill instead of three.</param>
    public string Prompt(bool mate)
    {
        if (lines.Count == 0)
        {
            return "";
        }

        var groups = lines.Select((line, i) => (line.Moment, line.Text, Number: i + 1)).GroupBy(line => line.Moment)
            .Select(group => $"{(mate ? "" : $"\"{FieldOf(group.Key)}\", ")}{Describe(group.Key)}: {string.Join(" ", group.Select(line => $"#{line.Number} {line.Text}"))}");
        return $"""
            Ready lines, which you can say by giving only their number, such as "#7", as the value of the field{(mate ? "" : "; each one only in the field written before it")}:
            {string.Join("\n", groups)}
            {(mate ? $"\"{Usual}\" is the usual short answer to an order: give it whenever the order isn't \"none\"." : "")}
            The number is never spoken: it stands alone as the whole value. Never write it next to words of your own, and never talk about numbers or lines.
            If you can't make sense of what they said, always answer with one of the numbers after "{Describe(mate ? Moment.Repeat : Moment.Unclear)}", and don't repeat their words.
            {(thrift == Thrift.NearlyAlways
                ? "Nearly always answer with a number: a line that fits loosely is better than a new one. Write your own words only when they ask something precise and none of these answers it."
                : "Answer with a number whenever one of these fits what they said. Write your own words only when none does: a precise question, something to call by its name, an answer that would make no sense.")}
            """;
    }

    /// <summary>The words that the AI means: a ready line, or its own. Empty when it gave a number that isn't there or doesn't fit.</summary>
    /// <param name="field">"yes", "no" or "condition" for a stranger, null for a teammate.</param>
    public string Resolve(string said, string? field)
    {
        // Not without the brackets: "[#7]" is a number too
        var number = Alone().Match(said) is { Success: true } alone ? alone : AtStart().Match(said);
        if (lines.Count == 0 || !number.Success)
        {
            // "Che? Ridillo. #17": the words are what counts, and nobody may read out the number
            said = WithoutNumbers(said);
            if (thrift == Thrift.Never)
            {
                return said;
            }

            // Its own way of asking to repeat is worth no more than a ready one
            return ReadyLines.SameAs(said) ?? (field is null or "yes" && ReadyLines.AsksToRepeat(said)
                ? lines.FirstOrDefault(line => line.Moment is Moment.Repeat or Moment.Unclear).Text ?? said : said);
        }

        // "#7 Va bene": the number is what counts
        return int.TryParse(number.Groups[1].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var which) && which >= 1 && which <= lines.Count
            && (field == null || FieldOf(lines[which - 1].Moment) == field || (lines[which - 1].Moment == Moment.Taunt && field == "no"))
            ? lines[which - 1].Text : "";
    }

    /// <summary>A line as it may be heard and read: no number of a ready line, wherever and however the AI has written it.</summary>
    public static string WithoutNumbers(string said)
    {
        if (!Number().IsMatch(said))
        {
            return said;
        }

        var words = Number().Replace(said, " ").Replace("#", "");
        // What the number leaves behind: "Pazienza, #20" and "Va bene (#7)."
        words = Leftover().Replace(EmptyBrackets().Replace(words, " "), "$1");
        words = Dangling().Replace(Spaces().Replace(words, " "), "").Trim().TrimStart(',', ';', ' ');
        return Delivery.Strip(words).Any(char.IsLetterOrDigit) ? words : "";
    }

    /// <summary>"#7", "[calm] (#7)", or only "7".</summary>
    [GeneratedRegex(@"^\s*(?:\[[^\[\]#\d]*\]\s*)*[\[(""']*\s*(?:(?:#|№|\bhashtag\b|\bcancelletto\b)\s*)?(\d+)[\])""'.!\s]*$", RegexOptions.IgnoreCase)]
    private static partial Regex Alone();

    /// <summary>"#7 Va bene".</summary>
    [GeneratedRegex(@"^\s*(?:\[[^\[\]#\d]*\]\s*)*[\[(""']*\s*(?:#|№)\s*(\d+)")]
    private static partial Regex AtStart();

    [GeneratedRegex(@"(?:#|№|\bhashtag\b|\bcancelletto\b)\s*\d+", RegexOptions.IgnoreCase)]
    private static partial Regex Number();

    [GeneratedRegex(@"[\[(]\s*[\])]")]
    private static partial Regex EmptyBrackets();

    [GeneratedRegex(@"\s+([,;:.!?…])")]
    private static partial Regex Leftover();

    [GeneratedRegex(@"[\s,;:\-–—]+$")]
    private static partial Regex Dangling();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Spaces();

    private static string FieldOf(Moment moment) => moment switch
    {
        Moment.Condition => "condition",
        Moment.Refuse or Moment.Insulted => "no",
        _ => "yes",
    };

    private static string Describe(Moment moment) => moment switch
    {
        Moment.Yes => "agreeing",
        Moment.No => "disagreeing",
        Moment.DontKnow => "you don't know",
        Moment.Repeat => "you didn't understand",
        Moment.Welcome => "they thank you",
        Moment.Praise => "they or the team did well",
        Moment.Encourage => "they are worried or scared",
        Moment.Fine => "they ask how you are",
        Moment.Hurt => "they ask how you are, and you are wounded",
        Moment.Alert => "about the quiet around",
        Moment.Fighting => "in the middle of the fight",
        Moment.Joke => "joking, small talk",
        Moment.Offended => "they insult or provoke you",
        Moment.Sorry => "they blame you",
        Moment.Forgive => "they apologise",
        Moment.KeepsWeapon => "they want you to drop your weapon",
        Moment.Loot => "about loot",
        Moment.Dead => "about someone dead",
        Moment.Home => "about getting out",
        Moment.Enemy => "about an enemy or a stranger",
        Moment.Greeting => "they call you or greet you",
        Moment.Think => "they ask what to do",
        Moment.Peace => "intent peace",
        Moment.Surrender => "intent surrender",
        Moment.GiveLoot => "intent give_loot",
        Moment.Gift => "intent ask_gift",
        Moment.Trade => "intent trade",
        Moment.Leave => "intent leave",
        Moment.Hello => "intent none, a greeting or a call",
        Moment.WhoAreYou => "intent none, they ask who you are",
        Moment.Unclear => "intent none, it makes no sense",
        Moment.SmallTalk => "intent none, a question or small talk",
        Moment.Prisoner => "intent none",
        Moment.Taunt => "intent none, a taunt",
        Moment.Refuse => "refusing",
        Moment.Insulted => "intent insult",
        _ => "what you want first",
    };
}
