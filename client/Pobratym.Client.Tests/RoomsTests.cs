using System.Numerics;
using Pobratym.Client.Talks;
using Pobratym.Client.Team;
using Xunit;

namespace Pobratym.Client.Tests;

public class RoomsTests
{
    // A door on the wall Z = 0, one metre wide, with the team on the south side
    private static readonly Doorway Door = Doorway.Between(new(-0.5f, 0f, 0f), new(0.5f, 0f, 0f), new(0f, 0f, -3f), Vector3.UnitZ);

    /// <summary>A room from the door to the north, with a block of furniture in it if asked.</summary>
    private static List<Cell> Room(float west, float east, float depth, Func<Vector3, bool>? furniture = null) =>
        Rooms.Flood(Door.At(0f, 1f), Rooms.Reach, (_, to) => to.X < west || to.X > east || to.Z < 0.2f || to.Z > depth || furniture?.Invoke(to) == true ? null : to);

    [Fact]
    public void The_inside_is_the_side_where_the_team_is_not()
    {
        Assert.Equal(1f, Door.Into.Z, 3);
        Assert.Equal(1f, Door.Along.X, 3);
        var fromNorth = Doorway.Between(new(-0.5f, 0f, 0f), new(0.5f, 0f, 0f), new(0f, 0f, 3f), Vector3.UnitZ);
        Assert.Equal(-1f, fromNorth.Into.Z, 3);
        Assert.Equal(-1f, fromNorth.Along.X, 3);
        // On the threshold what counts is where the player looks
        Assert.Equal(-1f, Doorway.Between(new(-0.5f, 0f, 0f), new(0.5f, 0f, 0f), new(0f, 0f, 0.1f), -Vector3.UnitZ).Into.Z, 3);
    }

    [Fact]
    public void Nobody_waits_in_front_of_the_door()
    {
        var spots = Rooms.Stack(4, 0.5f, 5f, 5f);
        Assert.All(spots, spot => Assert.True(Math.Abs(spot.Along) > 1f && spot.Into < 0f));
        Assert.True(spots[0].Along * spots[1].Along < 0f);
        Assert.Equal(4, spots.Distinct().Count());
        // A wall right beside it: all on the other side
        Assert.All(Rooms.Stack(3, 0.5f, 0.3f, 5f), spot => Assert.True(spot.Along < 0f));
    }

    [Fact]
    public void They_go_to_opposite_sides_near_the_wall_of_the_door()
    {
        var places = Rooms.Places(Door, Room(-4f, 4f, 6f), 2, _ => true);
        Assert.Equal(2, places.Count);
        Assert.True(Door.Side(places[0]) * Door.Side(places[1]) < 0f);
        Assert.All(places, place => Assert.True(Math.Abs(Door.Side(place)) >= 2f && Door.Depth(place) <= 4f));
    }

    [Fact]
    public void With_a_wall_beside_the_door_one_goes_deeper_and_they_do_not_overlap()
    {
        var places = Rooms.Places(Door, Room(-0.6f, 6f, 6f), 2, _ => true);
        Assert.True(Door.Side(places[0]) >= 2f);
        Assert.True(Door.Side(places[1]) < 1f && Door.Depth(places[1]) >= 2f);
        Assert.True(Vector3.Distance(places[0], places[1]) > 1.5f);
    }

    [Fact]
    public void The_room_ends_at_its_other_doors()
    {
        Vector3 one = new(3f, 0f, 3.4f), other = new(3f, 0f, 4.6f);
        Assert.True(Rooms.Crosses(new(2.5f, 0f, 4f), new(3.5f, 0f, 4f), one, other));
        Assert.False(Rooms.Crosses(new(2.5f, 0f, 6f), new(3.5f, 0f, 6f), one, other));
        Assert.False(Rooms.Crosses(new(1f, 0f, 4f), new(2f, 0f, 4f), one, other));
    }

    [Fact]
    public void Behind_the_furniture_there_is_ground_to_look_at()
    {
        var cells = Room(-3f, 3f, 6f, to => to.Z is > 2.5f and < 3.5f && to.X > -2.5f);
        Assert.Contains(cells, cell => cell.Place.X > 2f && cell.Place.Z > 4f);
        Assert.DoesNotContain(cells, cell => cell.Place.Z is > 2.5f and < 3.5f && cell.Place.X > -2.5f);
    }

