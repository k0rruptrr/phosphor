using Phosphor.Core;
using Phosphor.Scenes;
using static System.MathF;

namespace Phosphor.ScenePacks;

public sealed class IceRinkScene : IScene, IPreferredRows
{
    public string Id => "icerink";
    public int PreferredRows => 68;
    private RetroCanvas _c = null!;
    private float _speed, _t, _unit;
    private Rgba[] _landscape = [];
    private static readonly Rgba Snow = Rgba.Hex(0xD7FDFF), Ink = Rgba.Hex(0x0F1A3B);
    private static readonly uint[] Lights = [0xFFE68C, 0xFF6854, 0x84FFF2, 0xFFA4BF];

    public void Init(int cols, int rows, Random rng, SceneOptions options)
    {
        _c = new(cols, rows, CanvasMode.HalfBlock);
        _unit = Max(.53f, Min(cols / 108f, _c.Height / 88f));
        _speed = Max(0, options.Speed);
        _t = 0;
        int bank = (int)(_c.Height * .34f);
        for (int y = 0; y < _c.Height; y++)
        {
            var c = y < bank ? Rgba.Lerp(Ink, Rgba.Hex(0xA75B84), (float)y / bank)
                : Rgba.Lerp(Rgba.Hex(0x85BDD9), Rgba.Hex(0x133564), (float)(y - bank) / (_c.Height - bank));
            _c.FillRect(0, y, cols, y + 1, c);
        }
        for (int i = 0; i < cols; i++)
        {
            int x = rng.Next(cols), y = rng.Next(bank, _c.Height);
            _c.FillRect(x, y, x + rng.Next(1, 13), y + 1, Rgba.Lerp(_c.Get(x, y), Snow, .13f));
        }
        for (int x = 0; x < cols; x += rng.Next(5, 14))
        {
            int h = rng.Next(4, Math.Max(5, bank));
            for (int y = 0; y < h; y++)
            {
                int half = (int)(y * .21f + y % 6 * .39f);
                _c.FillRect(x - half, bank - h + y, x + half + 1, bank - h + y + 1, Rgba.Hex(0x10364B));
                _c.Set(x - half, bank - h + y, Snow.Scale(.72f));
            }
        }
        _c.FillRect(0, bank - 2, cols, bank, Snow);
        _landscape = (Rgba[])_c.Pixels.Clone();
    }

    public void Update(float dt)
    {
        if (dt > 0 && float.IsFinite(dt)) _t = (_t + dt * _speed) % (Tau * 50);
    }

    public void Draw(CharGrid grid)
    {
        _landscape.CopyTo(_c.Pixels, 0);
        int span = Math.Max(8, _c.Width / 4);
        for (int x = 0; x < _c.Width; x++)
        {
            float u = x % span / (float)span;
            int y = (int)(_c.Height * (.05f + .39f * u * (1 - u)));
            if (x % span == 0) _c.FillRect(x, y - 2, x + 2, (int)(_c.Height * .34f), Ink);
            _c.Set(x, y, Ink);
            if (x % 5 != 2) continue;
            var light = Rgba.Hex(Lights[(x / 5) % 4]).Scale(.85f + .15f * Sin(_t * 3 + x));
            _c.FillRect(x, y + 1, x + 2, y + 4, light);
            for (int j = (int)(_c.Height * .35f); j < _c.Height * .62f; j += 3)
            {
                int a = x + (int)(2 * Sin(_t + j * x));
                _c.Set(a, j, Rgba.Lerp(_c.Get(a, j), light, .37f));
            }
        }
        for (int k = 0; k < 2; k++)
        {
            var prev = Position(_t - 8, k);
            for (int i = 1; i <= 300; i++)
            {
                var p = Position(_t - 8 + 8f * i / 300, k);
                Line(prev.x, prev.y, p.x, p.y, Rgba.Lerp(_c.Get((int)p.x, (int)p.y), Snow, i * .0028f));
                prev = p;
            }
        }
        int back = Position(_t, 0).y < Position(_t, 1).y ? 0 : 1;
        Skater(back);
        Skater(1 - back);
        for (int i = 0; i < _c.Width / 2; i++)
            _c.Set((int)(i * 27.8f + 6 + 6 * Sin(i + _t)) % _c.Width, (int)(i * 91.7f + _t * (5 + i % 8)) % _c.Height, Snow);
        _c.Present(grid);
    }

    private (float x, float y) Position(float time, int k)
    {
        float a = time * .6f + k * PI;
        return ((.5f + .39f * Sin(a)) * _c.Width, (.672f + .165f * Sin(2 * a) + .085f * Cos(a)) * _c.Height);
    }

    private void Skater(int k)
    {
        var (x, y) = Position(_t, k);
        float d = Position(_t + .05f, k).x > x ? 1 : -1;
        float s = _unit * (.57f + y / _c.Height * .66f);
        float stride = Sin(_t * 4 + k);
        var coat = Rgba.Hex(k == 0 ? 0xFF354Du : 0xFFAF25u);
        void Stroke(float a, float b, float c, float e, Rgba color) =>
            Line(x + d * a * s, y - b * s, x + d * c * s, y - e * s, color);

        Stroke(-5, -1, 4, -1, Rgba.Hex(0x27517B));
        Stroke(0, 0, 1, 4, Ink);
        Stroke(1, 4, -1, 7, Ink);
        Stroke(-1, 7, -6, 4 + 2 * stride, Ink);
        Stroke(-1, 0, 2, 0, Snow);
        Stroke(-7, 4 + 2 * stride, -5, 4 + 2 * stride, Snow);
        Stroke(0, 11, 6, 11 + stride, coat);
        Stroke(0, 11, -6, 10 - stride, coat);
        for (int i = -2; i <= 2; i++)
            Stroke(i - 1, 6, i * .6f + 1, 12, coat.Scale(.84f + i * .08f));
        Stroke(1, 12, -6, 13 + stride, Snow);
        Stroke(-6, 13 + stride, -9, 12, Snow);
        for (int i = 0; i < 3; i++) Stroke(0, 13 + i, 3, 13 + i, Rgba.Hex(0xFFCC9B));
        Stroke(-1, 15, 3, 15, Ink);
        Stroke(0, 16, 2, 16, coat);
        Stroke(1, 17, 1, 18, Snow);
    }

    private void Line(float x, float y, float u, float v, Rgba color)
    {
        int n = Math.Max(1, (int)Ceiling(Max(Abs(x - u), Abs(y - v))));
        for (int i = 0; i <= n; i++)
            _c.Set((int)Round(x + (u - x) * i / n), (int)Round(y + (v - y) * i / n), color);
    }
}
