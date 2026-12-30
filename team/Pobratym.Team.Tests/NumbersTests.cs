using Pobratym.Team;
using Xunit;

namespace Pobratym.Team.Tests;

public class NumbersTests
{
    private static Teammate Mate(string id, int number = 0, bool active = true) => new() { Id = id, Name = id, Number = number, Active = active };

    [Fact]
    public void The_chosen_numbers_come_first_and_nobody_shares_one()
    {
        var squad = new Squad { Teammates = [Mate("a"), Mate("b", 2), Mate("c", 2), Mate("x", 3, active: false), Mate("d", 9)] };
        Assert.Equal([("b", 2), ("a", 3), ("c", 4), ("d", 5)], squad.Numbers.OrderBy(one => one.Value).Select(one => (one.Key, one.Value)));
    }

    [Fact]
    public void Starters_of_an_old_file_get_their_nick_but_an_empty_one_stays()
    {
        var folder = Directory.CreateTempSubdirectory().FullName;
        var file = new SquadFile(folder);
        var squad = Squad.Starter();
        squad.Teammates[0].Nick = null;
        squad.Teammates[1].Nick = "";
        file.Save(squad);
        Assert.Equal(["Wolf", "", "Berry"], file.Load().Teammates.Select(mate => mate.Nick));
        Assert.Equal([2, 3, 4], file.Load().Teammates.Select(mate => file.Load().Numbers[mate.Id]));
        Directory.Delete(folder, true);
    }
}
