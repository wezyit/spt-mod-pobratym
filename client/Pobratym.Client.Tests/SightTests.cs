using Pobratym.Client.Team;
using Xunit;

namespace Pobratym.Client.Tests;

public class SightTests
{
    [Theory]
    [InlineData(20f, 3f, true)]
    [InlineData(20f, 30f, false)]
    [InlineData(5f, 60f, true)]
    [InlineData(1f, 90f, false)]
    [InlineData(60f, 2f, false)]
    public void A_name_shows_only_for_who_the_player_looks_at(float angle, float distance, bool shows) =>
        Assert.Equal(shows, Sight.LooksAt(angle, distance, 80f));
}
