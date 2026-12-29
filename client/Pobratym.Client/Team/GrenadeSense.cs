using EFT;
using EFT.InventoryLogic;
using UnityEngine;

namespace Pobratym.Client.Team;

/// <summary>Which grenades on the ground or in the air can hurt someone.</summary>
internal static class GrenadeSense
{
    private const float Reach = 14f;

    /// <summary>Where the live ones are, whoever threw them. Smoke and flashes are not worth running from.</summary>
    public static List<Vector3> Live(GameWorld world)
    {
        var found = new List<Vector3>();
        if (world.Grenades is not { Count: > 0 } all)
        {
            return found;
        }

        for (var i = 0; i < all.Count; i++)
        {
            if (all.GetByIndex(i)?.TryCast<Grenade>() is { _isPlantedItem: false } grenade && grenade != null
                && grenade.WeaponSource is { ThrowType: ThrowWeapType.frag_grenade })
            {
                found.Add(grenade.transform.position);
            }
        }

        return found;
    }

    /// <summary>Close enough and with nothing solid in between.</summary>
    public static bool IsDanger(Vector3 grenade, Vector3 feet)
    {
        var distance = Vector3.Distance(grenade, feet);
        return distance < 3f || (distance < Reach
            && !Physics.Linecast(grenade + Vector3.up * 0.3f, feet + Vector3.up, LayerMask.GetMask("Terrain", "HighPolyCollider")));
    }
}
