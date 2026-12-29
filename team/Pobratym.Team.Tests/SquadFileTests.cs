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
        Assert.Equal(3, file.Load().Active.Count());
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

    [Theory]
    [InlineData(false, 3)]
    // Whoever has chosen to go with one keeps it that way
    [InlineData(true, 1)]
    public void A_file_with_only_the_first_starter_awake_gets_the_others_once(bool joined, int active)
    {
        var file = new SquadFile(_folder);
        var squad = Squad.Starter();
        squad.StartersJoined = joined;
        squad.Teammates[1].Active = squad.Teammates[2].Active = false;
        file.Save(squad);
        Assert.Equal(active, file.Load().Active.Count());

        var changed = file.Load();
        changed.Teammates[1].Active = changed.Teammates[2].Active = false;
        file.Save(changed);
        Assert.Single(file.Load().Active);
    }

    [Fact]
    public void Tactics_are_kept_within_reason_and_follow_the_job_when_left_empty()
    {
        File.WriteAllText(Path.Combine(_folder, SquadFile.Name), """
            { "version": 1, "teammates": [
              { "name": "Uno", "style": "Marksman", "temper": "Aggressive" },
              { "name": "Due", "tactics": { "distance": 900, "chase": 1, "fire": "WhenAttacked", "initiative": "High" } },
              { "name": "Tre", "tactics": null } ] }
            """);
        var mates = new SquadFile(_folder).Load().Teammates;
        Assert.Equal((14, 60), (mates[0].Tactics.DistanceOf(mates[0]), mates[0].Tactics.ChaseOf(mates[0])));
        Assert.Equal((40, 80), (mates[1].Tactics.DistanceOf(mates[1]), mates[1].Tactics.ChaseOf(mates[1])));
        Assert.Equal((FireMode.WhenAttacked, Initiative.High), (mates[1].Tactics.Fire, mates[1].Tactics.Initiative));
        Assert.Equal((FireMode.Free, Initiative.Low), (mates[2].Tactics.Fire, mates[2].Tactics.Initiative));
    }

    [Fact]
    public void A_saved_profile_is_put_on_as_a_copy()
    {
        var file = new SquadFile(_folder);
        var squad = Squad.Starter();
        var vuk = squad.Teammates[0];
        vuk.Loadout.Slots[GearSlot.ArmorVest] = new Gear("5c0e51be86f774598e797894") { Plates = new() { ["Front_plate"] = "x" } };
        vuk.Loadout.Contents = [new Content("544fb25a4bdc2dfb738b4567", "Pockets", "pocket1", 0, 0)];
        squad.Profiles.Add(GearProfile.Of("Notte", vuk.Loadout, new Outfit { Upper = "u" }));
        file.Save(squad);

        squad = file.Load();
        var profile = Assert.Single(squad.Profiles);
        var sokil = squad.Teammates[1];
        profile.PutOn(sokil);
        Assert.Equal((profile.Id, "u", 1), (sokil.Profile, sokil.Outfit.Upper, sokil.Loadout.Contents.Count));
        sokil.Loadout.Contents.Clear();
        sokil.Loadout.Slots[GearSlot.ArmorVest].Plates!["Front_plate"] = "";
        sokil.Outfit.Upper = null;
        Assert.Equal(("x", "u", 1), (profile.Loadout.Slots[GearSlot.ArmorVest].Plates!["Front_plate"], profile.Outfit!.Upper, profile.Loadout.Contents.Count));
        profile.PutOn(squad.Player);
        Assert.Equal(profile.Id, squad.Player.Profile);
        Assert.NotEqual(profile.Id, profile.Copy("Notte 2").Id);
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

    [Theory]
    [InlineData("""{ "teammates": [] }""", 4)]
    [InlineData("""{ "teammates": [], "scavs": null }""", 4)]
    [InlineData("""{ "teammates": [], "scavs": [] }""", 0)]
    public void An_old_squad_gets_the_scavs_but_who_removed_them_does_not(string file, int scavs)
    {
        File.WriteAllText(Path.Combine(_folder, SquadFile.Name), file);
        var squad = new SquadFile(_folder).Load();
        Assert.Equal(scavs, squad.ActiveScavs.Count());
        Assert.Empty(squad.Active);
    }

    [Fact]
    public void The_scavs_can_be_changed_like_the_others()
    {
        var file = new SquadFile(_folder);
        var squad = file.Load();
        squad.Scavs[3].Name = "Lev";
        squad.Scavs.RemoveAt(0);
        file.Save(squad);
        var saved = file.Load();
        Assert.Equal(3, saved.Scavs.Count);
        Assert.Equal("Lev", Assert.Single(saved.Scavs, mate => mate.Medic).Name);
        Assert.Equal(7, squad.Teammates.Concat(Squad.Starter().Scavs).Select(mate => mate.Id).Distinct().Count());
    }

    [Fact]
    public void The_ai_reads_the_story_but_never_an_endless_one()
    {
        Assert.All(Squad.Starter().Teammates.Concat(Squad.Starter().Scavs), mate =>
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
