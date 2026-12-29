using Xunit;

namespace Pobratym.Tests;

public sealed class SpeechPiecesTests
{
    [Theory]
    [InlineData("Fermo!", "Fermo!")]
    [InlineData("Va bene, non sparo. Tu però abbassa l'arma.", "Va bene, non sparo.|Tu però abbassa l'arma.")]
    [InlineData("No! Non mi fido di te.", "No! Non mi fido di te.")]
    [InlineData("Calma, amico, qui nessuno si fa male e nessuno deve per forza sparare oggi.", "Calma, amico,|qui nessuno si fa male e nessuno deve per forza sparare oggi.")]
    public void CutsWhereOneWouldBreathe(string text, string pieces) => Assert.Equal(pieces.Split('|'), SpeechPieces.Split(text));
}
