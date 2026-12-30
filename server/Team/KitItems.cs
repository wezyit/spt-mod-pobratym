using Pobratym.Team;
using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.Models.Eft.Common.Tables;
using SPTarkov.Server.Core.Models.Spt.Tables;
using SPTarkov.Server.Core.Utils;

namespace Pobratym;

/// <summary>Turns the items of a kit into the server's own: brand new, or as worn as the ones of the player they are a copy of.</summary>
[Injectable]
public sealed class KitItems(TemplateTable templates, JsonUtil json)
{
    public ItemLocationOrIndex? PlaceOf(KitItem item) => item switch
    {
        { Place: { } place } => new ItemLocationOrIndex(new ItemLocation { X = place.X, Y = place.Y, R = place.Turned ? ItemRotation.Vertical : ItemRotation.Horizontal }),
        { Index: { } index } => new ItemLocationOrIndex(index),
        _ => null,
    };

    public Item ToItem(KitItem item)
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
            upd.Foldable = new UpdFoldable { Folded = item.Folded };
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
            Location = PlaceOf(item),
            Upd = item.State is { } state ? json.Deserialize<Upd>(state.GetRawText()) : upd,
        };
    }
}
