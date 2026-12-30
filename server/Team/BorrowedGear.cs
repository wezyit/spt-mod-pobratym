using System.Collections.Concurrent;
using Pobratym.Team;
using SPTarkov.Common.Models.Logging;
using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.DI;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Eft.Common.Request;
using SPTarkov.Server.Core.Models.Eft.Common.Tables;
using SPTarkov.Server.Core.Models.Eft.Match;
using SPTarkov.Server.Core.Servers;
using SPTarkov.Server.Core.Services.Commerce;
using SPTarkov.Server.Core.Utils;

namespace Pobratym;

/// <summary>
/// With <see cref="Rules.LootVanishes"/>, takes back what the player carries out of a raid after picking it up from a teammate:
/// it was free, or a copy of something in the stash.
/// </summary>
[Injectable]
public sealed class BorrowedGear(SaveServer saves, MailSendService mail, ISptLogger<BorrowedGear> logger)
{
    private const long KeptSeconds = 30 * 24 * 3600;
    // By player, since the raid began. Whoever stops the server during a raid loses the raid too
    private static readonly ConcurrentDictionary<string, HashSet<string>> Lent = new();

    /// <summary>A raid begins: what was lent in the one before no longer counts.</summary>
    public static void Forget(MongoId session) => Lent.TryRemove(session.ToString(), out _);

    public static void Lend(MongoId session, IEnumerable<Item> items) => Lent.GetOrAdd(session.ToString(), _ => []).UnionWith(items.Select(item => item.Id.ToString()));

    /// <summary>After the server has written in the profile what the player brought out.</summary>
    /// <returns>Whether the profile has changed.</returns>
    public bool TakeBack(MongoId session)
    {
        if (!Lent.TryRemove(session.ToString(), out var lent))
        {
            return false;
        }

        var (taken, returned) = (0, new List<Item>());
        var profile = saves.GetProfile(session);
        var characters = profile.CharacterData;
        foreach (var inventory in new[] { characters?.PmcData?.Inventory, characters?.ScavData?.Inventory })
        {
            if (inventory?.Items is not { } items)
            {
                continue;
            }

            var (kept, orphans) = Reclaim.From(items, item => item.Id.ToString(), item => item.ParentId, lent);
            taken += items.Count - kept.Count - orphans.Count;
            returned.AddRange(orphans);
            if (kept.Count != items.Count)
            {
                inventory.Items = kept;
                var left = kept.Select(item => item.Id.ToString()).ToHashSet();
                inventory.FastPanel = inventory.FastPanel?.Where(key => left.Contains(key.Value.ToString())).ToDictionary();
            }
        }

        // What was sent home with the BTR, which arrives later
        foreach (var delivery in profile.BtrDeliveryList ?? [])
        {
            if (delivery.Items is { } sent)
            {
                var (kept, orphans) = Reclaim.From(sent, item => item.Id.ToString(), item => item.ParentId, lent);
                taken += sent.Count - kept.Count - orphans.Count;
                returned.AddRange(orphans);
                delivery.Items = kept;
            }
        }

        if (taken == 0)
        {
            return false;
        }

        // What the player had put in a teammate's backpack is theirs, and there may be no other room for it
        if (returned.Count > 0)
        {
            var here = returned.Select(item => item.Id.ToString()).ToHashSet();
            var container = new MongoId();
            foreach (var item in returned.Where(item => item.ParentId is null || !here.Contains(item.ParentId)))
            {
                item.ParentId = container;
                item.SlotId = "main";
                item.Location = null;
            }

            mail.SendSystemMessageToPlayer(session, "Le cose tue che erano dentro l'equipaggiamento di un compagno.", returned, KeptSeconds);
        }

        logger.Info($"[Pobratym] Tolti {taken} oggetti presi dai compagni, come vuole il livello di difficoltà; {returned.Count} messi dal giocatore al loro interno sono nei suoi messaggi.");
        return true;
    }
}

/// <summary>Comes after the server's own route, which writes in the profile what the player has brought out.</summary>
[Injectable(TypePriority = int.MaxValue)]
public sealed class BorrowedGearRouter(JsonUtil json, BorrowedGear gear, SaveServer saves, ISptLogger<BorrowedGearRouter> logger) : StaticRouter(json,
[
    new RouteAction<EndLocalRaidRequestData>("/client/match/local/end", async (_, _, session, output, cancellationToken) =>
    {
        try
        {
            if (gear.TakeBack(session))
            {
                await saves.SaveProfileAsync(session, cancellationToken);
            }
        }
        catch (Exception e)
        {
            // The end of the raid counts more
            logger.Error($"[Pobratym] Oggetti dei compagni non tolti: {e.Message}", e);
        }

        return output!;
    }),
]);
