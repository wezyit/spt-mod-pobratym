using System.Text.Json;
using Pobratym.Team;
using Xunit;

namespace Pobratym.Team.Tests;

public sealed class PopulationTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("pobratym").FullName;

    public void Dispose() => Directory.Delete(_folder, true);

    [Theory]
    [InlineData("bossKilla", Folk.Boss)]
    [InlineData("followerBully", Folk.Boss)]
    [InlineData("sectantPriest", Folk.Boss)]
    [InlineData("tagillaHelperAgro", Folk.Boss)]
    [InlineData("pmcBEAR", Folk.Pmc)]
    [InlineData("pmcUSEC", Folk.Pmc)]
    [InlineData("assault", Folk.Scav)]
    [InlineData("marksman", Folk.Scav)]
    [InlineData("pmcBot", Folk.Soldier)]
    [InlineData("pmcBotBlackDiv", Folk.Soldier)]
    [InlineData("bossBullyBlackDiv", Folk.Soldier)]
    [InlineData("exUsecFree", Folk.Soldier)]
    [InlineData("sentry", Folk.Soldier)]
    [InlineData("assaultTutorial", Folk.Other)]
    [InlineData("infectedAssault", Folk.Other)]
    [InlineData("infectedTagilla", Folk.Other)]
    [InlineData(null, Folk.Other)]
    public void Everyone_belongs_to_one_group(string? role, Folk folk) => Assert.Equal(folk, Population.FolkOf(role));

    [Fact]
    public void Everyone_is_on_until_the_player_says_otherwise_and_the_level_stays()
    {
        // As written by the version before there was a choice, then by hand
        File.WriteAllText(Path.Combine(_folder, DifficultyFile.Name), """{ "level": "Hard", "maps": "AsInGame" }""");
        var file = new DifficultyFile(_folder);
        Assert.Equal(new Population(), file.Current.Spawns);

        file.Save(file.Current with { Spawns = file.Current.Spawns with { Bosses = false } });
        Assert.Equal((Level.Hard, MapAccess.AsInGame, new Population { Bosses = false }), (file.Current.Level, file.Current.Maps, file.Current.Spawns));
        Assert.False(file.Current.With(rules => rules with { Aggressiveness = 10 }).Spawns.Bosses);

        var half = JsonSerializer.Deserialize<Population>("""{ "Scavs": false }""");
        Assert.Equal(new Population { Scavs = false }, half);
    }

    [Theory]
    [InlineData("factory4_day", false)]
    [InlineData("sandbox_high", false)]
    [InlineData("Sandbox_start", true)]
    [InlineData("terminal", true)]
    [InlineData(null, true)]
    public void Only_the_story_keeps_its_people(string? map, bool alone)
    {
        Assert.Equal(alone, new Population { Pmcs = false }.LeavesAlone(map));
        Assert.True(new Population().LeavesAlone(map));
    }
}
