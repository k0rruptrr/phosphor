using Phosphor.Core;
using Phosphor.Scenes;
using static System.MathF;

namespace Phosphor.ScenePacks;

public sealed class BellTowerScene : IScene, IDataScene, IPreferredRows
{
    public string Id => "belltower";
    public int PreferredRows => 74;
    public IReadOnlyList<string> DataKeys { get; } = new[] { "clock" };
    private RetroCanvas _canvas = null!;
    private float _speed, _aspect, _time, _scale, _elapsed;
    private DateTime _clock;
    private static readonly Rgba Gold = Rgba.Hex(0xFFD380), Snow = Rgba.Hex(0xD9F2FF);

    public void Init(int cols, int rows, Random rng, SceneOptions options)
    {
        _canvas = new(cols, rows, CanvasMode.HalfBlock);
        _speed = Max(0, options.Speed);
        _aspect = Max(.25f, options.CellAspect / 2);
        _scale = Min(cols / 1.58f, _canvas.Height * _aspect);
        _time = _elapsed = 0;
        _clock = new DateTime(2000, 12, 31, 23, 59, 48);
    }

    public void OnData(string key, DataSnapshot snapshot)
    {
        if (key != "clock" || snapshot is not ClockSnapshot clock) return;
        _clock = clock.Local;
        _elapsed = 0;
    }

    public void Update(float dt)
    {
        if (dt <= 0 || !float.IsFinite(dt)) return;
        _time = (_time + dt * _speed) % 3600;
        _elapsed += dt;
    }

    public void Draw(CharGrid grid)
    {
        var now = _clock.AddSeconds(_elapsed);
        var hands = ClocksScene.HandAngles(now, true);
        float swing = now.Minute == 0 && now.Second < 12 ? .58f : .24f;
        for (int j = 0; j < _canvas.Height; j++)
        for (int i = 0; i < _canvas.Width; i++)
        {
            float x = (i + .5f - _canvas.Width / 2f) / _scale;
            float y = (j + .5f - _canvas.Height / 2f) * _aspect / _scale;
            float a = Abs(x);
            var c = Rgba.Lerp(Rgba.Hex(0x080D2D), Rgba.Hex(0x884365), Math.Clamp(.55f + y, 0, 1));
            if (a < .75f)
            {
                bool side = a > .31f;
                float u = side ? a - .525f : x;
                float roof = side ? -.34f + Abs(u) * .7f : -.46f + a * .63f;
                if (y > roof)
                {
                    float brick = (Floor(y * 26) % 2) * .042f;
                    bool seam = Abs(IEEERemainder(y, 1 / 26f)) < .003f || Abs(IEEERemainder(u + brick, .084f)) < .003f;
                    c = Rgba.Hex(seam ? 0x44202Du : 0x72323Bu);
                    if (y < roof + .08f) c = Rgba.Hex(y < roof + .022f ? 0xDBF3FFu : 0x183B50u);
                    if (y > .345f && y < .39f) c = y < .36f ? Snow : Gold.Scale(.64f);
                    if (side && y > -.1f - Sqrt(Max(0, .157f * .157f - u * u)) && Abs(u) < .157f && y < .29f)
                        c = Bell(u, y + .145f, swing * Sin(_time * 3.3f + Sign(x) * 1.3f));
                    if (Abs(a - .31f) < .023f || a > .72f) c = Rgba.Hex(0xB57754);
                    if (!side) c = Dial(x, y - .035f, c);
                }
            }
            _canvas.Set(i, j, c);
        }
        Hand(hands.Hour, .13f, .012f, Gold);
        Hand(hands.Minute, .193f, .008f, Snow);
        Hand(hands.Second, .208f, .002f, Rgba.Hex(0xFF5050));
        for (int i = 0; i < _canvas.Width; i++)
        {
            int x = (int)(i * 71.37f + 5 * Sin(_time + i) + 5) % _canvas.Width;
            int y = (int)(i * 37.91f + (5 + i % 9) * _time) % _canvas.Height;
            _canvas.Set(x, y, Rgba.Lerp(_canvas.Get(x, y), Snow, .36f + i % 4 * .17f));
        }
        _canvas.Present(grid);
    }

    private static Rgba Dial(float x, float y, Rgba wall)
    {
        float r = Sqrt(x * x + y * y);
        if (r > .278f) return wall;
        if (r > .267f || r is > .244f and < .251f) return Gold;
        float a = Atan2(x, y);
        if (r > .19f && r < .234f && Abs(IEEERemainder(a, PI / 6)) < .043f) return Gold;
        if (r > .218f && r < .231f && Cos(a * 60) > .8f) return Snow;
        return Rgba.Lerp(Rgba.Hex(0x173649), Rgba.Hex(0x041328), r * 3.5f);
    }

    private static Rgba Bell(float u, float v, float angle)
    {
        float x = Cos(angle) * u + Sin(angle) * v;
        float y = Cos(angle) * v - Sin(angle) * u;
        float width = .075f * Sqrt(Math.Clamp((y - .035f) * 14, 0, 1)) + .055f * Pow(Max(0, y / .262f), 6);
        if (y > .035f && y < .264f && Abs(x) < width)
        {
            if (y > .242f || Abs(y - .132f) < .006f) return Gold;
            return Rgba.Lerp(Rgba.Hex(0xA64310), Rgba.Hex(0xFFF4AE), Exp(-Pow((x + .032f) * 23, 2)));
        }
        if (x * x + (y - .28f) * (y - .28f) < .0009f || (Abs(x) < .012f && y < .055f)) return Gold;
        return Rgba.Hex(0x081024);
    }

    private void Hand(float degrees, float length, float halfWidth, Rgba color)
    {
        float a = degrees * PI / 180;
        for (float s = -length * .14f; s <= length; s += .4f / _scale)
        for (float w = -halfWidth; w <= halfWidth; w += .45f / _scale)
        {
            int x = (int)(_canvas.Width * .5f + (s * Sin(a) + w * Cos(a)) * _scale);
            int y = (int)(_canvas.Height * .5f + (.035f - s * Cos(a) + w * Sin(a)) * _scale / _aspect);
            _canvas.Set(x, y, color);
        }
    }
}
