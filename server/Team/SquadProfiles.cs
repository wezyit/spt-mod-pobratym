using Pobratym.Team;
using SPTarkov.Common.Models.Logging;
using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.Generators.Bot;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Eft.Common.Tables;
using SPTarkov.Server.Core.Models.Spt.Bots;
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
    ISptLogger<SquadProfiles> logger)
{
    private const string Difficulty = "hard";

    public static SquadFile File { get; } = new(ConfigStore.ModFolder);

    /// <param name="scav">For a raid as a scav, which has a squad of its own.</param>
    public List<BotBase> Generate(MongoId session, bool scav)
    {
        var player = saves.GetProfile(session).CharacterData?.PmcData?.Info;
        var squad = File.Load();
        var mates = (scav ? squad.ActiveScavs : squad.Active).ToList();
        if (player is null || mates.Count == 0)
        {
            return [];
        }

        // The server is started from SPT_Runtime. The catalog is big and serves once a raid, so it is not kept
        var catalog = Catalog.Load(".", modFolder: ConfigStore.ModFolder);
        var lending = squad.OnlyOwned && !scav ? new Lending(owned.Of(session)) : null;
        var bots = new List<BotBase>();
        foreach (var mate in mates)
        {
            try
            {
                bots.Add(Generate(session, player, mate, scav, catalog, lending, squad.Builds));
            }
            catch (Exception e)
            {
                // The others can go in anyway
                logger.Error($"[Pobratym] {mate.Name} non può entrare in raid: {e.Message}", e);
            }
        }

        return bots;
    }

    private BotBase Generate(MongoId session, Info player, Teammate mate, bool scav, Catalog catalog, Lending? lending, IReadOnlyList<WeaponBuild> builds)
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
            BotDifficulty = Difficulty,
            GameVersion = "",
        });

        var kit = KitBuilder.Build(mate.Loadout, catalog, lending, builds);
        foreach (var problem in kit.Problems)
        {
            logger.Warning($"[Pobratym] {mate.Name}: {problem}");
        }

        Dress(bot, kit);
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
        botCache.CacheBot(bot);
        return bot;
    }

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
