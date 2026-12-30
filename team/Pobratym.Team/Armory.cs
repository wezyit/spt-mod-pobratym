using System.Buffers.Text;
using System.IO.Compression;
using System.Text;
using System.Text.Json;

namespace Pobratym.Team;

/// <summary>A weapon or a helmet put together by the player, saved in team.json. Its id goes in <see cref="Gear.Build"/>.</summary>
public sealed class WeaponBuild
{
    /// <summary>24 hexadecimal digits. It never changes.</summary>
    public string Id { get; set; } = GameId.New();
    public string Name { get; set; } = "";
    /// <summary>Id of the weapon, or of the helmet, in the game's database.</summary>
    public string Weapon { get; set; } = "";
    public List<BuildPart> Parts { get; set; } = [];
    /// <summary>The stock folded, on a weapon that has one that folds: so it is drawn, and so it arrives in the game. Unfolded when false.</summary>
    public bool Folded { get; set; }

    public string? PartAt(string place) => Parts.FirstOrDefault(part => part.Place == place)?.Item;

    /// <summary>
    /// A weapon as it is in the game, with its parts in any order. What isn't a part, such as the rounds, is left out: it is chosen apart.
    /// </summary>
    /// <returns>Null when it doesn't make sense.</returns>
    public static WeaponBuild? FromGame(string? weapon, IReadOnlyCollection<BuildPart?>? parts)
    {
        if (weapon is null || !GameId.IsValid(weapon) || parts is null || parts.Count > MostParts
            || parts.Any(part => part is not { Place.Length: > 0 and < 400, Item: not null } || !GameId.IsValid(part.Item)))
        {
            return null;
        }

        var kept = parts.OfType<BuildPart>().Where(part => part.Place.Split('/').All(slot => slot.StartsWith("mod_", StringComparison.Ordinal))).ToList();
        return kept.DistinctBy(part => part.Place).Count() == kept.Count
            ? new WeaponBuild { Weapon = weapon, Parts = [.. kept.OrderBy(part => part.Place.Count(letter => letter == '/'))] }
            : null;
    }

    /// <summary>The same parts in the same places, whatever the name.</summary>
    public bool IsSameWeapon(WeaponBuild other) => Weapon == other.Weapon && Parts.Count == other.Parts.Count && Parts.ToHashSet().SetEquals(other.Parts);

    /// <summary>To pass a build to a friend, who gets one of their own with <see cref="FromCode"/>.</summary>
    public string ToCode() => Prefix + Convert.ToBase64String(JsonSerializer.SerializeToUtf8Bytes(new Shared(Name, Weapon, Parts, Folded)));

    /// <summary>Null when the code is not one of ours. The parts may still not exist here: see <see cref="Armory.Check"/>.</summary>
    public static WeaponBuild? FromCode(string code)
    {
        code = code.Trim();
        if (!code.StartsWith(Prefix, StringComparison.Ordinal))
        {
            return null;
        }

        try
        {
            return JsonSerializer.Deserialize<Shared>(Convert.FromBase64String(code[Prefix.Length..])) is { Weapon: not null } shared
                ? Mended(new WeaponBuild { Name = shared.Name, Weapon = shared.Weapon, Parts = shared.Parts, Folded = shared.Folded })
                : null;
        }
        catch (Exception e) when (e is FormatException or JsonException)
        {
            return null;
        }
    }

    /// <summary>The parts in few letters, for the address of the picture: a new part gives a new address, a new name does not.</summary>
    public string ToPicture()
    {
        using var packed = new MemoryStream();
        using (var writer = new StreamWriter(new BrotliStream(packed, CompressionLevel.Optimal), new UTF8Encoding(false)))
        {
            writer.Write(string.Join('\n', Parts.Select(part => $"{part.Place} {part.Item}")));
        }

        return Base64Url.EncodeToString(packed.ToArray());
    }

    /// <summary>Null when the text does not come from <see cref="ToPicture"/>.</summary>
    public static WeaponBuild? FromPicture(string weapon, string picture)
    {
        try
        {
            using var reader = new StreamReader(new BrotliStream(new MemoryStream(Base64Url.DecodeFromChars(picture)), CompressionMode.Decompress));
            return new WeaponBuild
            {
                Weapon = weapon,
                Parts = [.. reader.ReadToEnd().Split('\n').Select(line => line.Split(' ')).Where(words => words.Length == 2).Select(words => new BuildPart(words[0], words[1]))],
            };
        }
        catch (Exception e) when (e is FormatException or InvalidDataException or InvalidOperationException)
        {
            return null;
        }
    }

