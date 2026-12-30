namespace Pobratym.Team;

/// <summary>
/// The weapon that each job starts with, which the player then changes or puts together in the armory. A weapon the player has
/// chosen or built is never replaced here without asking.
/// </summary>
public static class RoleWeapons
{
    // The game's own ready-made builds; the sniper's have a magnifying sight on them
    private static readonly Gear Sv98 = new("55801eed4bdc2d89578b4588", "629766c15c9e3c392f7c2db0");
    private static readonly Gear G28 = new("6176aca650224f204c1da3fb", "6193e5f3aa34a3034236bdb3");
    private static readonly Gear Ak74M = new("5ac4cd105acfc40016339859");
    private static readonly Gear M4A1 = new("5447a9cd4bdc2dbd208b4567");
    // Their boxes of rounds are big: more would not fit
    private static readonly Gear Pkm = new("64637076203536ad5600c990", SpareMagazines: 1);
    private static readonly Gear M60 = new("65fb023261d5829b2d090755", SpareMagazines: 1);
    private static readonly Gear Rpk16 = new("5beed0f50db834001c062b12");

    // What the first starters had before there were weapons for the jobs
    private static readonly Gear[] Before = [new("5c46fbd72e2216398b5a8c9c"), new("57dc2fa62459775949412633")];

    private static readonly Dictionary<MateStyle, string[]> Categories = new()
    {
        [MateStyle.Assault] = ["5b5f78fc86f77409407a7f90", "5b5f78e986f77447ed5636b1", "5b5f796a86f774093f2ed3c0", "5b5f794b86f77409407a7f92"],
        [MateStyle.Marksman] = ["5b5f791486f774093f2ed3be", "5b5f798886f77447ed5636b5"],
        [MateStyle.Support] = ["5b5f79a486f77409407a7f94"],
    };

    /// <summary>The weapons to offer for a job, the one they start with first. Americans start with American ones.</summary>
    public static IReadOnlyList<Gear> For(MateStyle style, MateOrigin origin)
    {
        var isAmerican = origin == MateOrigin.American;
        return style switch
        {
            MateStyle.Marksman => isAmerican ? [G28, Sv98] : [Sv98, G28],
            MateStyle.Support => isAmerican ? [M60, Pkm, Rpk16] : [Pkm, M60, Rpk16],
            _ => isAmerican ? [M4A1, Ak74M] : [Ak74M, M4A1],
        };
    }

    /// <summary>Whether a weapon is of the kind that a job needs, whoever chose it.</summary>
    public static bool Suits(MateStyle style, string weapon, Catalog catalog) => catalog.CategoryOf(weapon).Any(category => Categories[style].Contains(category.Id));

    /// <summary>
    /// Gives a teammate a job. With no weapon, or with one of ours that nobody has touched, they get the new job's at once.
    /// </summary>
    /// <returns>
    /// The weapon to offer when they have one of the player's own that doesn't suit the job: ask, and only then put it in
    /// <see cref="GearSlot.FirstPrimaryWeapon"/>. Null when there is nothing to ask.
    /// </returns>
    public static Gear? Choose(Teammate mate, MateStyle style, Catalog catalog)
    {
        mate.Style = style;
        var offer = OfferFor(mate, catalog);
        if (offer is null || !IsOurs(mate))
        {
            return offer;
        }

        mate.Loadout.Slots[GearSlot.FirstPrimaryWeapon] = offer;
        return null;
    }

    /// <summary>What to offer to someone whose weapon doesn't suit the job they have; null when it does. It changes nothing.</summary>
    public static Gear? OfferFor(Teammate mate, Catalog catalog) =>
        mate.Loadout.Slots.GetValueOrDefault(GearSlot.FirstPrimaryWeapon) is { } has && Suits(mate.Style, has.Item, catalog)
            ? null
            : For(mate.Style, mate.Origin).FirstOrDefault(weapon => catalog.Find(weapon.Item) is not null);

    /// <summary>No weapon, or one exactly as we gave it: not another cartridge, nor other parts, nor one of the player's own.</summary>
    private static bool IsOurs(Teammate mate) => mate.Loadout.Slots.GetValueOrDefault(GearSlot.FirstPrimaryWeapon) is not { } has
        || Enum.GetValues<MateStyle>().SelectMany(style => For(style, mate.Origin)).Concat(Before).Contains(has);
}
