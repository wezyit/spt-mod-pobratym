namespace Pobratym.Team;

/// <summary>What is written in team.json.</summary>
public sealed class Squad
{
    public const int MaxActive = 4;
    /// <summary>The first number of a teammate: see <see cref="Numbers"/>.</summary>
    public const int FirstNumber = 2;
    internal static readonly string[] OtherStarters = ["50627261747900000000a002", "50627261747900000000a003"];
    /// <summary>For the starters whose name is hard to say, or to transcribe, for whoever isn't from there.</summary>
    internal static readonly Dictionary<string, string> StarterNicks = new() { [FirstStarter] = "Wolf", [OtherStarters[0]] = "Falcon", [OtherStarters[1]] = "Berry" };

    internal const string FirstStarter = "50627261747900000000a001";

    public int Version { get; set; } = 1;
    /// <summary>False in the files from when only the first of the starters entered the raid: see <see cref="SquadFile.Load"/>.</summary>
    public bool StartersJoined { get; set; }
    /// <summary>Which of the changes to the starter squads this file already has: see <see cref="StarterUpdates"/>.</summary>
    public int StarterEdition { get; set; }
    /// <summary>
    /// From before the difficulty levels: <see cref="DifficultyFile"/> reads it once. Now see <see cref="Rules.PlayerOwned"/> and <see cref="Rules.MatesOwned"/>.
    /// </summary>
    public bool OnlyOwned { get; set; }
    /// <summary>From before the difficulty levels too: now see <see cref="Rules.Toughness"/>.</summary>
    public int Toughness { get; set; } = Pobratym.Team.Toughness.Boss;
    /// <summary>The ones for the raids with the player's PMC.</summary>
    public List<Teammate> Teammates { get; set; } = [];
    /// <summary>
    /// The ones for the raids as a scav. Their gear is always their own, never the player's.
    /// A file saved before they existed gets the starter ones.
    /// </summary>
    public List<Teammate> Scavs { get; set; } = StarterScavs.All();
    /// <summary>Weapons put together in the panel, for anyone to use.</summary>
    public List<WeaponBuild> Builds { get; set; } = [];
    /// <summary>
    /// The builds that were in the file when it was read; null when it wasn't. The server adds the weapons copied in the game while a page
    /// of the panel is open: this is how <see cref="SquadFile.Save"/> tells them from the ones deleted there. Not in the file.
    /// </summary>
    internal HashSet<string>? BuildsRead { get; set; }
    /// <summary>Whole sets of equipment saved under a name, to put on anyone: see <see cref="GearProfile"/>.</summary>
    public List<GearProfile> Profiles { get; set; } = [];
    /// <summary>What the whole squad wears, saved under a name: see <see cref="SquadProfile"/>.</summary>
    public List<SquadProfile> SquadProfiles { get; set; } = [];
    /// <summary>The equipment that the player prepares for themselves, and maybe wants to receive.</summary>
    public PlayerGear Player { get; set; } = new();
    /// <summary>The same for the player's own scav.</summary>
    public PlayerScav PlayerScav { get; set; } = new();

    /// <summary>
    /// Set it to a new one to pay for what the PMC teammates it names have on, when the level has <see cref="Rules.Prices"/>: see <see cref="Lockers"/>.
    /// When it is done is the same as for <see cref="PlayerGear.WearOrder"/>.
    /// </summary>
    public DeliveryOrder? MatesOrder { get; set; }

    /// <summary>How many the difficulty allows, for whoever needs to know who enters: <see cref="Rules.MostMates"/>. Not in the file.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public int Most { get; set; } = MaxActive;

    /// <summary>Two builds with the same name can't be told apart in the lists.</summary>
    public string FreeBuildName(string name)
    {
        var free = name;
        for (var n = 2; Builds.Any(build => build.Name == free); n++)
        {
            free = $"{name} {n}";
        }

        return free;
    }

    /// <summary>For a save of the builds alone, over the rest that is on disk.</summary>
    public void UseBuildsOf(Squad other) => (Builds, BuildsRead) = (other.Builds, other.BuildsRead);

    /// <summary>The ones who enter the raid with the player's PMC.</summary>
    public IEnumerable<Teammate> Active => Teammates.Where(mate => mate.Active).Take(Most);

