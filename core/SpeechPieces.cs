using System.Text.RegularExpressions;

namespace Pobratym;

/// <summary>Cuts a line where a person would breathe, so that its beginning can be heard while the rest is being made.</summary>
public static partial class SpeechPieces
{
    /// <summary>A shorter piece would sound cut off from the rest.</summary>
    private const int Shortest = 12;

    /// <summary>A first sentence longer than this is cut at a comma too.</summary>
    private const int LongStart = 60;

    public static IReadOnlyList<string> Split(string text)
    {
        var pieces = new List<string>();
        foreach (var sentence in SentenceEnd().Split(text.Trim()))
        {
            if (pieces.Count > 0 && (pieces[^1].Length < Shortest || sentence.Length < Shortest))
            {
                pieces[^1] += " " + sentence;
            }
            else
            {
                pieces.Add(sentence);
            }
        }

        if (pieces[0].Length > LongStart)
        {
            var pause = Pause().Matches(pieces[0]).FirstOrDefault(m => m.Index >= Shortest && pieces[0].Length - m.Index > Shortest);
            if (pause != null)
            {
                pieces.Insert(1, pieces[0][(pause.Index + pause.Length)..]);
                pieces[0] = pieces[0][..pause.Index];
            }
        }

        return pieces;
    }

    [GeneratedRegex(@"(?<=[.!?…])\s+")]
    private static partial Regex SentenceEnd();

    [GeneratedRegex(@"(?<=[,;:])\s+")]
    private static partial Regex Pause();
}
