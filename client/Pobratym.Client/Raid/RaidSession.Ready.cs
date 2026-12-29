using EFT;
using Pobratym.Client.Talks;

namespace Pobratym.Client.Raid;

/// <summary>Answers taken from the lines that are paid only once.</summary>
internal sealed partial class RaidSession
{
    /// <summary>How many ready lines must be heard before the same one may come back.</summary>
    private const int RecentLines = 40;

    private readonly List<string> _recentLines = [];

    /// <summary>The player wants new words only when there is no other way.</summary>
    private static bool MustSave => PanelSettings.Voices.AreOnline && PanelSettings.Thrift == Thrift.NearlyAlways;

    /// <summary>The voices of the PC cost nothing, so there the AI writes everything.</summary>
    private ReadyChoice ReadyFor(BotOwner who, string character, Moment[] moments, Remark condition = Remark.Demand) =>
        PanelSettings.Voices.AreOnline && VoiceToPlayer(who.GetPlayer) is { } voice
            ? ReadyLines.Offer(character, PanelSettings.Language, moments, condition, PanelSettings.Thrift,
                line => _bank.Has(PanelSettings.Voices.Phrase(voice, line, ParleyLines.StyleOf(line))), _recentLines, Random.Shared)
            : ReadyChoice.None;

    private void Heard(string? line)
    {
        if (line == null || ParleyLines.StyleOf(line) == null)
        {
            return;
        }

        _recentLines.Remove(line);
        _recentLines.Add(line);
        if (_recentLines.Count > RecentLines)
        {
            _recentLines.RemoveAt(0);
        }
    }

    /// <summary>Whether nobody will say these words again: written by the AI, and not one of the ready lines.</summary>
    private static bool IsNew(string? line, bool isAi) => isAi && (line == null || ParleyLines.StyleOf(line) == null);
}
