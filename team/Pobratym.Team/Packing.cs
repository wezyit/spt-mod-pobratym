namespace Pobratym.Team;

/// <summary>Something put in a precise place of what they wear.</summary>
/// <param name="Container">"Pockets", "TacticalVest" or "Backpack": see <see cref="Packing.Containers"/>.</param>
/// <param name="Grid">The game's name of the compartment, such as "pocket1" or "main".</param>
/// <param name="X">Cells from the left, of the item's top left corner.</param>
/// <param name="Turned">Its width goes down.</param>
/// <param name="Count">For what stacks, such as rounds.</param>
/// <param name="Ammo">For magazines, what they are filled with. Null is what the weapon they fit fires, or empty when they fit none.</param>
public sealed record Content(string Item, string Container, string Grid, int X, int Y, bool Turned = false, int Count = 1, string? Ammo = null)
{
    /// <summary>
    /// For magazines that are not full of one kind of round, what is in them from the bottom to the top: the last one is fired first.
    /// <see cref="Ammo"/> is not used then. Null is full, an empty list is empty.
    /// </summary>
    public IReadOnlyList<Load>? Loads { get; init; }
}

/// <summary>Some rounds of the same kind, one after the other in a magazine.</summary>
public sealed record Load(string Ammo, int Count);

/// <summary>A compartment of a container.</summary>
public sealed record GridSize(string Name, int Columns, int Rows);

public sealed record Cells(int Width, int Height);

/// <summary>A free place found for an item.</summary>
public sealed record Room(string Container, string Grid, int X, int Y, bool Turned);

/// <summary>
/// What fits where in the pockets, rig and backpack of a loadout. For the screen: make a new one after each change, it costs nothing.
/// It only knows <see cref="Loadout.Contents"/>: spare magazines and supplies without a place are put in what is left by <see cref="KitBuilder"/>.
/// </summary>
public sealed class Packing
{
    public const string Pockets = "Pockets";
    /// <summary>The player's secure container, in <see cref="PlayerGear.SecureContents"/>.</summary>
    public const string Secure = "SecuredContainer";
    private readonly Catalog _catalog;
    private readonly List<(string Container, Grid Grid)> _grids = [];
    private readonly List<Content> _misplaced = [];

    /// <param name="pockets">The player's own, from <see cref="Belongings.PocketsItem"/>. Null is the ones that teammates have.</param>
    public Packing(Loadout loadout, Catalog catalog, string? pockets = null)
        : this(Containers(loadout, pockets), loadout.Contents, catalog)
    {
    }

    private Packing(IEnumerable<(string Name, string Item)> containers, IEnumerable<Content> contents, Catalog catalog)
    {
        _catalog = catalog;
        foreach (var (name, item) in containers)
        {
            _grids.AddRange((catalog.Find(item)?.Props.Grids ?? []).Select(grid => (name, new Grid(item, grid))));
        }

        foreach (var content in contents)
        {
            if (!Fits(content.Item, content.Container, content.Grid, content.X, content.Y, content.Turned))
            {
                _misplaced.Add(content);
                continue;
            }

            var size = catalog.SizeOf(content.Item);
            Find(content.Container, content.Grid)!.Occupy(content.X, content.Y, content.Turned ? size.Height : size.Width, content.Turned ? size.Width : size.Height);
        }
    }

    /// <summary>The player's secure container.</summary>
    /// <param name="container">Item of the container: the one they want, or the one they have.</param>
    public static Packing OfSecure(string container, IEnumerable<Content> contents, Catalog catalog) => new([(Secure, container)], contents, catalog);

    /// <summary>What no longer has its place, for example because the rig was changed. The kit puts it elsewhere, if there is room.</summary>
    public IReadOnlyList<Content> Misplaced => _misplaced;

