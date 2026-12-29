using System.Diagnostics;
using EFT.Ballistics;
using EFT.Interactive;
using UnityEngine;

namespace Pobratym.Client.Map;

/// <summary>
/// Measures the place from above with the game's own collisions, a little at each frame: no drawing of the maps has to come with the mod,
/// and maps added or changed by others work too.
/// </summary>
internal sealed class MapScan
{
    private readonly MapGrid _grid;
    private readonly float _ceiling;
    private readonly float _depth;
    // What each thing is made of, but for the terrain, which changes from place to place
    private readonly Dictionary<ulong, byte> _made = [];
    private TreeInteractive[]? _trees;
    private int _tree;
    private int _at;

    public MapScan(MapFrame frame, float highest, float lowest)
    {
        _grid = new MapGrid(frame);
        // Above every roof: a ray that starts inside a skyscraper falls through it down to the cellars
        _ceiling = highest + 1000f;
        _depth = _ceiling - lowest + 80f;
    }

    public MapGrid Grid => _grid;
    public bool Done => _at >= _grid.Top.Length && _tree >= _trees?.Length;
    public float Progress => _at / (float)_grid.Top.Length;

    /// <summary>What stops people and bullets.</summary>
    public static int Solid => LayerMask.GetMask("Terrain", "HighPolyCollider", "LowPolyCollider");

    public void Go(float milliseconds)
    {
        var (frame, down) = (_grid.Frame, Vector3.down);
        // Bullets meet finer shapes than people do, and those know what they are made of
        var water = LayerMask.GetMask("Water");
        var fine = LayerMask.GetMask("Terrain", "HighPolyCollider") | water;
        var rough = LayerMask.GetMask("LowPolyCollider");
        var clock = Stopwatch.StartNew();
        // Looking at the clock costs as much as a measure
        for (var done = 1; _at < _grid.Top.Length; done++)
        {
            if ((done & 31) == 0 && clock.Elapsed.TotalMilliseconds > milliseconds)
            {
                return;
            }

            Measure(_at++, frame, down, fine, rough, water);
        }

        _trees ??= MapSpots.InScene<TreeInteractive>().ToArray();
        for (var done = 1; _tree < _trees.Length; done++)
        {
            if ((done & 15) == 0 && clock.Elapsed.TotalMilliseconds > milliseconds)
            {
                return;
            }

            Look(_trees[_tree++]);
        }
    }

    private void Measure(int cell, MapFrame frame, Vector3 down, int fine, int rough, int water)
    {
        var (x, z) = frame.ToWorld((cell % frame.Columns + 0.5f) * frame.Cell, (cell / frame.Columns + 0.5f) * frame.Cell);
        var from = new Vector3(x, _ceiling, z);
        if (Physics.Raycast(from, down, out var hit, _depth, fine, QueryTriggerInteraction.Ignore))
        {
            _grid.Surface[cell] = MadeOf(hit);
        }
        else if (Physics.Raycast(from, down, out hit, _depth, rough, QueryTriggerInteraction.Ignore))
        {
            _grid.Surface[cell] = MapGrid.Rough;
        }
        else
        {
            return;
        }

        _grid.Top[cell] = _ceiling - hit.m_Distance;
        if (Physics.Raycast(from, down, out hit, _depth, water, QueryTriggerInteraction.Collide))
        {
            _grid.Water[cell] = _ceiling - hit.m_Distance;
        }
    }

    private byte MadeOf(RaycastHit hit)
    {
        var id = hit.m_Collider.m_rawData;
        if (_made.TryGetValue(id, out var made))
        {
            return made;
        }

        var thing = hit.collider;
        var ballistic = thing.GetComponent<BaseBallistic>();
        var material = ballistic != null && ballistic.Get(hit.m_Point) is { } part ? (byte)part.TypeOfMaterial : (byte)0;
        // Two bits are ours
        material = material < MapGrid.Terrain ? material : (byte)0;
        if (thing.gameObject.layer == LayerMask.NameToLayer("Terrain"))
        {
            material |= MapGrid.Terrain;
        }

        if (ballistic != null && ballistic.TryCast<TerrainBallistic>() != null)
        {
            return material;
        }

        _made[id] = material;
        return material;
    }

    private void Look(TreeInteractive tree)
    {
        // What rustles is a part of the plant: its leaves are next to it
        var plant = tree != null ? tree.transform.parent : null;
        if (plant == null || plant.GetComponentInChildren<MeshRenderer>(true) is not { } leaves || leaves == null)
        {
            return;
        }

        var bounds = leaves.bounds;
        var (extents, middle) = (bounds.extents, bounds.center);
        var radius = (extents.x + extents.z) / 2f;
        // Larger than any tree: a whole hedge or something else
        if (radius is > 0.4f and < 9f)
        {
            var (east, north) = _grid.Frame.ToMap(middle.x, middle.z);
            _grid.Trees.Add(new MapGrid.Tree(east, north, bounds.min.y, radius));
        }
    }
}

/// <summary>The floor the player is on, around them: from above only the roof would be seen.</summary>
internal sealed class FloorScan
{
    private const float Side = 130f;
    private const float Cell = 0.4f;
    private int _at;

    public FloorScan(MapFrame map, Vector3 player)
    {
        Frame = map.Square(player.x, player.z, Side, Cell);
        Middle = player;
        Floor = new float[Frame.Columns * Frame.Rows];
        Wall = new bool[Floor.Length];
        Array.Fill(Floor, float.NaN);
    }

    public MapFrame Frame { get; }
    public Vector3 Middle { get; }
    public float[] Floor { get; }
    public bool[] Wall { get; }
    public bool Done => _at >= Floor.Length;

    /// <summary>False when the player has gone up, down or far enough for it to be useless.</summary>
    public bool Suits(Vector3 player) => Math.Abs(player.y - Middle.y) < 1.8f && new Vector2(player.x - Middle.x, player.z - Middle.z).magnitude < Side * 0.25f;

    public static bool IsIndoors(Vector3 player) => Physics.Raycast(player + Vector3.up * 1.7f, Vector3.up, 40f, LayerMask.GetMask("Terrain", "HighPolyCollider"), QueryTriggerInteraction.Ignore);

    public void Go(float milliseconds)
    {
        var solid = MapScan.Solid;
        var clock = Stopwatch.StartNew();
        while (_at < Floor.Length && ((_at & 31) != 0 || clock.Elapsed.TotalMilliseconds < milliseconds))
        {
            Measure(_at++, solid);
        }
    }

    private void Measure(int cell, int solid)
    {
        var (x, z) = Frame.ToWorld((cell % Frame.Columns + 0.5f) * Cell, (cell / Frame.Columns + 0.5f) * Cell);
        var chest = new Vector3(x, Middle.y + 1.4f, z);
        Wall[cell] = Physics.CheckSphere(chest, Cell * 0.55f, solid, QueryTriggerInteraction.Ignore);
        if (Physics.Raycast(chest, Vector3.down, out var hit, 4.5f, solid, QueryTriggerInteraction.Ignore))
        {
            Floor[cell] = chest.y - hit.m_Distance;
        }
    }
}
