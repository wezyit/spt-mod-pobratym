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
/// with one click, and nothing is lost when the stash is full. When everyone can only have what the player owns, it dresses them instead.
/// </summary>
[Injectable(TypePriority = OnLoadOrder.PostLoad + 2)]
public sealed class GearDelivery(SaveServer saves, MailSendService mail, KitItems items, PlayerInventory inventory, PlayerBody body, ScavWardrobe scavs, PlayerStash stash, StashMarket market, ReloadPress press, Storefront store, MarketKeeper keeper, RealPrices real,
    Purse purse, GameWatch game, ISptLogger<GearDelivery> logger) : IOnLoad
{
    private const long KeptSeconds = 30 * 24 * 3600;
    private readonly DeliveryLog _log = new(ConfigStore.ModFolder);
    private readonly ProfileCopies _copies = new(ConfigStore.ModFolder);
    private readonly StashOrderFile _stash = new(ConfigStore.ModFolder);
    private readonly StashQuotesFile _quotes = new(ConfigStore.ModFolder);
    private readonly ReloadRecipesFile _recipes = new(ConfigStore.ModFolder);
    private readonly MarketFile _market = new(ConfigStore.ModFolder);
    private DateTime _seen;
    private DateTime _wearSeen;
    private DeliveryOrder?[] _wear = [];
    private static readonly CultureInfo Italian = CultureInfo.GetCultureInfo("it-IT");
    // The server and the plugin's route each have their own copy of this class
    private static readonly SemaphoreSlim OneAtATime = new(1, 1);

    public Task OnLoadAsync(CancellationToken cancellationToken)
    {
        try
        {
            // From the first start: what the teammates have before anyone touches the panel is theirs
            if (SquadProfiles.Difficulty.Current.Rules is { Prices: > 0, MatesOwned: false })
            {
                SquadProfiles.Lockers.Load(SquadProfiles.File.Load(), Catalog.Load(".", modFolder: ConfigStore.ModFolder));
            }
        }
        catch (Exception e)
        {
            logger.Warning($"[Pobratym] {LockersFile.Name}: {e.Message}");
        }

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
                // On the internet, so nobody waits for it at the door
                await real.FollowAsync(keeper.Settings.RealPrices, cancellationToken);
            }
            catch (Exception e)
            {
                logger.Error($"[Pobratym] Prezzi del gioco vero: {e.Message}", e);
            }

            // The plugin may be asking for the same through the other door
            await OneAtATime.WaitAsync(CancellationToken.None);
            try
            {
                GameWatch.Look();
                if (_copies.Asked() is { } back && game.IsClosed(back.Profile))
                {
                    var (ok, message) = await RestoreAsync(back, cancellationToken);
                    _log.Add(new Delivery(back.Id, ok, message, DateTimeOffset.Now));
                    _copies.Forget();
                    logger.Info($"[Pobratym] {message}");
                }

                if (_quotes.Asked() is { } wanted)
                {
                    Quote(wanted);
                }

                if (_recipes.Asked() is { } reloader && HasStash(reloader))
                {
                    _recipes.Answer(press.Recipes(reloader));
                }

                if (_market.Asked() is { } shopper && HasStash(shopper))
                {
                    _market.Answer(store.Look(shopper, real));
                }

                if (_stash.Asked() is { } arranged && game.IsClosed(arranged.Profile))
                {
                    await ArrangeAsync(arranged, cancellationToken);
                }

                if (keeper.Follow(profile => !game.IsInRaid(profile), game.IsClosed))
                {
                    await keeper.WorkAsync(profile => BackUpAsync(profile, cancellationToken, true), cancellationToken);
                }

                var written = File.GetLastWriteTimeUtc(SquadProfiles.File.Path);
                if (written == _seen)
                {
                    continue;
                }

                var squad = SquadProfiles.File.Load();
                var onlyOwned = SquadProfiles.Difficulty.Current.Rules.PlayerOwned;
                var done = _log.Load();
                DeliveryOrder? New(DeliveryOrder? asked) => asked is not null && done.All(old => old.Id != asked.Id) ? asked : null;
                // The game keeps its own copy of the profile: changing it from here while it is open would break it
                bool Playing(DeliveryOrder order) => !game.IsClosed(order.Profile);
                var pending = New(squad.Player.Order) is { } gear && !(onlyOwned && Playing(gear)) ? gear : null;
                var change = New(squad.Player.BodyOrder) is { } looks && !Playing(looks) ? looks : null;
                var wear = New(squad.Player.WearOrder) is { } whole && !Playing(whole) ? whole : null;
                var scav = New(squad.PlayerScav.WearOrder) is { } rags && !Playing(rags) ? rags : null;
                var mates = New(squad.MatesOrder) is { } theirs && !Playing(theirs) ? theirs : null;
                var waiting = pending != New(squad.Player.Order) || change != New(squad.Player.BodyOrder) || wear != New(squad.Player.WearOrder) || scav != New(squad.PlayerScav.WearOrder) || mates != New(squad.MatesOrder);
                if (!waiting)
                {
                    _seen = written;
                }

                foreach (var whom in new[] { mates, wear, scav }.OfType<DeliveryOrder>())
                {
                    await WearAsync(whom, squad, cancellationToken);
                }

                if (pending is { } order)
                {
                    var (ok, message) = onlyOwned
                        ? await DressAsync(order, squad.Player.Loadout, cancellationToken)
                        : SquadProfiles.Difficulty.Current.Rules.PlayerPrices > 0
                            ? (false, "Con il tuo livello di difficoltà l'equipaggiamento si paga: usa \"Mettimelo addosso\" nella pagina Squadra.")
                        : await DeliverAsync(order, squad.Player.Loadout, squad.Builds, cancellationToken);
                    _log.Add(new Delivery(order.Id, ok, message, DateTimeOffset.Now));
                    logger.Info($"[Pobratym] {message}");
                }

                if (change is not null)
                {
                    var (ok, message) = await ChangeAsync(change, squad, cancellationToken);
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
            finally
            {
                OneAtATime.Release();
            }
        }
    }

    /// <summary>Only reads: with the game open too, the prices are those of now.</summary>
    private void Quote(string profile)
    {
        if (HasStash(profile))
        {
            _quotes.Answer(market.Quote(profile, Catalog.Load(".", modFolder: ConfigStore.ModFolder)));
        }
    }

    private bool HasStash(string profile) => MongoId.IsValidMongoId(profile) && saves.ProfileExists(profile) && saves.GetProfile(profile).CharacterData?.PmcData?.Inventory?.Items is not null;

    /// <summary>Whether this player has asked in the panel to be dressed, or to have the stash arranged, and it hasn't been done yet.</summary>
    public bool IsWearWanted(string profile) => _stash.Asked()?.Profile == profile || keeper.IsWaiting(profile) || WearWanted(profile).Count > 0;

    /// <summary>For their PMC, for their scav, or both.</summary>
    private IReadOnlyList<DeliveryOrder> WearWanted(string profile)
    {
        // Asked every few seconds: most of the times the file hasn't changed
        var written = File.GetLastWriteTimeUtc(SquadProfiles.File.Path);
        if (written != _wearSeen)
        {
            var squad = SquadProfiles.File.Load();
            _wear = [squad.MatesOrder, squad.Player.WearOrder, squad.PlayerScav.WearOrder];
            _wearSeen = written;
        }

        var asked = _wear.OfType<DeliveryOrder>().Where(order => order.Profile == profile).ToList();
        if (asked.Count > 0)
        {
            var done = _log.Load().Select(old => old.Id).ToHashSet();
            asked.RemoveAll(order => done.Contains(order.Id));
        }

        return asked;
    }

    /// <summary>For the plugin, with the game on its main menu: right after this it must load the profile again. Null when there is nothing to do.</summary>
    public async Task<Delivery?> WearNowAsync(string profile, CancellationToken cancellationToken)
    {
        await OneAtATime.WaitAsync(cancellationToken);
        try
        {
            var squad = SquadProfiles.File.Load();
            var done = new List<Delivery>();
            // First, because dressing puts things in the stash
            if (_stash.Asked() is { } arranged && arranged.Profile == profile)
            {
                done.Add(await ArrangeAsync(arranged, cancellationToken));
            }

            if (keeper.IsWaiting(profile) && await keeper.WorkAsync(each => BackUpAsync(each, cancellationToken, true), cancellationToken) is > 0 and var count)
            {
                done.Add(new Delivery(GameId.New(), true, count == 1 ? "Automatismi del mercatino: una cosa fatta. La trovi nel pannello." : $"Automatismi del mercatino: {count} cose fatte. Le trovi nel pannello.", DateTimeOffset.Now));
            }

            foreach (var order in WearWanted(profile))
            {
                done.Add(await WearAsync(order, squad, cancellationToken));
            }

            // One that went well is enough for the game to have to load the profile again
            return done.Count == 0 ? null : new Delivery(done[0].Id, done.Any(each => each.Ok), string.Join(" ", done.Select(each => each.Message)), DateTimeOffset.Now);
        }
        finally
        {
            OneAtATime.Release();
        }
    }

    /// <summary>However it goes, the order is taken away: the panel has to look at the stash again before asking for something else.</summary>
    private async Task<Delivery> ArrangeAsync(StashOrder order, CancellationToken cancellationToken)
    {
        var (ok, message) = await TryArrangeAsync(order, cancellationToken);
        var delivery = new Delivery(order.Id, ok, message, DateTimeOffset.Now);
        _log.Add(delivery);
        _stash.Forget();
        logger.Info($"[Pobratym] {message}");
        return delivery;
    }

    private async Task<(bool Ok, string Message)> TryArrangeAsync(StashOrder order, CancellationToken cancellationToken)
    {
        if (!HasStash(order.Profile))
        {
            return (false, "Il profilo di cui sistemare lo stash non esiste.");
        }

        Action? undo = null;
        var listed = new List<MongoId>();
        try
        {
            await BackUpAsync(order.Profile, cancellationToken);
            var catalog = Catalog.Load(".", modFolder: ConfigStore.ModFolder);
            undo = market.Remember(order.Profile);
            var made = new List<string>();
            var bought = new List<(string Item, int Count, double Roubles)>();
            if ((stash.Apply(order, catalog, out _) ?? (order.Deals is { Count: > 0 } ? market.Do(order, catalog, listed) : null) ?? press.Make(order, catalog, made)
                ?? (order.Purchases is { Count: > 0 } wanted ? store.Buy(order.Profile, wanted, catalog, bought) : null)) is { } problem)
            {
                undo();
                market.Unlist(listed);
                return (false, "Non ho cambiato nulla. " + problem);
            }

            await saves.SaveProfileAsync(order.Profile, cancellationToken);
            return (true, Told(order, made, bought));
        }
        catch (Exception e)
        {
            undo?.Invoke();
            market.Unlist(listed);
            logger.Error($"[Pobratym] Stash: {e.Message}", e);
            return (false, "Non ho potuto sistemare lo stash, e non ho cambiato nulla: " + e.Message);
        }
    }

    private static string Told(StashOrder order, IReadOnlyList<string> made, IReadOnlyList<(string Item, int Count, double Roubles)> bought)
    {
        var sold = order.Deals?.Count(deal => !deal.Repair && deal.Trader != StashDeal.Flea) ?? 0;
        var listed = order.Deals?.Count(deal => !deal.Repair && deal.Trader == StashDeal.Flea) ?? 0;
        var repaired = order.Deals?.Count(deal => deal.Repair) ?? 0;
        var parts = new[]
        {
            sold == 0 ? null : sold == 1 ? "venduto un oggetto, i soldi sono nello stash" : $"venduti {sold} oggetti, i soldi sono nello stash",
            listed == 0 ? null : listed == 1 ? "un'offerta è sul mercatino: quando si vende, i soldi arrivano nei messaggi" : $"{listed} offerte sono sul mercatino: quando si vendono, i soldi arrivano nei messaggi",
            repaired == 0 ? null : repaired == 1 ? "riparato un oggetto" : $"riparati {repaired} oggetti",
            made.Count == 0 ? null : $"nello stash ci sono {string.Join(", ", made)} appena ricaricati",
            bought.Count == 0 ? null : $"{(bought.Sum(each => each.Count) == 1 ? "comprato un oggetto" : $"comprati {bought.Sum(each => each.Count).ToString("N0", Italian)} oggetti")} per {bought.Sum(each => each.Roubles).ToString("N0", Italian)} rubli, nello stash",
        }.OfType<string>().ToList();
        return parts.Count == 0 ? "Fatto: lo stash è come l'hai sistemato nel pannello." : $"Fatto: {string.Join("; ", parts)}.";
    }

    private async Task<Delivery> WearAsync(DeliveryOrder order, Squad squad, CancellationToken cancellationToken)
    {
        var (ok, message) = order.Id == squad.PlayerScav.WearOrder?.Id
            ? await DressScavAsync(order, squad, cancellationToken)
            : order.Id == squad.MatesOrder?.Id ? await PayForMatesAsync(order, squad, cancellationToken)
            : await PutAllOnAsync(order, squad, cancellationToken);
        var delivery = new Delivery(order.Id, ok, message, DateTimeOffset.Now);
        _log.Add(delivery);
        logger.Info($"[Pobratym] {message}");
        return delivery;
    }

    /// <summary>Takes the money, and what the teammates wear now is theirs. They put it on when the next raid starts.</summary>
    private async Task<(bool Ok, string Message)> PayForMatesAsync(DeliveryOrder order, Squad squad, CancellationToken cancellationToken)
    {
        if (!MongoId.IsValidMongoId(order.Profile) || !saves.ProfileExists(order.Profile) || saves.GetProfile(order.Profile).CharacterData?.PmcData is not { Inventory.Items: { } before } pmc)
        {
            return (false, "Il profilo che deve pagare non esiste.");
        }

        var done = false;
        try
        {
            var catalog = Catalog.Load(".", modFolder: ConfigStore.ModFolder);
            var mates = squad.Teammates.Where(mate => order.Mates?.Contains(mate.Id) == true).ToList();
            var owned = inventory.Of(order.Profile);
            var lockers = SquadProfiles.Lockers.Load(squad, catalog);
            var bill = lockers.BillFor(mates, squad.Builds, owned, catalog, SquadProfiles.Difficulty.Current.Rules.Prices);
            if ((mates.Count == 0 ? "I compagni da equipaggiare non ci sono più." : TooDear(bill, order)) is { } no)
            {
                return (false, "Non ho comprato nulla. " + no);
            }

            await BackUpAsync(order.Profile, cancellationToken);
            if (purse.Pay(pmc, bill.Cost) is { } problem)
            {
                return (false, "Non ho comprato nulla. " + problem);
            }

            await saves.SaveProfileAsync(order.Profile, cancellationToken);
            done = true;
            lockers.Settle(mates, squad.Builds, owned, catalog);
            SquadProfiles.Lockers.Save(lockers);
            return (true, $"Fatto: {Paid(bill)} per l'equipaggiamento di {string.Join(", ", mates.Select(mate => mate.Name))}. Lo indossano dal prossimo raid.");
        }
        catch (Exception e)
        {
            logger.Error($"[Pobratym] Equipaggiamento dei compagni: {e.Message}", e);
            if (done)
            {
                // Paid but not written down: the money goes back
                pmc.Inventory.Items = before;
                await saves.SaveProfileAsync(order.Profile, cancellationToken);
            }

            return (false, "Non ho potuto comprare l'equipaggiamento dei compagni, e non ho cambiato nulla: " + e.Message);
        }
        finally
        {
            if (!done)
            {
                pmc.Inventory.Items = before;
            }
        }
    }

    /// <summary>Why it can't be done at the price the player agreed to, or null.</summary>
    private static string? TooDear(GearBill bill, DeliveryOrder order) => bill.Cost > order.Cost * 1.01 + 1
        ? $"Ora costa {bill.Cost.ToString("N0", Italian)} rubli, e non {order.Cost.ToString("N0", Italian)}: guarda il nuovo totale nella pagina Squadra e conferma di nuovo." : null;

    private static string Paid(GearBill bill) => bill.Cost > 0 ? $"pagati {bill.Cost.ToString("N0", Italian)} rubli" : "niente da pagare";

    private async Task<(bool Ok, string Message)> DressScavAsync(DeliveryOrder order, Squad squad, CancellationToken cancellationToken)
    {
        if (!MongoId.IsValidMongoId(order.Profile) || !saves.ProfileExists(order.Profile))
        {
            return (false, "Il profilo da equipaggiare non esiste.");
        }

        try
        {
            await BackUpAsync(order.Profile, cancellationToken);
            var problem = scavs.Dress(order.Profile, squad, out var notes);
            if (problem is not null)
            {
                return (false, "Non ho cambiato nulla. " + problem);
            }

            await saves.SaveProfileAsync(order.Profile, cancellationToken);
            return (true, string.Join(" ", notes.Prepend("Fatto: il tuo scav ha addosso l'equipaggiamento che hai scelto.")));
        }
        catch (Exception e)
        {
            logger.Error($"[Pobratym] Equipaggiamento dello scav: {e.Message}", e);
            return (false, "Non ho potuto equipaggiare il tuo scav: " + e.Message);
        }
    }

    private async Task<(bool Ok, string Message)> PutAllOnAsync(DeliveryOrder order, Squad squad, CancellationToken cancellationToken)
    {
        if (!MongoId.IsValidMongoId(order.Profile) || !saves.ProfileExists(order.Profile))
        {
            return (false, "Il profilo da equipaggiare non esiste.");
        }

        var pmc = saves.GetProfile(order.Profile).CharacterData?.PmcData?.Inventory;
        if (pmc?.Items is null)
        {
            return (false, "Questo profilo non ha ancora un personaggio: entra in gioco una volta, poi riprova.");
        }

        var (items, keys) = (pmc.Items, pmc.FastPanel?.ToDictionary(pair => pair.Key, pair => pair.Value));
        var done = false;
        try
        {
            await BackUpAsync(order.Profile, cancellationToken);
            var catalog = Catalog.Load(".", modFolder: ConfigStore.ModFolder);
            var gear = squad.Player;
            var rules = SquadProfiles.Difficulty.Current.Rules;
            var onlyOwned = rules.PlayerOwned;
            var paid = !onlyOwned && rules.PlayerPrices > 0;
            IReadOnlyList<string> notes = [];
            var hasLoadout = gear.Loadout.Slots.Values.Any(slot => slot is not null) || gear.Loadout.Contents.Count + gear.Loadout.Supplies.Count > 0;
            var hasLooks = gear.Outfit is not { Upper: null, Lower: null, Head: null } || gear.SecureContainer is not null || gear.SecureContents.Count + gear.Special.Count > 0;
            var bill = paid ? GearBill.ForPlayer(gear, squad.Builds, inventory.Of(order.Profile), catalog, rules.PlayerPrices, !hasLoadout) : GearBill.None;
            // The money first: clothes and face, at the end, are not put back
            var problem = TooDear(bill, order) ?? purse.Pay(saves.GetProfile(order.Profile).CharacterData!.PmcData!, bill.Cost);
            problem ??= !hasLoadout && hasLooks ? null
                : onlyOwned ? inventory.PutOn(order.Profile, gear.Loadout, catalog)
                : inventory.PutOnNew(order.Profile, gear.Loadout, squad.Builds, catalog, paid, out notes);
            problem ??= body.Apply(order.Profile, gear, catalog, onlyOwned, paid);
            if (problem is not null)
            {
                return (false, "Non ho cambiato nulla. " + problem);
            }

            await saves.SaveProfileAsync(order.Profile, cancellationToken);
            done = true;
            return (true, string.Join(" ", notes.Prepend("Fatto: hai addosso l'equipaggiamento che hai scelto. Quello che c'era al suo posto è nello stash." + (bill.Cost > 0 ? $" Hai pagato {bill.Cost.ToString("N0", Italian)} rubli." : ""))));
        }
        catch (Exception e)
        {
            logger.Error($"[Pobratym] Equipaggiamento addosso: {e.Message}", e);
            return (false, "Non ho potuto metterti addosso l'equipaggiamento, e non ho cambiato nulla: " + e.Message);
        }
        finally
        {
            if (!done)
            {
                pmc.Items = items;
                pmc.FastPanel = keys;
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

    private async Task<(bool Ok, string Message)> ChangeAsync(DeliveryOrder order, Squad squad, CancellationToken cancellationToken)
    {
        if (!MongoId.IsValidMongoId(order.Profile) || !saves.ProfileExists(order.Profile))
        {
            return (false, "Il profilo da cambiare non esiste.");
        }

        try
        {
            await BackUpAsync(order.Profile, cancellationToken);
            var catalog = Catalog.Load(".", modFolder: ConfigStore.ModFolder);
            var rules = SquadProfiles.Difficulty.Current.Rules;
            var paid = !rules.PlayerOwned && rules.PlayerPrices > 0;
            var bill = paid ? GearBill.ForPlayer(squad.Player, squad.Builds, inventory.Of(order.Profile), catalog, rules.PlayerPrices, bodyOnly: true) : GearBill.None;
            var pmc = saves.GetProfile(order.Profile).CharacterData!.PmcData!;
            var before = pmc.Inventory!.Items;
            // The money first: here it is the last thing that can be undone, since clothes are changed at the end
            var problem = TooDear(bill, order) ?? purse.Pay(pmc, bill.Cost) ?? body.Apply(order.Profile, squad.Player, catalog, rules.PlayerOwned, paid);
            if (problem is not null)
            {
                pmc.Inventory.Items = before;
                return (false, "Non ho cambiato nulla. " + problem);
            }

            await saves.SaveProfileAsync(order.Profile, cancellationToken);
            return (true, "Fatto: vestiario, tasca segreta e slot speciali sono quelli che hai scelto. Una copia del profilo di prima è nella cartella backup.");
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
    private async Task BackUpAsync(string profile, CancellationToken cancellationToken, bool automatic = false)
    {
        await saves.SaveProfileAsync(profile, cancellationToken);
        _copies.Make(profile, PathOf(profile), DateTime.Now, automatic);
    }

    private static string PathOf(string profile) => Path.Combine("user", "profiles", profile + ".json");
}
