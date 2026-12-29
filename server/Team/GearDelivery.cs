using System.Text.Json;
using Pobratym.Team;
using SPTarkov.Common.Models.Logging;
using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.DI;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Servers;
using SPTarkov.Server.Core.Services.Commerce;
using SPTarkov.Server.Core.Services.Profile;

namespace Pobratym;

/// <summary>
/// Sends the player the equipment they ordered in the panel, in a message of the game: from there it goes to the stash
/// with one click, and nothing is lost when the stash is full. When everyone can only have what the player owns, it dresses them instead.
/// </summary>
[Injectable(TypePriority = OnLoadOrder.PostLoad + 2)]
public sealed class GearDelivery(SaveServer saves, MailSendService mail, KitItems items, PlayerInventory inventory, PlayerBody body,
    ProfileActivityService activity, ISptLogger<GearDelivery> logger) : IOnLoad
{
    private const long KeptSeconds = 30 * 24 * 3600;
    private const int MinutesClosed = 3;
    private readonly DeliveryLog _log = new(ConfigStore.ModFolder);
    private readonly ProfileCopies _copies = new(ConfigStore.ModFolder);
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
                if (_copies.Asked() is { } back && !activity.ActiveWithinLastMinutes(back.Profile, MinutesClosed))
                {
                    var (ok, message) = await RestoreAsync(back, cancellationToken);
                    _log.Add(new Delivery(back.Id, ok, message, DateTimeOffset.Now));
                    _copies.Forget();
                    logger.Info($"[Pobratym] {message}");
                }

                var written = File.GetLastWriteTimeUtc(SquadProfiles.File.Path);
                if (written == _seen)
                {
                    continue;
                }

                var squad = SquadProfiles.File.Load();
                var done = _log.Load();
                DeliveryOrder? New(DeliveryOrder? asked) => asked is not null && done.All(old => old.Id != asked.Id) ? asked : null;
                // The game keeps its own copy of the profile: changing it from here while it is open would break it
                bool Playing(DeliveryOrder order) => activity.ActiveWithinLastMinutes(order.Profile, MinutesClosed);
                var pending = New(squad.Player.Order) is { } gear && !(squad.OnlyOwned && Playing(gear)) ? gear : null;
                var change = New(squad.Player.BodyOrder) is { } looks && !Playing(looks) ? looks : null;
                var waiting = pending != New(squad.Player.Order) || change != New(squad.Player.BodyOrder);
                if (!waiting)
                {
                    _seen = written;
                }

                if (pending is { } order)
                {
                    var (ok, message) = squad.OnlyOwned
                        ? await DressAsync(order, squad.Player.Loadout, cancellationToken)
                        : await DeliverAsync(order, squad.Player.Loadout, squad.Builds, cancellationToken);
                    _log.Add(new Delivery(order.Id, ok, message, DateTimeOffset.Now));
                    logger.Info($"[Pobratym] {message}");
                }

                if (change is not null)
                {
                    var (ok, message) = await ChangeAsync(change, squad.Player, squad.OnlyOwned, cancellationToken);
                    _log.Add(new Delivery(change.Id, ok, message, DateTimeOffset.Now));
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

    private async Task<(bool Ok, string Message)> DeliverAsync(DeliveryOrder order, Loadout loadout, IReadOnlyList<WeaponBuild> builds, CancellationToken cancellationToken)
    {
        if (!MongoId.IsValidMongoId(order.Profile) || !saves.ProfileExists(order.Profile))
        {
            return (false, "Il profilo che deve ricevere l'equipaggiamento non esiste.");
        }

        try
        {
            var kit = KitBuilder.Build(loadout, Catalog.Load(".", modFolder: ConfigStore.ModFolder), builds: builds, loose: true);
            var pieces = KitBuilder.Unpack(kit).Select(items.ToItem).ToList();
            if (pieces.Count == 0)
            {
                return (false, "Non hai scelto nessun equipaggiamento da ricevere.");
            }

            await BackUpAsync(order.Profile, cancellationToken);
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

    private async Task<(bool Ok, string Message)> DressAsync(DeliveryOrder order, Loadout loadout, CancellationToken cancellationToken)
    {
        if (!MongoId.IsValidMongoId(order.Profile) || !saves.ProfileExists(order.Profile))
        {
            return (false, "Il profilo da equipaggiare non esiste.");
        }

        try
        {
            await BackUpAsync(order.Profile, cancellationToken);
            var problem = inventory.PutOn(order.Profile, loadout, Catalog.Load(".", modFolder: ConfigStore.ModFolder));
            if (problem is not null)
            {
                return (false, "Non ho cambiato nulla. " + problem);
            }

            await saves.SaveProfileAsync(order.Profile, cancellationToken);
            return (true, "Equipaggiamento indossato: quello che avevi in quei posti è nello stash.");
        }
        catch (Exception e)
        {
            logger.Error($"[Pobratym] Cambio di equipaggiamento: {e.Message}", e);
            return (false, "Non ho potuto cambiare l'equipaggiamento: " + e.Message);
        }
    }

    private async Task<(bool Ok, string Message)> ChangeAsync(DeliveryOrder order, PlayerGear gear, bool onlyOwned, CancellationToken cancellationToken)
    {
        if (!MongoId.IsValidMongoId(order.Profile) || !saves.ProfileExists(order.Profile))
        {
            return (false, "Il profilo da cambiare non esiste.");
        }

        try
        {
            await BackUpAsync(order.Profile, cancellationToken);
            var problem = body.Apply(order.Profile, gear, Catalog.Load(".", modFolder: ConfigStore.ModFolder), onlyOwned);
            if (problem is not null)
            {
                return (false, "Non ho cambiato nulla. " + problem);
            }

            await saves.SaveProfileAsync(order.Profile, cancellationToken);
            return (true, "Fatto: vestiario e tasca segreta sono quelli che hai scelto. Una copia del profilo di prima è nella cartella backup.");
        }
        catch (Exception e)
        {
            logger.Error($"[Pobratym] Cambio di vestiario e tasca segreta: {e.Message}", e);
            return (false, "Non ho potuto cambiare vestiario e tasca segreta: " + e.Message);
        }
    }

    private async Task<(bool Ok, string Message)> RestoreAsync(RestoreOrder order, CancellationToken cancellationToken)
    {
        if (!MongoId.IsValidMongoId(order.Profile) || !saves.ProfileExists(order.Profile))
        {
            return (false, "Il profilo da ripristinare non esiste.");
        }

        try
        {
            var copy = _copies.Open(order);
            await BackUpAsync(order.Profile, cancellationToken);
            var current = PathOf(order.Profile);
            await File.WriteAllTextAsync(current + ".pobratym", copy, cancellationToken);
            File.Move(current + ".pobratym", current, true);
            await saves.LoadProfileAsync(order.Profile, cancellationToken);
            return (true, "Profilo ripristinato. Anche quello che c'era un momento fa è fra le copie.");
        }
        catch (Exception e)
        {
            logger.Error($"[Pobratym] Ripristino del profilo: {e.Message}", e);
            return (false, "Non ho potuto ripristinare il profilo: " + e.Message);
        }
    }

    /// <summary>Of the profile as it is now: the server may know more than what it has last written.</summary>
    private async Task BackUpAsync(string profile, CancellationToken cancellationToken)
    {
        await saves.SaveProfileAsync(profile, cancellationToken);
        _copies.Make(profile, PathOf(profile), DateTime.Now);
    }

    private static string PathOf(string profile) => Path.Combine("user", "profiles", profile + ".json");
}