    [Fact]
    public void Clear_is_said_only_when_everything_has_been_looked_at()
    {
        var sweep = new Sweep([new(-3f, 1f, 3f), new(3f, 1f, 3f), new(3f, 1f, -6f)]);
        Vector3 eyes = new(0f, 1.6f, 0f);
        sweep.Look(eyes, Vector3.UnitZ, place => place.X > 0f);
        Assert.Equal(2, sweep.Left);
        // On their own side first, even if it is further
        Assert.Equal(new Vector3(3f, 1f, -6f), sweep.Next(eyes, place => place.X > 0f));
        sweep.Look(eyes, Vector3.UnitZ, _ => true);
        // Behind their back
        Assert.False(sweep.IsDone);
        sweep.Look(eyes, -Vector3.UnitZ, _ => true);
        Assert.True(sweep.IsDone);
        Assert.Null(sweep.Next(eyes, _ => true));
        sweep.Restart();
        Assert.Equal(3, sweep.Left);
    }

    [Fact]
    public void The_dangerous_place_is_the_one_seen_from_furthest()
    {
        Assert.Equal(3, Rooms.Danger([(15f, 15f), (1f, 1f), (1f, 6f), (14f, 1f), (1f, 1f), (15f, 1f)]));
        Assert.Equal(-1, Rooms.Danger([(15f, 1f), (1f, 1f), (2f, 1f), (1f, 15f)]));
    }

    [Fact]
    public void Stairs_end_on_the_next_floor_and_not_on_a_step()
    {
        // Flat for four metres, then half a metre up at every metre for six, then flat again
        static float Height(float z) => Math.Clamp((z - 4f) * 0.5f, 0f, 3f);
        var cells = Rooms.Flood(Vector3.Zero, 18f, (_, to) => Math.Abs(to.X) > 1.2f || to.Z < 0f || to.Z > 14f ? null : to with { Y = Height(to.Z) }, 700);
        var end = Rooms.EndOfStairs(cells, 0f, true);
        Assert.True(end >= 0);
        Assert.Equal(3f, cells[end].Place.Y, 2);
        Assert.Equal(-1, Rooms.EndOfStairs(cells, 0f, false));
        Assert.Equal(-1, Rooms.EndOfStairs(Room(-4f, 4f, 6f), 0f, true));
    }

    [Fact]
    public void A_way_is_measured_by_the_metre()
    {
        var way = Rooms.Along([Vector3.Zero, new(2.5f, 0f, 0f), new(2.5f, 0f, 2f)], 1f);
        Assert.Equal([new(0f, 0f, 0f), new(1f, 0f, 0f), new(2f, 0f, 0f), new(2.5f, 0f, 0.5f), new(2.5f, 0f, 1.5f), new(2.5f, 0f, 2f)], way);
    }

    [Theory]
    [InlineData("Ripulite la stanza!", Order.Clear)]
    [InlineData("Pulite quella stanza", Order.Clear)]
    [InlineData("Controllate la stanza", Order.Clear)]
    [InlineData("Ragazzi, alla porta", Order.Stack)]
    [InlineData("Andate alla porta", Order.Stack)]
    [InlineData("Entrate!", Order.Enter)]
    [InlineData("Non entrate", Order.Hold)]
    [InlineData("Entrate in copertura", Order.Cover)]
    [InlineData("Entrate in formazione", Order.FormUp)]
    [InlineData("Vuk, copri dietro", Order.Rear)]
    [InlineData("Attraversate uno alla volta", Order.Cross)]
    [InlineData("Coprite le scale", Order.Stairs)]
    [InlineData("Ripulite le scale", Order.Stairs)]
    [InlineData("Clear the room", Order.Clear)]
    [InlineData("Stack up", Order.Stack)]
    // What was there before stays as it was
    [InlineData("Copritemi", Order.Guard)]
    [InlineData("Copri a destra", Order.Right)]
    [InlineData("Controlla là", Order.Go)]
    [InlineData("Non sparate, entrate", Order.HoldFire)]
    public void The_new_orders_are_understood(string said, Order order) => Assert.Equal(order, OrderReader.Read(said, ["Vuk"]).Order);

    [Fact]
    public void There_is_something_to_say_for_each_report()
    {
        foreach (var call in Enum.GetValues<RoomCall>())
        {
            Assert.NotNull(MateLines.For(call, "it"));
            Assert.NotNull(MateLines.For(call, "en"));
        }
    }
}
