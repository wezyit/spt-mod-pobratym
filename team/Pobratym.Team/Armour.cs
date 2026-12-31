namespace Pobratym.Team;

/// <summary>A real vest or rig of the player that protects: what they have on, or one in the stash.</summary>
/// <param name="Slot">Where they wear it, null when it is in the stash.</param>
/// <param name="Sewn">The wear of what is sewn in it, null when nothing is.</param>
/// <param name="Things">What is in its pockets.</param>
public sealed record ArmourPiece(string Id, string Item, GearSlot? Slot, string? Tag, Wear? Sewn, IReadOnlyList<ArmourPlate> Plates, IReadOnlyList<SecureThing> Things);

/// <param name="Slot">As in <see cref="PlateSlot.Name"/>.</param>
public sealed record ArmourPlate(string Id, string Item, string Slot, Wear Wear);

/// <param name="Most">What a repair can bring it back to at best: each one lowers it.</param>
/// <param name="New">What it had when it was new.</param>
public sealed record Wear(double Now, double Most, double New)
{
    public double Share => New > 0 ? Math.Clamp(Now / New, 0, 1) : 1;
    /// <summary>As the server sees it: less than half a point is not worth a repair.</summary>
    public bool IsWorn => Most - Now >= 0.5;
}
