using Pobratym.Client.Map;
using Pobratym.Client.Talks;
using Xunit;

namespace Pobratym.Client.Tests;

public class MapTests
{
    [Theory]
    [InlineData(0f, 1f)]
    [InlineData(1f, 0f)]
    [InlineData(-0.6f, 0.8f)]
    [InlineData(0f, -1f)]
    public void EveryPointFallsInsideAndComesBack(float northX, float northZ)
    {
        (float X, float Z)[] points = [(-336f, -86f), (671f, -54f), (140f, -322f), (489f, 221f)];
        var frame = MapFrame.Around(points, northX, northZ);
        foreach (var (x, z) in points)
        {
            var (east, north) = frame.ToMap(x, z);
            Assert.InRange(east, 0f, frame.Width);
            Assert.InRange(north, 0f, frame.Height);
            var (backX, backZ) = frame.ToWorld(east, north);
            Assert.Equal(x, backX, 0.01f);
            Assert.Equal(z, backZ, 0.01f);
        }

        Assert.True(frame.Columns <= MapFrame.MostCells + 1 && frame.Rows <= MapFrame.MostCells + 1);
    }

    [Fact]
    public void NorthIsUpAndEastIsOnTheRight()
    {
        var frame = MapFrame.Around([(0f, 0f), (100f, 100f)], 0f, 1f);
        Assert.Equal(0f, frame.Heading(0f, 1f), 0.01f);
        Assert.Equal(90f, frame.Heading(1f, 0f), 0.01f);
        // Where north is along X, east is towards -Z, as the teammates say it too
        var turned = MapFrame.Around([(0f, 0f), (100f, 100f)], 1f, 0f);
        Assert.Equal(0f, turned.Heading(1f, 0f), 0.01f);
        Assert.Equal(90f, turned.Heading(0f, -1f), 0.01f);
        Assert.Equal(2, Bearing.Between(0f, 0f, 0f, -50f, 1f, 0f).Direction);
    }

    [Fact]
    public void ASquareAroundThePlayerHasThemInTheMiddle()
    {
        var frame = MapFrame.Around([(0f, 0f), (400f, 300f)], 0.6f, 0.8f);
        var (east, north) = frame.Square(120f, 80f, 130f, 0.4f).ToMap(120f, 80f);
        Assert.Equal(65f, east, 0.01f);
        Assert.Equal(65f, north, 0.01f);
    }

    [Fact]
    public void WaterRoadsHousesAndTreesLookDifferent()
    {
        var grid = Flat(80);
        Fill(grid, 0, 0, 80, 10, (i, _) => (grid.Top[i], grid.Water[i]) = (11f, 11f));
        Fill(grid, 0, 20, 80, 8, (i, _) => (grid.Top[i], grid.Surface[i]) = (10.1f, 1));
        Fill(grid, 30, 40, 15, 15, (i, _) => (grid.Top[i], grid.Surface[i]) = (16f, 5));
        grid.Trees.Add(new MapGrid.Tree(60f, 60f, 10f, 3f));
        var picture = MapPainter.Paint(grid);
        var seen = new[] { (40, 5), (40, 24), (37, 47), (60, 60), (10, 70) }.Select(at => Color(picture, at.Item1 + at.Item2 * 80)).ToArray();
        Assert.Equal(5, seen.Distinct().Count());
    }

    [Fact]
    public void AHouseStandsOutWhereTheMapHasNoSoil()
    {
        var grid = Flat(100);
        Array.Fill(grid.Surface, (byte)0);
        Fill(grid, 40, 40, 20, 20, (i, _) => grid.Top[i] = 18f);
        var picture = MapPainter.Paint(grid);
        Assert.NotEqual(Color(picture, 50 + 50 * 100), Color(picture, 10 + 10 * 100));
    }

    [Fact]
    public void AWideRoofIsAHouseEvenWithAGardenOnIt()
    {
        // As in Ground Zero, where whole blocks were taken for ground
        var grid = Flat(200);
        Array.Fill(grid.Surface, (byte)1);
        Fill(grid, 40, 40, 100, 100, (i, _) => (grid.Top[i], grid.Surface[i]) = (60f, 5));
        Fill(grid, 60, 60, 20, 20, (i, _) => (grid.Top[i], grid.Surface[i]) = (58f, 22));
        var picture = MapPainter.Paint(grid);
        var street = Color(picture, 10 + 10 * 200);
        Assert.NotEqual(street, Color(picture, 100 + 100 * 200));
        Assert.Equal(Color(picture, 100 + 100 * 200), Color(picture, 70 + 70 * 200));
    }

    [Fact]
    public void TheSceneryAroundTheMapStaysDark()
    {
        var grid = Flat(100);
        Fill(grid, 0, 0, 30, 100, (i, _) => (grid.Top[i], grid.Surface[i]) = (-15f, MapGrid.Rough));
        var (red, green, blue) = Color(MapPainter.Paint(grid), 10 + 50 * 100);
        Assert.True(red < 40 && green < 40 && blue < 40);
    }

