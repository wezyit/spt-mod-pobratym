using System.Diagnostics;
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
    private int _at;

    public MapScan(MapFrame frame, float highest, float lowest)
    {
        _grid = new MapGrid(frame);
        _ceiling = highest + 120f;
        _depth = _ceiling - lowest + 80f;
    }

    public MapGrid Grid => _grid;
    public bool Done => _at >= _grid.Top.Length;
    public float Progress => _at / (float)_grid.Top.Length;

    /// <summary>What stops people and bullets.</summary>
    public static int Solid => LayerMask.GetMask("Terrain", "HighPolyCollider", "LowPolyCollider");

    public void Go(float milliseconds)
    {
        var (frame, down) = (_grid.Frame, Vector3.down);
        var (soil, water) = (LayerMask.GetMask("Terrain"), LayerMask.GetMask("Water"));
        var all = Solid | water;
        var clock = Stopwatch.StartNew();
        while (_at < _grid.Top.Length)
        {
            // Looking at the clock costs as much as a measure
            if ((_at & 31) == 0 && clock.Elapsed.TotalMilliseconds > milliseconds)
            {
                _at++;
                Measure(_at - 1, frame, down, all, soil, water);
                return;
            }

            Measure(_at++, frame, down, all, soil, water);
        }
    }

    private void Measure(int cell, MapFrame frame, Vector3 down, int all, int soil, int water)
    {
        var (x, z) = frame.ToWorld((cell % frame.Columns + 0.5f) * frame.Cell, (cell / frame.Columns + 0.5f) * frame.Cell);
        var from = new Vector3(x, _ceiling, z);
        if (!Physics.Raycast(from, down, out var hit, _depth, all, QueryTriggerInteraction.Ignore))
        {
            return;
        }

        _grid.Top[cell] = _ceiling - hit.m_Distance;
        if (Physics.Raycast(from, down, out hit, _depth, soil, QueryTriggerInteraction.Ignore))
        {
            _grid.Soil[cell] = _ceiling - hit.m_Distance;
        }

        if (Physics.Raycast(from, down, out hit, _depth, water, QueryTriggerInteraction.Collide))
        {
            _grid.Water[cell] = _ceiling - hit.m_Distance;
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
