using System.Text.Json;
using Phosphor.Core;

namespace Phosphor.Scenes.Tests;

public sealed class MotivationSceneTests
{
    private const int Cols = 120, Rows = 56;
    private static readonly AudioFrame Music = AudioFrame.Silent with { Active = true, Bpm = 120f };

    [Fact]
    public void Contract() => SceneContract.VerifyAll(() => new MotivationScene(), "motivation");

    [Fact]
    public void Repeating_Staircase_Keeps_The_Ball_Moving_Forward_Across_Long_Porches()
    {
        var scene = Create(arrow: true);
        long step = 0;
        double origin = 0, lastZ = scene.BallPosition.Z;
        float distanceAcrossPorch = 0f;
        for (int frame = 0; frame < 7200; frame++)
        {
            float before = scene.BallPosition.Z;
            scene.Update(SceneContract.Dt);
            Assert.InRange(scene.StepIndex - step, 0L, 2L);
            if (scene.StepIndex == step && MotivationScene.TreadDepth(step) >= 7f)
                distanceAcrossPorch = MathF.Max(distanceAcrossPorch, scene.BallPosition.Z);
            while (step < scene.StepIndex) origin += MotivationScene.TreadDepth(step++);
            double z = origin + scene.BallPosition.Z;
            Assert.True(z > lastZ, $"frame={frame}, step={step}, local Z {before:F4} → {scene.BallPosition.Z:F4}");
            lastZ = z;
        }

        Assert.True(step > 100);
        Assert.True(distanceAcrossPorch > 6f);
        for (int i = -20; i <= 20; i++)
            Assert.Equal(MotivationScene.TreadDepth(i), MotivationScene.TreadDepth(i + MotivationScene.StepsPerSection));
    }

    [Fact]
    public void Ball_Compresses_Then_Rebounds_After_Contact()
    {
        var scene = Create(arrow: true);
        var restingHeight = scene.BallPosition.Y;
        for (int frame = 0; frame < 100 && scene.StepIndex == 0; frame++) scene.Update(SceneContract.Dt);
        Assert.True(scene.StepIndex > 0);

        var poses = new List<(float Scale, float Height)>();
        for (int frame = 0; frame < 12; frame++)
        {
            poses.Add((scene.BallScaleY, scene.BallPosition.Y));
            scene.Update(SceneContract.Dt);
        }
        int squash = poses.FindIndex(p => p.Scale < 0.8f);
        Assert.True(squash >= 0);
        Assert.Contains(poses.Skip(squash + 1), p => p.Height > restingHeight + 0.10f);
    }

    [Fact]
    public void BeatSync_Waits_For_Beat_Then_Launches_And_Recovers_In_Silence()
    {
        var scene = Create(arrow: true, beatSync: true);
        var rest = SceneContract.Snap(scene, Cols, Rows);

        Tick(scene, 18, Music);
        Assert.Equal(rest.Cells, SceneContract.Snap(scene, Cols, Rows).Cells);

        scene.OnAudio(Music with { Beat = true });
        scene.Update(SceneContract.Dt);
        Tick(scene, 10, Music);
        Assert.True(BallCenter(SceneContract.Snap(scene, Cols, Rows)).Y < BallCenter(rest).Y - 3f);

        Tick(scene, 32, Music);
        var landed = SceneContract.Snap(scene, Cols, Rows);
        Tick(scene, 18, AudioFrame.Silent);
        Assert.True(BallCenter(SceneContract.Snap(scene, Cols, Rows)).Y < BallCenter(landed).Y - 3f);
    }

    [Fact]
    public void Arrow_Is_Behind_The_Ball_Without_Moving_It()
    {
        var marked = Create(arrow: true);
        var plain = Create(arrow: false);
        Tick(marked, 34, AudioFrame.Silent);
        Tick(plain, 34, AudioFrame.Silent);
        var withArrow = SceneContract.Snap(marked, Cols, Rows);
        var without = SceneContract.Snap(plain, Cols, Rows);

        var ball = BallCenter(withArrow);
        var changed = Enumerable.Range(0, withArrow.Cells.Length)
            .Where(i => !withArrow.Cells[i].Equals(without.Cells[i])).Select(i => i % Cols).ToArray();
        Assert.True(changed.Length >= 10);
        Assert.All(changed, x => Assert.True(x < ball.X));
        Assert.Equal(ball, BallCenter(without));
    }

    private static MotivationScene Create(bool arrow, bool beatSync = false)
    {
        var scene = new MotivationScene();
        scene.Init(Cols, Rows, new Random(7), new SceneOptions { Params = JsonSerializer.SerializeToElement(new { arrow, beatSync }) });
        return scene;
    }

    private static void Tick(MotivationScene scene, int frames, AudioFrame audio)
    {
        for (int frame = 0; frame < frames; frame++)
        {
            scene.OnAudio(audio);
            scene.Update(SceneContract.Dt);
        }
    }

    private static (double X, double Y) BallCenter(CharGrid grid)
    {
        var pixels = grid.Cells.SelectMany((cell, i) => new[]
            {
                (Color: cell.Fg, X: i % Cols, Y: 2 * (i / Cols)),
                (Color: cell.Bg, X: i % Cols, Y: 2 * (i / Cols) + 1),
            })
            .Where(p => p.Color.R > 140 && p.Color.R > 1.4f * p.Color.G && p.Color.B < 90)
            .ToArray();
        return (pixels.Average(p => p.X), pixels.Average(p => p.Y));
    }
}
