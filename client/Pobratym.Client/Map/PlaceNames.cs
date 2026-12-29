using System.Globalization;
using System.Text.RegularExpressions;
using Pobratym.Client.Talks;

namespace Pobratym.Client.Map;

/// <summary>
/// Names for the zones that the game's own bots are divided into. The game has a position for each, but names only for its developers;
/// those whose place isn't certain are left out.
/// </summary>
public static class PlaceNames
{
    private static readonly Dictionary<string, (string Italian, string English)> Zones = new()
    {
        // Customs
        ["ZoneBlockPost"] = ("Posto di blocco militare", "Military checkpoint"),
        ["ZoneBrige"] = ("Ponte", "Bridge"),
        ["ZoneCustoms"] = ("Dogana", "Customs offices"),
        ["ZoneDormitory"] = ("Dormitori", "Dorms"),
        ["ZoneFactoryCenter"] = ("Fabbrica", "Factory"),
        ["ZoneFactorySide"] = ("Lato fabbrica", "Factory side"),
        ["ZoneOldAZS"] = ("Vecchio benzinaio", "Old gas station"),
        ["ZoneScavBase"] = ("Base degli scav", "Scav base"),
        ["ZoneTankSquare"] = ("Serbatoi", "Fuel tanks"),
        ["ZoneWade"] = ("Guado", "River crossing"),
        // Customs and Shoreline
        ["ZoneGasStation"] = ("Benzinaio", "Gas station"),
        // Interchange
        ["ZoneBearCamp"] = ("Campo BEAR", "BEAR camp"),
        ["ZoneCenter"] = ("Centro commerciale", "Mall"),
        ["ZoneGoshan"] = ("Goshan", "Goshan"),
        ["ZoneIDEA"] = ("IDEA", "IDEA"),
        ["ZoneIDEAPark"] = ("Parcheggio IDEA", "IDEA parking"),
        ["ZoneOLI"] = ("OLI", "OLI"),
        ["ZoneOLIPark"] = ("Parcheggio OLI", "OLI parking"),
        // Interchange and Shoreline
        ["ZonePowerStation"] = ("Centrale elettrica", "Power station"),
        // Laboratory
        ["BotZoneArmory"] = ("Armeria", "Armory"),
        ["BotZoneBasement"] = ("Seminterrato", "Basement"),
        ["BotZoneGreenOffice"] = ("Uffici verdi", "Green offices"),
        // Lighthouse
        ["Zone_Blockpost"] = ("Posto di blocco", "Checkpoint"),
        ["Zone_Bridge"] = ("Ponte", "Bridge"),
        ["Zone_Chalet"] = ("Chalet", "Chalet"),
        ["Zone_DestroyedHouse"] = ("Casa distrutta", "Destroyed house"),
        ["Zone_Hellicopter"] = ("Elicottero", "Helicopter"),
        ["Zone_Island"] = ("Isola del faro", "Lighthouse island"),
        ["Zone_OldHouse"] = ("Casa vecchia", "Old house"),
        ["Zone_Rocks"] = ("Rocce", "Rocks"),
        ["Zone_TreatmentBeach"] = ("Spiaggia del depuratore", "Water treatment beach"),
        ["Zone_TreatmentContainers"] = ("Container del depuratore", "Water treatment containers"),
        ["Zone_TreatmentRocks"] = ("Rocce del depuratore", "Water treatment rocks"),
        ["Zone_Village"] = ("Villaggio", "Village"),
        // Reserve
        ["ZoneBarrack"] = ("Caserme", "Barracks"),
        ["ZoneBunkerStorage"] = ("Deposito del bunker", "Bunker storage"),
        ["ZoneRailStrorage"] = ("Deposito ferroviario", "Rail depot"),
        ["ZoneSubStorage"] = ("Deposito sotterraneo", "Underground storage"),
        // Shoreline
        ["ZoneBunker"] = ("Bunker", "Bunker"),
        ["ZoneBusStation"] = ("Fermata dell'autobus", "Bus station"),
        ["ZoneGreenHouses"] = ("Serre", "Greenhouses"),
        ["ZoneIsland"] = ("Isola", "Island"),
        ["ZoneMeteoStation"] = ("Stazione meteo", "Weather station"),
        ["ZonePort"] = ("Molo", "Pier"),
        ["ZoneRailWays"] = ("Ferrovia", "Railway"),
        ["ZoneSanatorium1"] = ("Sanatorio", "Health resort"),
        ["ZoneSanatorium2"] = ("Sanatorio", "Health resort"),
        ["ZoneSmuglers"] = ("Contrabbandieri", "Smugglers' camp"),
        ["ZoneStartVillage"] = ("Villaggio", "Village"),
        ["ZoneTunnel"] = ("Tunnel", "Tunnel"),
        // Streets
        ["ZoneCarShowroom"] = ("Concessionaria", "Car dealership"),
        ["ZoneCard1"] = ("Cardinal", "Cardinal"),
        ["ZoneCinema"] = ("Cinema", "Cinema"),
        ["ZoneClimova"] = ("Via Klimov", "Klimov Street"),
        ["ZoneConcordia_1"] = ("Concordia", "Concordia"),
        ["ZoneConcordiaParking"] = ("Parcheggio Concordia", "Concordia parking"),
        ["ZoneConstruction"] = ("Cantiere", "Construction site"),
        ["ZoneFactory"] = ("Fabbrica", "Factory"),
        ["ZoneHotel_1"] = ("Hotel", "Hotel"),
        ["ZoneHotel_2"] = ("Hotel", "Hotel"),
        // Woods
        ["ZoneBigRocks"] = ("Grandi rocce", "Big rocks"),
        ["ZoneBrokenVill"] = ("Villaggio distrutto", "Ruined village"),
        ["ZoneClearVill"] = ("Villaggio", "Village"),
        ["ZoneDepo"] = ("Deposito", "Depot"),
        ["ZoneScavBase2"] = ("Base degli scav", "Scav base"),
        ["ZoneStoneBunker"] = ("Bunker", "Bunker"),
        ["ZoneUsecBase"] = ("Campo USEC", "USEC camp"),
        ["ZoneWoodCutter"] = ("Segheria", "Sawmill"),
        // Icebreaker
        ["BotZoneFront"] = ("Prua", "Bow"),
        ["BotZoneKitchen"] = ("Cucina", "Kitchen"),
        ["BotZoneEngineCenter"] = ("Sala macchine", "Engine room"),
        ["BotZoneStern"] = ("Poppa", "Stern"),
    };

