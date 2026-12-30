using Pobratym.Client.Team;
using Xunit;

namespace Pobratym.Client.Tests;

public class FormationsTests
{
    [Theory]
    [InlineData(Formation.Column)]
    [InlineData(Formation.Line)]
    [InlineData(Formation.Wedge)]
    public void Nobody_shares_a_place_or_stands_on_the_player(Formation formation)
    {
        for (var count = 1; count <= 4; count++)
        {
            var places = Enumerable.Range(0, count).Select(rank => Formations.Place(formation, rank, count)).Append((0f, 0f)).ToArray();
            for (var i = 0; i < places.Length; i++)
            {
                for (var j = 0; j < i; j++)
                {
                    Assert.True(MathF.Sqrt(MathF.Pow(places[i].Item1 - places[j].Item1, 2) + MathF.Pow(places[i].Item2 - places[j].Item2, 2)) > 2.5f);
                }
            }
        }
    }

    [Fact]
    public void The_last_of_three_closes_the_wedge_and_watches_behind()
    {
        Assert.Equal((0f, 7f), Formations.Place(Formation.Wedge, 2, 3));
        Assert.Equal(180f, Formations.Watches(Formation.Wedge, 2, 3));
        Assert.Equal(180f, Formations.Watches(Formation.Column, 2, 3));
    }

    [Fact]
    public void In_the_open_the_guards_share_the_whole_circle()
    {
        var sides = Guarding.Sides(Enumerable.Repeat(18f, 24).ToArray(), 3);
        Assert.Equal(3, sides.Distinct().Count());
        foreach (var one in sides)
        {
            Assert.All(sides.Where(other => other != one), other => Assert.True(Math.Min(Math.Abs(one - other), 24 - Math.Abs(one - other)) >= 6));
        }
    }

    [Fact]
    public void In_a_room_the_door_comes_first()
    {
        var room = Enumerable.Repeat(3f, 24).ToArray();
        room[7] = 18f;
        Assert.Equal(7, Guarding.Sides(room, 3)[0]);
        room[19] = 12f;
        Assert.Equal([7, 19], Guarding.Sides(room, 2));
    }
}
