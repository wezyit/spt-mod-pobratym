using System.Text.Json;
using Pobratym.Team;
using Xunit;

namespace Pobratym.Client.Tests;

public sealed class StrangersTests
{
    [Fact]
    public void The_choice_reaches_the_plugin_as_the_player_made_it()
    {
        var web = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        var chosen = new Population { Bosses = false, Pmcs = false, Soldiers = false };
        Assert.Equal(chosen, JsonSerializer.Deserialize<Population>(JsonSerializer.Serialize(chosen, web), web));
    }
}
