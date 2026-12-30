using EFT;
using EFT.InventoryLogic;
using Pobratym.Client.Talks;
using UnityEngine;

namespace Pobratym.Client.Raid;

/// <summary>
/// Reads from the game what someone is carrying right now. Shared: <see cref="Loadout"/> is the whole truth, and
/// <see cref="Loadout.SeenFrom"/> what a stranger may know of it. Only for the main thread.
/// </summary>
internal sealed class Kit(Player who)
{
    /// <summary>What can be reached during a fight: a magazine in the backpack doesn't count.</summary>
    private static readonly EquipmentSlot[] AtHand = [EquipmentSlot.TacticalVest, EquipmentSlot.Pockets];
    private static readonly EBodyPart[] Body =
        [EBodyPart.Head, EBodyPart.Chest, EBodyPart.Stomach, EBodyPart.LeftArm, EBodyPart.RightArm, EBodyPart.LeftLeg, EBodyPart.RightLeg];
    private Loadout? _latest;
    private float _next;
    private (string? Id, float Until, bool Found) _searched;

    /// <summary>Null when the game doesn't let itself be read.</summary>
    public Loadout? Now
    {
        get
        {
            if (Time.time >= _next)
            {
                _next = Time.time + 1f;
                try
                {
                    _latest = Read();
                }
                catch (Exception e)
                {
                    _latest = null;
                    _next = Time.time + 30f;
                    Plugin.Logger.LogWarning($"Can't read what {who.Profile.Info.Nickname} carries: {e}");
                }
            }

            return _latest;
        }
    }

    /// <summary>For the log. Empty hands are an item too, without a name.</summary>
    public static string InHands(Player who)
    {
        var item = who.HandsController == null ? null : who.HandsController.Item;
        var name = item?.ShortName.Localized().Trim() ?? "";
        return name is "" or "ShortName" ? "nothing" : name;
    }

    /// <summary>The firearm in their hands.</summary>
    public Weapon? Gun => who.HandsController == null ? null : who.HandsController.TryCast<Player.FirearmController>()?.Item?.TryCast<Weapon>();

    /// <summary>Whether a magazine goes in that weapon, whatever is in it.</summary>
    public static bool Fits(Weapon gun, Magazine magazine) => gun.GetMagazineSlot()?.CheckCompatibility(magazine) == true;

    /// <summary>In rig and pockets, with at least a round in: also to find one that a teammate can hand over.</summary>
    public IEnumerable<Magazine> MagazinesFor(Weapon gun) => AtHand.Select(ItemIn).OfType<Item>().SelectMany(All)
        .Select(item => item.TryCast<Magazine>()).OfType<Magazine>().Where(magazine => magazine.Count > 0 && Fits(gun, magazine));

    public Item? Backpack => ItemIn(EquipmentSlot.Backpack);

    /// <summary>What they can eat or drink, wherever they keep it.</summary>
    public IEnumerable<FoodDrink> Food => AtHand.Append(EquipmentSlot.Backpack).Select(ItemIn).OfType<Item>().SelectMany(All)
        .Select(item => item.TryCast<FoodDrink>()).OfType<FoodDrink>();

    /// <summary>Whether it is for thirst or for hunger: whichever it relieves more.</summary>
    public static bool IsFor(Craving craving, FoodDrink food)
    {
        var effects = food.HealthEffectsComponent?.HealthEffects;
        var water = effects != null && effects.TryGetValue(EFT.HealthSystem.EHealthFactorType.Hydration, out var hydration) ? hydration.Value : 0f;
        var energy = effects != null && effects.TryGetValue(EFT.HealthSystem.EHealthFactorType.Energy, out var nourishment) ? nourishment.Value : 0f;
        return craving == Craving.Thirst ? water > 0f && water >= energy : energy > 0f && energy > water;
    }

    /// <summary>The long weapon that isn't in their hands.</summary>
    public Item? Slung
    {
        get
        {
            var held = who.HandsController == null ? null : who.HandsController.Item;
            return new[] { EquipmentSlot.FirstPrimaryWeapon, EquipmentSlot.SecondPrimaryWeapon }
                .Select(ItemIn).FirstOrDefault(item => item != null && item.Id != held?.Id);
        }
    }

    /// <summary>What kinds of firearm they carry, in their hands or not. Empty when it can't be read.</summary>
    public Arm[] Arms
    {
        get
        {
            try
            {
                return new[] { EquipmentSlot.FirstPrimaryWeapon, EquipmentSlot.SecondPrimaryWeapon, EquipmentSlot.Holster }
                    .Select(slot => ItemIn(slot)?.TryCast<Weapon>()).OfType<Weapon>().Select(gun => Loadout.ArmOf(gun.WeapClass)).ToArray();
            }
            catch (Exception e)
            {
                Plugin.Logger.LogWarning($"Can't read the weapons of {who.Profile.Info.Nickname}: {e.Message}");
                return [];
            }
        }
    }

    /// <summary>How much the strongest sight on the weapon in their hands magnifies; 1 without one, or when it can't be read.</summary>
    public float Zoom
    {
        get
        {
            var zoom = 1f;
            try
            {
                foreach (var part in Gun is { } gun ? Parts(gun) : [])
                {
                    for (var i = 0; i < part.Components.Count; i++)
                    {
                        zoom = Math.Max(zoom, part.Components[i].TryCast<SightComponent>()?.GetMaxOpticZoom() ?? 1f);
                    }
                }
            }
            catch (Exception e)
            {
                Plugin.Logger.LogWarning($"Can't read the sight of {who.Profile.Info.Nickname}: {e.Message}");
            }

            return zoom;
        }
    }

