namespace Pobratym.Team;

public enum TidyBy { Category, Space, Value }

/// <summary>In the order they take in the stash.</summary>
public enum StashKind { Cases, Weapons, Gear, Magazines, Ammo, Grenades, Parts, Medicine, Food, Keys, Money, Info, Barter, Other }

/// <param name="Join">Rounds and money of the same kind in full piles.</param>
/// <param name="UseCases">Each thing in the most suitable box the player has.</param>
/// <param name="Turn">Things can be turned to save room.</param>
/// <param name="InsideCases">What is in the boxes is tidied too.</param>
public sealed record TidyOptions(TidyBy By = TidyBy.Category, bool Join = true, bool UseCases = true, bool Turn = true, bool InsideCases = false);

/// <param name="Joined">Piles that are gone because they were joined to others.</param>
/// <param name="Boxed">Things that went from the stash in a box.</param>
/// <param name="Problem">Why nothing was done.</param>
public sealed record TidyResult(Stash After, int Joined, int Boxed, string? Problem);

/// <summary>Automatic tidying of the stash. It never throws anything away, and leaves alone what is protected.</summary>
public static class StashTidy
{
    private const string SimpleContainer = "5795f317245977243854e041";
    // In the order they are looked for: a magazine is also a part, a case of the game is not gear
    private static readonly (StashKind Kind, string[] Ancestors)[] Kinds =
    [
        (StashKind.Cases, [SimpleContainer]),
        (StashKind.Weapons, ["5422acb9af1c889c16000029", "5447e1d04bdc2dff2f8b4567"]),
        (StashKind.Magazines, ["5448bc234bdc2d3c308b4569"]),
        (StashKind.Ammo, ["5485a8684bdc2da71d8b4567", "543be5cb4bdc2deb348b4568"]),
        (StashKind.Grenades, ["543be6564bdc2df4348b4568"]),
        (StashKind.Parts, ["5448fe124bdc2da5018b4567"]),
        (StashKind.Medicine, ["543be5664bdc2dd4348b4569"]),
        (StashKind.Food, ["543be6674bdc2df1348b4569"]),
        (StashKind.Keys, ["543be5e94bdc2df1348b4568"]),
        (StashKind.Money, ["543be5dd4bdc2deb348b4569"]),
        (StashKind.Info, ["5448ecbe4bdc2d60728b4568", "664b81bfa322b5b99a037a03", "567849dd4bdc2d150f8b456e", "6a28212a0368f4438b0d0a45"]),
        (StashKind.Barter, ["5448eb774bdc2d0a728b4567", "6759673c76e93d8eb20b2080"]),
        (StashKind.Gear, ["543be5f84bdc2dd4348b456a", "5645bcb74bdc2ded0b8b4578", "5448e53e4bdc2d60728b4567", "5448e5284bdc2dcb718b4567", "5448bf274bdc2dfc2f8b456a"]),
    ];

    public static StashKind KindOf(string item, Catalog catalog)
    {
        foreach (var (kind, ancestors) in Kinds)
        {
            if (ancestors.Any(ancestor => catalog.Is(item, ancestor)))
            {
                return kind;
            }
        }

        return StashKind.Other;
    }

    public static TidyResult Plan(Stash stash, TidyOptions options, Catalog catalog)
    {
        var after = stash;
        var joined = 0;
        var boxed = 0;
        if (options.Join)
        {
            (after, joined) = JoinPiles(after, catalog);
        }

        if (options.UseCases)
        {
            (after, boxed) = FillCases(after, catalog);
        }

        if (options.InsideCases)
        {
            foreach (var box in after.In(after.Root).Where(thing => !thing.IsProtected && IsCase(thing, catalog)).ToList())
            {
                foreach (var grid in after.GridsOf(box.Id))
                {
                    // A box that is so full that it can't be done better stays as it is
                    after = Arrange(after, box.Id, grid, options, catalog) ?? after;
                }
            }
        }

        // Tidying must not end up with less free room than before, nor with something left out
        return Arrange(after, after.Root, after.GridsOf(after.Root)[0], options, catalog) is { } tidy
            ? new TidyResult(tidy, joined, boxed, null)
            : new TidyResult(stash, 0, 0, "Con queste scelte non ci sta tutto: libera qualche casella, permetti di girare gli oggetti o proteggine di meno.");
    }

    private static bool IsCase(StashThing thing, Catalog catalog) => catalog.Is(thing.Item, SimpleContainer) && catalog.GridsOf(thing.Item).Count > 0;

    /// <summary>In the stash and in its boxes. Rigs and backpacks are left as the player packed them.</summary>
    private static (Stash After, int Joined) JoinPiles(Stash stash, Catalog catalog)
    {
        var boxes = stash.In(stash.Root).Where(thing => !thing.IsProtected && IsCase(thing, catalog)).Select(thing => thing.Id).ToHashSet();
        var joined = 0;
        foreach (var pile in stash.Things.Values
            .Where(thing => (thing.Container == stash.Root || boxes.Contains(thing.Container)) && !thing.IsProtected && catalog.StackOf(thing.Item) > 1)
            .GroupBy(thing => stash.FactsOf(thing.Id).Kind).Where(group => group.Count() > 1))
        {
            // Those in a box are filled first, then the biggest
            var order = pile.OrderBy(thing => thing.Container == stash.Root).ThenByDescending(thing => thing.Count).ThenBy(thing => thing.Id, StringComparer.Ordinal).Select(thing => thing.Id).ToList();
            var into = 0;
            var from = order.Count - 1;
            while (into < from)
            {
                if (stash.Join(order[from], order[into]) is not { } next)
                {
                    into++;
                    continue;
                }

                stash = next;
                if (!stash.Things.ContainsKey(order[from]))
                {
                    joined++;
                    from--;
                }
            }
        }

        return (stash, joined);
    }

