using System.Globalization;
using System.Text.Json;
using Pobratym.Team;
using SPTarkov.Common.Models.Logging;
using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.DI;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Servers;
using SPTarkov.Server.Core.Services.Commerce;

namespace Pobratym;

/// <summary>
/// Sends the player the equipment they ordered in the panel, in a message of the game: from there it goes to the stash
/// with one click, and nothing is lost when the stash is full.
/// </summary>
[Injectable(TypePriority = OnLoadOrder.PostLoad + 2)]
public sealed class GearDelivery(SaveServer saves, MailSendService mail, KitItems items, ISptLogger<GearDelivery> logger) : IOnLoad
{
    private const long KeptSeconds = 30 * 24 * 3600;
    private const int Backups = 10;
    private readonly DeliveryLog _log = new(ConfigStore.ModFolder);
    private DateTime _seen;

    public Task OnLoadAsync(CancellationToken cancellationToken)
    {
        _ = FollowOrdersAsync(cancellationToken);
        return Task.CompletedTask;
    }

    private async Task FollowOrdersAsync(CancellationToken cancellationToken)
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            await Task.Delay(TimeSpan.FromSeconds(2), CancellationToken.None);
            try
            {
                var written = File.GetLastWriteTimeUtc(SquadProfiles.File.Path);
                if (written == _seen)
                {
                    continue;
                }

                var player = SquadProfiles.File.Load().Player;
                _seen = written;
                if (player.Order is { } order && _log.Load().All(done => done.Id != order.Id))
                {
                    var (ok, message) = await DeliverAsync(order, player.Loadout, cancellationToken);
                    _log.Add(new Delivery(order.Id, ok, message, DateTimeOffset.Now));
                    logger.Info($"[Pobratym] {message}");
                }
            }
            catch (Exception e) when (e is JsonException or IOException)
            {
                // Someone may be writing it by hand: it is tried again
            }
            catch (Exception e)
            {
                logger.Error($"[Pobratym] Consegna dell'equipaggiamento: {e.Message}", e);
            }
        }
    }

    private async Task<(bool Ok, string Message)> DeliverAsync(DeliveryOrder order, Loadout loadout, CancellationToken cancellationToken)
    {
        if (!MongoId.IsValidMongoId(order.Profile) || !saves.ProfileExists(order.Profile))
        {
            return (false, "Il profilo che deve ricevere l'equipaggiamento non esiste.");
        }

        try
        {
            var kit = KitBuilder.Build(loadout, Catalog.Load(".", modFolder: ConfigStore.ModFolder));
            var pieces = KitBuilder.Unpack(kit).Select(items.ToItem).ToList();
            if (pieces.Count == 0)
            {
                return (false, "Non hai scelto nessun equipaggiamento da ricevere.");
            }

            BackUp(order.Profile);
            // The game shows as attachments the items that lie in the message's own invisible container
            var container = new MongoId();
            foreach (var piece in pieces.Where(piece => piece.ParentId is null))
            {
                piece.ParentId = container;
                piece.SlotId = "main";
            }

            mail.SendSystemMessageToPlayer(order.Profile, "Il tuo equipaggiamento da Pobratym.", pieces, KeptSeconds);
            await saves.SaveProfileAsync(order.Profile, cancellationToken);
            return (true, string.Join(" ", kit.Problems.Prepend("Equipaggiamento inviato: lo trovi nei messaggi del gioco.")));
        }
        catch (Exception e)
        {
            logger.Error($"[Pobratym] Consegna dell'equipaggiamento: {e.Message}", e);
            return (false, "Non ho potuto inviare l'equipaggiamento: " + e.Message);
        }
    }

    private static void BackUp(string profile)
    {
        var folder = Directory.CreateDirectory(Path.Combine(ConfigStore.ModFolder, "backup"));
        var current = Path.Combine("user", "profiles", profile + ".json");
        if (File.Exists(current))
        {
            File.Copy(current, Path.Combine(folder.FullName, $"{profile}-{DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture)}.json"), true);
        }

        foreach (var old in folder.GetFiles(profile + "-*.json").OrderByDescending(file => file.Name).Skip(Backups))
        {
            old.Delete();
        }
    }
}
