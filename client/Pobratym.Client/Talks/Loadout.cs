namespace Pobratym.Client.Talks;

/// <summary>What someone holds, from the least to the most frightening.</summary>
public enum Arm
{
    None,
    Knife,
    Pistol,
    /// <summary>A shotgun or a submachine gun.</summary>
    Light,
    Rifle,
    /// <summary>A marksman's or sniper's rifle.</summary>
    Precision,
    /// <summary>A machine gun or a grenade launcher.</summary>
    Heavy,
}

/// <summary>
/// What someone is carrying and how they are. The same type holds the whole truth, for the player's friends, and the part of
/// it that a stranger can see: null is what can't be known. No game object here, so it can be tested.
/// </summary>
public sealed record Loadout
{
    public Arm InHands { get; init; }
    public string? Weapon { get; init; }
    /// <summary>In the weapon now, and how many its magazine holds.</summary>
    public int? Rounds { get; init; }
    public int? MagazineSize { get; init; }
    /// <summary>For the same weapon, in rig and pockets: the rounds also count the loose ones, the magazines only those that fit and aren't empty.</summary>
    public int? SpareRounds { get; init; }
    public int? SpareMagazines { get; init; }
    /// <summary>The other long weapon, on their back.</summary>
    public string? SlungWeapon { get; init; }
    /// <summary>The game's class, 0 for none.</summary>
    public int? Armor { get; init; }
    public int? Helmet { get; init; }
    public bool? FaceCovered { get; init; }
    public string? Backpack { get; init; }
    public string? Rig { get; init; }
    /// <summary>0 to 1.</summary>
    public float? Health { get; init; }
    public bool? LightBleeding { get; init; }
    public bool? HeavyBleeding { get; init; }

    /// <summary>From the name the game gives to a kind of weapon.</summary>
    public static Arm ArmOf(string? weaponClass) => weaponClass?.ToLowerInvariant() switch
    {
        null or "" => Arm.None,
        "pistol" or "revolver" => Arm.Pistol,
        "smg" or "shotgun" => Arm.Light,
        "marksmanrifle" or "sniperrifle" => Arm.Precision,
        "machinegun" or "grenadelauncher" or "rocketlauncher" => Arm.Heavy,
        _ => Arm.Rifle,
    };

    /// <summary>What can be made out from there. Ammunition never can.</summary>
    /// <param name="facing">Degrees between where they are looking and whoever is watching them: 180 for someone right behind.</param>
    public Loadout SeenFrom(float distance, float facing)
    {
        // A backpack sticks out from behind the shoulders, a slung weapon much less
        var side = facing > 40f;
        return new Loadout
        {
            InHands = InHands,
            Weapon = distance <= 30f ? Weapon : null,
            SlungWeapon = distance <= (side ? 40f : 12f) ? SlungWeapon : null,
            Armor = distance <= 40f ? Armor : null,
            Helmet = distance <= 40f ? Helmet : null,
            FaceCovered = distance <= 40f ? FaceCovered : null,
            Backpack = distance <= (side ? 50f : 25f) ? Backpack : null,
            Rig = distance <= 15f ? Rig : null,
            Health = distance <= 25f ? Health : null,
            HeavyBleeding = distance <= 10f ? HeavyBleeding : null,
        };
    }

    /// <summary>-1 for an easy prey, 1 for someone to run from.</summary>
    public float Might()
    {
        var might = InHands switch
        {
            Arm.None or Arm.Knife => -0.6f,
            Arm.Pistol => -0.4f,
            Arm.Light => -0.05f,
            Arm.Rifle => 0.15f,
            Arm.Precision => 0.2f,
            _ => 0.55f,
        };
        might += Armor switch
        {
            null => 0f,
            >= 5 => 0.3f,
            >= 3 => 0.1f,
            _ => -0.15f,
        };
        might += Helmet switch
        {
            null => 0f,
            >= 3 => 0.1f,
            0 => -0.05f,
            _ => 0f,
        };
        might -= Health < 0.5f ? 0.3f : 0f;
        return Math.Clamp(might, -1f, 1f);
    }

    /// <summary>In a few words of English, for the AI: only what is known.</summary>
    public string Describe()
    {
        List<string> parts =
        [
            InHands switch
            {
                Arm.None => "empty hands",
                Arm.Knife => "only a knife in their hands",
                _ => (Weapon ?? KindOf(InHands)) + (Weapon == null ? "" : $" ({KindOf(InHands)})") + " in their hands",
            },
        ];
        void Add(bool known, string what)
        {
            if (known)
            {
                parts.Add(what);
            }
        }

        Add(Rounds != null, $"{Rounds} rounds in it out of {MagazineSize}, {SpareRounds} more in {SpareMagazines} spare magazines and loose");
        Add(SlungWeapon != null, $"another weapon on their back: {SlungWeapon}");
        Add(Armor != null, Armor switch { >= 5 => "heavy body armour", >= 3 => "body armour", > 0 => "light body armour", _ => "no body armour" });
        Add(Helmet > 0, Helmet >= 3 ? "a solid helmet" : "a light helmet");
        Add(FaceCovered == true, "their face covered");
        Add(Rig != null, $"a rig: {Rig}");
        Add(Backpack != null, $"a backpack: {Backpack}");
        Add(Health < 0.5f, "badly wounded");
        Add(HeavyBleeding == true, "bleeding heavily");
        Add(LightBleeding == true, "bleeding a little");
        return string.Join("; ", parts);
    }

    private static string KindOf(Arm arm) => arm switch
    {
        Arm.Pistol => "a pistol",
        Arm.Light => "a shotgun or submachine gun",
        Arm.Precision => "a long precision rifle",
        Arm.Heavy => "a heavy weapon",
        _ => "a rifle",
    };
}
