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
/// Makes the active teammates into bots the game can spawn: SPT generates a PMC of the player's side,
/// and here it gets the teammate's id, name and equipment.
/// </summary>
[Injectable]
public sealed class SquadProfiles(
    BotGenerator generator,
    MatchBotDetailsCacheService botCache,
    TemplateTable templates,
    SaveServer saves,
    ISptLogger<SquadProfiles> logger)
{
    private const string Difficulty = "hard";

    public static SquadFile File { get; } = new(ConfigStore.ModFolder);

    public List<BotBase> Generate(MongoId session)
    {
        var player = saves.GetProfile(session).CharacterData?.PmcData?.Info;
        var mates = File.Load().Active.ToList();
        if (player is null || mates.Count == 0)
        {
            return [];
        }

        // The server is started from SPT_Runtime. The catalog is big and serves once a raid, so it is not kept
        var catalog = Catalog.Load(".", modFolder: ConfigStore.ModFolder);
        var bots = new List<BotBase>();
        foreach (var mate in mates)
        {
            try
            {
                bots.Add(Generate(session, player, mate, catalog));
            }
            catch (Exception e)
            {
                // The others can go in anyway
                logger.Error($"[Pobratym] {mate.Name} non può entrare in raid: {e.Message}", e);
            }
        }

        return bots;
    }

    private BotBase Generate(MongoId session, Info player, Teammate mate, Catalog catalog)
    {
        var bear = string.Equals(player.Side, "Bear", StringComparison.OrdinalIgnoreCase);
        var bot = generator.PrepareAndGenerateBot(session, new BotGenerationDetails
        {
            IsPmc = true,
            Role = bear ? "pmcBEAR" : "pmcUSEC",
            RoleLowercase = bear ? "pmcbear" : "pmcusec",
            Side = bear ? "Bear" : "Usec",
            PlayerLevel = player.Level ?? 1,
            PlayerName = player.Nickname,
            BotCountToGenerate = 1,
            BotDifficulty = Difficulty,
            GameVersion = "",
        });

        var kit = KitBuilder.Build(mate.Loadout, catalog);
        foreach (var problem in kit.Problems)
        {
            logger.Warning($"[Pobratym] {mate.Name}: {problem}");
        }

        Dress(bot, kit);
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
        inventory.Items = [.. kit.Items.Select(ToItem), .. kept];
        inventory.FastPanel = [];
    }

    private Item ToItem(KitItem item)
    {
        var props = templates.Items[item.Template].Properties;
        var upd = new Upd { StackObjectsCount = item.Count };
        if (props?.MaxDurability is > 0 and var most)
        {
            upd.Repairable = new UpdRepairable { Durability = most, MaxDurability = most };
        }

        if (props?.WeapFireType is { Count: > 0 } modes)
        {
            upd.FireMode = new UpdFireMode { FireMode = modes.Contains("fullauto") ? "fullauto" : modes.First() };
        }

        if (props?.Foldable == true)
        {
            upd.Foldable = new UpdFoldable { Folded = false };
        }

        if (props?.HasHinge == true)
        {
            upd.Togglable = new UpdTogglable { On = true };
        }

        if (props?.MaxHpResource is > 0 and var resource)
        {
            upd.MedKit = new UpdMedKit { HpResource = resource };
        }

        return new Item
        {
            Id = item.Id,
            Template = item.Template,
            ParentId = item.Parent,
            SlotId = item.Slot,
            Location = item switch
            {
                { Place: { } place } => new ItemLocationOrIndex(new ItemLocation { X = place.X, Y = place.Y, R = place.Turned ? ItemRotation.Vertical : ItemRotation.Horizontal }),
                { Index: { } index } => new ItemLocationOrIndex(index),
                _ => (ItemLocationOrIndex?)null,
            },
            Upd = upd,
        };
    }
}
