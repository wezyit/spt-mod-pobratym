namespace Pobratym.Team;

/// <summary>What to change on the player's body to have them wear a loadout, without touching the profile.</summary>
/// <param name="Added">New items. The ones without a parent go to the stash, the others have one that is in the profile or in this list.</param>
/// <param name="ToStash">Ids of the things that are in the way: they leave the body with all that is in them.</param>
/// <param name="Notes">Sentences for the player: what came out different from what they chose.</param>
public sealed record DressingPlan(IReadOnlyList<KitItem> Added, IReadOnlyList<string> ToStash, IReadOnlyList<string> Notes, string? Problem)
{
    /// <summary>The player's own things that go on them instead of new ones: the id is that of the profile, the rest is where they go. Only from <see cref="Reuse"/>.</summary>
    public IReadOnlyList<KitItem> Moved { get; init; } = [];
    /// <summary>Piles in the stash that are used up, by id: how many are left, 0 for the ones that go.</summary>
    public IReadOnlyDictionary<string, int> Piles { get; init; } = new Dictionary<string, int>();
    /// <summary>What the player doesn't have, by item: it is to be paid.</summary>
    public IReadOnlyDictionary<string, int> Bought { get; init; } = new Dictionary<string, int>();
}

/// <summary>
/// Puts a loadout with brand new items on the player. What is already there and just the same stays, so that asking twice changes nothing.
/// Places that were not chosen are left alone, unless what is there can't be worn together with the rest.
/// </summary>
public static class Dressing
{
    public static DressingPlan Plan(Loadout loadout, IReadOnlyList<WeaponBuild> builds, Belongings owned, Catalog catalog)
    {
        var kit = KitBuilder.Build(loadout, catalog, builds: builds, loose: true, pockets: owned.PocketsItem);
        var inside = kit.Items.Where(item => item.Parent is not null).ToLookup(item => item.Parent!);
        var added = new List<KitItem>();
        var toStash = new List<string>();
        var notes = kit.Problems.ToList();
        var worn = new Dictionary<GearSlot, string>();
        var parts = new Dictionary<GearSlot, IReadOnlyList<string>>();
        foreach (var piece in inside[kit.EquipmentId])
        {
            if (Enum.TryParse<GearSlot>(piece.Slot, out var slot) && piece.Slot == slot.ToString())
            {
                worn[slot] = piece.Template;
                parts[slot] = piece.Exact ? [.. All(piece).Select(part => part.Template)] : [piece.Template];
                if (owned.InSlot(slot) is { } old)
                {
                    if (owned.LooksLike(old, piece, inside))
                    {
                        continue;
                    }

                    toStash.Add(old);
                }

                Add(piece with { Parent = owned.Equipment });
            }
            else if (piece.Slot == Packing.Pockets)
            {
                FillPockets(piece);
            }
            else if (piece.Slot != Packing.Secure)
            {
                // It has no place in what they wear
                Add(piece with { Parent = null, Slot = null, Place = null });
            }
        }

        if (worn.Count == 0 && added.Count == 0 && inside[kit.EquipmentId].All(piece => !inside[piece.Id].Any()))
        {
            return new DressingPlan([], [], notes, string.Join(" ", notes.Append("Non hai scelto nessun equipaggiamento.")));
        }

        foreach (var slot in Enum.GetValues<GearSlot>().Where(slot => !worn.ContainsKey(slot)))
        {
            if (owned.InSlot(slot) is { } other && owned.TemplateOf(other) is { } template
                && worn.FirstOrDefault(piece => catalog.Clash(slot, [template], piece.Key, parts[piece.Key])) is { Value: { } reason })
            {
                toStash.Add(other);
                notes.Add($"{catalog.NameOf(template)} è nello stash: non si può portare insieme a {catalog.NameOf(reason)}.");
            }
        }

        return new DressingPlan(added, toStash, notes, null);

        IEnumerable<KitItem> All(KitItem item) => inside[item.Id].SelectMany(All).Prepend(item);

        void Add(KitItem item)
        {
            added.Add(item);
            foreach (var part in inside[item.Id])
            {
                Add(part);
            }
        }

        void FillPockets(KitItem pockets)
        {
            // Some editions of the game have bigger ones
            var own = owned.Pockets;
            var grids = own is null ? [] : catalog.GridsOf(own.Value.Item).ToDictionary(grid => grid.Name);
            var there = own is null ? [] : owned.ThingsIn(own.Value.Id, catalog).ToList();
            foreach (var piece in inside[pockets.Id])
            {
                if (piece.Place is not { } place || !grids.TryGetValue(piece.Slot!, out var grid))
                {
                    Add(piece with { Parent = null, Slot = null, Place = null });
                    continue;
                }

                var size = Turned(catalog.SizeOf(piece.Template), place.Turned);
                if (place.X + size.Width > grid.Columns || place.Y + size.Height > grid.Rows)
                {
                    Add(piece with { Parent = null, Slot = null, Place = null });
                    continue;
                }

                var inTheWay = there.Where(thing => thing.Grid == piece.Slot && Overlap(thing, place, size)).ToList();
                if (inTheWay is [var same] && same.X == place.X && same.Y == place.Y && same.Turned == place.Turned && owned.LooksLike(same.Id, piece, inside))
                {
                    continue;
                }

                toStash.AddRange(inTheWay.Select(thing => thing.Id).Except(toStash));
                Add(piece with { Parent = own!.Value.Id });
            }
        }
    }

    private static Cells Turned(Cells size, bool turned) => turned ? new Cells(size.Height, size.Width) : size;

    private static bool Overlap(SecureThing thing, KitPlace place, Cells size)
    {
        var other = Turned(thing.Size, thing.Turned);
        return thing.X < place.X + size.Width && place.X < thing.X + other.Width && thing.Y < place.Y + size.Height && place.Y < thing.Y + other.Height;
    }
}
