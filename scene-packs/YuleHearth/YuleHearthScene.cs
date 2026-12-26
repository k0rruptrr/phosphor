using Phosphor.Core;
using Phosphor.Scenes;
using static System.MathF;

namespace Phosphor.ScenePacks;

public sealed class YuleHearthScene : IScene, IPreferredRows
{
    public string Id => "yulehearth";
    public int PreferredRows => 104;

    private RetroCanvas _c = null!;
    private float _t, _speed, _aspect, _size;

    public void Init(int cols, int rows, Random rng, SceneOptions options)
    {
        _c = new(cols, rows, CanvasMode.HalfBlock);
        _aspect = options.CellAspect is >= .25f and <= 8f ? options.CellAspect * .5f : .9f;
        _size = Min(_c.Width / 1.34f, _c.Height * _aspect);
        _speed = float.IsFinite(options.Speed) ? Math.Clamp(options.Speed, 0, 8) : 1;
        _t = 0;
    }

    public void Update(float dt)
    {
        if (dt > 0 && float.IsFinite(dt)) _t += dt * _speed;
    }

    public void Draw(CharGrid grid)
    {
        float flicker = .92f + .06f * Sin(7 * _t) + .045f * Cos(11 * _t);
        for (int y = 0; y < _c.Height; y++)
        for (int x = 0; x < _c.Width; x++)
        {
            float u = (x - .5f * _c.Width) / _size;
            float v = .5f + (y - .5f * _c.Height) * _aspect / _size;
            float a = Abs(u);
            float glow = flicker / (1 + 6 * u * u + 5 * (v - .7f) * (v - .7f));
            var color = Rgba.Lerp(Rgba.Hex(0x110D1E), Rgba.Hex(0x913928), glow);
            if (v > .9f)
            {
                float plank = Abs(IEEERemainder(a / (v - .56f), .39f));
                color = Rgba.Hex(0xCA6737).Scale(glow * (plank < .009f ? .17f : .58f + .1f * Sin(412 * plank + 8 * v)));
            }
            else if (a < .58f)
            {
                int row = (int)Floor(v / .072f);
                float bx = a / .18f + (row & 1) * .5f;
                float by = v / .072f - row;
                float brick = .85f + .15f * Cos(7 * row + 13 * Floor(bx));
                if (bx - Floor(bx) < .035f || by < .09f) brick = .35f;
                else if (by < .16f) brick = 1.2f;
                color = Rgba.Hex(0xC45538).Scale(glow * brick);
                if (a < .422f && v > .282f + .56f * a * a)
                {
                    color = Rgba.Hex(0xFF6015).Scale(.025f + .44f * Exp(-9 * a * a - 14 * (v - .79f) * (v - .79f)) * flicker);
                    color = Fire(u, .81f - v, color);
                }
            }

            if (a < .64f && v > .16f && v < .255f)
                color = Rgba.Hex(0xAA5736).Scale(v < .175f ? 1.4f : v < .225f ? .8f + .11f * Sin(v * 590 + u * 6) : .36f);
            if (a < .63f && v > .858f && v < .924f)
                color = Rgba.Hex(0xB75637).Scale(glow * (v < .875f ? 1.28f : .4f));
            if (a < .64f && v > .055f && v < .24f)
            {
                float garland = .123f + .022f * Cos(u * 22);
                float leaf = Abs(v - garland);
                if (leaf < .044f + .015f * Cos(204 * u + leaf * 92))
                    color = Rgba.Hex(0x21855B).Scale(.6f + .23f * Sin(235 * u + v * 73) + .24f * Cos(v * 123));
                float bulb = IEEERemainder(u, .075f);
                float d = bulb * bulb + (v - garland) * (v - garland);
                if (d < .00024f) color = Rgba.Hex(Cos(u * 42) > 0 ? 0xFFC961u : 0xE63336u);
                if (d < .00006f) color = Rgba.Hex(0xFFF0AE).Scale(.83f + .17f * Sin(3 * _t + u * 22));
            }

            if (v > .205f && v < .54f && a > .24f)
            {
                float h = v - .225f;
                float s = a - .437f + h * (.17f + .045f * Sin(2 * _t + 4 * u));
                float toe = (s + .064f) * (s + .064f) + (h - .216f) * (h - .216f);
                float heel = s * s + (h - .208f) * (h - .208f);
                if (Abs(s) < .058f && h < .21f || toe < .0042f || heel < .0035f)
                {
                    var wool = Rgba.Hex(u < 0 ? 0xE12734u : 0x11906Au);
                    if (h < .052f || s < -.096f || h > .19f && s > .033f ||
                        Abs(h - .116f - .015f * Cos(s * 130)) < .008f || Abs(h - .079f) < .005f)
                        wool = Rgba.Hex(0xFFEABF);
                    color = wool.Scale(.86f + .1f * Cos(s * 43) + .06f * Sin(321 * s));
                }
                if (h < .05f && Abs(s) < .07f) color = Rgba.Hex(0xFFE2B1);
            }
            _c.Set(x, y, color);
        }

        for (int i = 0; i < 38; i++)
        {
            float age = (i * .618f + _t * (.29f + i % 5 * .052f)) % 1;
            float x = .23f * Sin(i * 7) + .045f * Sin(i + 8 * age);
            float y = .746f - age * .44f;
            _c.Set((int)(_c.Width * .5f + x * _size), (int)(_c.Height * .5f + (y - .5f) * _size / _aspect),
                Rgba.Hex(0xFFE281).Scale(1 - .83f * age));
        }
        _c.Present(grid);
    }

    private Rgba Fire(float x, float h, Rgba background)
    {
        if (h < -.05f || h > .49f) return background;
        float wavy = x + h * (.14f * Sin(23 * h - _t * 5) + .08f * Cos(32 * x + 7 * _t));
        float fuel = .31f - .58f * Abs(wavy) + .055f * Sin(18 * wavy + _t * 4)
            + .085f * Cos(53 * wavy - 2 * _t) + .041f * Sin(86 * wavy + 3 * _t);
        float heat = (fuel - h) * 4.3f;
        var color = background;
        if (heat > 0 && Abs(x) < .32f)
        {
            color = Rgba.Lerp(Rgba.Hex(0xDC3011), Rgba.Hex(0xFFB217), Min(1, heat * 1.4f));
            if (heat > .72f) color = Rgba.Lerp(color, Rgba.Hex(0xFFFFC4), Min(1, (heat - .72f) * 1.5f));
        }
        if (h > .16f) return color;
        for (int side = -1; side <= 1; side += 2)
        {
            float u = x * side, v = h - .037f + .19f * u;
            if (u > -.286f && u < .285f && Abs(v) < .042f)
            {
                float bark = Sin(v * 550 + 3 * Sin(u * 33)) + .5f * Cos(u * 86);
                color = Rgba.Hex(0x632523).Scale(.7f + .29f * bark);
                if (bark > 1.2f || v > .035f) color = Rgba.Hex(0xFF6423).Scale(.76f + .24f * Sin(_t * 7 + 42 * u));
            }
            float end = Sqrt((u - .285f) * (u - .285f) * 1.6f + v * v);
            if (end < .043f) color = Rgba.Hex(0xC7733D).Scale(.75f + .21f * Cos(end * 470));
        }
        return color;
    }
}
