using System.Numerics;
using Pobratym.Client.Team;
using Xunit;

namespace Pobratym.Client.Tests;

public class LineOfFireTests
{
    private static readonly Vector3 Muzzle = new(0f, 1.4f, 0f);
    private static readonly Vector3 Ahead = Vector3.UnitZ;

    [Theory]
    [InlineData(0f, 5f, true)]
    [InlineData(0.3f, 5f, true)]
    [InlineData(1f, 5f, false)]
    [InlineData(0f, -2f, false)]
    [InlineData(0f, 40f, false)]
    public void OnlyFriendsInBetweenAreInTheWay(float side, float ahead, bool crosses) =>
        Assert.Equal(crosses, LineOfFire.Crosses(Muzzle, Ahead, 30f, new Vector3(side, 0f, ahead)));

    [Fact]
    public void AShotAboveTheirHeadIsFine() =>
        Assert.False(LineOfFire.Crosses(Muzzle, Vector3.Normalize(new Vector3(0f, 0.5f, 1f)), 30f, new Vector3(0f, 0f, 5f)));

    [Fact]
    public void NoDirectionNoDanger() => Assert.False(LineOfFire.Crosses(Muzzle, Vector3.Zero, 30f, Vector3.Zero));
}