    internal static WeaponBuild Mended(WeaponBuild build)
    {
        build.Id = GameId.IsValid(build.Id) ? build.Id : GameId.New();
        build.Name ??= "";
        build.Weapon ??= "";
        build.Parts = [.. (build.Parts ?? []).Where(part => part is { Place: not null, Item: not null })];
        return build;
    }

    /// <summary>Far more than any weapon has.</summary>
    private const int MostParts = 200;
    private const string Prefix = "POBRATYM1:";

    private sealed record Shared(string Name, string Weapon, List<BuildPart> Parts, bool Folded = false);
}

/// <param name="Place">The slots from the weapon to the part, such as "mod_reciever/mod_barrel/mod_muzzle".</param>
/// <param name="Item">Id of the part in the game's database.</param>
public sealed record BuildPart(string Place, string Item);

/// <summary>What a part changes on a weapon, as the game shows it. The numbers of a whole weapon are in <see cref="WeaponStats"/>.</summary>
/// <param name="Recoil">Percent: -5 is less recoil.</param>
/// <param name="Accuracy">Percent: 5 is more accurate.</param>
/// <param name="Moa">Only for barrels: the spread they give to the weapon, before the other parts.</param>
/// <param name="Velocity">Percent of the bullet's speed.</param>
/// <param name="Loudness">Negative for silencers.</param>
/// <param name="Rounds">Only for magazines.</param>
public sealed record PartStats(double Ergonomics, double Recoil, double Accuracy, double? Moa, double Velocity, int Loudness, double Weight, int Rounds);

/// <summary>Before the skills of the character and the cartridge, which change them in raid.</summary>
/// <param name="Moa">Spread in minutes of arc: lower is better.</param>
/// <param name="Velocity">Percent added to the bullet's speed.</param>
/// <param name="Weight">In kilograms, unloaded.</param>
public sealed record WeaponStats(double Ergonomics, double VerticalRecoil, double HorizontalRecoil, double Moa, double Velocity, int Loudness, double Weight, int FireRate, int Rounds);

/// <param name="Classes">Of all the layers that cover it, from the best. Empty when nothing does.</param>
public sealed record HeadZone(string Name, IReadOnlyList<int> Classes);

/// <param name="Ergonomics">Percent on the weapon's: -9 is worse.</param>
/// <param name="Turning">Percent on how fast one turns.</param>
/// <param name="Speed">Percent on how fast one walks.</param>
/// <param name="Muffles">Whether it makes the ears hear less.</param>
/// <param name="Blocks">The places of the body where nothing can be worn with it.</param>
public sealed record HelmetStats(double Weight, double Ergonomics, double Turning, double Speed, bool Muffles, IReadOnlyList<HeadZone> Zones, IReadOnlyList<GearSlot> Blocks);

/// <summary>Puts weapons and helmets together. Nothing here changes a build: every step gives a new one.</summary>
public sealed class Armory(Catalog catalog)
{
    // From the game's spread to minutes of arc: an M4A1's standard barrel, 0.053, is shown as 1.82
    private const double SpreadToMoa = 100 / 2.9089;
    private const string Magazine = "mod_magazine";

    /// <summary>A new build with the parts of one of the game's, or of the standard one.</summary>
    /// <param name="ready">From <see cref="Catalog.Builds"/>.</param>
    public WeaponBuild New(string weapon, string? ready = null, string? name = null)
    {
        var build = new WeaponBuild { Weapon = weapon, Name = name ?? catalog.NameOf(weapon) };
        if (catalog.BuildOf(weapon, ready) is { } game)
        {
            Add(game.RootId, "");

            void Add(string parent, string place)
            {
                // Rounds are chosen apart
                foreach (var part in game.Items.Where(part => part.Parent == parent && part.Slot?.StartsWith("mod_", StringComparison.Ordinal) == true))
                {
                    build.Parts.Add(new BuildPart(place + part.Slot, part.Template));
                    Add(part.Id, place + part.Slot + "/");
                }
            }
        }

        // A few of the game's builds come without
        if (build.PartAt(Magazine) is null && catalog.PartsFor(weapon, Magazine) is { Count: > 0 } magazines)
        {
            build.Parts.Add(new BuildPart(Magazine, catalog.BuildOf(weapon, null)?.Items.FirstOrDefault(part => part.Slot == Magazine)?.Template ?? magazines[0].Id));
        }

        return build;
    }

