using Pobratym.Team;
using Xunit;

namespace Pobratym.Team.Tests;

public sealed class GrievancesTests : IDisposable
{
    private static readonly DateTimeOffset Today = new(2026, 12, 29, 18, 0, 0, TimeSpan.Zero);
    private readonly string _folder = Directory.CreateTempSubdirectory("pobratym").FullName;

    public void Dispose() => Directory.Delete(_folder, true);

    [Fact]
    public void A_raid_is_one_memory_however_many_times_it_is_told()
    {
        var file = new GrievancesFile(_folder);
        file.Remember(new Grievance("vuk", "raid1", Today, "Ground Zero", 2, false, "LeftLeg"));
        file.Tease("vuk", "raid1");
        file.Remember(new Grievance("vuk", "raid1", Today.AddMinutes(1), "Ground Zero", 5, true, "Head"));
        Assert.Equal(new Grievance("vuk", "raid1", Today, "Ground Zero", 5, true, "Head", 1), Assert.Single(new GrievancesFile(_folder).Load()));
    }

    [Fact]
    public void Each_one_remembers_the_latest_and_forgives_the_oldest()
    {
        var file = new GrievancesFile(_folder);
        for (var i = 0; i < 8; i++)
        {
            file.Remember(new Grievance("vuk", "raid" + i, Today.AddDays(i), "Customs", 1, false, "Chest"));
        }

        file.Remember(new Grievance("bea", "raid0", Today, "Customs", 1, false, "Chest"));
        var all = file.Load();
        Assert.Equal(GrievancesFile.Remembered, all.Count(one => one.Mate == "vuk"));
        Assert.Equal("raid7", all[0].Raid);
        Assert.Contains(all, one => one.Mate == "bea");
    }

    [Fact]
    public void A_broken_file_is_no_reason_to_stay_home()
    {
        File.WriteAllText(Path.Combine(_folder, GrievancesFile.Name), "[{\"mate\":");
        Assert.Empty(new GrievancesFile(_folder).Load());
    }
}
