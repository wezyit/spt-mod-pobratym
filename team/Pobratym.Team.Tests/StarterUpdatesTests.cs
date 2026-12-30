using System.Text.Json;
using Pobratym.Team;
using Xunit;

namespace Pobratym.Team.Tests;

public sealed class StarterUpdatesTests : IDisposable
{
    private const string Before = """
        { "version": 1, "startersJoined": true, "teammates": [
          { "id": "50627261747900000000a001", "name": "Vuk", "outfit": { "head": "mio" } },
          { "id": "50627261747900000000a003", "name": "Bereza", "nick": "Bea", "voice": "if_sara", "outfit": {},
            "dossier": { "fullName": "Iryna Bondar", "build": "1,70 m, 63 kg", "marks": "Una cicatrice.",
              "family": "Nubile. Il fratello minore, Danylo, lavorava per una ditta di Tarkov: nessuna notizia da quando la città è stata chiusa.",
              "service": [ { "when": "2014-2018", "what": "Paramedica sulle ambulanze di Poltava." }, { "when": "2018-2021", "what": "Soccorritrice militare." },
                { "when": "2021-oggi", "what": "Contractor USEC. Ha chiesto lei di essere mandata a Tarkov." } ],
              "character": "Pratica e diretta, tiene insieme la squadra. Rimprovera chi rischia per niente e cura anche chi ha appena insultato. Chiede del fratello a chiunque sembri conoscere la città." },
            "loadout": { "slots": { "FirstPrimaryWeapon": { "item": "661cec09b2c6356b4d0c7a36" } } } },
          { "id": "50627261747900000000c001", "name": "Aggiunto" } ] }
        """;

    private readonly string _folder = Directory.CreateTempSubdirectory("pobratym").FullName;

    public void Dispose() => Directory.Delete(_folder, true);

    private Squad Load(string text)
    {
        File.WriteAllText(Path.Combine(_folder, SquadFile.Name), text);
        return new SquadFile(_folder).Load();
    }

    [Fact]
    public void A_saved_Bereza_becomes_the_new_one_and_keeps_the_gear()
    {
        var saved = Load(Before).Teammates[1];
        var starter = Squad.Starter().Teammates[2];
        Assert.Equal((starter.Voice, starter.Nick, "Ihor Bondar"), (saved.Voice, saved.Nick, saved.Dossier.FullName));
        Assert.Equal((starter.Dossier.Build, starter.Dossier.Family, starter.Dossier.Character), (saved.Dossier.Build, saved.Dossier.Family, saved.Dossier.Character));
        Assert.Equal(starter.Dossier.Service, saved.Dossier.Service);
        Assert.Equal("Una cicatrice.", saved.Dossier.Marks);
        Assert.Equal("661cec09b2c6356b4d0c7a36", saved.Loadout.Slots[GearSlot.FirstPrimaryWeapon].Item);
    }

    [Fact]
    public void What_the_player_wrote_stays()
    {
        var mate = Load(Before.Replace("if_sara", "uk_f1").Replace("Iryna Bondar", "Olena").Replace("Bea\"", "Betty\"").Replace("Soccorritrice militare.", "Chirurga.")).Teammates[1];
        Assert.Equal(("uk_f1", "Olena", "Betty", "Chirurga."), (mate.Voice, mate.Dossier.FullName, mate.Nick, mate.Dossier.Service[1].What));
    }

    [Fact]
    public void Faces_are_given_once_and_only_where_there_was_none()
    {
        var squad = Load(Before);
        Assert.Equal("mio", squad.Teammates[0].Outfit.Head);
        Assert.NotNull(squad.Teammates[0].Outfit.Upper);
        Assert.Null(squad.Teammates[2].Outfit.Head);

        // Whoever goes back to a random face keeps it
        squad.Teammates[1].Outfit = new Outfit();
        squad.Teammates[1].Voice = "if_sara";
        var file = new SquadFile(_folder);
        file.Save(squad);
        Assert.Equal((null, "if_sara"), (file.Load().Teammates[1].Outfit.Head, file.Load().Teammates[1].Voice));
    }

    [Fact]
    public void Nobody_in_a_squad_looks_like_another()
    {
        foreach (var mates in new[] { Squad.Starter().Teammates, Squad.Starter().Scavs })
        {
            Assert.Equal(mates.Count, mates.Select(mate => mate.Outfit.Head).Distinct().Count());
            Assert.Equal(mates.Count, mates.Select(mate => mate.Outfit.Upper).Distinct().Count());
        }
    }

    [Fact]
    public void The_game_has_all_their_faces_and_clothes()
    {
        if (Environment.GetEnvironmentVariable("SPT_RUNTIME") is not { } runtime)
        {
            return;
        }

        var catalog = Catalog.Load(runtime);
        var squad = Squad.Starter();
        foreach (var (mate, scav) in squad.Teammates.Select(mate => (mate, false)).Concat(squad.Scavs.Select(mate => (mate, true))))
        {
            var body = catalog.BodyOf(mate.Outfit, Catalog.SideOf(mate, scav));
            Assert.True(body is { Head: not null, Body: not null, Hands: not null, Feet: not null }, mate.Name);
        }
    }
}
