using Pobratym.Client.Talks;
using Xunit;

namespace Pobratym.Client.Tests;

/// <summary>What went wrong in the raid of 29 December with 0.16.0.</summary>
public class CoherentTalkTests
{
    private static readonly MateSituation Mate = new("Vuk", "Assault", "Balanced", "it", 50, 5f, 1f, false, []);

    [Fact]
    public void ATeammateKnowsWhatWasSaid()
    {
        var prompt = MatePrompt.Build(Mate with { Said = ["The player: andiamo", "You: Ti seguo."] });
        Assert.Contains("The player: andiamo\nYou: Ti seguo.", prompt);
        Assert.DoesNotContain("What was said in the team", MatePrompt.Build(Mate));
    }

    [Fact]
    public void ShootIsNotReadAsDontShoot() => Assert.Contains("\"parate\" is \"sparate\"", MatePrompt.Build(Mate));

    [Fact]
    public void SmallTalkIsNoAgreement() =>
        Assert.Contains("when intent is \"none\"", ScavPrompt.Build("Ivan", "assault", "it", new Situation { Health = 1f }, ["Bende"], true, []));
}
