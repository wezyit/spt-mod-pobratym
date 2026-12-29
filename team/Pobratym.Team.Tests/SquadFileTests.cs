using System.Text.Json;
using Pobratym.Team;
using Xunit;

namespace Pobratym.Team.Tests;

public sealed class SquadFileTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("pobratym").FullName;

    public void Dispose() => Directory.Delete(_folder, true);

    [Fact]
    public void Without_a_file_the_starter_squad_always_has_the_same_ids()
    {
        var file = new SquadFile(_folder);
        Assert.Equal(file.Load().Teammates.Select(mate => mate.Id), file.Load().Teammates.Select(mate => mate.Id));
        Assert.Single(file.Load().Active);
        Assert.All(file.Load().Teammates, mate => Assert.True(GameId.IsValid(mate.Id)));
    }

    [Fact]
    public void What_is_saved_comes_back_and_reads_well()
    {
        var file = new SquadFile(_folder);
        var squad = Squad.Starter();
        squad.Teammates[1].Name = "Più Veloce";
        squad.Teammates[1].Active = true;
        squad.Teammates[1].Loadout.Slots[GearSlot.Holster] = new Gear("5a7ae0c351dfba0017554310", SpareMagazines: 1);
        file.Save(squad);

        var text = File.ReadAllText(file.Path);
        Assert.Contains("Più Veloce", text);
        Assert.Contains("\"FirstPrimaryWeapon\"", text);
        Assert.Equal(JsonSerializer.Serialize(squad), JsonSerializer.Serialize(file.Load()));
        Assert.Single(Directory.GetFiles(_folder));
    }

    [Fact]
    public void A_file_written_by_hand_is_mended()
    {
        File.WriteAllText(Path.Combine(_folder, SquadFile.Name), """{ "version": 1, "teammates": [ { "id": "x", "name": "Solo", "active": true, "loadout": null, } ] }""");
        var mate = Assert.Single(new SquadFile(_folder).Load().Teammates);
        Assert.True(GameId.IsValid(mate.Id));
        Assert.Empty(mate.Loadout.Slots);
        Assert.Equal(MateTemper.Balanced, mate.Temper);
    }

    [Fact]
    public void A_file_without_the_players_equipment_is_fine()
    {
        File.WriteAllText(Path.Combine(_folder, SquadFile.Name), """{ "teammates": [], "player": { "order": { "id": "a", "profile": "b" } } }""");
        var player = new SquadFile(_folder).Load().Player;
        Assert.Equal(new DeliveryOrder("a", "b"), player.Order);
        Assert.Empty(player.Loadout.Slots);
    }

    [Fact]
    public void An_old_squad_gets_the_personal_files_and_a_photo_stays_in_its_folder()
    {
        File.WriteAllText(Path.Combine(_folder, SquadFile.Name), """
            { "teammates": [
              { "id": "50627261747900000000a001", "name": "Vuk", "dossier": null },
              { "id": "50627261747900000000a009", "name": "Nuovo", "dossier": { "family": null, "offences": null, "photo": "..\\..\\segreto.png" } }
            ] }
            """);
        var mates = new SquadFile(_folder).Load().Teammates;
        Assert.NotEmpty(mates[0].Dossier.Offences);
        Assert.Equal("", mates[1].Dossier.Family);
        Assert.Empty(mates[1].Dossier.Offences);
        Assert.Equal("segreto.png", mates[1].Dossier.Photo);
        Assert.Equal("", mates[1].Dossier.ForTheAi());
    }

    [Fact]
    public void The_ai_reads_the_story_but_never_an_endless_one()
    {
        Assert.All(Squad.Starter().Teammates, mate =>
        {
            var text = mate.Dossier.ForTheAi();
            Assert.StartsWith("Character: ", text);
            Assert.Contains("Criminal record: ", text);
            Assert.DoesNotContain("…", text);
        });
        Assert.InRange(new Dossier { Notes = new string('a', 9000) }.ForTheAi().Length, 2000, 2600);
    }

    [Fact]
    public void Deliveries_are_remembered_in_order()
    {
        var log = new DeliveryLog(_folder);
        Assert.Empty(log.Load());
        log.Add(new Delivery("a", true, "Fatto.", DateTimeOffset.Now));
        log.Add(new Delivery("b", false, "Perché no.", DateTimeOffset.Now));
        Assert.Equal(["a", "b"], log.Load().Select(delivery => delivery.Id));
    }

    [Fact]
    public void Lists_only_profiles_with_a_character()
    {
        var profiles = Directory.CreateDirectory(Path.Combine(_folder, "user", "profiles")).FullName;
        File.WriteAllText(Path.Combine(profiles, "one.json"), """{ "characters": { "pmc": { "Info": { "Nickname": "Prova", "Side": "Bear", "Level": 3 } } } }""");
        File.WriteAllText(Path.Combine(profiles, "two.json"), """{ "characters": { "pmc": {} } }""");
        Assert.Equal(new PlayerProfile("one", "Prova", "Bear", 3), Assert.Single(PlayerProfile.List(_folder)));
        Assert.Empty(PlayerProfile.List("nowhere"));
    }

    [Fact]
    public void A_newer_file_is_refused()
    {
        File.WriteAllText(Path.Combine(_folder, SquadFile.Name), """{ "version": 2 }""");
        Assert.Throws<JsonException>(() => new SquadFile(_folder).Load());
    }

    [Fact]
    public void No_more_than_four_enter_the_raid() =>
        Assert.Equal(Squad.MaxActive, new Squad { Teammates = [.. Enumerable.Range(0, 7).Select(_ => new Teammate { Active = true })] }.Active.Count());
}