    /// <summary>The build with a part in a place, or with that place empty. What was mounted on the old part stays when it fits on the new one.</summary>
    public WeaponBuild Mount(WeaponBuild build, string place, string? item)
    {
        var parts = build.Parts.Where(part => part.Place != place && !part.Place.StartsWith(place + "/", StringComparison.Ordinal)).ToList();
        if (item is not null)
        {
            parts.Add(new BuildPart(place, item));
            foreach (var part in build.Parts.Where(part => part.Place.StartsWith(place + "/", StringComparison.Ordinal)).OrderBy(Depth))
            {
                var (above, slot) = Split(part.Place);
                if (parts.FirstOrDefault(other => other.Place == above) is { } parent && Fits(parent.Item, slot, part.Item))
                {
                    parts.Add(part);
                }
            }
        }

        return new WeaponBuild { Id = build.Id, Name = build.Name, Weapon = build.Weapon, Parts = parts, Folded = build.Folded };
    }

    /// <summary>Whether the weapon, or a part mounted on it, folds: only then does <see cref="WeaponBuild.Folded"/> mean something.</summary>
    public bool CanFold(WeaponBuild build) => build.Parts.Select(part => part.Item).Prepend(build.Weapon).Any(catalog.CanFold);

    /// <summary>Sentences for the player: why the weapon can't be used as it is. Empty when it is fine.</summary>
    public IReadOnlyList<string> Check(WeaponBuild build)
    {
        var (_, problems, missing) = Assemble(build);
        return [.. problems, .. missing];
    }

    /// <summary>The numbers of the weapon with the parts that can really be mounted. Null when the weapon doesn't exist.</summary>
    public WeaponStats? StatsOf(WeaponBuild build)
    {
        if (Assemble(build).Build is not { } whole)
        {
            return null;
        }

        var weapon = catalog.Find(build.Weapon)!.Props;
        var parts = whole.Items.Where(item => item.Id != whole.RootId).Select(item => catalog.Find(item.Template)!.Props).ToList();
        var recoil = 1 + parts.Sum(part => part.Recoil) / 100;
        // The spread is the barrel's, for the weapons that have a separate one
        var spread = parts.Select(part => part.CenterOfImpact).FirstOrDefault(barrel => barrel > 0) ?? weapon.CenterOfImpact ?? 0;
        return new WeaponStats(
            Math.Round(Math.Clamp(weapon.Ergonomics + parts.Sum(part => part.Ergonomics), 0, 100), 1),
            Math.Round(weapon.RecoilForceUp * recoil),
            Math.Round(weapon.RecoilForceBack * recoil),
            Math.Round(spread * SpreadToMoa * (1 - (weapon.Accuracy + parts.Sum(part => part.Accuracy)) / 100), 2),
            Math.Round(weapon.Velocity + parts.Sum(part => part.Velocity), 1),
            (int)parts.Sum(part => part.Loudness),
            Math.Round(weapon.Weight + parts.Sum(part => part.Weight), 3),
            (int)weapon.FireRate,
            whole.Items.Where(item => item.Slot == Magazine).Select(item => catalog.CapacityOf(item.Template)).FirstOrDefault());
    }

    // As the game calls them, and as a person does
    private static readonly (string Collider, string Name)[] Head = [("ParietalHead", "Sopra"), ("BackHead", "Nuca"), ("HeadCommon", "Viso"), ("Eyes", "Occhi"), ("Ears", "Orecchie"), ("Jaw", "Mandibola")];

    /// <summary>What a helmet does with the parts that can really be mounted. Null when it doesn't exist.</summary>
    public HelmetStats? HelmetOf(WeaponBuild build)
    {
        if (Whole(build).Build is not { } whole)
        {
            return null;
        }

        var parts = whole.Items.Select(item => (item.Template, catalog.Find(item.Template)!.Props)).ToList();
        return new HelmetStats(
            Math.Round(parts.Sum(part => part.Props.Weight), 2),
            Math.Round(parts.Sum(part => part.Props.ErgonomicsPenalty), 1),
            Math.Round(parts.Sum(part => part.Props.TurningPenalty), 1),
            Math.Round(parts.Sum(part => part.Props.SpeedPenalty), 1),
            parts.Any(part => part.Props.DeafStrength is { Length: > 0 } deaf && deaf != "None"),
            [.. Head.Select(zone => new HeadZone(zone.Name, [.. parts.Where(part => part.Props.ArmorClass > 0 && part.Props.Protects?.Contains(zone.Collider) == true)
                .Select(part => part.Props.ArmorClass).OrderDescending()]))],
            [.. new[] { GearSlot.Earpiece, GearSlot.Eyewear, GearSlot.FaceCover }.Where(slot => parts.Any(part => catalog.Blocks(part.Template, slot)))]);
    }

