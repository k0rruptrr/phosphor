using System.Text.Json;
using Phosphor.Core;

namespace Phosphor.Scenes.Tests;

public sealed class SpherefieldSceneTests
{
    [Fact]
    public void Contract() => SceneContract.VerifyAll(() => new SpherefieldScene(), "spherefield");

    [Fact]
    public void Flight_Changes_The_View_And_Keeps_A_Bright_Gate()
    {
        var scene = SceneContract.Make(() => new SpherefieldScene(), 96, 42, 41);
        var start = SceneContract.Snap(scene, 96, 42);
        scene.Update(8f);
        var later = SceneContract.Snap(scene, 96, 42);

        Assert.True(start[48, 17].Fg.B > start[7, 17].Fg.B + 60);
        Assert.True(later[48, 17].Fg.B > later[7, 17].Fg.B + 60);
        Assert.True(start.Cells.Zip(later.Cells).Count(pair => pair.First.Fg != pair.Second.Fg) > 100);
    }

    [Fact]
    public void Gate_Light_Does_Not_Show_Through_Gaps_In_The_Foreground()
    {
        const int cols = 144, rows = 45;
        var scene = SceneContract.Make(() => new SpherefieldScene(), cols, rows, 41, new SceneOptions
        {
            Params = JsonSerializer.SerializeToElement(new { density = 0.65f, sphereSize = 0.6f })
        });
        for (int i = 0; i < 24; i++)
        {
            var grid = SceneContract.Snap(scene, cols, rows);
            Assert.Contains(grid.Cells, cell => cell.Fg.R > 120 || cell.Bg.R > 120);
            Assert.All(grid.Cells.Skip(cols * 33), cell => Assert.True(cell.Fg.R < 110 && cell.Bg.R < 110));
            scene.Update(0.85f);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Stationary_Camera_Only_Responds_To_Audio_When_Enabled(bool audio)
    {
        var options = new SceneOptions { Params = JsonSerializer.SerializeToElement(new { cameraSpeed = 0, audio }) };
        var scene = new SpherefieldScene();
        scene.Init(96, 42, new Random(41), options);
        var start = SceneContract.Snap(scene, 96, 42);

        scene.OnAudio(AudioFrame.Silent with { Active = true, Bass = 1f });
        scene.Update(2f);
        var later = SceneContract.Snap(scene, 96, 42);

        Assert.Equal(audio, later[48, 17].Fg.B > start[48, 17].Fg.B);
        if (!audio) Assert.Equal(start.Cells, later.Cells);
    }
}
