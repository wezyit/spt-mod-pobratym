using System.Text.Json;
using Pobratym.Team;
using Xunit;

namespace Pobratym.Team.Tests;

public class ToughnessTests
{
    [Fact]
    public void The_measure_is_the_middle_boss_and_nobody_gets_weaker()
    {
        var typical = Toughness.Typical([new Dictionary<string, double> { ["Head"] = 62, ["Chest"] = 145 }, new Dictionary<string, double> { ["Head"] = 70, ["Chest"] = 210 }, new Dictionary<string, double> { ["Head"] = 100, ["Chest"] = 360 }]);
        Assert.Equal(70, typical["Head"]);
        Assert.Equal(210, typical["Chest"]);
        Assert.Equal(210, Toughness.Points(85, 210, 100));
        Assert.Equal(105, Toughness.Points(85, 210, 50));
        Assert.Equal(85, Toughness.Points(85, 210, 10));
        Assert.Equal(85, Toughness.Points(85, 210, 0));
    }

    [Fact]
    public void A_file_from_before_gets_the_health_of_a_boss()
    {
        var folder = Directory.CreateTempSubdirectory().FullName;
        File.WriteAllText(Path.Combine(folder, SquadFile.Name), """{"version":1,"teammates":[]}""");
        Assert.Equal(100, new SquadFile(folder).Load().Toughness);
        File.WriteAllText(Path.Combine(folder, SquadFile.Name), """{"version":1,"teammates":[],"toughness":900}""");
        Assert.Equal(200, new SquadFile(folder).Load().Toughness);
    }
}
