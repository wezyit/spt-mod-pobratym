using System.Text.Json;
using Pobratym.Team;
using SPTarkov.Common.Models.Logging;
using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Servers;

namespace Pobratym;

/// <summary>
/// The automatic rules of the flea market's page: every ten minutes it looks at what they would do, and does it through the same steps as the
/// panel's own orders. It is <see cref="GearDelivery"/> that calls it, when the profile can be changed.
/// </summary>
[Injectable(InjectionType.Singleton)]
public sealed class MarketKeeper(SaveServer saves, PlayerStash stashes, StashMarket market, Storefront store, RealPrices real, Purse purse, ISptLogger<MarketKeeper> logger)
{
    private static readonly TimeSpan Every = TimeSpan.FromMinutes(10), SaidAgain = TimeSpan.FromHours(12);
    private readonly MarketSettingsFile _file = new(ConfigStore.ModFolder);
    private readonly MarketDiaryFile _diary = new(ConfigStore.ModFolder);
    private MarketSettings _settings = new();
    private DateTime _read;
    private DateTimeOffset _next = DateTimeOffset.Now.AddMinutes(1);
    private int? _asked;
    /// <summary>There is something to do, and it waits for the game to be closed or on its main menu.</summary>
    private volatile bool _ready;
    private volatile string? _profile;

    public MarketSettings Settings
    {
        get
        {
            var written = File.GetLastWriteTimeUtc(_file.Path);
            if (written != _read)
            {
                _settings = _file.Load() ?? new MarketSettings();
                _read = written;
            }

            return _settings;
        }
    }

    /// <summary>For the plugin, on the main menu: the game must load the profile again after it.</summary>
    public bool IsWaiting(string profile) => _ready && _profile == profile;

    /// <summary>Looks whether it is time, and gets ready.</summary>
    /// <param name="canChange">The game is closed: what there is to do can be done at once.</param>
    /// <returns>Whether <see cref="Work"/> is to be called now.</returns>
    public bool Follow(Func<string, bool> canLook, Func<string, bool> canChange)
    {
        var settings = Settings;
        if (_profile != settings.Profile)
        {
            _profile = settings.Profile;
            _ready = false;
        }

        // "Look now" in the panel
        if (_asked is { } before && before != settings.Asked)
        {
            _next = default;
        }

        _asked = settings.Asked;
        if (!settings.On || settings.Profile is not { } profile || !MongoId.IsValidMongoId(profile) || !saves.ProfileExists(profile) || saves.GetProfile(profile).CharacterData?.PmcData?.Inventory?.Items is null)
        {
            _ready = false;
            return false;
        }

        if (_ready)
        {
            return canChange(profile);
        }

        // In raid the player's things are elsewhere: it waits for the end
        if (DateTimeOffset.Now < _next || !canLook(profile))
        {
            return false;
        }

        _next = DateTimeOffset.Now + Every;
        try
        {
            var most = SquadProfiles.Difficulty.Current.Rules.Automations;
            var catalog = Catalog.Load(".", modFolder: ConfigStore.ModFolder);
            var steps = Plan(profile, settings, most, catalog);
            if (MarketPlanner.OnlyTells(settings, most))
            {
                Write([.. steps.Select(step => Event(step, true))]);
            }
            else
            {
                Write([]);
                _ready = steps.Count > 0;
            }
        }
        catch (Exception e)
        {
            logger.Error($"[Pobratym] Automatismi del mercatino: {e.Message}", e);
            Write([], "Non sono riuscito a guardare il mercatino: riprovo al prossimo controllo.");
        }

        return _ready && canChange(profile);
    }