    [Fact]
    public void ASavedMapComesBackOnlyForTheSamePlace()
    {
        var grid = Flat(30);
        grid.Top[7] = float.NaN;
        grid.Surface[9] = 22;
        grid.Trees.Add(new MapGrid.Tree(3f, 4f, 10f, 2f));
        var file = new MemoryStream();
        grid.Save(file);
        var back = MapGrid.Load(new MemoryStream(file.ToArray()), grid.Frame);
        Assert.NotNull(back);
        Assert.True(float.IsNaN(back.Top[7]));
        Assert.Equal((byte)22, back.Surface[9]);
        Assert.Equal(grid.Trees, back.Trees);
        Assert.Null(MapGrid.Load(new MemoryStream(file.ToArray()), grid.Frame with { OriginX = 5f }));
        Assert.Null(MapGrid.Load(new MemoryStream([1, 2, 3]), grid.Frame));
        Assert.Null(MapGrid.Load(new MemoryStream(file.ToArray()[..40]), grid.Frame));
    }

    [Fact]
    public void ZoomingKeepsWhatIsUnderThePointer()
    {
        var window = new MapWindow();
        window.Fit(1000f, 800f, 1200f, 700f);
        var before = window.ToMap(300f, 200f);
        window.Zoom(3f, 300f, 200f, 1200f, 700f);
        var after = window.ToMap(300f, 200f);
        Assert.Equal(before.East, after.East, 0.01f);
        Assert.Equal(before.North, after.North, 0.01f);
        window.Zoom(100f, 300f, 200f, 1200f, 700f);
        Assert.Equal(MapWindow.Closest, window.Scale);
        var (x, y) = window.ToScreen(before.East, before.North);
        window.Drag(10f, 20f);
        var (movedX, movedY) = window.ToScreen(before.East, before.North);
        Assert.Equal(x + 10f, movedX, 0.01f);
        Assert.Equal(y + 20f, movedY, 0.01f);
    }

    [Fact]
    public void NamesAreInTheLanguageOfThePlayer()
    {
        Assert.Equal("Dormitori", PlaceNames.Zone("ZoneDormitory", "it"));
        Assert.Equal("Dorms", PlaceNames.Zone("ZoneDormitory", "fr"));
        Assert.Null(PlaceNames.Zone("ZoneSW00", "it"));
        Assert.Equal("Incrocio", PlaceNames.Exit("ex_customs_pmc_crossroads", "Incrocio"));
        Assert.Equal("Milkpp", PlaceNames.Exit("exit_scav_milkpp", "exit_scav_milkpp"));
    }

    [Fact]
    public void PartsOfTheSamePlaceBecomeOne()
    {
        Place Hotel(float x) => new("Hotel", PlaceKind.Area, x, 0f, 0f, 35f);
        var one = Assert.Single(PlaceNames.Merge([Hotel(0f), Hotel(60f)]));
        Assert.Equal((30f, 65f), (one.X, one.Radius));
        Assert.Equal(2, PlaceNames.Merge([Hotel(0f), Hotel(600f)]).Count());
    }

    [Fact]
    public void NamesThatWouldOverlapGiveWay()
    {
        var room = new NameRoom();
        Assert.True(room.Take(0f, 0f, 100f, 20f));
        Assert.False(room.Take(50f, 10f, 100f, 20f));
        Assert.True(room.Take(0f, 20f, 100f, 20f));
    }

    [Theory]
    [InlineData(MapIcon.Player)]
    [InlineData(MapIcon.Mate)]
    [InlineData(MapIcon.Exit)]
    [InlineData(MapIcon.Passage)]
    [InlineData(MapIcon.Trader)]
    public void EveryShapeIsFullInTheMiddleAndClearAtTheCorners(MapIcon icon)
    {
        var points = MapIcons.Draw(icon);
        Assert.Equal(255, points[MapIcons.Size / 2 * MapIcons.Size + MapIcons.Size / 2].Alpha);
        Assert.Equal(0, points[^1].Alpha);
        Assert.Equal(0, points[0].Alpha);
    }

    private static MapGrid Flat(int side)
    {
        var grid = new MapGrid(new MapFrame(0f, 0f, 0f, 1f, 1f, side, side));
        Array.Fill(grid.Top, 10f);
        Array.Fill(grid.Surface, (byte)(14 | MapGrid.Terrain));
        return grid;
    }

    private static void Fill(MapGrid grid, int x, int y, int width, int height, Action<int, int> set)
    {
        for (var i = 0; i < width * height; i++)
        {
            set((y + i / width) * grid.Frame.Columns + x + i % width, i);
        }
    }

    private static (byte, byte, byte) Color(byte[] picture, int cell) => (picture[cell * 4], picture[cell * 4 + 1], picture[cell * 4 + 2]);
}
