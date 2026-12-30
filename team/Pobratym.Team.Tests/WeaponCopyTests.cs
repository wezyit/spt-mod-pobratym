using Pobratym.Team;
using Xunit;

namespace Pobratym.Team.Tests;

public sealed class WeaponCopyTests(RealItems real) : IClassFixture<RealItems>, IDisposable
{
    private const string M4 = "5447a9cd4bdc2dbd208b4567";
    private const string Grip = "55d4b9964bdc2d1d4e8b456e";
    private const string Stock = "55d4ae6c4bdc2d8b2f8b456e";
    private readonly string _folder = Directory.CreateTempSubdirectory("pobratym").FullName;

    public void Dispose() => Directory.Delete(_folder, true);

    private static WeaponBuild Copy(params BuildPart[] parts) => WeaponBuild.FromGame(M4, parts)!;

    [Fact]
    public void Rounds_are_left_out_and_parts_come_after_what_they_are_on()
    {
        var build = Copy(new("mod_a/mod_b", Stock), new("mod_a", Grip), new("mod_magazine/cartridges", Stock), new("mod_magazine/camora_000", Stock), new("patron_in_weapon", Stock));
        Assert.Equal(["mod_a", "mod_a/mod_b"], build.Parts.Select(part => part.Place));
    }

    [Fact]
    public void What_makes_no_sense_is_refused()
    {
        Assert.Null(WeaponBuild.FromGame("../x", []));
        Assert.Null(WeaponBuild.FromGame(null, []));
        Assert.Null(WeaponBuild.FromGame(M4, null));
        Assert.Null(WeaponBuild.FromGame(M4, [null]));
        Assert.Null(WeaponBuild.FromGame(M4, [new("mod_a", "no")]));
        Assert.Null(WeaponBuild.FromGame(M4, [new("mod_a", Grip), new("mod_a", Stock)]));
        Assert.Null(WeaponBuild.FromGame(M4, [.. Enumerable.Range(0, 201).Select(n => new BuildPart("mod_" + n, Grip))]));
    }

    [Fact]
    public void The_same_weapon_is_saved_once_and_names_never_repeat()
    {
        var file = new SquadFile(_folder);
        var first = file.AddCopy(Copy(new("mod_a", Grip), new("mod_b", Stock)), "M4A1 copiata");
        var again = file.AddCopy(Copy(new("mod_b", Stock), new("mod_a", Grip)), "M4A1 copiata");
        var other = file.AddCopy(Copy(new BuildPart("mod_a", Grip)), "M4A1 copiata");
        Assert.False(first.Known);
        Assert.True(again.Known);
        Assert.Equal(first.Build.Id, again.Build.Id);
        Assert.Equal(["M4A1 copiata", "M4A1 copiata 2"], file.Load().Builds.Select(build => build.Name));
        Assert.Equal("M4A1 copiata 2", other.Build.Name);
    }

    [Fact]
    public void A_page_that_was_open_during_the_raid_does_not_erase_the_copy_nor_bring_back_what_it_deleted()
    {
        var file = new SquadFile(_folder);
        var old = file.AddCopy(Copy(new BuildPart("mod_a", Grip)), "Vecchia").Build;
        var page = file.Load();
        var armory = file.Load();
        file.AddCopy(Copy(new BuildPart("mod_b", Stock)), "Nuova");

        page.Teammates[0].Name = "Cambiato";
        page.Builds.RemoveAll(build => build.Id == old.Id);
        file.Save(page);
        Assert.Equal(["Nuova"], file.Load().Builds.Select(build => build.Name));
        Assert.Equal("Cambiato", file.Load().Teammates[0].Name);
        // Deleted later on the same page, it stays deleted
        page.Builds.Clear();
        file.Save(page);
        Assert.Empty(file.Load().Builds);

        // The armory writes its builds over the rest that is on disk
        file.AddCopy(Copy(new BuildPart("mod_c", Stock)), "Ultima");
        var rest = file.Load();
        rest.UseBuildsOf(armory);
        file.Save(rest);
        Assert.Equal(["Vecchia", "Ultima"], file.Load().Builds.Select(build => build.Name));
        Assert.Equal(2, armory.Builds.Count);
        Assert.Empty(file.TakeNewBuilds(armory));
    }

    [Fact]
    public void Two_programs_that_save_together_lose_nothing()
    {
        Parallel.For(0, 24, n => new SquadFile(_folder).AddCopy(Copy(new BuildPart("mod_" + n, Grip)), "Arma"));
        Assert.Equal(24, new SquadFile(_folder).Load().Builds.Select(build => build.Name).Distinct().Count());
    }

    [NeedsItemsFact]
    public void Every_weapon_of_the_game_comes_back_the_same_from_what_the_plugin_reads()
    {
        var catalog = real.Catalog!;
        var armory = new Armory(catalog);
        foreach (var weapon in catalog.For(GearSlot.FirstPrimaryWeapon).Concat(catalog.For(GearSlot.Holster)))
        {
            foreach (var ready in catalog.Builds(weapon.Id))
            {
                var build = armory.New(weapon.Id, ready.Id);
                var copy = WeaponBuild.FromGame(weapon.Id, [.. build.Parts.AsEnumerable().Reverse()])!;
                Assert.True(copy.IsSameWeapon(build), ready.Name);
                Assert.Equal(armory.Check(build).Order(), armory.Check(copy).Order());
                Assert.InRange($"{catalog.ShortNameOf(weapon.Id)} copiata 99".Length, 1, 40);
            }
        }
    }
}
