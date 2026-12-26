using Phosphor.Core;
using Phosphor.Scenes;
using static System.MathF;

namespace Phosphor.ScenePacks;

public sealed class BaubleWaltzScene : IScene, IPreferredRows
{
    public string Id => "baublewaltz";
    public int PreferredRows => 108;

    private static readonly uint[] Enamel = [0x0AA79B, 0xEC913F, 0xD11843, 0x7661D1, 0x148EAD];
    private static readonly Rgba Gold = Rgba.Hex(0xFFDA83);
    private RetroCanvas _c = null!;
    private float _t, _speed, _aspect;

    public void Init(int cols, int rows, Random rng, SceneOptions options)
    {
        _c = new(cols, rows, CanvasMode.HalfBlock);
        _aspect = options.CellAspect is >= .25f and <= 8f ? options.CellAspect * .5f : .9f;
        _speed = float.IsFinite(options.Speed) ? Math.Clamp(options.Speed, 0, 8) : 1;
        _t = 0;
    }

    public void Update(float dt)
    {
        if (dt > 0 && float.IsFinite(dt)) _t += dt * _speed;
    }

    public void Draw(CharGrid grid)
    {
        float height = _c.Height * _aspect;
        for (int y = 0; y < _c.Height; y++)
        for (int x = 0; x < _c.Width; x++)
        {
            float u = x / (float)_c.Width, v = y / (float)_c.Height;
            float pleat = .5f + .5f * Cos(u * 71 + 2 * Sin(u * 23) + v * v);
            var damask = Rgba.Lerp(Rgba.Hex(0x100F21), Rgba.Hex(0x55233D), pleat * (.32f + v * .68f));
            if (v > .92f && (Abs(v - .954f) < .004f || Abs(v - .93f) < .007f * (1 + Cos(48 * Tau * u))))
                damask = Gold.Scale(.5f);
            _c.Set(x, y, damask);
        }
        for (int i = 0; i < 90; i++)
        {
            int x = (int)(_c.Width * (i * .618034f % 1)), y = (int)(_c.Height * (i * .43577f % .91f));
            float shimmer = .55f + .45f * Sin(_t * 1.9f + i);
            _c.Set(x, y, Gold.Scale(shimmer));
            if (shimmer < .94f) continue;
            for (int j = -2; j <= 2; j++)
            {
                var c = Gold.Scale(1 - .36f * Abs(j));
                _c.Set(x, y + j, c);
                _c.Set(x + j, y, c);
            }
        }
        int count = _c.Width < height * 1.1f ? 3 : 5;
        float spacing = Min(_c.Width / (float)count, .42f * height);
        for (int k = -count / 2; k <= count / 2; k++)
        {
            int i = k + 2;
            float pivot = _c.Width * .5f + spacing * k;
            float radius = spacing * (k == 0 ? .438f : .36f);
            float length = height * (k == 0 ? .68f : Abs(k) == 1 ? .36f : .55f);
            // Small-angle pendulums with a common impulse and unequal periods.
            float angle = Min(.26f, .19f * spacing / length) * Sin(1.52f * _t * Sqrt(height / length) + i * .91f);
            float cx = pivot + length * Sin(angle), cy = length * Cos(angle);
            for (int y = 0; y * _aspect < cy; y++)
                _c.Set((int)Round(pivot + y * _aspect * Tan(angle)), y, Gold.Scale(y % 4 == 0 ? .9f : .52f));

            var tint = Rgba.Hex(Enamel[i]);
            float spin = .58f * Sin(_t * .83f + i);
            for (int y = (int)((cy - 1.3f * radius) / _aspect); y * _aspect <= cy + radius; y++)
            for (int x = (int)(cx - radius); x <= cx + radius; x++)
            {
                float u = (x - cx) / radius, v = (y * _aspect - cy) / radius;
                float lat = v * Cos(angle) - u * Sin(angle), lon = u * Cos(angle) + v * Sin(angle);
                float d = 1 - u * u - v * v;
                if (d < 0)
                {
                    if (Abs(lon) < .19f && lat < 0 && lat > -1.17f)
                        _c.Set(x, y, Gold.Scale(.78f + .22f * Sin(lon * 64)));
                    continue;
                }

                float z = Sqrt(d);
                float a = Atan2(lon, z) + spin;
                float petal = Abs(IEEERemainder(a * 6, Tau)) / PI;
                float band = Abs(lat - .105f * z);
                bool trim = Abs(band - .39f) < .036f || Abs(band - .48f) < .018f;
                bool pattern = (i % 3) switch
                {
                    0 => Abs(band - .33f * petal) < .048f || band < .06f,
                    1 => band < .105f + .105f * Cos(12 * a) || Abs(band - .26f) < .033f,
                    _ => Abs(band + petal * .5f - .32f) < .06f || band + petal * .43f < .14f
                };
                float light = .26f + .55f * z - .24f * u - .26f * v + .35f * Pow(1 - z, 3);
                var color = (trim || pattern ? Gold : tint).Scale(light);
                float dx = u + .36f + .04f * Cos(_t + i), dy = v + .49f;
                float shine = Exp(-26 * (dx * dx + dy * dy)) * .62f;
                if (Abs(dx + .32f * dy) < .078f && Abs(dy) < .13f) shine = .96f;
                if (Abs(z - .31f) < .032f && v > .32f) shine = .46f;
                _c.Set(x, y, Rgba.Lerp(color, Rgba.Hex(0xFFFCE0), shine));
            }
        }
        _c.Present(grid);
    }
}
