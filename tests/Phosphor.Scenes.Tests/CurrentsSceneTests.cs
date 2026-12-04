using System.Text.Json;
using Phosphor.Core;

namespace Phosphor.Scenes.Tests;

public sealed class CurrentsSceneTests
{
    [Fact]
    public void Contract() => SceneContract.VerifyAll(() => new CurrentsScene(), "currents");

    [Fact]
    public void Vortices_Bend_The_Downstream_Lines()
    {
        var smooth = Render(0f);
        var swirling = Render(1f);

        Assert.Equal(smooth[10, 10], swirling[10, 10]);
        Assert.True(smooth.Cells.Zip(swirling.Cells).Count(pair => !pair.First.Equals(pair.Second)) > 100);
        var center = swirling[66, 30].Fg;
        Assert.True(center.R > 105 && Math.Abs(center.R - center.G) < 30 && Math.Abs(center.R - center.B) < 35);
    }

    private static CharGrid Render(float wake)
    {
        var scene = new CurrentsScene();
        scene.Init(120, 50, new Random(7), new SceneOptions { Params = JsonSerializer.SerializeToElement(new { wake }) });
        scene.Update(0.35f);
        return SceneContract.Snap(scene, 120, 50);
    }
}