    /// <summary>
    /// What each PMC who enters the raid is called on the radio, by id: from 2 on, because the player is always 1, the lead.
    /// The numbers chosen in the panel first, then the free ones in order; two with the same one don't both keep it. Scavs are called by name.
    /// </summary>
    public IReadOnlyDictionary<string, int> Numbers
    {
        get
        {
            var numbers = new Dictionary<string, int>();
            foreach (var mate in Active.Where(mate => mate.Number is >= FirstNumber and < FirstNumber + MaxActive))
            {
                if (!numbers.ContainsValue(mate.Number))
                {
                    numbers[mate.Id] = mate.Number;
                }
            }

            foreach (var mate in Active.Where(mate => !numbers.ContainsKey(mate.Id)).ToArray())
            {
                numbers[mate.Id] = Enumerable.Range(FirstNumber, MaxActive).First(number => !numbers.ContainsValue(number));
            }

            return numbers;
        }
    }

    /// <summary>The ones who enter the raid with the player's scav.</summary>
    public IEnumerable<Teammate> ActiveScavs => Scavs.Where(mate => mate.Active).Take(Most);

    /// <summary>The squad of whoever has never touched the panel.</summary>
    public static Squad Starter() => new()
    {
        StartersJoined = true,
        StarterEdition = StarterUpdates.Latest,
        Teammates =
        [
            new Teammate
            {
                Id = "50627261747900000000a001", Name = "Vuk", Nick = "Wolf", Active = true, Style = MateStyle.Assault, Temper = MateTemper.Balanced, HotHeaded = 70, Voice = "im_nicola",
                Dossier = StarterDossiers.Vuk(),
                Outfit = StarterLooks.Of("50627261747900000000a001"),
                Loadout = new Loadout
                {
                    Slots = new()
                    {
                        [GearSlot.Headwear] = new("5a7c4850e899ef00150be885"),
                        [GearSlot.Earpiece] = new("5b432b965acfc47a8774094e"),
                        [GearSlot.ArmorVest] = new("5c0e51be86f774598e797894"),
                        [GearSlot.TacticalVest] = new("5ca20abf86f77418567a43f2"),
                        [GearSlot.Backpack] = new("5ca20d5986f774331e7c9602"),
                        [GearSlot.FirstPrimaryWeapon] = new("5ac4cd105acfc40016339859"),
                    },
                    Supplies = [new("5751a25924597722c463c472", 2), new("60098af40accd37ef2175f27", 1), new("544fb45d4bdc2dee738b4568", 1), new("5710c24ad2720bc3458b45a3", 2)],
                },
            },
            new Teammate
            {
                Id = "50627261747900000000a002", Name = "Sokil", Nick = "Falcon", Active = true, Style = MateStyle.Marksman, Temper = MateTemper.Careful, HotHeaded = 15, Voice = "am_michael",
                Dossier = StarterDossiers.Sokil(),
                Outfit = StarterLooks.Of("50627261747900000000a002"),
                Loadout = new Loadout
                {
                    Slots = new()
                    {
                        [GearSlot.Earpiece] = new("5b432b965acfc47a8774094e"),
                        [GearSlot.ArmorVest] = new("5648a7494bdc2d9d488b4583"),
                        [GearSlot.TacticalVest] = new("5648a69d4bdc2ded0b8b457b"),
                        [GearSlot.FirstPrimaryWeapon] = new("5c46fbd72e2216398b5a8c9c"),
                        [GearSlot.Holster] = new("5a7ae0c351dfba0017554310"),
                    },
                    Supplies = [new("5751a25924597722c463c472", 1), new("5710c24ad2720bc3458b45a3", 1)],
                },
            },
            new Teammate
            {
                Id = "50627261747900000000a003", Name = "Bereza", Nick = "Berry", Active = true, Style = MateStyle.Support, Temper = MateTemper.Careful, HotHeaded = 40, Voice = "uk_m5", Medic = true,
                Dossier = StarterDossiers.Bereza(),
                Outfit = StarterLooks.Of("50627261747900000000a003"),
                Loadout = new Loadout
                {
                    Slots = new()
                    {
                        [GearSlot.Headwear] = new("5645bc214bdc2d363b8b4571"),
                        [GearSlot.ArmorVest] = new("5c0e51be86f774598e797894"),
                        [GearSlot.TacticalVest] = new("5648a69d4bdc2ded0b8b457b"),
                        [GearSlot.Backpack] = new("56e335e4d2720b6c058b456d"),
                        [GearSlot.FirstPrimaryWeapon] = RoleWeapons.For(MateStyle.Support, MateOrigin.Ukrainian)[0],
                    },
                    Supplies = [new("5751a25924597722c463c472", 4), new("5d02778e86f774203e7dedbe", 1), new("544fb45d4bdc2dee738b4568", 1)],
                },
            },
        ],
    };
}

