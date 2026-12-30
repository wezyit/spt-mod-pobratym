using Comfort.Common;
using EFT;
using EFT.InventoryLogic;
using UnityEngine;

namespace Pobratym.Client.Overlay;

/// <summary>
/// Saves the weapon in the player's hands, part by part, among the builds of the panel, whoever it belonged to. It only reads: the weapon stays as it is.
/// In a raid and in the hideout.
/// </summary>
internal static class WeaponCopy
{
    private static readonly ServerLink Server = new();
    private static bool _asking;

    /// <summary>At every frame.</summary>
    public static void Tick()
    {
        // With the pointer free the player may be writing in one of the game's screens
        if (PanelSettings.Enabled && !Cursor.visible && Input.GetKeyDown(PanelSettings.CopyWeaponKey) && Player != null)
        {
            Start();
        }
    }

    public static async void Start()
    {
        if (_asking)
        {
            return;
        }

        string weapon;
        var parts = new List<WeaponPart>();
        try
        {
            var hands = Player == null ? null : Player.HandsController;
            if (hands == null || hands.TryCast<Player.FirearmController>()?.Item is not { } gun)
            {
                Report(false, "NESSUNA ARMA IN MANO", "Impugna l'arma da copiare e riprova.");
                return;
            }

            weapon = gun.StringTemplateId;
            Read(gun, "", parts);
        }
        catch (Exception e)
        {
            Plugin.Logger.LogError($"The weapon can't be read: {e}");
            Report(false, "ARMA NON COPIATA", "Non riesco a leggere i suoi pezzi.");
            return;
        }

        _asking = true;
        Plugin.Logger.LogInfo($"Copying the weapon {weapon}: {string.Join(", ", parts.Select(part => $"{part.Place}={part.Item}"))}");
        var reply = await Server.CopyWeaponAsync(weapon, parts, TimeSpan.FromSeconds(15)).ConfigureAwait(false);
        MainThread.Run(() =>
        {
            _asking = false;
            if (!reply.Ok)
            {
                Report(false, "ARMA NON COPIATA", reply.Error ?? "Il server non l'ha salvata.");
            }
            else
            {
                Report(true, reply.Known ? "CE L'HAI GIÀ" : "ARMA COPIATA", $"«{reply.Name}»", reply.Missing ?? "La trovi nel pannello, pagina Armeria.");
            }
        });
    }

    private static Player? Player => Singleton<GameWorld>.Instantiated && Singleton<GameWorld>.Instance is { } world && world != null ? world.MainPlayer : null;

    /// <summary>Everything mounted on it, and on what is mounted. The rounds are not in these slots, or have names that the server leaves out.</summary>
    private static void Read(Item item, string above, List<WeaponPart> parts)
    {
        if (item.TryCast<CompoundItem>()?.Slots is not { } slots)
        {
            return;
        }

        foreach (var slot in slots)
        {
            if (slot?.ContainedItem is { } part)
            {
                parts.Add(new WeaponPart(above + slot.ID, part.StringTemplateId));
                Read(part, above + slot.ID + "/", parts);
            }
        }
    }

    private static void Report(bool ok, string title, string text, string note = "") => Hud.Sign.Report(ok, title, text, note, Time.unscaledTime);
}
