using Pobratym.Team;
using Xunit;

namespace Pobratym.Team.Tests;

public sealed class DifficultyTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("pobratym").FullName;

    public void Dispose() => Directory.Delete(_folder, true);

    private void Write(string name, string text) => File.WriteAllText(Path.Combine(_folder, name), text);

    private Difficulty Prepared()
    {
        var file = new DifficultyFile(_folder);
        file.Prepare();
        return new DifficultyFile(_folder).Current;
    }

    [Fact]
    public void Whoever_installs_it_now_starts_on_normal()
    {
        Assert.Equal(Level.Normal, Prepared().Level);
        // The settings written later don't change that
        Write("config.json", """{ "Aggressiveness": 30 }""");
        Assert.Equal(Level.Normal, Prepared().Level);
    }

    [Fact]
    public void Whoever_already_had_it_keeps_what_they_had()
    {
        Write("config.json", """{ "Aggressiveness": 65, }""");
        Write("team.json", """{ "onlyOwned": true, "toughness": 150 }""");
        var difficulty = Prepared();
        Assert.Equal(Level.Custom, difficulty.Level);
        Assert.Equal(new Rules { PlayerOwned = true, MatesOwned = true, Toughness = 150, Aggressiveness = 65 }, difficulty.Rules);
    }

    [Theory]
    [InlineData("""{ "Provider": "Claude" }""", null)]
    [InlineData("[]", "{")]
    public void Without_readable_settings_they_get_what_the_mod_did_before(string config, string? team)
    {
        Write("config.json", config);
        if (team is not null)
        {
            Write("team.json", team);
        }

        Assert.Equal(new Difficulty(), Prepared());
        Assert.False(new Rules().Countdown);
        Assert.True(new Rules().MateNames);
        Assert.True(Rules.Of(Level.Easy).MateNames);
        Assert.False(Rules.Of(Level.Normal).MateNames);
        Assert.Equal((30, 100, 4, 500, false, true), (new Rules().Aggressiveness, new Rules().Toughness, new Rules().MostMates, new Rules().Medicine, new Rules().PlayerOwned, new Rules().SharpAim));
    }

    [Fact]
    public void Each_level_is_at_least_as_hard_as_the_one_before()
    {
        var levels = new[] { Level.Easy, Level.Normal, Level.Hard, Level.Realistic }.Select(Rules.Of).ToArray();
        foreach (var (easier, harder) in levels.Zip(levels.Skip(1)))
        {
            Assert.True(harder.Aggressiveness > easier.Aggressiveness && harder.MostMates <= easier.MostMates && harder.Toughness <= easier.Toughness
                && harder.Medicine <= easier.Medicine && harder.Map >= easier.Map && harder.Prices >= easier.Prices && harder.PlayerPrices >= easier.PlayerPrices);
            Assert.False((easier.PlayerOwned && !harder.PlayerOwned) || (easier.MatesOwned && !harder.MatesOwned) || (easier.LootVanishes && !harder.LootVanishes)
                || harder.Countdown || harder.MateNames || (!easier.ScavFree && harder.ScavFree) || (!easier.SharpAim && harder.SharpAim));
        }
    }

    [Fact]
    public void Changing_one_rule_leaves_the_level_and_keeps_the_others()
    {
        var hard = new Difficulty { Level = Level.Hard };
        Assert.Same(hard, hard.With(rules => rules with { Aggressiveness = 55 }));
        var mine = hard.With(rules => rules with { Aggressiveness = 10 });
        Assert.Equal(Level.Custom, mine.Level);
        Assert.Equal(Rules.Of(Level.Hard) with { Aggressiveness = 10 }, mine.Rules);
    }

    [Fact]
    public void The_maps_are_open_at_every_level_until_the_player_says_otherwise()
    {
        // As written by the version before there was a choice
        Write(DifficultyFile.Name, """{ "level": "Hard", "custom": { "aggressiveness": 40 } }""");
        var file = new DifficultyFile(_folder);
        Assert.Equal(MapAccess.Open, file.Current.Maps);

        file.Save(file.Current with { Maps = MapAccess.AsInGame });
        Assert.Equal((Level.Hard, MapAccess.AsInGame), (file.Current.Level, file.Current.Maps));
        Assert.Equal(MapAccess.AsInGame, file.Current.With(rules => rules with { Aggressiveness = 10 }).Maps);
        Assert.Equal(MapAccess.AsInGame, (file.Current with { Level = Level.Easy }).Maps);
    }

    [Fact]
    public void The_file_reads_well_and_survives_wrong_values()
    {
        var file = new DifficultyFile(_folder);
        file.Save(new() { Level = Level.Hard, Custom = new() { Map = MapRule.None } });
        Assert.Contains("\"level\": \"Hard\"", File.ReadAllText(file.Path));
        Assert.Equal(MapRule.None, file.Current.Custom.Map);
        Assert.Equal(MapRule.NoPositions, file.Current.Rules.Map);

        Write(DifficultyFile.Name, """{ "level": "Custom", "custom": { "mostMates": 9, "medicine": -5, "aggressiveness": 400 } }""");
        var rules = new DifficultyFile(_folder).Current.Rules;
        Assert.Equal((4, 0, 100), (rules.MostMates, rules.Medicine, rules.Aggressiveness));
    }

    [Fact]
    public void While_the_file_is_broken_the_last_level_counts()
    {
        var file = new DifficultyFile(_folder);
        file.Save(new() { Level = Level.Realistic });
        Assert.Equal(Level.Realistic, file.Current.Level);
        Write(DifficultyFile.Name, "{ \"level\": ");
        File.SetLastWriteTimeUtc(file.Path, DateTime.UtcNow.AddMinutes(1));
        Assert.Equal(Level.Realistic, file.Current.Level);
    }

    [Fact]
    public void Only_as_many_enter_as_the_level_allows()
    {
        var squad = Squad.Starter();
        squad.Most = 2;
        Assert.Equal(["Vuk", "Sokil"], squad.Active.Select(mate => mate.Name));
        Assert.Equal(2, squad.Numbers.Count);
        Assert.Equal(2, squad.ActiveScavs.Count());
    }

    [Fact]
    public void What_was_put_inside_a_borrowed_thing_is_not_lost()
    {
        (string Id, string? Parent)[] items = [("body", null), ("backpack", "body"), ("theirs", "backpack"), ("mine", "backpack"), ("magazine", "mine"), ("rifle", "body"), ("scope", "rifle")];
        var (kept, orphans) = Reclaim.From(items, item => item.Id, item => item.Parent, new HashSet<string> { "backpack", "theirs", "scope" });
        Assert.Equal(["body", "rifle"], kept.Select(item => item.Id));
        Assert.Equal(["mine", "magazine"], orphans.Select(item => item.Id));
    }
}
