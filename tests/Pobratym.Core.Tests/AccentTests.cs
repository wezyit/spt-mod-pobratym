using Xunit;

namespace Pobratym.Core.Tests;

public sealed class AccentTests
{
    [Theory]
    // Chosen by ear, give or take a sound
    [InlineData("Fermo dove sei. Ancora un passo... e ti lascio qui, a marcire nel fango.", "/ˈfʲermə ˈdovʲɪ sʲej/. /ɐnˈkorə un ˈpasə/... /i tʲi ˈlaʂə kvʲi/, /ə mɐrˈtɕirʲɪ nʲel ˈfanɡə/.")]
    [InlineData("Getta l'arma. Non lo ripeto.", "/ˈdʒetə ˈlarmə/. /nʲon lə rʲiˈpʲetə/.")]
    [InlineData("Può sparare già più giù.", "/pwo spɐˈrarʲɪ dʒa pʲju dʒu/.")]
    [InlineData("Niente. Vorrei il mio zaino, subito!", "/ˈnʲjentʲɪ/. /vɐˈrʲej il ˈmʲiə ˈtsajnə/, /ˈsubʲitə/!")]
    [InlineData("Parliamone. Sparano! Voglio famiglia.", "/pɐrˈlʲjamənʲɪ/. /ˈsparənə/! /ˈvolʲə fɐˈmʲilʲə/.")]
    public void Russians_soften_and_swallow(string line, string sounds) => Assert.Equal(sounds, Accent.Italian(line, "ru"));

    [Fact]
    public void Ukrainians_keep_their_vowels() => Assert.Equal("/ˈfʲermo ˈdovʲe sʲej/.", Accent.Italian("Fermo dove sei.", "uk"));

    [Fact]
    public void Directions_numbers_and_foreign_words_stay() =>
        Assert.Equal("[sigh] /o/ 3 /kərʲikɐˈtorʲi/, AK, Killa Вася [laughs]", Accent.Italian("[sigh] Ho 3 caricatori, AK, Killa Вася [laughs]", "ru"));

    [Theory]
    [InlineData("FERMO!", "/ˈfʲermə/!")]
    [InlineData("a/b", "/ə/,/b/")]
    [InlineData("", "")]
    [InlineData("...", "...")]
    [InlineData("'", "'")]
    public void Odd_lines_do_no_harm(string line, string sounds) => Assert.Equal(sounds, Accent.Italian(line, "ru"));

    [Theory]
    [InlineData("ru", "it", true)]
    [InlineData("uk", "it", true)]
    [InlineData("en", "it", false)]
    [InlineData("ru", "ru", false)]
    [InlineData("ru", "en", false)]
    public void Only_for_Russians_and_Ukrainians_who_speak_Italian(string native, string language, bool has) => Assert.Equal(has, Accent.Has(native, language));
}