public sealed class Teammate
{
    /// <summary>24 hexadecimal digits, like every id of the game. It never changes.</summary>
    public string Id { get; set; } = GameId.New();
    public string Name { get; set; } = "";
    /// <summary>Another name to call them by, easy to say in any language. "" is none on purpose; null is never chosen, and a starter then gets their own.</summary>
    public string? Nick { get; set; }
    /// <summary>The number they are called by on the radio, 2 to 5, only for the PMC squad. 0 is whichever is free: see <see cref="Squad.Numbers"/>.</summary>
    public int Number { get; set; }
    /// <summary>Where they come from: it decides their uniform and how they speak. A scav has a scav's body anyway.</summary>
    public MateOrigin Origin { get; set; } = MateOrigin.Ukrainian;
    /// <summary>Whether they enter the next raid.</summary>
    public bool Active { get; set; }
    /// <summary>Their job: where they stay, who goes first, how they fire. To change it with its weapon: <see cref="RoleWeapons.Choose"/>.</summary>
    public MateStyle Style { get; set; } = MateStyle.Assault;
    /// <summary>How far they chase an enemy.</summary>
    public MateTemper Temper { get; set; } = MateTemper.Balanced;
    /// <summary>
    /// From 0 (always calm) to 100: how easily they argue, insult the enemy and ignore an order to hold fire.
    /// Temper is about distance and caution instead: a careful one can still be hot-headed.
    /// </summary>
    public int HotHeaded { get; set; } = 40;
    /// <summary>Whether they can treat the player's wounds when asked.</summary>
    public bool Medic { get; set; }
    /// <summary>One of Kokoro's voices, such as "im_nicola".</summary>
    public string Voice { get; set; } = "im_nicola";
    /// <summary>Language they speak, such as "it".</summary>
    public string Language { get; set; } = "it";
    /// <summary>From 0 (only what is needed) to 100 (comments on everything).</summary>
    public int Talkativeness { get; set; } = 50;
    /// <summary>What they wear under the equipment, and their face.</summary>
    public Outfit Outfit { get; set; } = new();
    /// <summary>The <see cref="GearProfile"/> they last put on. Their equipment may have changed since.</summary>
    public string? Profile { get; set; }
    /// <summary>How they behave in a raid.</summary>
    public Tactics Tactics { get; set; } = new();
    /// <summary>Their story. With <see cref="HotHeaded"/> it is their whole personality, also when the team argues over a negotiation.</summary>
    public Dossier Dossier { get; set; } = new();
    public Loadout Loadout { get; set; } = new();
}

/// <summary>Ukrainians and Americans wear USEC's uniform, Russians BEAR's. In the raid they are all on the player's side.</summary>
public enum MateOrigin { Ukrainian, American, Russian }

/// <summary>
/// A set of equipment with a name. Whoever puts it on gets a copy: changing one later doesn't change the other.
/// Clothes that the side of the person can't wear are ignored, not lost.
/// </summary>
public sealed class GearProfile
{
    public string Id { get; set; } = GameId.New();
    public string Name { get; set; } = "";
    public Loadout Loadout { get; set; } = new();
    /// <summary>Null when it says nothing about clothes: whoever puts it on keeps their own.</summary>
    public Outfit? Outfit { get; set; }

    /// <summary>Saves what someone has now.</summary>
    public static GearProfile Of(string name, Loadout loadout, Outfit? outfit = null) => new() { Name = name, Loadout = loadout.Copy(), Outfit = outfit?.Copy() };

    public GearProfile Copy(string name) => Of(name, Loadout, Outfit);

    public void PutOn(Teammate mate)
    {
        mate.Loadout = Loadout.Copy();
        mate.Outfit = Outfit?.Copy() ?? mate.Outfit;
        mate.Profile = Id;
    }

