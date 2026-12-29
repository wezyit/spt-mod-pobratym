using EFT;
using Pobratym.Client.Overlay;
using UnityEngine;

namespace Pobratym.Client.Raid;

/// <summary>The gesture that says "I mean no harm": a key lowers the weapon, and aiming or shooting raises it.</summary>
internal sealed class LoweredWeapon(Player player)
{
    private IntPtr _hands;

    public bool IsLowered { get; private set; }

    /// <summary>At every frame.</summary>
    public void Tick(bool canPress)
    {
        var hands = player.HandsController;
        if (IsLowered && (Input.GetMouseButton(0) || Input.GetMouseButton(1) || hands == null || hands.Pointer != _hands))
        {
            Set(false);
        }
        else if (canPress && Input.GetKeyDown(PanelSettings.LowerKey))
        {
            Set(!IsLowered);
            Hud.Sign.Tell(IsLowered ? "ARMA ABBASSATA" : "ARMA PRONTA", IsLowered ? "Mira, spara o premi di nuovo per rialzarla." : "", "", Time.unscaledTime);
        }
    }

    public void Raise()
    {
        if (IsLowered)
        {
            Set(false);
        }
    }

    /// <summary>
    /// Where the barrel really points: down, if the player lowers it, whichever way they are facing.
    /// With no firearm in hand, where they look.
    /// </summary>
    public Vector3 Direction
    {
        get
        {
            var hands = player.HandsController;
            var gun = hands == null ? null : hands.TryCast<Player.FirearmController>();
            var barrel = gun == null || gun.CurrentFireport == null ? Vector3.zero : gun.WeaponDirection;
            return barrel.sqrMagnitude > 0.5f ? barrel : player.LookDirection;
        }
    }

    /// <summary>Whether whoever is there has nothing to fear from it now.</summary>
    /// <param name="angle">Between the barrel and the closest of them.</param>
    public bool IsHarmless(float angle)
    {
        var hands = player.HandsController;
        if (IsLowered)
        {
            return true;
        }

        if (hands == null || hands.TryCast<Player.BaseGrenadeHandsController>() != null)
        {
            return false;
        }

        // Empty hands, a bandage or a knife; otherwise not aiming, and pointed clearly elsewhere
        return hands.TryCast<Player.FirearmController>() is not { } gun || (!gun.IsAiming && !gun.IsTriggerPressed && angle > 40f);
    }

    private void Set(bool lowered)
    {
        IsLowered = lowered;
        _hands = player.HandsController == null ? IntPtr.Zero : player.HandsController.Pointer;
        try
        {
            // The pose of someone walking around in peace, with the barrel to the ground
            player.MovementContext.SetPatrol(lowered);
        }
        catch (Exception e)
        {
            // The gesture counts even if it doesn't show
            Plugin.Logger.LogWarning($"The weapon can't be seen {(lowered ? "going down" : "coming up")}: {e.Message}");
        }
    }
}
