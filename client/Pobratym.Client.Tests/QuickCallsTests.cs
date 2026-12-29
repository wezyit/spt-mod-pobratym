using Pobratym.Client.Talks;
using Xunit;

namespace Pobratym.Client.Tests;

public class QuickCallsTests
{
    private static readonly string[] Names = ["Vuk", "Sokil", "Bereza"];

    [Theory]
    [InlineData("Contatto.", QuickCall.Contact)]
    [InlineData("Contatto davanti.", QuickCall.ContactThere)]
    [InlineData("Contatto a sinistra.", QuickCall.ContactThere)]
    [InlineData("Vuk, nemici a nord-est, 50 metri!", QuickCall.ContactThere)]
    [InlineData("Contact left!", QuickCall.ContactThere)]
    [InlineData("Granata. Granata.", QuickCall.Grenade)]
    [InlineData("Attenti, granata!", QuickCall.Grenade)]
    [InlineData("Ehi. Ehi.", QuickCall.Hail)]
    [InlineData("Ragazzi, mi sentite?", QuickCall.Hail)]
    // Anything with more in it is for the AI
    [InlineData("Hai una granata?", QuickCall.None)]
    [InlineData("Lancia una granata a sinistra", QuickCall.None)]
    [InlineData("Avete perso il contatto?", QuickCall.None)]
    [InlineData("Nessun contatto", QuickCall.None)]
    [InlineData("Ehi, come stai?", QuickCall.None)]
    [InlineData("A sinistra", QuickCall.None)]
    [InlineData("Vuk", QuickCall.None)]
    [InlineData("", QuickCall.None)]
    public void Reads(string text, QuickCall call) => Assert.Equal(call, QuickCalls.Read(text, Names));

    [Fact]
    public void EveryCallHasEnoughAnswersToReuse()
    {
        foreach (var call in Enum.GetValues<QuickCall>().Where(call => call != QuickCall.None))
        {
            Assert.Equal(3, QuickCalls.Answers(call, "it").Length);
            Assert.Equal(3, QuickCalls.Answers(call, "en").Length);
            Assert.Empty(QuickCalls.Answers(call, "de"));
            Assert.DoesNotContain(QuickCalls.Answers(call, "it").Concat(QuickCalls.Answers(call, "en")), MateLines.ClaimsToBeThere);
        }

        Assert.Empty(QuickCalls.Answers(QuickCall.None, "it"));
    }

    [Fact]
    public void AContactIsOnlyReported()
    {
        Assert.Equal(Order.Contact, QuickCalls.OrderFor(QuickCall.Contact));
        Assert.Equal(Order.Contact, QuickCalls.OrderFor(QuickCall.ContactThere));
        // An order in the same sentence wins: the session looks for a call only without one
        Assert.Equal(Order.HoldFire, OrderReader.Read("Contatto davanti. Non sparate.", Names).Order);
    }

    [Theory]
    [InlineData("Fokko, fokko.")]
    [InlineData("Vi spara no. Fokko, fokko, fokko, fokko.")]
    public void FireAsItIsTranscribed(string text) => Assert.Equal(Order.Fire, OrderReader.Read(text, Names).Order);

    [Fact]
    public void NearContactsAreFewEnoughToRecord()
    {
        var near = new HashSet<string>();
        for (var direction = 0; direction < 8; direction++)
        {
            for (var metres = 1f; metres < 113f; metres++)
            {
                var shout = PlaceLines.Shout(new Bearing(metres, direction), "Banca", "it", "Quattro")!.Value;
                Assert.True(shout.Repeats);
                near.Add(shout.Text);
            }
        }

        Assert.Equal(40, near.Count);
        Assert.Contains("Quattro, contatto a est, 25 metri!", near);
        Assert.Equal(("Contatto a est, 150 metri, zona Banca!", false), PlaceLines.Shout(new Bearing(150f, 2), "Banca", "it"));
        Assert.Null(PlaceLines.Shout(new Bearing(20f, 2), null, "de"));
    }
}
