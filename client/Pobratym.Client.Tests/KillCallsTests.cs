using Pobratym.Client.Talks;
using Xunit;

namespace Pobratym.Client.Tests;

public class KillCallsTests
{
    private static readonly string[] Team = ["vuk", "sokil", "bereza"];

    [Fact]
    public void WhoeverFiredSaysIt()
    {
        var calls = new KillCalls();
        calls.Fell("vuk", ["sokil", "vuk"], 10f);
        Assert.Null(calls.Next(true, Team, 10.1f));
        Assert.Equal(new KillCall("vuk", 1, true), calls.Next(true, Team, 10.7f));
        // Once
        Assert.Null(calls.Next(true, Team, 20f));
    }

    [Fact]
    public void SomeoneConfirmsThePlayersKill()
    {
        var calls = new KillCalls();
        calls.Fell(null, ["sokil", "vuk"], 10f);
        Assert.Equal(new KillCall("sokil", 1, false), calls.Next(true, Team, 11f));
    }

    [Fact]
    public void NobodySpeaksOfWhatNobodySaw()
    {
        var calls = new KillCalls();
        calls.Fell(null, [], 10f);
        Assert.Null(calls.Next(true, Team, 11f));
        Assert.False(calls.IsClear(true, false, 19f));
        // A grenade around a corner: who threw it can't know, who saw it can
        calls.Fell("vuk", ["bereza"], 20f);
        Assert.Equal(new KillCall("bereza", 1, false), calls.Next(true, Team, 21f));
    }

    [Fact]
    public void WhoWasToldToBeQuietLeavesItToAnother()
    {
        var calls = new KillCalls();
        calls.Fell("vuk", ["vuk", "sokil"], 10f);
        Assert.Equal(new KillCall("sokil", 1, false), calls.Next(true, ["sokil"], 11f));
        calls.Fell("vuk", ["vuk"], 20f);
        Assert.Null(calls.Next(true, ["sokil"], 21f));
    }

    [Fact]
    public void SeveralTogetherAreOneSentence()
    {
        var calls = new KillCalls();
        calls.Fell("vuk", ["vuk", "sokil"], 10f);
        calls.Fell("sokil", ["vuk", "sokil"], 10.5f);
        Assert.Null(calls.Next(true, Team, 10.9f));
        Assert.Equal(new KillCall("sokil", 2, true), calls.Next(true, Team, 11.3f));
        // Those who fall right after the call wait for the next one
        calls.Fell(null, ["vuk"], 12f);
        Assert.Null(calls.Next(true, Team, 13f));
        Assert.Equal(new KillCall("vuk", 1, false), calls.Next(true, Team, 14.4f));
    }

    [Fact]
    public void WaitsForThePlayerButNotForLong()
    {
        var calls = new KillCalls();
        calls.Fell("vuk", ["vuk"], 10f);
        Assert.Null(calls.Next(false, Team, 12f));
        Assert.NotNull(calls.Next(true, Team, 14f));
        calls.Fell("vuk", ["vuk"], 20f);
        Assert.Null(calls.Next(false, Team, 24f));
        Assert.Null(calls.Next(true, Team, 27f));
    }

    [Fact]
    public void ClearOnlyOnceAndOnlyWhenItIsQuiet()
    {
        var calls = new KillCalls();
        Assert.False(calls.IsClear(true, false, 5f));
        calls.Fell(null, ["vuk"], 10f);
        Assert.False(calls.IsClear(true, false, 12f));
        Assert.False(calls.IsClear(true, true, 15f));
        Assert.False(calls.IsClear(true, false, 18f));
        Assert.False(calls.IsClear(false, false, 23f));
        Assert.True(calls.IsClear(true, false, 24f));
        Assert.False(calls.IsClear(true, false, 25f));
    }

    [Fact]
    public void ClearIsNotSaidLongAfter()
    {
        var calls = new KillCalls();
        calls.Fell(null, ["vuk"], 10f);
        Assert.False(calls.IsClear(true, true, 30f));
        Assert.False(calls.IsClear(true, false, 40f));
    }

    [Theory]
    [InlineData("it")]
    [InlineData("en")]
    public void HasLines(string language)
    {
        for (var count = 1; count < 7; count++)
        {
            Assert.NotEmpty(KillCalls.Lines(count, true, language));
            Assert.NotEmpty(KillCalls.Lines(count, false, language));
        }

        Assert.NotEmpty(KillCalls.ClearLines(language));
        Assert.Empty(KillCalls.Lines(1, true, "de"));
    }
}
