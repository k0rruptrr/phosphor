using System.Text.Json;
using Phosphor.Core;

namespace Phosphor.Scenes.Tests;

public sealed class PuppetfieldSceneTests
{
    [Fact]
    public void Contract() => SceneContract.VerifyAll(() => new PuppetfieldScene(), "puppetfield");

    [Fact]
    public void Flight_Moves_The_Bright_Headstones()
    {
        var scene = SceneContract.Make(() => new PuppetfieldScene(), 120, 45, 7);
        var start = SceneContract.Snap(scene, 120, 45);
        scene.Update(6f);
        var later = SceneContract.Snap(scene, 120, 45);

        Assert.True(start.Cells.Count(c => c.Fg.G > 145) > 60);
        Assert.True(later.Cells.Count(c => c.Fg.G > 145) > 60);
        Assert.True(start.Cells.Zip(later.Cells).Count(pair => (pair.First.Fg.G > 145) != (pair.Second.Fg.G > 145)) > 100);
    }

    [Fact]
    public void Threads_Change_The_Sky_Above_The_Field()
    {
        var off = Render(0f);
        var on = Render(1f);
        Assert.True(off.Cells.Take(120 * 19).Zip(on.Cells).Count(pair => pair.First.Fg != pair.Second.Fg) > 20);
        Assert.Equal(off[119, 44], on[119, 44]);
    }

    private static CharGrid Render(float threads)
    {
        var scene = new PuppetfieldScene();
        scene.Init(120, 45, new Random(7), new SceneOptions { Params = JsonSerializer.SerializeToElement(new { threads }) });
        return SceneContract.Snap(scene, 120, 45);
    }
}