    private static (Stash After, int Boxed) FillCases(Stash stash, Catalog catalog)
    {
        var known = catalog.Carriable();
        // The box that takes the fewest kinds of things is the most suitable. One that takes nearly everything is for the player to fill
        var boxes = stash.In(stash.Root).Where(thing => !thing.IsProtected && IsCase(thing, catalog))
            .GroupBy(thing => thing.Item)
            .Select(group => (Boxes: group.OrderBy(thing => thing.Y).ThenBy(thing => thing.X).Select(thing => thing.Id).ToList(),
                Takes: known.Count(item => catalog.Find(group.Key)!.Props.Grids!.Any(grid => new Grid(group.Key, grid).Accepts(item.Id, catalog)))))
            .Where(group => group.Takes < known.Count * 0.6)
            .OrderBy(group => group.Takes).SelectMany(group => group.Boxes).ToList();
        var boxed = 0;
        foreach (var thing in stash.In(stash.Root).Where(thing => !thing.IsProtected && !IsCase(thing, catalog))
            .OrderByDescending(thing => stash.FactsOf(thing.Id).Size is var size ? size.Width * size.Height : 0).ThenBy(thing => thing.Item, StringComparer.Ordinal).ThenBy(thing => thing.Id, StringComparer.Ordinal).ToList())
        {
            foreach (var box in boxes)
            {
                if (stash.PutIn([thing.Id], box) is { } next)
                {
                    stash = next;
                    boxed++;
                    break;
                }
            }
        }

        return (stash, boxed);
    }

    /// <summary>One compartment. Null when not everything fits.</summary>
    private static Stash? Arrange(Stash stash, string container, GridSize grid, TidyOptions options, Catalog catalog)
    {
        var free = stash.In(container).Where(thing => thing.Grid == grid.Name && !thing.IsProtected).ToList();
        if (free.Count == 0)
        {
            return stash;
        }

        var moving = free.Select(thing => thing.Id).ToHashSet();
        int Area(StashThing thing) => stash.FactsOf(thing.Id).Size is var size ? size.Width * size.Height : 0;
        int Longest(StashThing thing) => stash.FactsOf(thing.Id).Size is var size ? Math.Max(size.Width, size.Height) : 0;
        IOrderedEnumerable<StashThing> Same(IOrderedEnumerable<StashThing> things) => things.ThenBy(thing => catalog.NameOf(thing.Item), StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(thing => thing.Item, StringComparer.Ordinal).ThenByDescending(thing => thing.Count).ThenBy(thing => thing.Id, StringComparer.Ordinal);

        var tight = new[]
        {
            Same(free.OrderByDescending(Area).ThenByDescending(Longest)),
            Same(free.OrderByDescending(Longest).ThenByDescending(Area)),
            Same(free.OrderByDescending(thing => stash.FactsOf(thing.Id).Size.Height).ThenByDescending(Area)),
        }.Select(order => order.ToList()).ToList();
        IEnumerable<Stash?> Tight() => tight.Select(order => Place(order, _ => 0));

        return options.By switch
        {
            TidyBy.Space => Best(Tight()),
            TidyBy.Value => Place(Same(free.OrderByDescending(thing => stash.ValueOf(thing) / Math.Max(1, Area(thing)))).ToList(), _ => 0) ?? Best(Tight()),
            _ => Place(ByKind(), thing => (int)KindOf(thing.Item, catalog)) ?? Place(ByKind(), _ => 0) ?? Best(Tight()),
        };

        List<StashThing> ByKind() => [.. Same(free.OrderBy(thing => KindOf(thing.Item, catalog)).ThenByDescending(Area).ThenByDescending(Longest))];

        Stash? Best(IEnumerable<Stash?> tries) => tries.OfType<Stash>().MinBy(RowsUsed);

        int RowsUsed(Stash tried) => tried.In(container).Where(thing => thing.Grid == grid.Name && thing.IsPlaced).Max(thing => thing.Y + tried.SizeOf(thing).Height);

        // Each group starts where the one before is ending, so that they stay together without leaving empty rows between them
        Stash? Place(List<StashThing> order, Func<StashThing, int> group)
        {
            var space = stash.Space(container, grid.Name, moving)!;
            var now = stash;
            int current = -1, start = 0, end = 0;
            foreach (var thing in order)
            {
                var size = stash.FactsOf(thing.Id).Size;
                if (group(thing) != current)
                {
                    current = group(thing);
                    start = Math.Max(start, end - (options.Turn ? Math.Min(size.Width, size.Height) : stash.SizeOf(thing).Height));
                }

                var place = options.Turn ? space.Find(size.Width, size.Height, start) : FindAs(stash.SizeOf(thing), thing.Turned);
                if (place is null)
                {
                    return null;
                }

                var (width, height) = place.Turned ? (size.Height, size.Width) : (size.Width, size.Height);
                space.Occupy(place.X, place.Y, width, height);
                end = Math.Max(end, place.Y + height);
                now = now.Changed(thing with { X = place.X, Y = place.Y, Turned = place.Turned });
            }

            return now;

            KitPlace? FindAs(Cells cells, bool turned)
            {
                for (var y = start; y <= grid.Rows - cells.Height; y++)
                {
                    for (var x = 0; x <= grid.Columns - cells.Width; x++)
                    {
                        if (space.IsFree(x, y, cells.Width, cells.Height))
                        {
                            return new KitPlace(x, y, turned);
                        }
                    }
                }

                return null;
            }
        }
    }
}
