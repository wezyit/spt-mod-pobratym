using Pobratym.Client.Talks;
using Xunit;

namespace Pobratym.Client.Tests;

public class AddresseeTests
{
    private static Addressee Read(string text, bool called = false, bool stranger = true, bool lookingAtMate = false) =>
        AddresseeReader.Read(text, OrderReader.Read(text, []).Order, called, stranger, lookingAtMate);

    // What Michele said in the raid with 0.21.0, and Vuk took for himself
    [Theory]
    [InlineData("Butta l'arma.")]
    [InlineData("Ho detto butto il fucile.")]
    [InlineData("Butta giù l'arma!")]
    [InlineData("Abbassa l'arma.")]
    [InlineData("Metti giù l'arma.")]
    [InlineData("Mani in alto!")]
    [InlineData("Buttate le armi!")]
    [InlineData("Vai via, vai via da qua.")]
    [InlineData("Drop your weapon!")]
    [InlineData("Abbassalo tu, spariamo.")]
    public void Words_for_an_enemy_are_never_for_the_team(string text)
    {
        Assert.Equal(Addressee.Stranger, Read(text));
        Assert.Equal(Addressee.Stranger, Read(text, lookingAtMate: true));
        Assert.Equal(Addressee.Nobody, Read(text, stranger: false));
        Assert.Equal(Addressee.Team, Read(text, called: true));
    }

    [Theory]
    [InlineData("Chi sei?")]
    [InlineData("No, che si spara. Sei tranquillo, dè.")]
    [InlineData("Parla con me.")]
    [InlineData("Non sparare, parliamo!")]
    [InlineData("Fermo!")]
    [InlineData("Vieni qui.")]
    [InlineData("Che ne dici se facciamo uno scambio e poi ognuno se ne va con me contento?")]
    public void A_stranger_who_hears_comes_first(string text) => Assert.Equal(Addressee.Stranger, Read(text));

    [Theory]
    [InlineData("Seguitemi!")]
    [InlineData("Squadra, vedete qualcuno?")]
    [InlineData("Ragazzi, non sparate.")]
    [InlineData("Contatto a sinistra!")]
    [InlineData("Sparate!")]
    [InlineData("Venite qui.")]
    [InlineData("Zitto!")]
    [InlineData("Tirate una granata!")]
    [InlineData("Buttate le granate!")]
    [InlineData("Tirate le granate, sono ferito.")]
    public void Clear_orders_and_calls_are_for_the_team(string text) => Assert.Equal(Addressee.Team, Read(text));

    [Theory]
    [InlineData("Abbassate le armi.")]
    [InlineData("Grazie.")]
    [InlineData("È morto?")]
    [InlineData("A terra!")]
    public void With_nobody_else_around_the_team_answers(string text) => Assert.Equal(Addressee.Team, Read(text, stranger: false));

    [Theory]
    [InlineData("Non sparate!")]
    [InlineData("Non sparare!")]
    [InlineData("Cessate il fuoco!")]
    [InlineData("Hold fire!")]
    public void Not_to_shoot_is_for_the_possible_enemy(string text)
    {
        Assert.Equal(Addressee.Stranger, Read(text));
        Assert.Equal(Addressee.Stranger, Read(text, lookingAtMate: true));
        Assert.Equal(Addressee.Team, Read(text, stranger: false));
        Assert.Equal(Addressee.Team, Read("Ragazzi, " + text));
        Assert.True(AddresseeReader.CallsTeam("Ragazzi, " + text));
        Assert.False(AddresseeReader.CallsTeam(text));
    }

    [Fact]
    public void Small_talk_is_for_the_teammate_in_front() => Assert.Equal(Addressee.Team, Read("Come stai?", lookingAtMate: true));
}
