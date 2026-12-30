using Comfort.Common;
using EFT;
using EFT.Interactive;
using EFT.Interactive.SecretExfiltrations;
using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.InteropTypes;
using Pobratym.Client.Talks;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Pobratym.Client.Map;

/// <param name="Note">What the player has to do or bring.</param>
internal sealed record MapSpot(string Name, MapIcon? Icon, Vector3 Position, bool Open = true, string Note = "");

/// <summary>Reads from the raid what is marked on the map: only what the player may know.</summary>
internal sealed class MapSpots
{
    private readonly GameWorld _world;
    private readonly Player _player;
    private readonly List<(string Zone, Vector3 Middle)> _zones = [];
    private readonly List<(string Name, Vector3 Position)> _traders = [];
    private string _told = "";

    public MapSpots(GameWorld world, Player player)
    {
        (_world, _player) = (world, player);
        foreach (var zone in InScene<BotZone>())
        {
            _zones.Add((zone.NameZone, zone.CenterOfSpawnPoints is var middle && middle != Vector3.zero ? middle : zone.transform.position));
        }

        var language = PanelSettings.Language;
        foreach (var entry in InScene<RaidDialogEntryPoint>())
        {
            AddTrader(PlaceNames.Trader(entry.DialogueOwner.ToString(), language), entry.transform.position);
        }

        foreach (var person in InScene<NPCObject>())
        {
            AddTrader(PlaceNames.Trader(person.NPC.ToString(), language), person.transform.position);
        }
    }

    public IReadOnlyList<MapSpot> Exits { get; private set; } = [];
    public IReadOnlyList<MapSpot> Traders { get; private set; } = [];
    public IReadOnlyList<MapSpot> Areas { get; private set; } = [];
    public IReadOnlyList<Place> Places { get; private set; } = [];

    /// <summary>Everything that the drawing has to include.</summary>
    public IEnumerable<Vector3> Corners()
    {
        yield return _player.Position;
        // Those of both sides, so that the drawing is the same in every raid and can be kept
        foreach (var point in Each(_world.ExfiltrationController?.ExfiltrationPoints).Concat(Each(_world.ExfiltrationController?.ScavExfiltrationPoints)))
        {
            yield return point.transform.position;
        }

        foreach (var transit in Transits())
        {
            yield return transit.transform.position;
        }

        foreach (var (_, middle) in _zones)
        {
            yield return middle;
        }
    }

    public void Refresh()
    {
        var language = PanelSettings.Language;
        Exits = MyExits().Select(Read).Concat(Transits().Where(transit => transit.Enabled || transit.IsActive).Select(Read)).ToArray();
        Traders = _traders.Select(trader => new MapSpot(trader.Name, MapIcon.Trader, trader.Position)).Concat(Btr()).ToArray();
        var areas = PlaceNames.Merge(_zones.Select(zone => (Name: PlaceNames.Zone(zone.Zone, language), zone.Middle)).Where(zone => zone.Name != null)
            .Select(zone => new Place(zone.Name!, PlaceKind.Area, zone.Middle.x, zone.Middle.y, zone.Middle.z, 35f))).ToArray();
        Areas = areas.Select(area => new MapSpot(area.Name, null, new Vector3(area.X, area.Y, area.Z))).ToArray();
        Places =
        [
            .. areas,
            .. Traders.Select(trader => At(trader, PlaceKind.Trader, 15f)),
            // Passages to other maps end the raid too, but nobody who asks for the exit means those
            .. Exits.Where(exit => exit.Icon == MapIcon.Exit).Select(exit => At(exit, PlaceKind.Exit, 15f)),
        ];
        // Not by number: the same number can be of different exits
        var told = $"{_player.Profile.Info.EntryPoint}: {string.Join(", ", Exits.Select(exit => exit.Name))}";
        if (_told != told)
        {
            _told = told;
            Plugin.Logger.LogInfo($"On the map: {Exits.Count} exits ({string.Join(", ", Exits.Select(exit => $"{exit.Name}{(exit.Open ? "" : " (closed)")}"))}); "
                + $"traders: {(Traders.Count == 0 ? "none" : string.Join(", ", Traders.Select(trader => trader.Name)))}; zones: {string.Join(", ", _zones.Select(zone => zone.Zone))}");
            Plugin.Logger.LogInfo($"Exits as the game has them, for a player from \"{_player.Profile.Info.EntryPoint}\": "
                + string.Join(", ", AllExits().Select(point => $"{point.Settings?.Name ?? point.name} {point.Status}{(point.InfiltrationMatch(_player) ? " (theirs)" : "")}")));
        }
    }