    /// <summary>Whether they still have it, wherever they put it. Looked for at most twice a second.</summary>
    public bool Carries(string id)
    {
        if (_searched.Id != id || Time.time >= _searched.Until)
        {
            _searched = (id, Time.time + 0.5f, false);
            try
            {
                _searched.Found = All(who.InventoryController.Inventory.Equipment).Any(item => item.Id == id);
            }
            catch (Exception e)
            {
                // Nobody gets shot because of an inventory that can't be read
                Plugin.Logger.LogWarning($"Can't search what {who.Profile.Info.Nickname} carries: {e}");
            }
        }

        return _searched.Found;
    }

    public static string NameOf(Item item) => LocalizationExtensions.LocalizedShortName(item);

    private Item? ItemIn(EquipmentSlot slot) => who.InventoryController.Inventory.Equipment.GetSlot(slot)?.ContainedItem;

    private Loadout Read()
    {
        var hands = who.HandsController;
        var gun = Gun;
        var rounds = 0;
        var magazines = 0;
        if (gun != null)
        {
            foreach (var magazine in MagazinesFor(gun))
            {
                magazines++;
                rounds += magazine.Count;
            }

            rounds += AtHand.Select(ItemIn).OfType<Item>().SelectMany(All).Select(item => item.TryCast<Ammo>())
                .Where(ammo => ammo != null && ammo.Caliber == gun.AmmoCaliber).Sum(ammo => ammo!.StackObjectsCount);
        }

        var (light, heavy) = Bleeding();
        var slung = Slung;
        var backpack = Backpack;
        var rig = ItemIn(EquipmentSlot.TacticalVest);
        return new Loadout
        {
            InHands = gun != null ? Loadout.ArmOf(gun.WeapClass) : hands != null && hands.TryCast<Player.KnifeController>() != null ? Arm.Knife : Arm.None,
            Weapon = gun == null ? null : NameOf(gun),
            Rounds = gun == null ? null : gun.GetCurrentMagazineCount() + gun.ChamberAmmoCount,
            MagazineSize = gun == null ? null : gun.GetMaxMagazineCount(),
            SpareRounds = gun == null ? null : rounds,
            SpareMagazines = gun == null ? null : magazines,
            SlungWeapon = slung == null ? null : NameOf(slung),
            Armor = Math.Max(ClassOf(ItemIn(EquipmentSlot.ArmorVest)), ClassOf(rig)),
            Helmet = ClassOf(ItemIn(EquipmentSlot.Headwear)),
            FaceCovered = ItemIn(EquipmentSlot.FaceCover) != null,
            Backpack = backpack == null ? null : NameOf(backpack),
            Rig = rig == null ? null : NameOf(rig),
            Health = who.HealthController.GetBodyPartHealth(EBodyPart.Common, true).Normalized,
            LightBleeding = light,
            HeavyBleeding = heavy,
        };
    }

    private (bool Light, bool Heavy) Bleeding()
    {
        var (light, heavy) = (false, false);
        foreach (var part in Body)
        {
            var effects = who.HealthController.GetAllActiveEffects(part)?.GetEnumerator();
            var steps = effects?.Cast<Il2CppSystem.Collections.IEnumerator>();
            while (steps != null && steps.MoveNext())
            {
                var effect = steps.Current;
                light |= effect?.TryCast<EFT.HealthSystem.ILightBleeding>() != null;
                heavy |= effect?.TryCast<EFT.HealthSystem.IHeavyBleeding>() != null;
            }
        }

        return (light, heavy);
    }

    /// <summary>The best plate in it, not what is in its pockets.</summary>
    private static int ClassOf(Item? item) => item == null ? 0 : Parts(item).Select(part =>
    {
        var best = 0;
        for (var i = 0; i < part.Components.Count; i++)
        {
            best = Math.Max(best, part.Components[i].TryCast<ArmorComponent>()?.ArmorClass ?? 0);
        }

        return best;
    }).DefaultIfEmpty(0).Max();

    private static IEnumerable<Item> Parts(Item item)
    {
        yield return item;
        if (item.TryCast<CompoundItem>()?.Slots is not { } slots)
        {
            yield break;
        }

        foreach (var slot in slots)
        {
            if (slot?.ContainedItem is { } inside)
            {
                foreach (var part in Parts(inside))
                {
                    yield return part;
                }
            }
        }
    }

    /// <summary>The item, its parts and everything in its pockets.</summary>
    private static IEnumerable<Item> All(Item item)
    {
        foreach (var part in Parts(item))
        {
            yield return part;
            // The rounds inside a magazine count with it
            if (part.TryCast<Magazine>() != null || part.TryCast<CompoundItem>()?.Grids is not { } grids)
            {
                continue;
            }

            foreach (var grid in grids)
            {
                var items = grid.ContainedItems.ItemsList;
                for (var i = 0; i < items.Count; i++)
                {
                    foreach (var inside in items[i] == null ? [] : All(items[i]))
                    {
                        yield return inside;
                    }
                }
            }
        }
    }
}