    public void PutOn(PlayerGear player)
    {
        player.Loadout = Loadout.Copy();
        player.Outfit = Outfit?.Copy() ?? player.Outfit;
        player.Profile = Id;
    }
}

/// <summary>The equipment of everyone at once: the player and each teammate, PMC or scav, by id.</summary>
public sealed class SquadProfile
{
    public string Id { get; set; } = GameId.New();
    public string Name { get; set; } = "";
    /// <summary>Null when it says nothing about the player.</summary>
    public WornSet? Player { get; set; }
    public Dictionary<string, WornSet> Mates { get; set; } = [];

    /// <param name="scavs">For the squad of the raids as a scav, where the player has no equipment of their own.</param>
    public static SquadProfile Of(string name, Squad squad, bool scavs = false) => new()
    {
        Name = name,
        Player = scavs ? null : new WornSet(squad.Player.Loadout.Copy(), squad.Player.Outfit.Copy()),
        Mates = (scavs ? squad.Scavs : squad.Teammates).ToDictionary(mate => mate.Id, mate => new WornSet(mate.Loadout.Copy(), mate.Outfit.Copy(), mate.Active)),
    };

    /// <summary>Whoever joined the squad later keeps what they have; whoever has left is skipped.</summary>
    public void PutOn(Squad squad)
    {
        if (Player is not null)
        {
            squad.Player.Loadout = Player.Loadout.Copy();
            squad.Player.Outfit = Player.Outfit.Copy();
            squad.Player.Profile = null;
        }

        foreach (var mate in squad.Teammates.Concat(squad.Scavs))
        {
            if (Mates.GetValueOrDefault(mate.Id) is { } worn)
            {
                mate.Loadout = worn.Loadout.Copy();
                mate.Outfit = worn.Outfit.Copy();
                mate.Active = worn.Active;
                mate.Profile = null;
            }
        }
    }
}

/// <param name="Active">Whether they enter the raid.</param>
public sealed record WornSet(Loadout Loadout, Outfit Outfit, bool Active = true);

/// <summary>Assaulter, sniper and machine gunner. The player is always the leader and has none.</summary>
public enum MateStyle { Assault, Marksman, Support }

public enum MateTemper { Careful, Balanced, Aggressive }

/// <summary>The slots that can be edited, named as the game names them.</summary>
public enum GearSlot
{
    Headwear, Earpiece, FaceCover, Eyewear, ArmorVest, TacticalVest, Backpack, ArmBand,
    FirstPrimaryWeapon, SecondPrimaryWeapon, Holster, Scabbard,
}

public sealed class PlayerGear
{
    public Loadout Loadout { get; set; } = new();
    /// <summary>The <see cref="GearProfile"/> last put on.</summary>
    public string? Profile { get; set; }
    /// <summary>Clothes and face for their PMC. What is null stays as it is.</summary>
    public Outfit Outfit { get; set; } = new();
    /// <summary>Which secure container they want, from <see cref="Catalog.SecureContainers"/>. Null keeps the one they have.</summary>
    public string? SecureContainer { get; set; }
    /// <summary>
    /// What they want in the secure container, with <see cref="Packing.Secure"/> as the container. What is there already is never thrown
    /// away: the wanted ones that are there count, the others give way and, if there is no room, go to the stash.
    /// </summary>
    public List<Content> SecureContents { get; set; } = [];
    /// <summary>
    /// What they want in each special slot, by <see cref="SpecialSlot.Name"/>, from <see cref="Catalog.ForSpecial"/>. A missing slot stays as it is,
    /// "" empties it. What comes out goes to the stash. What is <see cref="SpecialSlot.Fixed"/> can't be changed. Same orders as the secure container.
    /// </summary>
    public Dictionary<string, string> Special { get; set; } = [];
    /// <summary>
    /// "Put it on me": set it to a new one to have all of this put straight on their PMC, loadout, outfit and secure container, everything or
    /// nothing. The items are new, free or paid by <see cref="Rules.PlayerPrices"/>, or their own with <see cref="Rules.PlayerOwned"/>. What is in the way goes to the stash with all that
    /// is in it, and nothing changes when there is no room. A slot that is missing from the loadout stays as it is.
    /// It is done at once with the game closed, or when the game is on its main menu, which the plugin then loads again; otherwise it waits.
    /// </summary>
    public DeliveryOrder? WearOrder { get; set; }
    /// <summary>
    /// Set it to a new one to have outfit and secure container applied. They are written in the profile, so the server waits until the
    /// game is closed, saves a copy first, and changes everything or nothing.
    /// </summary>
    public DeliveryOrder? BodyOrder { get; set; }
    /// <summary>
    /// Set it to a new one to have the equipment sent, for free, in the game's messages: refused where there are <see cref="Rules.Prices"/>. The server does it within a couple of
    /// seconds, or at its next start, and writes how it went in deliveries.json.
    /// With <see cref="Rules.PlayerOwned"/> it is taken from the stash and put on instead: that waits until the game is closed.
    /// </summary>
    public DeliveryOrder? Order { get; set; }
}

