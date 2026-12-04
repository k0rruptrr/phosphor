using Phosphor.Core;

namespace Phosphor.Scenes.Tests;

public sealed class PrismSceneTests
{
    [Fact]
    public void Contract() => SceneContract.VerifyAll(() => new PrismScene(), "prism");

    [Fact]
    public void White_Light_Enters_And_Red_Leaves_Above_Violet()
    {
        const int cols = 120, rows = 60;
        var scene = SceneContract.Make(() => new PrismScene(), cols, rows, 7);
        var grid = SceneContract.Snap(scene, cols, rows);
        var input = Column(grid, 12);
        var output = Column(grid, cols - 8);

        Assert.Contains(input, color => color.R > 105 && color.G > 105 && color.B > 105);
        int red = Array.FindIndex(output, color => color.R > 130 && color.R - color.G > 65 && color.R - color.B > 65);
        int violet = Array.FindLastIndex(output, color => color.B > 90 && color.B - color.G > 38 && color.R - color.G > 24);
        Assert.InRange(red, 0, output.Length - 1);
        Assert.True(violet > red + 3);
    }

    private static Rgba[] Column(CharGrid grid, int x) =>
        Enumerable.Range(0, grid.Rows).SelectMany(y => new[] { grid[x, y].Fg, grid[x, y].Bg }).ToArray();
}
