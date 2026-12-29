using System.Text.Json;
using Pobratym.Client.Talks;
using Pobratym.Client.Team;
using Xunit;

namespace Pobratym.Client.Tests;

public class OrderReaderTests
{
    private static readonly string[] Names = ["Vuk", "Sokil", "Bereza"];

    [Theory]
    [InlineData("Seguimi!", Order.Follow, null)]
    [InlineData("Vuk, vieni qui.", Order.Follow, "Vuk")]
    [InlineData("Resta con me", Order.Follow, null)]
    [InlineData("Non seguirmi, Sokil", Order.Hold, "Sokil")]
    [InlineData("Fermi, aspettate qui", Order.Hold, null)]
    [InlineData("Sokol, vai là", Order.Go, "Sokil")]
    [InlineData("Vai avanti e poi aspetta", Order.Go, null)]
    [InlineData("Vuc fermati", Order.Hold, "Vuk")]
    [InlineData("Cover me!", Order.Follow, null)]
    [InlineData("Bereza, hold position", Order.Hold, "Bereza")]
    [InlineData("Move up", Order.Go, null)]
    [InlineData("Vuoi mangiare qualcosa?", Order.None, null)]
    [InlineData("Come stai, Vuk?", Order.None, "Vuk")]
    [InlineData("Arrenditi, mani in alto!", Order.None, null)]
    [InlineData("", Order.None, null)]
    public void Reads(string text, Order order, string? name) => Assert.Equal(new HeardOrder(order, name), OrderReader.Read(text, Names));
}

public class MateTalkTests
{
    [Fact]
    public void Reads_an_order_and_an_answer() =>
        Assert.Equal(new MateReply(Order.Hold, "Resto qui."), MateReply.Parse("```json\n{\"order\":\"HOLD\",\"say\":\" Resto qui. \"}```"));

    [Fact]
    public void An_unknown_order_is_only_talk() => Assert.Equal(new MateReply(Order.None, "Eh?"), MateReply.Parse("{\"order\":\"dance\",\"say\":\"Eh?\"}"));

    [Theory]
    [InlineData("Va bene, resto qui.")]
    [InlineData("{\"order\": \"hold\"")]
    [InlineData("{\"order\": }")]
    public void Refuses_what_is_not_json(string text) => Assert.Null(MateReply.Parse(text));

    [Fact]
    public void Every_order_has_a_line_in_italian()
    {
        foreach (var order in new[] { Order.Follow, Order.Hold, Order.Go })
        {
            Assert.NotNull(MateLines.For(order, "it"));
        }

        Assert.Null(MateLines.For(Order.Go, "de"));
    }
}

public class MannersTests
{
    [Fact]
    public void Reads_the_team_as_the_server_writes_it()
    {
        const string json = """{"ok":true,"mates":[{"id":"50627261747900000000a001","name":"Vuk","style":"Assault","temper":"Balanced","voice":"im_nicola","language":"it","talkativeness":50}],"error":null}""";
        var team = JsonSerializer.Deserialize<TeamReply>(json, new JsonSerializerOptions(JsonSerializerDefaults.Web));
        Assert.Equal(new MateInfo("50627261747900000000a001", "Vuk", "Assault", "Balanced", "im_nicola", "it", 50), Assert.Single(team!.Mates!));
    }

    [Fact]
    public void Small_steps_of_the_player_dont_make_them_walk()
    {
        var near = Manners.FollowDistance("Assault") + 1.5f;
        Assert.False(Manners.ShouldCatchUp("Assault", near, moving: false));
        Assert.True(Manners.ShouldCatchUp("Assault", near, moving: true));
        Assert.True(Manners.ShouldCatchUp("Assault", 20f, moving: false));
    }

    [Fact]
    public void They_run_when_far_and_sneak_when_the_player_does()
    {
        Assert.True(Manners.PaceFor(40f, playerSprints: false, playerPose: 0f).Sprint);
        Assert.True(Manners.PaceFor(10f, playerSprints: true, playerPose: 1f).Sprint);
        var sneaking = Manners.PaceFor(10f, playerSprints: false, playerPose: 0.2f);
        Assert.False(sneaking.Sprint);
        Assert.True(sneaking.Pose < 0.5f);
    }

    [Fact]
    public void A_careful_one_gives_up_a_chase_sooner()
    {
        Assert.False(Manners.Fights("Careful", sees: false, underFire: false, sinceSeen: 10f, fromPlayer: 20f));
        Assert.True(Manners.Fights("Aggressive", sees: false, underFire: false, sinceSeen: 10f, fromPlayer: 80f));
        Assert.True(Manners.Fights("Careful", sees: true, underFire: false, sinceSeen: 0f, fromPlayer: 200f));
    }
}
