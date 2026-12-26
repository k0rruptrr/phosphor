using Phosphor.Core;
using Phosphor.Scenes;
using static System.MathF;

namespace Phosphor.ScenePacks;

public sealed class TinselTreeScene : IScene, IPreferredRows, IAudioReactive
{
    public string Id => "tinseltree";
    public int PreferredRows => 110;

    private static readonly uint[] Bulbs = [0xFF465F, 0xFFCB45, 0x79DFFF, 0xFF8065, 0xE996FF];
    private readonly (float X, float Y, float Speed)[] _snow = new (float, float, float)[180];
    private RetroCanvas _c = null!;
    private float _aspect, _size, _speed, _t, _flash;

    public void Init(int cols, int rows, Random rng, SceneOptions options)
    {
        _c = new(cols, rows, CanvasMode.HalfBlock);
        _aspect = options.CellAspect is >= .25f and <= 8f ? options.CellAspect * .5f : .9f;
        _size = Min(_c.Width * 1.24f, _c.Height * _aspect);
        _speed = float.IsFinite(options.Speed) ? Math.Clamp(options.Speed, 0, 8) : 1;
        _t = _flash = 0;
        for (int i = 0; i < _snow.Length; i++)
            _snow[i] = (rng.NextSingle(), rng.NextSingle(), .026f + rng.NextSingle() * .036f);
    }

    public void OnAudio(in AudioFrame audio)
    {
        if (audio.Active && audio.Beat) _flash = 1;
    }

    public void Update(float dt)
    {
        if (!(dt > 0 && float.IsFinite(dt))) return;
        _t += dt * _speed;
        _flash *= Exp(-5 * dt);
    }

    private int X(float x) => (int)Round(_c.Width * .5f + x * _size);
    private int Y(float y) => (int)Round(_c.Height * .5f + (y - .5f) * _size / _aspect);

    public void Draw(CharGrid grid)
    {
        for (int y = 0; y < _c.Height; y++)
        for (int x = 0; x < _c.Width; x++)
        {
            float u = (x - _c.Width * .5f) / _size, v = .5f + (y - _c.Height * .5f) * _aspect / _size;
            float horizon = .89f + .026f * Sin(7 * u) - .08f * u * u;
            var sky = Rgba.Lerp(Rgba.Hex(0x070F25), Rgba.Hex(0x255579), Clamp01(v - .45f * Abs(u)));
            if (v > horizon)
                sky = Rgba.Lerp(Rgba.Hex(0x80B9CD), Rgba.Hex(0x213551), Clamp01((v - horizon) * 7));
            if (u * u + 55 * (v - .93f) * (v - .93f) < .105f) sky = Rgba.Hex(0x1D3450);
            if (Abs(u) < .029f && v > .76f && v < .938f) sky = Rgba.Hex(0x673428);
            _c.Set(x, y, sky);
        }
        for (int i = 0; i < _snow.Length; i++)
        {
            float phase = i * 2.39996f;
            var flake = _snow[i];
            int x = (int)(flake.X * _c.Width + 4 * Sin(_t + phase));
            int y = (int)(((flake.Y + _t * flake.Speed) % 1) * _c.Height);
            _c.Set(x, y, Rgba.Hex(0xCEF0FF).Scale(.55f + .32f * Cos(phase + _t)));
        }

        // Each skirt hides the upper edge of the one below it.
        for (int tier = 5; tier >= 0; tier--)
        {
            float bottom = .29f + tier * .11f, radius = .095f + .046f * tier;
            float height = .17f + tier * .023f;
            for (int y = Y(bottom - height); y <= Y(bottom + .05f); y++)
            {
                float h = (.5f + (y - _c.Height * .5f) * _aspect / _size - bottom) / height + 1;
                float width = radius * (.1f + .9f * h * h);
                for (int x = X(-radius); x <= X(radius); x++)
                {
                    float u = (x - _c.Width * .5f) / _size / radius;
                    float a = Asin(Math.Clamp(u, -1, 1)) - .19f * _t + tier;
                    float needles = Sin(29 * a + h * 5) * .03f + Cos(13 * a) * .046f;
                    float edge = 1 + needles - .13f * u * u;
                    if (h > edge || Abs(u) * radius > width + radius * needles) continue;
                    float light = Clamp01(.53f * h + .24f * Cos(a * 13) - u * .24f + .17f * Sin(51 * a - 9 * h));
                    var pine = Rgba.Lerp(Rgba.Hex(0x032127), Rgba.Hex(0x239C72), light);
                    if (edge - h < .04f) pine = Rgba.Lerp(pine, Rgba.Hex(0x94DFC8), .52f);
                    _c.Set(x, y, pine);
                }
            }
            int count = 12 + tier * 6;
            for (int j = 0; j < count * 6; j++)
            {
                float angle = Tau * j / (6 * count) + .19f * _t - tier;
                if (Cos(angle) < 0) continue;
                float u = .68f * radius * Sin(angle);
                float v = bottom - height * (.15f - .07f * Cos(5 * (angle - .19f * _t)) + .025f * Sin(angle) * Sin(angle));
                if (j % 6 != 0) _c.Set(X(u), Y(v), Rgba.Hex(0xBD8530));
                else
                {
                    float pulse = .74f + .26f * Cos(j + tier - _t * 3) + .34f * _flash;
                    Glow(u, v, .008f + tier * .0007f, Rgba.Hex(Bulbs[(j / 6 + tier) % Bulbs.Length]), pulse);
                }
            }
        }

        Glow(0, .103f, .033f, Rgba.Hex(0xFFA435), .7f + .15f * Sin(3 * _t));
        for (int y = Y(.03f); y <= Y(.18f); y++)
        for (int x = X(-.07f); x <= X(.07f); x++)
        {
            float u = (x - _c.Width * .5f) / _size, v = .397f + (y - _c.Height * .5f) * _aspect / _size;
            float a = Atan2(u, -v) * 5;
            float sector = Abs(IEEERemainder(a, Tau)) / 5;
            if (Sqrt(u * u + v * v) * Cos(1.255f - sector) < .021f)
                _c.Set(x, y, Rgba.Hex(Sin(a) > 0 ? 0xFFF5ACu : 0xFFB622u));
        }
        _c.Present(grid);
    }

    private static float Clamp01(float v) => Math.Clamp(v, 0, 1);

    private void Glow(float u, float v, float radius, Rgba color, float pulse)
    {
        int size = (int)Ceiling(radius * _size * 3);
        for (int y = -size; y <= size; y++)
        for (int x = -size; x <= size; x++)
        {
            float r2 = (x * x + y * y * _aspect * _aspect) / (_size * _size * radius * radius);
            int i = X(u) + x, j = Y(v) + y;
            var c = r2 < 1 ? Rgba.Lerp(color, Rgba.White, Clamp01(.8f - r2 * 2)) :
                Rgba.Lerp(_c.Get(i, j), color, .43f / r2);
            _c.Set(i, j, r2 < 1 ? c.Scale(pulse) : c);
        }
    }
}