    /// <summary>Name and item of each container that is worn, in the order they are filled.</summary>
    public static IReadOnlyList<(string Name, string Item)> Containers(Loadout loadout, string? pockets = null) =>
    [
        .. new[] { GearSlot.TacticalVest }.Where(slot => Worn(slot, loadout)).Select(slot => (slot.ToString(), loadout.Slots[slot].Item)),
        (Pockets, pockets ?? KitBuilder.PocketsTemplate),
        .. new[] { GearSlot.Backpack }.Where(slot => Worn(slot, loadout)).Select(slot => (slot.ToString(), loadout.Slots[slot].Item)),
    ];

    /// <summary>Whether an item can be put there now. To move one, make the packing without it first.</summary>
    public bool Fits(string item, string container, string grid, int x, int y, bool turned = false)
    {
        var size = _catalog.SizeOf(item);
        return _catalog.CanCarry(item) && Find(container, grid) is { } place && place.Accepts(item, _catalog)
            && place.IsFree(x, y, turned ? size.Height : size.Width, turned ? size.Width : size.Height);
    }

    /// <summary>The first free place, in one container or in any. Null when there is none.</summary>
    public Room? FirstRoom(string item, string? container = null)
    {
        if (!_catalog.CanCarry(item))
        {
            return null;
        }

        var size = _catalog.SizeOf(item);
        foreach (var (name, grid) in _grids.Where(grid => container is null || grid.Container == container))
        {
            if (grid.Accepts(item, _catalog) && grid.Find(size.Width, size.Height) is { } place)
            {
                return new Room(name, grid.Name, place.X, place.Y, place.Turned);
            }
        }

        return null;
    }

    /// <summary>Whether one compartment, empty, could ever hold it: when false, no amount of tidying up helps.</summary>
    public bool CouldFit(string item, string? container = null)
    {
        var size = _catalog.SizeOf(item);
        return _catalog.CanCarry(item) && _grids.Any(grid => (container is null || grid.Container == container) && grid.Grid.Accepts(item, _catalog)
            && ((size.Width <= grid.Grid.Columns && size.Height <= grid.Grid.Rows) || (size.Height <= grid.Grid.Columns && size.Width <= grid.Grid.Rows)));
    }

    private Grid? Find(string container, string grid) => _grids.FirstOrDefault(place => place.Container == container && place.Grid.Name == grid).Grid;

    private static bool Worn(GearSlot slot, Loadout loadout) => loadout.Slots.GetValueOrDefault(slot) is not null;
}

/// <summary>A compartment and which of its cells are taken.</summary>
/// <param name="container">Id of the item it belongs to.</param>
internal sealed class Grid(string container, RawGrid raw)
{
    private readonly bool[,] _taken = new bool[raw.Props.Columns, raw.Props.Rows];

    public string Container => container;
    public string Name => raw.Name;
    public int Columns => raw.Props.Columns;
    public int Rows => raw.Props.Rows;

    public bool Accepts(string item, Catalog catalog) =>
        raw.Props.Filters is not { Length: > 0 } filters || filters.All(filter =>
            (filter.Filter is not { Length: > 0 } || catalog.Matches(item, filter.Filter))
            && (filter.ExcludedFilter is not { Length: > 0 } || !catalog.Matches(item, filter.ExcludedFilter)));

    public KitPlace? Find(int width, int height, int fromRow = 0)
    {
        for (var y = fromRow; y < Rows; y++)
        {
            for (var x = 0; x < Columns; x++)
            {
                if (IsFree(x, y, width, height))
                {
                    return new KitPlace(x, y, false);
                }

                if (width != height && IsFree(x, y, height, width))
                {
                    return new KitPlace(x, y, true);
                }
            }
        }

        return null;
    }

    public bool IsFree(int x, int y, int width, int height)
    {
        if (x < 0 || y < 0 || width < 1 || height < 1 || x + width > Columns || y + height > Rows)
        {
            return false;
        }

        for (var i = 0; i < width * height; i++)
        {
            if (_taken[x + i % width, y + i / width])
            {
                return false;
            }
        }

        return true;
    }

    public void Occupy(int x, int y, int width, int height)
    {
        for (var i = 0; i < width * height; i++)
        {
            _taken[x + i % width, y + i / width] = true;
        }
    }
}
