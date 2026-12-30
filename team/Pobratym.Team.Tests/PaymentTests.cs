using Xunit;

namespace Pobratym.Team.Tests;

public class PaymentTests
{
    [Fact]
    public void The_small_piles_go_first_and_the_last_one_is_split()
    {
        var left = Payment.Pay([("big", 500_000), ("small", 1_000), ("middle", 20_000)], 30_000);

        Assert.Equal(new Dictionary<string, long> { ["small"] = 0, ["middle"] = 0, ["big"] = 491_000 }, left);
    }

    [Fact]
    public void Without_enough_money_nothing_is_taken()
    {
        Assert.Null(Payment.Pay([("a", 10), ("b", 20)], 31));
        Assert.Equal(2, Payment.Pay([("a", 10), ("b", 20)], 30)!.Count);
        Assert.Empty(Payment.Pay([("a", 10)], 0)!);
    }
}
