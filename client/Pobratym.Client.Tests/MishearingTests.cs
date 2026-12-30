using Pobratym.Client.Talks;
using Xunit;

namespace Pobratym.Client.Tests;

/// <summary>The sentences are from the log of the raid with 0.28.0.</summary>
public class MishearingTests
{
    private static readonly string[] Names = ["Bereza", "Sokil", "Vuk"];

    [Theory]
    [InlineData("Arediti.", "Arrenditi.")]
    [InlineData("A renditi subito.", "Arrenditi subito.")]
    [InlineData("Arrediti subito. Getta l'arma. Arrediti.", "Arrenditi subito. Getta l'arma. Arrenditi.")]
    [InlineData("C'è t'all'arma.", "Getta l'arma.")]
    [InlineData("C'è talarma. C'è talarma.", "Getta l'arma. Getta l'arma.")]
    [InlineData("butalearmi, butalearmi.", "butta le armi, butta le armi.")]
    [InlineData("Sperate.", "Sparate.")]
    [InlineData("Non sperate!", "Non sparate!")]
    [InlineData("Fermo. Mosparo.", "Fermo. O sparo.")]
    [InlineData("So Kila viene qui.", "Sokil, vieni qui.")]
    public void PutsRight(string heard, string meant) => Assert.Equal(meant, Mishearing.Repair(heard, "it", Names));

    [Theory]
    [InlineData("Arrenditi subito.")]
    [InlineData("C'è l'allarme.")]
    [InlineData("C'è un'arma a terra.")]
    [InlineData("Lui viene qui, spero.")]
    [InlineData("Sokil, vieni qui.")]
    [InlineData("A Sokil serve un medikit.")]
    [InlineData("Ehi, tu? Tu mi senti?")]
    [InlineData("Vu k")]
    [InlineData("")]
    public void LeavesTheRest(string text) => Assert.Equal(text, Mishearing.Repair(text, "it", Names));

    [Fact]
    public void ItalianSoundsAreForItalianOnly() => Assert.Equal("Sperate", Mishearing.Repair("Sperate", "en", Names));

    [Fact]
    public void WhatIsPutRightIsUnderstood()
    {
        Assert.Equal(Intent.Surrender, IntentReader.Read(Mishearing.Repair("C'è talarma.", "it", Names)));
        Assert.Equal(Intent.Surrender, IntentReader.Read(Mishearing.Repair("Arediti.", "it", Names)));
        Assert.Equal(Order.Fire, OrderReader.Read(Mishearing.Repair("Sperate.", "it", Names), []).Order);
        Assert.Equal(new HeardOrder(Order.Come, "Sokil"), OrderReader.Read(Mishearing.Repair("So Kila viene qui.", "it", Names), Names));
    }
}
