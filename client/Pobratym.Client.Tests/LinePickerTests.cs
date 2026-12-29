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
    public void A_single_line_can_be_repeated()
    {
        var picker = new LinePicker();
        Assert.Equal("a", picker.Pick(["a"]));
        Assert.Equal("a", picker.Pick(["a"]));
    }
}