    /// <summary>With what is sewn in it, which is not chosen and is not saved.</summary>
    internal (RawBuild? Build, List<string> Problems, List<string> Missing) Whole(WeaponBuild build)
    {
        var made = Assemble(build);
        made.Build?.Items = [.. made.Build.Items, .. catalog.SewnIn(build.Weapon).Select(insert => new RawBuildItem { Id = GameId.New(), Template = insert.Item, Parent = made.Build.RootId, Slot = insert.Slot })];
        return made;
    }

    public PartStats? StatsOf(string part) => catalog.Find(part)?.Props is { } props
        ? new PartStats(props.Ergonomics, props.Recoil, props.Accuracy, props.CenterOfImpact is > 0 and var spread ? Math.Round(spread * SpreadToMoa, 2) : null,
            props.Velocity, (int)props.Loudness, props.Weight, catalog.CapacityOf(part))
        : null;

    /// <summary>
    /// The build as the game writes its own, without what can't be mounted.
    /// </summary>
    internal (RawBuild? Build, List<string> Problems, List<string> Missing) Assemble(WeaponBuild build)
    {
        var problems = new List<string>();
        if (catalog.Find(build.Weapon) is null)
        {
            return (null, [$"{build.Name}: {(build.Weapon.Length > 0 ? "l'oggetto non esiste più" : "manca l'arma")}."], []);
        }

        var root = new RawBuildItem { Id = GameId.New(), Template = build.Weapon };
        var mounted = new Dictionary<string, RawBuildItem> { [""] = root };
        foreach (var part in build.Parts.OrderBy(Depth))
        {
            var (above, slot) = Split(part.Place);
            if (!mounted.TryGetValue(above, out var parent))
            {
                // Already said for the part it was on
                if (build.PartAt(above) is null)
                {
                    problems.Add($"{catalog.NameOf(part.Item)}: manca il pezzo su cui va montato.");
                }

                continue;
            }

            if (mounted.ContainsKey(part.Place) || !Fits(parent.Template, slot, part.Item))
            {
                problems.Add($"{catalog.NameOf(part.Item)} non esiste o non si monta su {catalog.NameOf(parent.Template)}.");
                continue;
            }

            if (mounted.Values.FirstOrDefault(other => catalog.Conflict(other.Template, part.Item)) is { } enemy)
            {
                problems.Add($"{catalog.NameOf(part.Item)} non si può montare insieme a {catalog.NameOf(enemy.Template)}.");
                continue;
            }

            mounted[part.Place] = new RawBuildItem { Id = GameId.New(), Template = part.Item, Parent = parent.Id, Slot = slot };
        }

        var missing = mounted.SelectMany(place => (catalog.Find(place.Value.Template)!.Props.Slots ?? [])
                // What is sewn in is not chosen
                .Where(slot => slot.Required && !slot.IsLocked && !Catalog.HoldsRound(slot.Name) && !mounted.ContainsKey(place.Key.Length == 0 ? slot.Name : $"{place.Key}/{slot.Name}"))
                .Select(slot => $"{catalog.NameOf(place.Value.Template)}: manca un pezzo indispensabile ({slot.Name})."))
            .ToList();
        if (!mounted.ContainsKey(Magazine) && catalog.PartsOf(build.Weapon).Any(slot => slot.Name == Magazine))
        {
            missing.Add($"{catalog.NameOf(build.Weapon)}: manca il caricatore.");
        }

        return (new RawBuild { Id = build.Id, RootId = root.Id, Items = [.. mounted.Values], Folded = build.Folded }, problems, missing);
    }

    private bool Fits(string parent, string slot, string item) =>
        catalog.Find(item) is { Type: "Item" } && !Catalog.HoldsRound(slot)
        && catalog.Find(parent)?.Props.Slots?.FirstOrDefault(place => place.Name == slot)?.Filter is { } filter && catalog.Matches(item, filter);

    private static int Depth(BuildPart part) => part.Place.Count(letter => letter == '/');

    private static (string Above, string Slot) Split(string place) =>
        place.LastIndexOf('/') is >= 0 and var end ? (place[..end], place[(end + 1)..]) : ("", place);
}
