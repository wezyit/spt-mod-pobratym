using Pobratym.Client.Talks;
using Pobratym.Client.Team;

namespace Pobratym.Client.Raid;

/// <summary>Who is who in the team: how they are called and what they carry.</summary>
internal sealed partial class RaidSession
{
    /// <summary>What is needed to understand who an order is for, read while still on the main thread.</summary>
    private sealed record TeamMember(CallSign Call, Arm[] Arms, bool Medic, string Style)
    {
        public static TeamMember Of(Mate mate) =>
            new(new CallSign(mate.Info.Name, mate.Info.Nick, mate.Info.Number), new Kit(mate.Bot.GetPlayer).Arms, mate.Info.Medic, mate.Info.Style);
    }

    /// <summary>For the AI, in English: how the team call each other.</summary>
    private string CallsFor(Mate mate)
    {
        string Numbered(Mate one) => $"{(one == mate ? "you are" : $"{one.Info.Name} is")} number {CallReader.Word(one.Info.Number, "en")}";
        var nick = mate.Info.Nick.Length > 0 ? $"The player may also call you {mate.Info.Nick}. " : "";
        return nick + (mate.Info.Number > 0
            ? $"On the radio everyone has a number, like soldiers: the player is number One, the lead; {string.Join("; ", _squad.Listening.Where(one => one.Info.Number > 0).Select(Numbered))}. Use them to call each other and to report, not in every sentence."
            : "You call each other by name.");
    }

    /// <summary>For the AI, in English.</summary>
    private static string Carried(Mate mate)
    {
        if (new Kit(mate.Bot.GetPlayer).Now is not { } has)
        {
            return "unknown";
        }

        var gun = has.Weapon == null ? "no gun in hand" : $"{has.Weapon} ({has.InHands.ToString().ToLowerInvariant()}), {has.SpareMagazines ?? 0} spare magazines";
        return gun + (has.SlungWeapon == null ? "" : $", also {has.SlungWeapon}") + (mate.Info.Medic ? ", medicines for the team" : "");
    }
}
