using Pobratym.Client.Talks;
using Xunit;

namespace Pobratym.Client.Tests;

public class NoFirstShotTests
{
    private readonly NoFirstShot _rule = new();

    [Fact]
    public void Only_who_heard_holds_and_only_for_that_group()
    {
        _rule.Ask(7, ["Vuk"], 100f, float.MaxValue);
        Assert.True(_rule.Binds(7, "Vuk"));
        Assert.False(_rule.Binds(7, "Sokil"));
        Assert.False(_rule.Binds(8, "Vuk"));
    }

    [Fact]
    public void They_fire_and_the_team_may_at_once()
    {
        _rule.Ask(7, ["Vuk"], 100f, float.MaxValue);
        Assert.False(_rule.Attacked(7, 99f));
        Assert.True(_rule.Attacked(7, 100.1f));
        Assert.False(_rule.Binds(7, "Vuk"));
    }

    [Fact]
    public void Who_was_already_firing_has_a_moment_to_hear()
    {
        _rule.Ask(7, ["Vuk"], 100f, 0.5f);
        Assert.False(_rule.Attacked(7, 100.8f));
        Assert.True(_rule.Attacked(7, 101.2f));
    }

    [Fact]
    public void The_player_fires_and_the_team_may_at_once()
    {
        _rule.Ask(7, ["Vuk"], 100f, float.MaxValue);
        Assert.True(_rule.End());
        Assert.False(_rule.Binds(7, "Vuk"));
        Assert.False(_rule.End());
    }

    [Fact]
    public void It_ends_with_the_encounter_not_with_the_raid()
    {
        _rule.Ask(7, ["Vuk"], 100f, float.MaxValue);
        _rule.GoesOn(7, 150f);
        _rule.Forget(150f + NoFirstShot.Encounter - 1f);
        Assert.True(_rule.Binds(7, "Vuk"));
        _rule.Forget(150f + NoFirstShot.Encounter + 1f);
        Assert.False(_rule.Binds(7, "Vuk"));
    }
}
