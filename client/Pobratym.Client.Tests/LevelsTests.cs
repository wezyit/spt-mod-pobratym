using Pobratym.Client.Team;
using Xunit;

namespace Pobratym.Client.Tests;

public class LevelsTests
{
    [Theory]
    // Right below, through the floor
    [InlineData(3.2f, 2f, 18f, false, true)]
    // At the top of a straight flight of stairs
    [InlineData(2.4f, 4f, 4.7f, false, true)]
    // Far on the same floor below: the way there is long
    [InlineData(3.2f, 12f, 30f, false, true)]
    [InlineData(-3.2f, 12f, float.PositiveInfinity, false, true)]
    // On a hill
    [InlineData(2.5f, 12f, 12.5f, false, false)]
    // Same floor, a step apart
    [InlineData(0.4f, 3f, 20f, false, false)]
    // On the stairs already: not until they are nearly level
    [InlineData(1.2f, 4f, 4.2f, true, true)]
    [InlineData(0.5f, 4f, 4.2f, true, false)]
    public void Tells_another_floor_from_a_slope(float height, float flat, float way, bool already, bool apart) =>
        Assert.Equal(apart, Levels.IsApart(height, flat, way, already));

    [Fact]
    public void Whoever_is_near_gets_out_with_the_player()
    {
        Leaving[] team = [new("Vuk", 12f, false), new("Sokil", 49f, false), new("Bereza", 72f, false)];
        Assert.Equal(("SIETE USCITI IN TRE", "Indietro: Bereza."), Muster.Tell(team, "it"));
        Assert.Equal(("SIETE USCITI IN DUE", "La squadra è al completo."), Muster.Tell(team[..1], "it"));
        // As in the raid of 30 December, when the sign forgot the dead
        Assert.Equal(("SIETE USCITI IN TRE", "Caduti: Sokil."), Muster.Tell([new("Vuk", 1f, false), new("Sokil", 0f, true), new("Bereza", 3f, false)], "it"));
        Assert.Equal(("SIETE USCITI IN DUE", "Mai arrivati: Sokil."), Muster.Tell([new("Vuk", 1f, false), new("Sokil", 0f, false, true)], "it"));
        Assert.Equal(("NESSUN COMPAGNO È USCITO CON TE", "Caduti: Vuk."), Muster.Tell([new("Vuk", 3f, true)], "it"));
    }
}
