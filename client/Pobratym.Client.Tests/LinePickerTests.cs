using Xunit;
using Pobratym.Client.Talks;

namespace Pobratym.Client.Tests;

public class LinePickerTests
{
    [Fact]
    public void Every_line_is_heard_before_one_comes_back()
    {
        string[] lines = ["a", "b", "c", "d"];
        for (var i = 0; i < 50; i++)
        {
            var picker = new LinePicker();
            var first = Enumerable.Range(0, 4).Select(_ => picker.Pick(lines)).ToArray();
            Assert.Equal(4, first.Distinct().Count());
            Assert.Equal(first[0], picker.Pick(lines));
        }
    }

    [Fact]
    public void Lines_already_recorded_come_first_when_there_are_enough()
    {
        string[] lines = ["a", "b", "c", "d", "e"];
        string[] ready = ["b", "c", "d"];
        for (var i = 0; i < 50; i++)
        {
            var picker = new LinePicker();
            var first = Enumerable.Range(0, 3).Select(_ => picker.Pick(lines, ready.Contains)).ToArray();
            Assert.Equal(ready, first.Order());
            // All of them just heard: better a new one than an echo
            Assert.Contains(picker.Pick(lines, ready.Contains), new[] { "a", "e" });
        }
    }

    [Fact]
    public void With_few_recorded_the_others_get_their_turn()
    {
        string[] lines = ["a", "b", "c", "d"];
        var heard = Enumerable.Range(0, 200).Select(_ => new LinePicker().Pick(lines, line => line is "a" or "b")).Distinct();
        Assert.Equal(lines, heard.Order());
    }

    [Fact]
    public void A_single_line_can_be_repeated()
    {
        var picker = new LinePicker();
        Assert.Equal("a", picker.Pick(["a"]));
        Assert.Equal("a", picker.Pick(["a"]));
    }
}
