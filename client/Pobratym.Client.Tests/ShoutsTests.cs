using Pobratym.Client.Talks;
using Xunit;

namespace Pobratym.Client.Tests;

public class ShoutsTests
{
    private static readonly string[] Languages = ["it", "en", "ru", "uk"];

    [Fact]
    public void Only_soldiers_report_a_contact()
    {
        foreach (var language in Languages)
        {
            var words = new[] { "Contatto", "Contact", "Контакт" };
            Assert.Contains(Phrases.For("OnFirstContact", language, "pmcBEAR"), line => words.Any(line.Contains));
            Assert.All(new[] { "assault", "bossKilla", "followerBully", "sectantWarrior" }, character =>
            {
                Assert.DoesNotContain(Phrases.For("OnRepeatedContact", language, character), line => words.Any(line.Contains));
                Assert.DoesNotContain(Phrases.Essential(language, true, character), line => words.Any(line.Text.Contains));
            });
        }
    }

    [Fact]
    public void The_subtitle_of_a_shout_is_in_the_same_place_in_every_language() =>
        Assert.All(new[] { "OnFirstContact", "OnWeaponReload", "OnFriendlyDown", "UnderFire", "CoverMe", "HoldPosition", "Suppress", "HoldFire", "Spreadout", "Regroup", "Clear",
            "Covering", "Negative", "Roger", "OnPosition", "Going", "LeftFlank", "RightFlank", "OnFight" }, trigger =>
            Assert.All(new[] { "assault", "pmcUSEC" }, character =>
                Assert.Single(Languages.Select(language => Phrases.For(trigger, language, character).Length).Distinct())));

    [Fact]
    public void A_scav_has_words_for_whatever_a_soldier_has() =>
        Assert.Equal(Phrases.Essential("ru", true, "pmcBEAR").Length, Phrases.Essential("ru", true, "assault").Length);
}