    /// <summary>Null for the zones without a sure name.</summary>
    public static string? Zone(string zone, string language) =>
        Zones.TryGetValue(zone, out var names) ? language == "it" ? names.Italian : names.English : null;

    /// <summary>The name that the game gives, or a readable one when it has none.</summary>
    /// <param name="translated">What the game answers for the key: the key itself when it doesn't know it.</param>
    public static string Exit(string key, string? translated)
    {
        if (!string.IsNullOrWhiteSpace(translated) && translated != key)
        {
            return translated.Trim();
        }

        var bare = Regex.Replace(key, "^(ex|exit|exfil|tr)_|_?(customs|pmc|scav|coop|secret)_", " ", RegexOptions.IgnoreCase).Replace('_', ' ').Trim();
        return bare.Length == 0 ? key : CultureInfo.InvariantCulture.TextInfo.ToTitleCase(bare);
    }

    /// <param name="person">The game's name for whoever owns the conversation.</param>
    public static string Trader(string person, string language) => person switch
    {
        "Lightkeeper" => language == "it" ? "Guardiano del faro" : "Lightkeeper",
        "Btr" => "BTR",
        "Terapevt" => "Therapist",
        "MrKerman" => "Mr. Kerman",
        "Scientist" => language == "it" ? "Scienziato" : "Scientist",
        "Radio" => "Radio",
        "None" or "" => language == "it" ? "Contatto" : "Contact",
        _ => person,
    };

    /// <summary>One entry for each place: several zones can be parts of the same one.</summary>
    public static IEnumerable<Place> Merge(IEnumerable<Place> places) => places
        .GroupBy(place => (place.Name, place.Kind))
        .SelectMany(group =>
        {
            var all = group.ToArray();
            var (x, y, z) = (all.Average(place => place.X), all.Average(place => place.Y), all.Average(place => place.Z));
            var reach = all.Max(place => MathF.Sqrt((place.X - x) * (place.X - x) + (place.Z - z) * (place.Z - z)) + place.Radius);
            // Too far apart: two places that share a name
            return all.Length == 1 || reach > 150f ? all : [all[0] with { X = x, Y = y, Z = z, Radius = reach }];
        });
}