    private static Place At(MapSpot spot, PlaceKind kind, float radius) => new(spot.Name, kind, spot.Position.x, spot.Position.y, spot.Position.z, radius, spot.Open);

    private IEnumerable<ExfiltrationPoint> AllExits()
    {
        if (_world.ExfiltrationController is not { } exits)
        {
            yield break;
        }

        var found = new HashSet<IntPtr>();
        foreach (var point in Each(_player.Side == EPlayerSide.Savage ? null : exits.ExfiltrationPoints)
            .Concat(Each(_player.Side == EPlayerSide.Savage ? exits.ScavExfiltrationPoints : null))
            .Concat(Each(exits.SecretExfiltrationPoints)))
        {
            if (point != null && found.Add(point.Pointer))
            {
                yield return point;
            }
        }
    }

    private static IEnumerable<ExfiltrationPoint> Each<T>(Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppReferenceArray<T>? points) where T : ExfiltrationPoint
    {
        for (var i = 0; i < (points?.Length ?? 0); i++)
        {
            yield return points![i];
        }
    }

    /// <summary>Secret ones only once found, the others only when they are for this player: as in the game's own list.</summary>
    private IEnumerable<ExfiltrationPoint> MyExits()
    {
        var all = AllExits().Where(point => point.Status != EExfiltrationStatus.Hidden).ToArray();
        var secret = all.Where(point => point.TryCast<SecretExfiltrationPoint>() != null).ToArray();
        var known = all.Except(secret).ToArray();
        var mine = known.Where(point => point.InfiltrationMatch(_player)).ToArray();
        // For the first seconds of a raid the game doesn't know yet from which side the player came, and says that no exit is theirs:
        // better one too many than an empty map
        return (mine.Length > 0 ? mine : known.Where(point => point.Status != EExfiltrationStatus.NotPresent))
            .Concat(secret.Where(point => point.Status != EExfiltrationStatus.NotPresent));
    }

    private MapSpot Read(ExfiltrationPoint point)
    {
        var key = point.Settings?.Name ?? point.name;
        var open = point.Status is EExfiltrationStatus.RegularMode or EExfiltrationStatus.Countdown;
        var note = "";
        if (!open)
        {
            // The game's own words, such as what to bring
            var tips = point.HasRequirements ? point.GetTips(_player.ProfileId) : null;
            note = tips is { Length: > 0 } ? string.Join(", ", tips.Where(tip => !string.IsNullOrWhiteSpace(tip))) : "";
            note = note.Length > 0 ? note : point.Status == EExfiltrationStatus.NotPresent ? "Non attiva" : "Ha delle condizioni";
        }

        return new MapSpot(PlaceNames.Exit(key, key.Localized()), MapIcon.Exit, point.transform.position, open, note);
    }

    private IEnumerable<TransitPoint> Transits()
    {
        if (_world.TransitController?.pointsById is not { } points)
        {
            yield break;
        }

        foreach (var pair in points)
        {
            if (pair.Value != null)
            {
                yield return pair.Value;
            }
        }
    }

    private static MapSpot Read(TransitPoint point)
    {
        var key = point.parameters?.description ?? point.name;
        return new MapSpot(PlaceNames.Exit(key, key.Localized()), MapIcon.Passage, point.transform.position, point.IsActive, point.IsActive ? "" : "Non ancora attivo");
    }

    /// <summary>The armoured bus is a trader that moves.</summary>
    private IEnumerable<MapSpot> Btr()
    {
        var view = _world.BtrController?.BtrView;
        return view == null ? [] : [new MapSpot("BTR", MapIcon.Trader, view.transform.position)];
    }

    private void AddTrader(string name, Vector3 position)
    {
        // The person and the spot from which one speaks to them are two things
        if (name != "BTR" && !_traders.Any(trader => Vector3.Distance(trader.Position, position) < 15f))
        {
            _traders.Add((name, position));
        }
    }

    internal static IEnumerable<T> InScene<T>() where T : Component => Resources.FindObjectsOfTypeAll(Il2CppType.Of<T>())
        .Select(found => found.TryCast<T>()).OfType<T>()
        // Those that are only models to copy are in no scene
        .Where(found => found.gameObject.scene.IsValid() && found.gameObject.activeInHierarchy);
}
