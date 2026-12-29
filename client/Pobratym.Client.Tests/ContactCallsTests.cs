using Pobratym.Client.Talks;
using Xunit;

namespace Pobratym.Client.Tests;

public class ContactCallsTests
{
    [Fact]
    public void NobodyIsNotAContact()
    {
        var calls = new ContactCalls();
        Assert.False(calls.Allows(null, 1f));
        // And it does not delay a real one
        Assert.True(calls.Allows("scav", 1.1f));
    }

    [Fact]
    public void TheSameEnemyIsNotRepeated()
    {
        var calls = new ContactCalls();
        Assert.True(calls.Allows("scav", 10f));
        Assert.False(calls.Allows("scav", 25f));
        Assert.True(calls.Allows("scav", 41f));
    }

    [Fact]
    public void AnotherEnemyWaitsALittle()
    {
        var calls = new ContactCalls();
        Assert.True(calls.Allows("one", 10f));
        Assert.False(calls.Allows("two", 12f));
        Assert.True(calls.Allows("two", 19f));
    }

    [Theory]
    [InlineData("OnFirstContact", true)]
    [InlineData("OnRepeatedContact", true)]
    [InlineData("InTheFront", true)]
    [InlineData("OnEnemyGrenade", false)]
    public void KnowsTheTriggers(string trigger, bool contact) => Assert.Equal(contact, ContactCalls.IsContact(trigger));
}
