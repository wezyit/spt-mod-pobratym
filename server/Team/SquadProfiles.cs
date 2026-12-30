using Pobratym.Team;
using SPTarkov.Common.Models.Logging;
using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.Generators.Bot;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Eft.Common.Tables;
using SPTarkov.Server.Core.Models.Spt.Bots;
using SPTarkov.Server.Core.Models.Spt.Tables;
using SPTarkov.Server.Core.Servers;
using SPTarkov.Server.Core.Services;
using SPTarkov.Server.Core.Services.Bot;

namespace Pobratym;

/// <summary>
/// Makes the active teammates into bots the game can spawn: SPT generates a PMC of the side they belong to,
/// and here it gets the teammate's id, name and equipment.
/// </summary>
[Injectable]
public sealed class SquadProfiles(
    BotGenerator generator,
    MatchBotDetailsCacheService botCache,
    KitItems items,
    PlayerInventory owned,
    SaveServer saves,
    BotTable botTable,
    ISptLogger<SquadProfiles> logger)
{
    public static SquadFile File { get; } = new(ConfigStore.ModFolder);

    /// <summary>The level of difficulty that the player has chosen.</summary>
    public static DifficultyFile Difficulty { get; } = new(ConfigStore.ModFolder);

    /// <summary>What the teammates own, where their equipment is paid.</summary>
    public static LockersFile Lockers { get; } = new(ConfigStore.ModFolder);

    /// <param name="scav">For a raid as a scav, which has a squad of its own.</param>
    public List<BotBase> Generate(MongoId session, bool scav)
    {
        var player = saves.GetProfile(session).CharacterData?.PmcData?.Info;
        var squad = File.Load();
        var rules = Difficulty.Current.Rules;
        squad.Most = rules.MostMates;
        BorrowedGear.Forget(session);
        var mates = (scav ? squad.ActiveScavs : squad.Active).ToList();
        if (player is null || mates.Count == 0)
        {
            return [];
        }

        // The server is started from SPT_Runtime. The catalog is big and serves once a raid, so it is not kept
        var catalog = Catalog.Load(".", modFolder: ConfigStore.ModFolder);
        var lending = rules.MatesOwned && !scav ? new Lending(owned.Of(session)) : null;
        if (rules.Prices > 0 && !rules.MatesOwned && !scav)
        {
            WearWhatIsTheirs(mates, squad, owned.Of(session), catalog, rules.Prices);
        }

        var bots = new List<BotBase>();
        foreach (var mate in mates)
        {
            try
            {
                bots.Add(Generate(session, player, mate, scav, catalog, lending, squad, rules));
            }
            catch (Exception e)
            {
                // The others can go in anyway
                logger.Error($"[Pobratym] {mate.Name} non può entrare in raid: {e.Message}", e);
            }
        }

        return bots;
    }

    /// <summary>
    /// Whoever wears something that hasn't been paid enters with the last things that were. Whoever has never had any stays home.
    /// What costs nothing, because it is in the player's stash, is theirs without asking.
    /// </summary>
    private void WearWhatIsTheirs(List<Teammate> mates, Squad squad, Belongings stash, Catalog catalog, int prices)
    {
        Lockers lockers;
        try
        {
            lockers = Lockers.Load(squad, catalog);
        }
        catch (Exception e) when (e is System.Text.Json.JsonException or IOException)
        {
            logger.Error($"[Pobratym] {LockersFile.Name} non si legge, i compagni entrano con quello che hanno nel pannello: {e.Message}");
            return;
        }

        var changed = false;
        foreach (var mate in mates.ToArray())
        {
            if (lockers.BillFor([mate], squad.Builds, stash, catalog, prices).Bought.Count == 0)
            {
                lockers.Settle([mate], squad.Builds, stash, catalog);
                changed = true;
            }
            else if (lockers.Mates.GetValueOrDefault(mate.Id) is { Worn: { } worn } locker)
            {
                mate.Loadout = worn;
                squad.Builds.RemoveAll(build => locker.Builds.Any(own => own.Id == build.Id));
                squad.Builds.AddRange(locker.Builds);
                logger.Info($"[Pobratym] {mate.Name}: il nuovo equipaggiamento non è pagato, entra con quello di prima.");
            }
            else
            {
                mates.Remove(mate);
                logger.Warning($"[Pobratym] {mate.Name} resta a casa: il suo equipaggiamento non è pagato.");
            }
        }

        if (changed)
        {
            Lockers.Save(lockers);
        }
    }

    private BotBase Generate(MongoId session, Info player, Teammate mate, bool scav, Catalog catalog, Lending? lending, Squad squad, Rules rules)
    {
        var bear = mate.Origin == MateOrigin.Russian;
        var bot = generator.PrepareAndGenerateBot(session, new BotGenerationDetails
        {
            IsPmc = !scav,
            Role = scav ? "assault" : bear ? "pmcBEAR" : "pmcUSEC",
            RoleLowercase = scav ? "assault" : bear ? "pmcbear" : "pmcusec",
            Side = scav ? "Savage" : bear ? "Bear" : "Usec",
            PlayerLevel = player.Level ?? 1,
            PlayerName = player.Nickname,
            BotCountToGenerate = 1,
            BotDifficulty = rules.SharpAim ? "hard" : "normal",
            GameVersion = "",
        });

        var kit = KitBuilder.Build(mate.Loadout, catalog, lending, squad.Builds);
        foreach (var problem in kit.Problems)
        {
            logger.Warning($"[Pobratym] {mate.Name}: {problem}");
        }

        Dress(bot, kit);
        Toughen(bot, rules.Toughness);
        var body = catalog.BodyOf(mate.Outfit, Catalog.SideOf(mate, scav));
        if (bot.Customization is { } looks)
        {
            looks.Head = body.Head is { } head ? new MongoId(head) : looks.Head;
            looks.Body = body.Body is { } torso ? new MongoId(torso) : looks.Body;
            looks.Hands = body.Hands is { } hands ? new MongoId(hands) : looks.Hands;
            looks.Feet = body.Feet is { } feet ? new MongoId(feet) : looks.Feet;
        }

        bot.Id = mate.Id;
        bot.Info!.Nickname = mate.Name;
        bot.Info.LowerNickname = mate.Name.ToLowerInvariant();
        // SPT gives a hard PMC a level around 50; a friend grows with the player
        bot.Info.Level = player.Level;
        bot.Info.Experience = player.Experience;
        // The same that SPT does for every PMC: the game wants them all as Savage and the client puts the side back
        bot.Info.Side = "Savage";
        if (rules.LootVanishes)
        {
            BorrowedGear.Lend(session, bot.Inventory!.Items!);
        }

        botCache.CacheBot(bot);
        return bot;
    }

    /// <summary>The health of a boss, so that a fight against one isn't a massacre.</summary>
    private void Toughen(BotBase bot, int percent)
    {
        if (percent <= Toughness.Ordinary || bot.Health?.BodyParts is not { } parts)
        {
            return;
        }

        var typical = Toughness.Typical(Toughness.Bosses
            .Select(name => botTable.Types.GetValueOrDefault(name)?.BotHealth?.BodyParts?.FirstOrDefault()).OfType<BodyPart>().Select(HealthOf));
        foreach (var (name, part) in parts)
        {
            if (part.Health is { Maximum: { } own } health && typical.TryGetValue(name, out var boss))
            {
                health.Maximum = health.Current = Toughness.Points(own, boss, percent);
            }
        }

        logger.Info($"[Pobratym] {bot.Info?.Nickname}: salute {parts.Values.Sum(part => part.Health?.Maximum ?? 0):0}");
    }

    private static Dictionary<string, double> HealthOf(BodyPart body) => new()
    {
        ["Head"] = body.Head.Max,
        ["Chest"] = body.Chest.Max,
        ["Stomach"] = body.Stomach.Max,
        ["LeftArm"] = body.LeftArm.Max,
        ["RightArm"] = body.RightArm.Max,
        ["LeftLeg"] = body.LeftLeg.Max,
        ["RightLeg"] = body.RightLeg.Max,
    };

    /// <summary>Takes away what SPT gave to the bot, except the dog tag, and puts the kit on.</summary>
    private void Dress(BotBase bot, Kit kit)
    {
        var inventory = bot.Inventory!;
        var old = inventory.Equipment.ToString();
        var kept = inventory.Items!.Where(item => item.ParentId is null && item.Id.ToString() != old).ToList();
        var dogtag = inventory.Items!.FirstOrDefault(item => item.SlotId == "Dogtag");
        if (dogtag is not null)
        {
            dogtag.ParentId = kit.EquipmentId;
            kept.Add(dogtag);
        }

        inventory.Equipment = kit.EquipmentId;
        inventory.Items = [.. kit.Items.Select(items.ToItem), .. kept];
        inventory.FastPanel = [];
    }
}
