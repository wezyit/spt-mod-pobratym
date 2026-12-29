using Pobratym.Team;
using Xunit;

namespace Pobratym.Team.Tests;

public sealed class SecureBoxTests(RealItems real) : IClassFixture<RealItems>
{
    private const string Alpha = "544a11ac4bdc2d470e8b456a";
    private const string Gamma = "5857a8bc2459772bad15db29";
    private const string Bandage = "544fb25a4bdc2dfb738b4567";
    private const string Grizzly = "590c657e86f77412b013051d";

    private Catalog Catalog => real.Catalog!;
    private static Content At(string item, int x, int y) => new(item, Packing.Secure, "main", x, y);
    private SecureThing There(string id, string item, int x, int y) => new(id, item, "main", x, y, false, Catalog.SizeOf(item));

    [NeedsItemsFact]
    public void What_is_there_is_used_first_and_never_lost()
    {
        var there = new[] { There("a", Bandage, 0, 0), There("b", Grizzly, 1, 0) };
        var same = SecureBox.Plan(Gamma, [At(Bandage, 0, 0)], there, Catalog);
        Assert.Null(same.Problem);
        Assert.Empty(same.ToStash);
        Assert.Equal(["a", "b"], same.Placed.Select(place => place.Id));

        // Full of what is wanted: the rest leaves, but is named
        var full = SecureBox.Plan(Alpha, [At(Bandage, 0, 0), At(Bandage, 1, 0), At(Bandage, 0, 1), At(Bandage, 1, 1)], there, Catalog);
        Assert.Equal(["b"], full.ToStash);
        Assert.Equal(3, full.Placed.Count(place => place.Id is null));
    }

    [NeedsItemsFact]
    public void Two_things_in_the_same_place_or_outside_are_refused()
    {
        Assert.NotNull(SecureBox.Plan(Gamma, [At(Bandage, 0, 0), At(Grizzly, 0, 0)], [], Catalog).Problem);
        Assert.NotNull(SecureBox.Plan(Gamma, [At(Bandage, 3, 0)], [], Catalog).Problem);
        Assert.False(Packing.OfSecure(Gamma, [At(Bandage, 0, 0)], Catalog).Fits(Bandage, Packing.Secure, "main", 0, 0));
        Assert.NotNull(Packing.OfSecure(Gamma, [At(Bandage, 0, 0)], Catalog).FirstRoom(Grizzly));
    }

    [NeedsItemsFact]
    public void A_player_can_have_the_known_containers_only()
    {
        var all = Catalog.SecureContainers().Select(choice => choice.Id).ToArray();
        Assert.Contains(Alpha, all);
        Assert.Contains(Gamma, all);
        Assert.DoesNotContain("5c0a794586f77461c458f892", all);
        Assert.DoesNotContain("5c0a5a5986f77476aa30ae64", all);
    }

    [Fact]
    public void A_squad_profile_dresses_everyone_who_is_still_there()
    {
        var squad = Squad.Starter();
        squad.Teammates[1].Active = false;
        squad.Player.Outfit.Upper = "mine";
        var profile = SquadProfile.Of("Notte", squad);
        foreach (var mate in squad.Teammates)
        {
            mate.Loadout.Slots.Clear();
            mate.Active = true;
        }

        squad.Player.Outfit.Upper = null;
        squad.Teammates.RemoveAt(2);
        squad.Teammates.Add(new Teammate { Name = "Nuovo", Active = true });
        profile.PutOn(squad);
        Assert.Equal([true, false, true], squad.Teammates.Select(mate => mate.Active));
        Assert.NotEmpty(squad.Teammates[0].Loadout.Slots);
        Assert.Empty(squad.Teammates[2].Loadout.Slots);
        Assert.Equal("mine", squad.Player.Outfit.Upper);
        squad.Teammates[0].Loadout.Slots.Clear();
        Assert.NotEmpty(profile.Mates[squad.Teammates[0].Id].Loadout.Slots);
    }
}
