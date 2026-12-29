using Pobratym.Client.Talks;
using Xunit;

namespace Pobratym.Client.Tests;

public class CallsTests
{
    private static readonly CallSign[] Team = [new("Vuk", "Wolf", 2), new("Sokil", "Falcon", 3), new("Bereza", "Bea", 4)];
    private static readonly CallSign[] Scavs = [new("Kapral"), new("Zek"), new("Batya", "Papi"), new("Dok")];

    [Theory]
    [InlineData("Due, seguimi", "Vuk")]
    [InlineData("due seguimi", "Vuk")]
    [InlineData("2, copriti!", "Vuk")]
    [InlineData("Tre e quattro con me", "Sokil,Bereza")]
    [InlineData("Due, tre e quattro, fermi", "Vuk,Sokil,Bereza")]
    [InlineData("Seguimi, quattro", "Bereza")]
    [InlineData("Seguimi due", "Vuk")]
    [InlineData("Ok due, dove sei?", "Vuk")]
    [InlineData("Quattro hai un caricatore?", "Bereza")]
    [InlineData("Due, contatti?", "Vuk")]
    [InlineData("Due copri a destra", "Vuk")]
    [InlineData("Two, follow me", "Vuk")]
    [InlineData("Three and four, hold position", "Sokil,Bereza")]
    [InlineData("Wolf, vieni qui", "Vuk")]
    [InlineData("Bea e tre, fermi", "Sokil,Bereza")]
    [InlineData("Sokil, al riparo", "Sokil")]
    // Everyone
    [InlineData("Seguitemi", "")]
    // How many, not who
    [InlineData("Due nemici a nord", "")]
    [InlineData("Ci sono due nemici, sparate", "")]
    [InlineData("Due nemici, spara!", "")]
    [InlineData("Aspettate due minuti", "")]
    [InlineData("Sparate tutti e tre", "")]
    [InlineData("Fermi voi due", "")]
    [InlineData("Uno, due, tre, fuoco!", "")]
    [InlineData("Ho tre colpi", "")]
    [InlineData("Tre metri avanti", "")]
    public void Numbers_and_names_call_someone(string said, string who) => Assert.Equal(who, string.Join(',', CallReader.Read(said, Team)));

    [Theory]
    [InlineData("Due, seguimi", "")]
    [InlineData("Papi, vieni qui", "Batya")]
    [InlineData("Zek e Dok, fermi", "Zek,Dok")]
    public void Scavs_have_no_numbers(string said, string who) => Assert.Equal(who, string.Join(',', CallReader.Read(said, Scavs)));

    [Theory]
    [InlineData("Chi ha il fucile di precisione guardi la strada", Speciality.Precision)]
    [InlineData("Cecchino, dove sei?", Speciality.Precision)]
    [InlineData("Chi ha la mitragliatrice spari", Speciality.Heavy)]
    [InlineData("Whoever has the shotgun, on me", Speciality.Light)]
    [InlineData("Medico, vieni qui", Speciality.Medic)]
    // An enemy
    [InlineData("Sparate al cecchino!", Speciality.None)]
    [InlineData("Attenti, c'è un cecchino", Speciality.None)]
    public void Asks_for_whoever_has_the_right_weapon(string said, Speciality kind) => Assert.Equal(kind, SpecialityReader.Read(said));

    [Fact]
    public void A_weapon_on_the_back_counts_too()
    {
        Assert.True(SpecialityReader.Suits(Speciality.Precision, [Arm.Rifle, Arm.Precision], false));
        Assert.False(SpecialityReader.Suits(Speciality.Precision, [Arm.Rifle, Arm.Pistol], true));
    }

    [Fact]
    public void They_report_with_their_number() =>
        Assert.Equal("Due, contatto a nord, 60 metri!", PlaceLines.Contact(new Bearing(60f, 0), null, "it", CallReader.Word(2, "it")));
}
