using Phosphor.Core;
using Phosphor.Scenes;
using static System.MathF;

namespace Phosphor.ScenePacks;

public sealed class FrostLaceScene : IScene, IPreferredRows
{
    public string Id => "frostlace";
    public int PreferredRows => 112;

    private RetroCanvas _c = null!;
    private float _t, _speed, _aspect, _size;
    private Rgba[] _glass = [];

    public void Init(int cols, int rows, Random rng, SceneOptions options)
    {
        _c = new(cols, rows, CanvasMode.HalfBlock);
        _aspect = options.CellAspect is >= .25f and <= 8f ? options.CellAspect * .5f : .9f;
        _size = Min(_c.Width, _c.Height * _aspect);
        _speed = float.IsFinite(options.Speed) ? Math.Clamp(options.Speed, 0, 8) : 1;
        _t = 0;
        // Out-of-focus holiday lights behind the pane.
        for (int y = 0; y < _c.Height; y++)
        for (int x = 0; x < _c.Width; x++)
        {
            float v = y / (float)_c.Height;
            float shimmer = .045f * rng.NextSingle() + .08f * Sin(x * .07f + v * 4);
            _c.Set(x, y, Rgba.Lerp(Rgba.Hex(0x071630), Rgba.Hex(0x176495), v * .72f + shimmer));
        }
        for (int i = 0; i < 70; i++)
        {
            float cx = rng.NextSingle() * _c.Width;
            float cy = _c.Height * (.65f + .22f * Sin(cx * .028f) + rng.NextSingle() * .33f);
            float radius = _size * (.018f + rng.NextSingle() * .059f);
            var light = Rgba.Hex((i % 4) switch { 0 => 0xFEAE54u, 1 => 0xFB7361u, 2 => 0x53D7CAu, _ => 0xFFDB99u });
            for (int y = Math.Max(0, (int)(cy - radius / _aspect)); y < _c.Height && y < cy + radius / _aspect; y++)
            for (int x = Math.Max(0, (int)(cx - radius)); x < _c.Width && x < cx + radius; x++)
            {
                float dx = x - cx, dy = (y - cy) * _aspect;
                float d = Sqrt(dx * dx + dy * dy) / radius;
                if (d < 1) _c.Set(x, y, Rgba.Lerp(_c.Get(x, y), light, .32f * Math.Clamp((1 - d) * 6, 0, 1)));
            }
        }
        _glass = (Rgba[])_c.Pixels.Clone();
    }

    public void Update(float dt)
    {
        if (dt > 0 && float.IsFinite(dt)) _t += dt * _speed;
    }

    public void Draw(CharGrid grid)
    {
        _glass.CopyTo(_c.Pixels, 0);
        for (int i = 0; i < 100; i++)
        {
            float phase = _t * .041f + i * .35783f;
            int x = (int)((i * .618034f % 1) * _c.Width + 7 * Sin(phase * 7));
            int y = (int)((phase % 1) * _c.Height);
            _c.Set(x, y, Rgba.Hex(0x7DA4C0));
        }

        // Offset the freeze/thaw cycle so the entire pane never clears at once.
        int fringe = Math.Clamp((int)(_c.Width * 5 / _size), 5, 28);
        for (int i = 0; i < fringe; i++)
        {
            float x = (i + .5f) * _c.Width / fringe;
            Flake(x, .015f * _c.Height, .18f, i + 3);
            Flake(x, .99f * _c.Height, .16f, i + 11);
        }
        Flake(.09f * _c.Width, .56f * _c.Height, .28f, 4);
        Flake(.88f * _c.Width, .35f * _c.Height, .32f, 9);
        Flake(.69f * _c.Width, .74f * _c.Height, .21f, 7);
        Flake(.32f * _c.Width, .32f * _c.Height, .19f, 6);
        Flake(.48f * _c.Width, .5f * _c.Height, .395f, 0);
        _c.Present(grid);
    }

    private void Flake(float x, float y, float scale, int seed)
    {
        float cycle = (_t * .047f + seed * .373f + .31f) % 1;
        float growth = Math.Clamp(Min(cycle * 2.2f, (1 - cycle) * 4.8f), 0, 1);
        if (seed == 0) growth = .32f + .68f * growth;
        for (int i = 0; i < 6; i++)
        {
            float angle = seed * 1.29f + i * PI / 3 - PI * .5f;
            Branch(x, y, angle, scale * _size, growth, 0, seed);
        }
    }

    private void Branch(float x, float y, float angle, float length, float growth, int depth, int seed)
    {
        if (growth <= 0 || length < 1) return;
        float dx = Cos(angle), dy = Sin(angle) / _aspect;
        float end = length * Min(1, growth);
        int steps = Math.Max(1, (int)Ceiling(end * Max(1, 1 / _aspect)));
        for (int i = 0; i <= steps; i++)
        {
            float along = end * i / steps;
            int px = (int)Round(x + dx * along), py = (int)Round(y + dy * along);
            float glint = .5f + .5f * Cos(along * .21f - _t * 2.3f + seed + depth);
            var ice = Rgba.Lerp(Rgba.Hex(0x68AFDB), Rgba.Hex(0xEEFFFF), .7f + .3f * glint - .27f * depth);
            if (depth == 0 && length > 38)
            {
                _c.Set(px + 1, py, Rgba.Hex(0x5296C7));
                _c.Set(px, py + 1, Rgba.Hex(0x72C7FA));
            }
            _c.Set(px, py, ice);
        }
        if (depth == 2 || length < 6) return;
        int forks = depth == 0 ? 6 : 3;
        for (int k = 1; k <= forks; k++)
        {
            float at = k / (forks + 1f);
            if (at >= growth) break;
            float ratio = (.4f + .12f * Sin(seed + 2 * k)) * (1 - .68f * at);
            for (int sign = -1; sign <= 1; sign += 2)
                Branch(x + dx * at * length, y + dy * at * length, angle + sign * PI / 3,
                    ratio * length, (growth - at) / ratio, depth + 1, seed);
        }
    }
}