/// <summary>
/// The gear of the player's own scav, always new and free, and only with <see cref="Rules.ScavFree"/>. The game makes a new scav, with random
/// things, after every raid as a scav. Here all that the scav wears is replaced, so a missing slot is empty, and what they had is gone: a scav has no stash.
/// </summary>
public sealed class PlayerScav
{
    public Loadout Loadout { get; set; } = new();
    /// <summary>From the clothes of the side "Savage". What is null stays as it is.</summary>
    public Outfit Outfit { get; set; } = new();
    /// <summary>The <see cref="GearProfile"/> last put on.</summary>
    public string? Profile { get; set; }
    /// <summary>Every new scav that the game makes gets this too. Otherwise it lasts for one raid.</summary>
    public bool Always { get; set; }
    /// <summary>Set it to a new one to dress the scav they have now: when and how is the same as for <see cref="PlayerGear.WearOrder"/>.</summary>
    public DeliveryOrder? WearOrder { get; set; }
}

/// <param name="Id">New for every order: the same id is never sent twice.</param>
/// <param name="Profile">Who receives it, and pays: see <see cref="PlayerProfile.List"/>.</param>
/// <param name="Cost">Roubles the player was shown and agreed to: when it has become dearer, nothing is done.</param>
/// <param name="Mates">For <see cref="Squad.MatesOrder"/>, whose equipment is paid.</param>
public sealed record DeliveryOrder(string Id, string Profile, double Cost = 0, IReadOnlyList<string>? Mates = null);

public sealed class Loadout
{
    /// <summary>A slot that is missing is empty.</summary>
    public Dictionary<GearSlot, Gear> Slots { get; set; } = [];
    /// <summary>Medicines and grenades. They go in the rig and the pockets first, then in the backpack.</summary>
    public List<Supply> Supplies { get; set; } = [];
    /// <summary>What has a precise place in pockets, rig and backpack. It goes in before the supplies and the spare magazines.</summary>
    public List<Content> Contents { get; set; } = [];

    /// <summary>One that can be changed without changing this.</summary>
    public Loadout Copy() => new()
    {
        Slots = Slots.ToDictionary(pair => pair.Key, pair => pair.Value is { Plates: { } plates } gear ? gear with { Plates = new(plates) } : pair.Value),
        Supplies = [.. Supplies],
        Contents = [.. Contents],
    };
}

/// <param name="Item">Id of the item in the game's database.</param>
/// <param name="Build">For weapons, which of the game's ready-made builds or of <see cref="Squad.Builds"/>. Null is the standard one. Not used with an owned weapon, which stays as it is.</param>
/// <param name="Ammo">For weapons, id of the cartridge. Null is the weapon's own default.</param>
/// <param name="SpareMagazines">For weapons, how many besides the one in the gun.</param>
/// <param name="Owned">Only for whoever takes from the stash: which of the player's own. Null is any of the same kind.</param>
public sealed record Gear(string Item, string? Build = null, string? Ammo = null, int SpareMagazines = 3, string? Owned = null)
{
    /// <summary>
    /// For armour and plate carriers, which plate in each place of <see cref="Catalog.PlatesOf"/>; "" is none. A place that is missing keeps
    /// the standard one. Not used with an owned item, which stays as it is.
    /// </summary>
    public Dictionary<string, string>? Plates { get; init; }
}

public sealed record Supply(string Item, int Count = 1);

public static class GameId
{
    public static string New() => Convert.ToHexStringLower(System.Security.Cryptography.RandomNumberGenerator.GetBytes(12));

    public static bool IsValid(string? id) => id is { Length: 24 } && id.All(char.IsAsciiHexDigit);
}
