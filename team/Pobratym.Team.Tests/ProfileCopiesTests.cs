using Pobratym.Team;
using Xunit;

namespace Pobratym.Team.Tests;

public sealed class ProfileCopiesTests : IDisposable
{
    private const string Player = "6b3390720829035c127c872d";
    private const string Whole = """{"characters":{"pmc":{"Inventory":{"items":[]}}},"n":1}""";
    private readonly string _folder = Directory.CreateTempSubdirectory().FullName;
    private string Profile => Path.Combine(_folder, "p.json");

    public void Dispose() => Directory.Delete(_folder, true);

    [Fact]
    public void ACopyComesBackAsItWas()
    {
        var copies = new ProfileCopies(_folder);
        File.WriteAllText(Profile, Whole);
        copies.Make(Player, Profile, new DateTime(2026, 12, 29, 16, 0, 0));
        File.WriteAllText(Profile, "changed");
        copies.Make(Player, Profile, new DateTime(2026, 12, 29, 16, 0, 0)); // the same second
        var copy = Assert.Single(copies.List());
        Assert.Equal(Whole, copies.Open(new RestoreOrder("a", Player, copy.File)));
    }

    [Fact]
    public void OnlyTheLastTenStay()
    {
        var copies = new ProfileCopies(_folder);
        File.WriteAllText(Profile, Whole);
        for (var i = 0; i < 13; i++) { copies.Make(Player, Profile, new DateTime(2026, 12, 29, 16, i, 0)); }
        Assert.Equal(10, copies.List().Count);
        Assert.Equal(12, copies.List()[0].Made.Minute);
    }

    [Fact]
    public void AutomaticCopiesDoNotPushOutTheOthers()
    {
        var copies = new ProfileCopies(_folder);
        File.WriteAllText(Profile, Whole);
        copies.Make(Player, Profile, new DateTime(2026, 12, 29, 15, 0, 0));
        for (var i = 0; i < 13; i++) { copies.Make(Player, Profile, new DateTime(2026, 12, 29, 16, i, 0), true); }
        Assert.Equal((5, 1), (copies.List().Count(copy => copy.Automatic), copies.List().Count(copy => !copy.Automatic)));
        Assert.Equal(Whole, copies.Open(new RestoreOrder("a", Player, copies.List()[0].File)));
    }

    [Theory]
    [InlineData("../p.json")]
    [InlineData("6b3390720829035c127c872e-20261229-160000.json")]
    [InlineData("6b3390720829035c127c872d-20261229-160000.json")]
    public void WhatIsNotACopyOfThisPlayerIsRefused(string file)
    {
        var copies = new ProfileCopies(_folder);
        Directory.CreateDirectory(copies.Folder);
        File.WriteAllText(Path.Combine(copies.Folder, "6b3390720829035c127c872d-20261229-160000.json"), "{\"broken");
        Assert.ThrowsAny<Exception>(() => copies.Open(new RestoreOrder("a", Player, file)));
    }

    [Fact]
    public void AnOrderCanBeAskedAndForgotten()
    {
        var copies = new ProfileCopies(_folder);
        Assert.Null(copies.Asked());
        var order = new RestoreOrder("a", Player, "f.json");
        copies.Ask(order);
        Assert.Equal(order, copies.Asked());
        copies.Forget();
        Assert.Null(copies.Asked());
    }
}
