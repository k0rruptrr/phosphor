using Phosphor.Core;

namespace Phosphor.Scenes.Tests;

public sealed class PulsarSceneTests
{
    [Fact]
    public void Contract() => SceneContract.VerifyAll(() => new PulsarScene(), "pulsar");

    [Fact]
    public void New_Profiles_Move_Through_A_Centered_Plot()
    {
        const int cols = 110, rows = 50;
        var scene = SceneContract.Make(() => new PulsarScene(), cols, rows, 7);
        var start = SceneContract.Snap(scene, cols, rows);
        scene.Update(1f);
        var later = SceneContract.Snap(scene, cols, rows);

        Assert.True(start.Cells.Count(cell => cell.Fg.R > 100) > 120);
        for (int y = 0; y < rows; y++)
            Assert.Equal(Rgba.Black, start[12, y].Bg);
        Assert.True(start.Cells.Zip(later.Cells).Count(pair => !pair.First.Equals(pair.Second)) > 120);
    }
}
