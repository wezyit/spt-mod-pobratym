namespace Pobratym.Team;

/// <summary>Works out how the player's secure container ends up, without touching the profile.</summary>
/// <param name="Placed">Where each thing goes: one the player has, by <see cref="SecureThing.Id"/>, or a new one.</param>
/// <param name="ToStash">Ids of the things that have no room any more.</param>
public sealed record SecurePlan(IReadOnlyList<SecurePlace> Placed, IReadOnlyList<string> ToStash, string? Problem);

/// <param name="Id">Null for one that isn't in the container yet.</param>
public sealed record SecurePlace(string? Id, Content Wanted);

/// <summary>Something that is in the container now, with the size of what is mounted on it.</summary>
public sealed record SecureThing(string Id, string Item, string Grid, int X, int Y, bool Turned, Cells Size);

public static class SecureBox
{
    public static SecurePlan Plan(string container, IReadOnlyList<Content> wanted, IReadOnlyList<SecureThing> there, Catalog catalog)
    {
        var grids = (catalog.Find(container)?.Props.Grids ?? []).Select(grid => new Grid(container, grid)).ToList();
        var left = there.ToList();
        var placed = new List<SecurePlace>();
        foreach (var content in wanted)
        {
            var known = left.FirstOrDefault(thing => thing.Item == content.Item && thing.Grid == content.Grid && thing.X == content.X && thing.Y == content.Y)
                ?? left.FirstOrDefault(thing => thing.Item == content.Item);
            var size = known?.Size ?? catalog.SizeOf(content.Item);
            var grid = grids.FirstOrDefault(grid => grid.Name == content.Grid);
            if (!catalog.CanCarry(content.Item) || grid?.Accepts(content.Item, catalog) != true || !Put(grid, content.X, content.Y, content.Turned, size))
            {
                return new SecurePlan([], [], $"{catalog.NameOf(content.Item)} non entra in quel posto della tasca segreta.");
            }

            if (known is not null)
            {
                left.Remove(known);
            }

            placed.Add(new SecurePlace(known?.Id, content));
        }

        // The rest stays where it is if it can, then anywhere, then goes to the stash
        var moving = new List<SecureThing>();
        foreach (var thing in left)
        {
            if (grids.FirstOrDefault(grid => grid.Name == thing.Grid) is { } grid && grid.Accepts(thing.Item, catalog) && Put(grid, thing.X, thing.Y, thing.Turned, thing.Size))
            {
                placed.Add(new SecurePlace(thing.Id, new Content(thing.Item, Packing.Secure, thing.Grid, thing.X, thing.Y, thing.Turned)));
            }
            else
            {
                moving.Add(thing);
            }
        }

        var toStash = new List<string>();
        foreach (var thing in moving)
        {
            var room = grids.Where(grid => grid.Accepts(thing.Item, catalog)).Select(grid => (grid, place: grid.Find(thing.Size.Width, thing.Size.Height))).FirstOrDefault(room => room.place is not null);
            if (room.place is not { } place)
            {
                toStash.Add(thing.Id);
                continue;
            }

            Put(room.grid, place.X, place.Y, place.Turned, thing.Size);
            placed.Add(new SecurePlace(thing.Id, new Content(thing.Item, Packing.Secure, room.grid.Name, place.X, place.Y, place.Turned)));
        }

        return new SecurePlan(placed, toStash, null);
    }

    private static bool Put(Grid grid, int x, int y, bool turned, Cells size)
    {
        var (width, height) = turned ? (size.Height, size.Width) : (size.Width, size.Height);
        if (!grid.IsFree(x, y, width, height))
        {
            return false;
        }

        grid.Occupy(x, y, width, height);
        return true;
    }
}
