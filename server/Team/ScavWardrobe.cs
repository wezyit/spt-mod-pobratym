using Pobratym.Team;
using SPTarkov.Common.Models.Logging;
using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.DI;
using SPTarkov.Server.Core.Extensions;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Eft.Common;
using SPTarkov.Server.Core.Models.Eft.Common.Tables;
using SPTarkov.Server.Core.Models.Eft.Match;
using SPTarkov.Server.Core.Servers;
using SPTarkov.Server.Core.Utils;

namespace Pobratym;

/// <summary>Dresses the player's own scav, the one the server has made for the next raid.</summary>
[Injectable]
public sealed class ScavWardrobe(SaveServer saves, KitItems kits, ISptLogger<ScavWardrobe> logger)
{
    /// <summary>Replaces all that the scav wears, or changes nothing and gives the reason.</summary>
    public string? Dress(MongoId profile, Squad squad, out IReadOnlyList<string> notes)
    {
        notes = [];
        var scav = saves.GetProfile(profile).CharacterData?.ScavData;
        if (scav?.Inventory is not { Items: { } items } inventory)
        {
            return "Il gioco non ha ancora creato il tuo scav: entra in gioco una volta, poi riprova.";
        }

        var wanted = squad.PlayerScav;
        var level = SquadProfiles.Difficulty.Current;
        var catalog = Catalog.Load(".", modFolder: ConfigStore.ModFolder);
        var equipment = inventory.Equipment.ToString()!;
        var hasLoadout = wanted.Loadout.Slots.Values.Any(gear => gear is not null) || wanted.Loadout.Contents.Count + wanted.Loadout.Supplies.Count > 0;
        if (hasLoadout && level.Rules.ScavFree)
        {
            var kit = KitBuilder.Build(wanted.Loadout, catalog, builds: squad.Builds);
            var pockets = kit.Items.First(item => item.Parent == kit.EquipmentId && item.Slot == Packing.Pockets);
            var secure = kit.Items.FirstOrDefault(item => item.Parent == kit.EquipmentId && item.Slot == Packing.Secure)?.Id;
            // Their pockets are a different item, usually with the same places
            var own = items.FirstOrDefault(item => item.ParentId == equipment && item.SlotId == Packing.Pockets);
            var template = own is not null && catalog.GridsOf(own.Template.ToString()).SequenceEqual(catalog.GridsOf(pockets.Template)) ? own.Template.ToString() : pockets.Template;
            var dressed = kit.Items
                .Where(item => item.Id != kit.EquipmentId && item.Id != secure && item.Parent != secure)
                .Select(item => item.Id == pockets.Id ? item with { Template = template } : item)
                .Select(item => kits.ToItem(item.Parent == kit.EquipmentId ? item with { Parent = equipment } : item))
                .ToList();
            // Whatever is not on the body stays, such as the box of the quest items
            var old = items.GetItemWithChildren(inventory.Equipment!.Value).Select(item => item.Id).Where(id => id.ToString() != equipment).ToHashSet();
            inventory.Items = [.. items.Where(item => !old.Contains(item.Id)), .. dressed];
            inventory.FastPanel = [];
            notes = kit.Problems;
        }
        else if (wanted.Outfit is { Upper: null, Lower: null, Head: null })
        {
            return hasLoadout ? $"Con il livello di difficoltà {level.Name} il tuo scav tiene la roba che gli dà il gioco." : "Non hai scelto nessun equipaggiamento per il tuo scav.";
        }

        var body = catalog.BodyOf(wanted.Outfit, "Savage");
        if (scav.Customization is { } looks)
        {
            looks.Head = body.Head is { } head ? new MongoId(head) : looks.Head;
            looks.Body = body.Body is { } torso ? new MongoId(torso) : looks.Body;
            looks.Hands = body.Hands is { } hands ? new MongoId(hands) : looks.Hands;
            looks.Feet = body.Feet is { } feet ? new MongoId(feet) : looks.Feet;
        }

        return null;
    }

    /// <summary>The game has just made a new scav. If something goes wrong they keep the random gear.</summary>
    /// <returns>Whether they have been dressed.</returns>
    public bool DressNew(MongoId profile)
    {
        try
        {
            var squad = SquadProfiles.File.Load();
            if (!squad.PlayerScav.Always)
            {
                return false;
            }

            var problem = Dress(profile, squad, out _);
            logger.Info($"[Pobratym] Nuovo scav: {problem ?? "ha l'equipaggiamento che hai scelto."}");
            return problem is null;
        }
        catch (Exception e)
        {
            logger.Error($"[Pobratym] Il nuovo scav tiene il suo equipaggiamento: {e.Message}", e);
            return false;
        }
    }

    public PmcData? Of(MongoId profile) => saves.GetProfile(profile).CharacterData?.ScavData;

    public Task SaveAsync(MongoId profile, CancellationToken cancellationToken) => saves.SaveProfileAsync(profile, cancellationToken);
}

/// <summary>
/// Comes after the server's own routes for the two moments when it makes a new scav: at the end of a raid in which the scav died,
/// and when the game asks for one after the player has taken what the scav brought out.
/// </summary>
[Injectable(TypePriority = int.MaxValue)]
public sealed class ScavRouter(JsonUtil json, HttpResponseUtil http, ScavWardrobe wardrobe) : StaticRouter(json,
[
    new RouteAction<EmptyRequestData>("/client/game/profile/savage/regenerate", (_, _, session, output, _) =>
        ValueTask.FromResult(wardrobe.DressNew(session) && wardrobe.Of(session) is { } scav ? http.GetBody(new List<PmcData> { scav }) : output!)),
    new RouteAction<EndLocalRaidRequestData>("/client/match/local/end", async (_, info, session, output, cancellationToken) =>
    {
        // The dead one has already been replaced; one who is alive still has the loot
        if (info.Results is { Result: not null } results && results.IsPlayerDead() && IsScavRaid(info.ServerId) && wardrobe.DressNew(session))
        {
            await wardrobe.SaveAsync(session, cancellationToken);
        }

        return output!;
    }),
])
{
    // "bigmap.savage.28_...", read as the server does
    private static bool IsScavRaid(string? raid) => raid?.Split('.') is [_, var side, ..] && !side.Contains("pmc", StringComparison.OrdinalIgnoreCase);
}