    /// <summary>Does what the rules want now. Each step on its own: one that fails is undone, and the others go on.</summary>
    /// <param name="backUp">A copy of the profile. When it fails nothing is changed.</param>
    /// <returns>How many things were done.</returns>
    public async Task<int> WorkAsync(Func<string, Task> backUp, CancellationToken cancellationToken)
    {
        if (Settings is not { On: true, Trial: false, Profile: { } profile } settings || SquadProfiles.Difficulty.Current.Rules.Automations is not (> 0 and var most))
        {
            _ready = false;
            return 0;
        }

        _ready = false;
        _next = DateTimeOffset.Now + Every;
        var catalog = Catalog.Load(".", modFolder: ConfigStore.ModFolder);
        var steps = Plan(profile, settings, most, catalog);
        if (steps.Count == 0)
        {
            return 0;
        }

        await backUp(profile);
        var done = new List<MarketEvent>();
        foreach (var step in steps)
        {
            var undo = market.Remember(profile);
            var listed = new List<MongoId>();
            try
            {
                var paid = new List<(string Item, int Count, double Roubles)>();
                var problem = step.Purchase is { } purchase ? store.Buy(profile, [purchase], catalog, paid) : Sell(profile, step, catalog, listed);
                if (problem is null)
                {
                    done.Add(Event(step, false) with { Roubles = paid.Count > 0 ? paid.Sum(each => each.Roubles) : step.Roubles });
                    continue;
                }

                undo();
                market.Unlist(listed);
                done.Add(Event(step, false) with { Act = MarketAct.Failed, Roubles = 0, Why = problem });
            }
            catch (Exception e)
            {
                undo();
                market.Unlist(listed);
                logger.Error($"[Pobratym] Automatismi del mercatino: {e.Message}", e);
                done.Add(Event(step, false) with { Act = MarketAct.Failed, Roubles = 0, Why = "Qualcosa è andato storto, e non ho cambiato nulla." });
            }
        }

        var well = done.Count(each => each.Act != MarketAct.Failed);
        if (well > 0)
        {
            await saves.SaveProfileAsync(profile, cancellationToken);
        }

        Write(done);
        logger.Info($"[Pobratym] Automatismi del mercatino: {well} fatti, {done.Count - well} non riusciti.");
        return well;
    }

    private string? Sell(string profile, MarketStep step, Catalog catalog, List<MongoId> listed)
    {
        var order = new StashOrder(GameId.New(), profile, [], [], [.. step.Sales!.Select(pick => pick.Deal)]);
        // The same checks as for what the player sells by hand: protected things, quest things, full boxes
        return order.ApplyTo(stashes.Read(saves.GetProfile(profile).CharacterData!.PmcData!, catalog), catalog).Problem ?? market.Do(order, catalog, listed);
    }

    private IReadOnlyList<MarketStep> Plan(string profile, MarketSettings settings, int most, Catalog catalog)
    {
        var pmc = saves.GetProfile(profile).CharacterData!.PmcData!;
        var working = MarketPlanner.Working(settings, most);
        if (working.Count == 0)
        {
            return [];
        }

        var kits = new Dictionary<string, IReadOnlyDictionary<string, int>>();
        if (working.Any(rule => rule.Kind == RuleKind.Refit))
        {
            var squad = SquadProfiles.File.Load();
            foreach (var gear in squad.Profiles.Where(gear => working.Any(rule => rule.Gear == gear.Id)))
            {
                kits[gear.Id] = MarketPlanner.KitOf(gear.Loadout, squad.Builds, catalog);
            }
        }

        var quotes = working.Any(rule => rule.Kind == RuleKind.Duplicates) ? market.Quote(profile, catalog) : null;
        return MarketPlanner.Plan(new MarketState(settings, store.Look(profile, real), stashes.Read(pmc, catalog), quotes, kits, _diary.Load().Events, purse.Roubles(pmc), DateTimeOffset.Now, most), catalog);
    }

    private static MarketEvent Event(MarketStep step, bool trial) => new(DateTimeOffset.Now, step.Rule.Id, step.Rule.Kind,
        step.Purchase is not null ? MarketAct.Bought : step.Sales!.All(pick => pick.Deal.Trader == StashDeal.Flea) ? MarketAct.Listed : MarketAct.Sold, trial, step.Item, step.Count, step.Roubles, step.Why);

    private void Write(IReadOnlyList<MarketEvent> events, string? note = null)
    {
        try
        {
            var before = _diary.Load().Events;
            // What was already said is not said again every ten minutes
            var fresh = events.Where(each => !each.Trial || !before.Any(old => old.Trial && old.Rule == each.Rule && old.Item == each.Item && old.Act == each.Act && old.Count == each.Count && each.At - old.At < SaidAgain));
            _diary.Save(new MarketDiary([.. before, .. fresh], _next, note));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            logger.Warning($"[Pobratym] {MarketDiaryFile.Name}: {e.Message}");
        }
    }
}
