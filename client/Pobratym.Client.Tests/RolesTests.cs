using Pobratym.Client.Talks;
using Pobratym.Client.Team;
using Xunit;

namespace Pobratym.Client.Tests;

public class RolesTests
{
    private static readonly string[] Jobs = ["Assault", "Support", "Marksman"];

    [Fact]
    public void Everyone_has_a_place_of_their_own_behind_the_leader()
    {
        foreach (var job in Jobs)
        {
            var sides = Enumerable.Range(0, 4).Select(nth => (Roles.Behind(job, nth) + 360f) % 360f).ToArray();
            Assert.All(sides, side => Assert.InRange(side, 91f, 269f));
            for (var i = 0; i < sides.Length; i++)
            {
                Assert.All(sides.Skip(i + 1), other => Assert.True(Math.Abs(other - sides[i]) >= 20f));
            }
        }
    }

    [Fact]
    public void The_assaulter_goes_first_and_the_medic_last()
    {
        Assert.Equal(["Assault", "Support", "Marksman"], Jobs.Reverse().OrderBy(job => Roles.EntryOrder(job, false)));
        Assert.True(Roles.EntryOrder("Assault", true) > Roles.EntryOrder("Marksman", false));
    }

    [Fact]
    public void The_machine_gunner_fires_for_longer_than_the_others()
    {
        static float Share(string job) => Roles.BurstOf(job) is var burst ? burst.Fire / (burst.Fire + (burst.LeastPause + burst.MostPause) / 2f) : 0f;
        Assert.True(Share("Support") > Share("Assault"));
        Assert.True(Share("Assault") > Share("Marksman"));
        Assert.True(Roles.PinsFor("Support") > Roles.PinsFor("Assault"));
    }

    [Fact]
    public void The_sniper_watches_the_open_side_and_the_machine_gunner_the_door()
    {
        Assert.Equal("Marksman", Jobs.MinBy(job => Roles.WatchOrder(job, 18f)));
        Assert.Equal("Support", Jobs.MinBy(job => Roles.WatchOrder(job, 6f)));
    }

    [Fact]
    public void The_sniper_never_goes_around_unless_asked()
    {
        Flanker sniper = new("Marksman", "Aggressive", false, 1f, true, 30f);
        Assert.Equal(-1, Drill.Pick([sniper, sniper]));
        Assert.Equal(1, Drill.Pick([sniper, sniper], [1]));
    }

    [Fact]
    public void The_sniper_moves_only_for_a_clearly_better_view()
    {
        Perch here = new(30f, 0f, 0f, true);
        Assert.Equal(-1, Overwatch.Pick(here, [new(35f, 0f, 10f, true)]));
        Assert.Equal(1, Overwatch.Pick(here, [new(45f, 0f, 10f, true), new(45f, 4f, 10f, true)]));
        // Neither where the player can't be seen, nor too long a way
        Assert.Equal(-1, Overwatch.Pick(here, [new(80f, 4f, 10f, false), new(80f, 4f, 60f, true)]));
    }

    [Fact]
    public void A_job_can_be_called_like_a_name()
    {
        (string, Arm[], bool, string)[] team = [("Vuk", [Arm.Heavy], false, "Assault"), ("Sokil", [Arm.Rifle], false, "Marksman"), ("Bereza", [Arm.Heavy], true, "Support")];
        Assert.Equal(["Bereza"], SpecialityReader.Best(SpecialityReader.Read("Mitragliere, coprimi"), team));
        Assert.Equal(["Sokil"], SpecialityReader.Best(SpecialityReader.Read("Cecchino, guarda la strada"), team));
        Assert.Equal(["Vuk"], SpecialityReader.Best(SpecialityReader.Read("Assaltatore, vai avanti"), team));
        Assert.Equal(["Bereza"], SpecialityReader.Best(Speciality.Medic, team));
        Assert.Empty(SpecialityReader.Best(Speciality.Light, team));
    }

    [Fact]
    public void They_know_their_job_and_who_leads()
    {
        var prompt = MatePrompt.Build(new MateSituation("Sokil", "Marksman", "Careful", "it", 50, 5f, 1f, false, []));
        Assert.Contains("The player is the leader", prompt);
        Assert.Contains("sniper", prompt);
    }
}
