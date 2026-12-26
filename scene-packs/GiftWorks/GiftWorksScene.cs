using Phosphor.Core;
using Phosphor.Scenes;
using static System.MathF;

namespace Phosphor.ScenePacks;

public sealed class GiftWorksScene : IScene, IPreferredRows
{
    public string Id => "giftworks";
    public int PreferredRows => 65;
    private RetroCanvas _c = null!;
    private float _t, _speed, _sx, _sy;
    private static readonly uint[] Wrap = [0xC9324C, 0x089E86, 0xA158AC, 0x2579BA, 0xE36935];
    private static readonly Rgba Ink = Rgba.Hex(0x101829), Brass = Rgba.Hex(0xEBA452),
        Ivory = Rgba.Hex(0xFFF4CA), Steel = Rgba.Hex(0x486070), Pine = Rgba.Hex(0x10605D);

    public void Init(int cols, int rows, Random rng, SceneOptions options)
    {
        _c = new(cols, rows, CanvasMode.HalfBlock);
        _sx = cols / 200f;
        _sy = _c.Height / 100f;
        _speed = Max(0, options.Speed);
        _t = 0;
    }

    public void Update(float dt)
    {
        if (dt > 0 && float.IsFinite(dt)) _t = (_t + dt * _speed) % 12.5f;
    }

    private void Box(float x, float y, float w, float h, Rgba color)
    {
        _c.FillRect((int)Round(x * _sx), (int)Round(y * _sy), (int)Round((x + w) * _sx), (int)Round((y + h) * _sy), color);
    }

    private void Disc(float x, float y, float r, Rgba color)
    {
        for (int i = (int)Floor(-r * _sy); i <= r * _sy; i++)
        {
            float a = Sqrt(Max(0, r * r - i * i / (_sy * _sy)));
            Box(x - a, y + i / _sy, 2 * a, 1 / _sy, color);
        }
    }

    public void Draw(CharGrid grid)
    {
        _c.Clear(Ink);
        for (int y = 0; y < 100; y += 6)
        for (int x = -(y % 12); x < 200; x += 12)
            Box(x, y, 11, 5, Rgba.Hex(0x292738));
        for (int x = 0; x <= 200; x += 40)
        {
            Disc(x, 32, 14, Steel);
            Box(x - 14, 32, 28, 30, Steel);
            Disc(x, 32, 12, Rgba.Hex(0x184267));
            Box(x - 12, 32, 24, 27, Rgba.Hex(0x184267));
            for (int j = 0; j < 18; j++)
                Box(x - 10 + j * 7 % 21, 26 + (j * 11 + _t * 7.2f) % 30, 1, 1, Ivory);
            Box(x - 1, 19, 2, 40, Ink);
            Box(x - 13, 34, 26, 2, Ink);
        }

        // The rollers, belt markings and packages share the same intermittent drive.
        float cycle = _t / 2.5f;
        float phase = cycle - Floor(cycle);
        float move = Math.Clamp((phase - .32f) / .68f, 0, 1);
        float progress = Floor(cycle) + move * move * (3 - 2 * move);
        float rotation = progress * Tau * 1.6f;
        Box(0, 72, 200, 17, Ink);
        Box(0, 72, 200, 2, Brass);
        Box(0, 87, 200, 2, Steel);
        for (int x = 0; x <= 200; x += 10)
        {
            Disc(x, 81, 4, Steel);
            Disc(x, 81, 2, Ink);
            Box(x + 2 * Cos(rotation) - .6f, 80 + 2 * Sin(rotation), 1.5f, 1.5f, Brass);
            Box(x - 10 + progress * 40 % 10, 73, 4, 2, Ivory);
        }

        for (int i = -6; i <= 5; i++)
        {
            float x = 20 + 40 * (i + progress);
            if (x < -18 || x > 218) continue;
            int k = (i + 10) % 5;
            float h = 17 + k % 3 * 3;
            float stage = x + (phase > .16f ? .1f : -.1f);
            Rgba paper = stage > 60 ? Rgba.Hex(Wrap[k]) : Rgba.Hex(0xAE6D42);
            Rgba ribbon = k % 2 == 0 ? Rgba.Hex(0xFFDA63) : Ivory;
            Box(x - 13, 72 - h, 26, h, paper);
            Box(x + 8, 72 - h, 5, h, paper.Scale(.65f));
            if (stage > 60)
                for (int u = -11; u < 8; u += 5)
                for (int v = 4; v < h; v += 5)
                    Box(x + u, 72 - v, 1.5f, 1.5f, Rgba.Lerp(paper, Ivory, .48f));
            Box(x - 14, 71 - h, 28, 4, Rgba.Lerp(paper, Ivory, .18f));
            Box(x - 13, 75 - h, 26, 1, paper.Scale(.55f));
            if (stage < 100) continue;
            Box(x - 3, 71 - h, 4, h + 1, ribbon);
            Box(x - 13, 71 - h * .42f, 26, 3, ribbon);
            if (stage < 140) continue;
            for (int j = -1; j <= 1; j += 2)
            {
                Disc(x - 1 + j * 4, 68 - h, 4, ribbon);
                Disc(x - 1 + j * 4, 68 - h, 2, Ink);
            }
            Disc(x - 1, 70 - h, 2.5f, ribbon);
        }

        float drop = Sin(PI * Min(1, phase / .32f));
        for (int x = 60; x <= 140; x += 40)
        {
            float top = 29 + 15 * drop;
            Box(x - 4, 5, 8, top, Steel);
            Box(x - 2, 5, 2, top, Ivory);
            Box(x - 9, 10, 18, 14, Pine);
            Box(x - 9, 21, 18, 3, Brass);
            Box(x - 14, top, 28, 6, Rgba.Hex(0xB43238));
            for (int j = -12; j < 14; j += 6) Box(x + j, top, 3, 6, Ivory);
            Box(x - 15, top + 6, 30, 2, Brass);
            Disc(x, 15, 3, drop > .5f ? Ivory : Rgba.Hex(0x50FEBC));
        }
        Box(0, 0, 200, 8, Pine);
        Box(0, 8, 200, 2, Brass);
        for (int i = 0; i < 25; i++) Disc(4 + i * 8, 4, 1.8f, Ivory.Scale(.7f + .3f * Sin(_t * 4 * PI + i)));
        _c.Present(grid);
    }
}
