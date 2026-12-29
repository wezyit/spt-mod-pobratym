using Pobratym.Client.Talks;
using Xunit;

namespace Pobratym.Client.Tests;

public class PlacesTests
{
    private static readonly Place Bank = new("Banca", PlaceKind.Building, 100f, 0f, 0f, 20f);
    private static readonly Place Square = new("Piazza", PlaceKind.Area, 100f, 0f, 0f, 80f);

    [Theory]
    [InlineData(0f, 60f, 0)]
    [InlineData(40f, 40f, 1)]
    [InlineData(60f, 0f, 2)]
    [InlineData(0f, -60f, 4)]
    [InlineData(-60f, 1f, 6)]
    [InlineData(-10f, 60f, 0)]
    [InlineData(-40f, 40f, 7)]
    public void The_eight_directions(float x, float z, int direction) => Assert.Equal(direction, Bearing.Between(0f, 0f, x, z, 0f, 1f).Direction);

    [Fact]
    public void North_is_where_the_map_says()
    {
        // On a map turned by a quarter, what lies along X is to the north
        Assert.Equal(0, Bearing.Between(5f, 5f, 65f, 5f, 1f, 0f).Direction);
        Assert.Equal(6, Bearing.Between(5f, 5f, 5f, 65f, 1f, 0f).Direction);
        Assert.Equal(4, Bearing.Between(0f, 0f, 0f, 60f, 0f, -1f).Direction);
    }

    [Theory]
    [InlineData(1f, 5)]
    [InlineData(13f, 15)]
    [InlineData(63f, 60)]
    [InlineData(318f, 300)]
    public void Distances_are_rounded_as_people_do(float metres, int said) => Assert.Equal(said, new Bearing(metres, 0).Rounded);

    [Fact]
    public void The_smallest_place_around_a_point_names_it()
    {
        Assert.Equal(Bank, PlaceFinder.At([Square, Bank], 105f, 0f));
        Assert.Equal(Square, PlaceFinder.At([Square, Bank], 160f, 0f));
        Assert.Null(PlaceFinder.At([Square, Bank], 400f, 0f));
    }

    [Fact]
    public void A_closed_exit_is_no_exit()
    {
        var near = new Place("Garage", PlaceKind.Exit, 10f, 0f, 0f, 3f, Open: false);
        var far = new Place("Emercom", PlaceKind.Exit, 200f, 0f, 0f, 3f);
        Assert.Equal([far], PlaceFinder.Exits([near, Bank, far], 0f, 0f));
    }

    [Theory]
    [InlineData("Dove siete?", Question.You)]
    [InlineData("Vuk, dove sei?", Question.You)]
    [InlineData("Quanto manca all'uscita?", Question.Exit)]
    [InlineData("Dov'è l'estrazione?", Question.Exit)]
    [InlineData("Dove sono i nemici?", Question.Enemies)]
    [InlineData("Where's the exit?", Question.Exit)]
    [InlineData("Come state?", Question.None)]
    public void Reads_questions(string said, Question question)
    {
        Assert.Equal(question, QuestionReader.Read(said));
        Assert.Equal(Order.None, OrderReader.Read(said, ["Vuk"]).Order);
    }

    [Fact]
    public void Says_where_things_are()
    {
        Assert.Equal("Contatto a nord-est, 60 metri, zona Banca!", PlaceLines.Contact(new Bearing(63f, 1), "Banca", "it"));
        Assert.Equal("Contact west, 20 metres!", PlaceLines.Contact(new Bearing(19f, 6), null, "en"));
        Assert.Null(PlaceLines.Contact(new Bearing(19f, 6), null, "de"));
        Assert.Equal("Io sono 15 metri a sud, zona Banca, Sokil qui con te.",
            PlaceLines.Positions([new("Vuk", new Bearing(14f, 4), "Banca"), new("Sokil", new Bearing(4f, 0))], "it"));
        Assert.Equal("Siamo qui con te.", PlaceLines.Positions([new("Vuk", new Bearing(4f, 4)), new("Sokil", new Bearing(4f, 0))], "it"));
        Assert.Equal("La più vicina è Emercom: 300 metri a ovest, in linea d'aria.", PlaceLines.Exit("Emercom", new Bearing(318f, 6), "it"));
    }

    [Fact]
    public void The_ai_gets_the_same_facts()
    {
        var mate = new MateSituation("Vuk", "Assault", "Balanced", "it", 50, 5f, 1f, false, []);
        Assert.DoesNotContain("Where things are", MatePrompt.Build(mate));
        Assert.Contains("Exit \"Emercom\": 300 metres west of the player", MatePrompt.Build(mate with { Around = [PlaceLines.Fact("Exit \"Emercom\"", new Bearing(318f, 6), null)] }));
    }
}
