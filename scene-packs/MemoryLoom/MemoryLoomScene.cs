using System.Numerics;
using Phosphor.Core;
using Phosphor.Scenes;

namespace Phosphor.ScenePacks;

public sealed class MemoryLoomScene : IScene, IDataScene, IPreferredRows
{
    public string Id => "memoryloom";
    public int PreferredRows => 75;

    private static readonly string[] Keys = { "system" };
    public IReadOnlyList<string> DataKeys => Keys;

    private const int Threads = 72, Capacity = 38;
    private const float Left = -96f, Right = 96f, Fell = 0f, PickHeight = 2.34f;
    private static readonly Rgba Brass = Rgba.Hex(0xC78C53);
    private static readonly Rgba BrassLight = Rgba.Hex(0xF3C58B);
    private static readonly Rgba Iron = Rgba.Hex(0x292127);
    private static readonly Rgba IronLight = Rgba.Hex(0x62494A);
    private static readonly Rgba Shadow = Rgba.Hex(0x110F19);
    private static readonly Rgba Linen = Rgba.Hex(0xF1CC9A);
    private static readonly Rgba Teal = Rgba.Hex(0x52B7B5);
    private static readonly Rgba Rust = Rgba.Hex(0xD15545);
    private static readonly Rgba Blue = Rgba.Hex(0x263A5B);
    private static readonly Rgba[] WarpInks = { Linen, Brass, Teal, Linen, Rust, Linen };

    private readonly Rgba[] _picks = new Rgba[Capacity * Threads];
    private RetroCanvas _canvas = null!;
    private Rgba[] _backdrop = Array.Empty<Rgba>();
    private float _scaleX, _scaleY, _speed, _phase, _load, _target;
    private double _time;
    private int _count, _head, _motifRow, _direction;
    private bool _hasSnapshot;

    public void Init(int cols, int rows, Random rng, SceneOptions options)
    {
        _canvas = new RetroCanvas(cols, rows, CanvasMode.Sextant);
        float pixelAspect = Math.Max(0.25f, options.CellAspect) * 2f / 3f;
        _scaleX = MathF.Min(_canvas.Width / 310f, _canvas.Height * pixelAspect / 224f);
        _scaleY = _scaleX / pixelAspect;
        _backdrop = new Rgba[_canvas.Pixels.Length];
        PaintBackdrop();

        _speed = Math.Clamp(options.Speed, 0f, 4f);
        _time = 0d;
        _phase = 0f;
        _load = _target = 0.43f;
        _hasSnapshot = false;
        _count = 0;
        _head = 0;
        _motifRow = rng.Next(64);
        _direction = 1;
        for (int row = 0; row < 8; row++) WeavePick();
    }

    public void OnData(string key, DataSnapshot snapshot)
    {
        if (key != "system" || snapshot is not SystemSnapshot system ||
            !double.IsFinite(system.RamUsedGb) || !double.IsFinite(system.RamTotalGb) || system.RamTotalGb <= 0d)
            return;

        _target = (float)Math.Clamp(system.RamUsedGb / system.RamTotalGb, 0d, 1d);
        _hasSnapshot = true;
    }

    public void Update(float dt)
    {
        if (!float.IsFinite(dt) || dt <= 0f) return;
        float advance = Math.Min(dt, 0.1f) * _speed;
        _time += advance;
        float fallback = 0.44f + 0.17f * (float)Math.Sin(_time * 0.18d) + 0.09f * (float)Math.Sin(_time * 0.34d);
        _load += ((_hasSnapshot ? _target : fallback) - _load) * (1f - MathF.Exp(-0.75f * dt));

        _phase += advance * 2.4f;
        while (_phase >= 1f)
        {
            WeavePick();
            _phase -= 1f;
            _direction = -_direction;
        }
    }

    public void Draw(CharGrid grid)
    {
        _backdrop.CopyTo(_canvas.Pixels, 0);
        DrawWarpAndCloth();
        DrawReedAndShuttle();
        DrawFrame();
        _canvas.Present(grid);
    }

    private void WeavePick()
    {
        _head = (_head + Capacity - 1) % Capacity;
        _count = Math.Min(_count + 1, Capacity);
        for (int col = 0; col < Threads; col++)
            _picks[_head * Threads + col] = WeftInk(col);
        _motifRow = (_motifRow + 1) % 160;
    }

    private Rgba WeftInk(int col)
    {
        if (col < 3 || col >= Threads - 3)
            return (_motifRow + col) % 4 < 2 ? Linen : Teal;

        if (col < 7 || col >= Threads - 7)
            return (col + _motifRow / 2) % 4 == 0 ? Rust : Blue;

        int y = _motifRow % 32;
        int vertical = Math.Min(y, 31 - y);
        int tile = (col - 7) / 19;
        int x = (col - 7) % 19;
        int diamond = Math.Abs(x - 9) + Math.Abs(vertical - 9);
        int flower = Math.Abs(x - 9) + Math.Abs(y - 16) / 2;
        int fill = 2 + (int)(_load * 6f);
        if (diamond == 9) return Linen;
        if (diamond < fill) return tile == 1 ? Teal : Rust;
        if (diamond == fill) return tile == 1 ? Rust : Teal;
        if (flower < 3 || (x % 6 == 1 && y % 8 == 2)) return BrassLight;
        return Rgba.Lerp(Blue, Shadow, (col + _motifRow) % 2 * 0.19f);
    }

    private void DrawWarpAndCloth()
    {
        float feed = _phase * PickHeight;
        float fabricEnd = Math.Min(91f, _count * PickHeight + feed);
        float shuttleProgress = Smooth(Math.Clamp(_phase / 0.84f, 0f, 1f));
        float split = MathF.Sin(MathF.PI * Math.Clamp(_phase / 0.86f, 0f, 1f));
        float shuttleX = _direction * (Left - 12f + (Right - Left + 24f) * shuttleProgress);
        float step = (Right - Left) / Threads;

        for (int col = 0; col < Threads; col++)
        {
            float center = Left + (col + 0.5f) * step;
            Rgba warp = WarpInks[(col + col / 6) % WarpInks.Length];
            bool lifted = (col + _motifRow) % 4 < 2;
            float latchY = -49f + (lifted ? -8f : 5f) * split;
            float anchorX = center * 0.79f;
            Line(anchorX, -76f, center, latchY, Rgba.Lerp(warp, Shadow, 0.45f));
            Line(center, latchY, center, Fell, Rgba.Lerp(warp, Shadow, lifted ? 0.12f : 0.53f));
            if (col % 3 == 1) Rect(center - 0.7f, latchY - 1f, center + 0.7f, latchY + 1f, BrassLight);
            Line(center, fabricEnd, center * 0.96f, 89f, Rgba.Lerp(warp, Shadow, 0.59f));
        }

        for (int row = 0; row < _count; row++)
        {
            float top = row * PickHeight + feed;
            if (top >= 91f) break;
            float bottom = Math.Min(91f, top + PickHeight);
            int offset = ((_head + row) % Capacity) * Threads;
            for (int col = 0; col < Threads; col++)
                DrawStitch(col, top, bottom, step, _picks[offset + col], (row + _motifRow + col) % 2 == 0);
        }

        for (int col = 0; col < Threads; col++)
        {
            float x = Left + (col + 0.5f) * step;
            if (_direction * (x - shuttleX) > 0f) continue;
            DrawStitch(col, Fell - 0.5f, Math.Max(Fell + 0.65f, feed), step, WeftInk(col), (col + _motifRow) % 2 == 0);
        }
    }

    private void DrawStitch(int col, float top, float bottom, float step, Rgba ink, bool warpOnTop)
    {
        float x = Left + col * step;
        float v = (x + 29f) / 135f;
        float shade = 0.20f * Math.Min(v * v, 1f) + 0.12f * Smooth((bottom - 63f) / 28f);
        ink = Rgba.Lerp(ink, Shadow, shade);
        Rect(x, top, x + step, bottom, ink);
        if (warpOnTop)
            Rect(x + step * 0.33f, top, x + step * 0.65f, bottom, Rgba.Lerp(ink, Linen, 0.25f));
        else
            Rect(x, bottom - PickHeight * 0.25f, x + step, bottom, Rgba.Lerp(ink, Shadow, 0.30f));
    }

    private void DrawReedAndShuttle()
    {
        float beat = Smooth((_phase - 0.84f) / 0.16f);
        float railY = -22f + beat * 16f;
        float travel = Smooth(_phase / 0.84f);
        float shuttleX = _direction * (Left - 12f + (Right - Left + 24f) * travel);
        for (int col = 0; col < Threads; col++)
        {
            float x = Left + (col + 0.5f) * (Right - Left) / Threads;
            Line(x, railY - 9f, x, railY - 1f, Rgba.Lerp(Iron, Brass, col % 3 == 0 ? 0.64f : 0.32f));
        }

        Beam(-119f, railY, 119f, railY + 4f, IronLight);
        Rect(-115f, railY + 3f, 115f, railY + 4f, Rgba.Lerp(Iron, Linen, 0.26f));
        float threadX = _direction > 0 ? Left : Right;
        Line(threadX, Fell, shuttleX, railY + 2f, Rust);
        Capsule(shuttleX - 13f, shuttleX + 13f, railY + 2f, 4.4f, Brass, BrassLight);
        Capsule(shuttleX - 7f, shuttleX + 7f, railY + 2f, 2.2f, Shadow, Iron);
        Rect(shuttleX - 4f, railY, shuttleX + 3f, railY + 3.5f, Rust);
        Rect(shuttleX - 4f, railY, shuttleX + 3f, railY + 1f, Linen);
    }

    private void DrawFrame()
    {
        Beam(-124f, -92f, 124f, -78f, Brass);
        Beam(-135f, 94f, 135f, 100f, IronLight);

        for (int side = -1; side <= 1; side += 2)
        {
            float x = 121f * side;
            Rect(x - 8f, -90f, x + 9f, 94f, Shadow);
            Rect(x - 6f, -89f, x + 7f, 92f, IronLight);
            Rect(x - 5f, -87f, x - 2f, 89f, Brass);
            Rect(x + 2f, -87f, x + 6f, 90f, Iron);
            Rect(x - 12f, 88f, x + 12f, 96f, IronLight);
            Rect(x - 11f, 89f, x + 11f, 90.4f, Brass);
            Gear(x + 10f * side, 66f, 12f, side * (_motifRow + _phase) * MathF.Tau / 16f);
            Bolt(x, -85f, 2.6f);
            Bolt(x, 89f, 2.6f);
        }

        float cardShift = (_motifRow % 5 + _phase) * 5.5f;
        Beam(-87f, -103f, 87f, -77f, IronLight);
        Rect(-82f, -100f, 83f, -80f, Rgba.Hex(0x886445));
        for (int col = -15; col <= 20; col++)
        {
            float x = col * 5.5f - cardShift;
            if (x < -80f || x > 80f) continue;
            for (int band = 0; band < 3; band++)
                if ((col * col + band) % 5 < 3)
                    Rect(x - 1.5f, -96f + band * 5.2f, x + 1.5f, -93.3f + band * 5.2f, Shadow);
        }
        Rect(-85f, -80f, 85f, -78.6f, Brass);
        Bolt(-94f, -85f, 2.5f);
        Bolt(94f, -85f, 2.5f);

        Capsule(-107f, 107f, 90f, 5.2f, Brass, BrassLight);
        Rect(Left, 87f, Right, 95f, Rgba.Lerp(Blue, Iron, 0.44f));
        for (int col = 0; col < Threads; col++)
        {
            float step = (Right - Left) / Threads;
            float x = Left + (col + 0.5f) * step;
            Rgba ink = _count > 36 ? _picks[((_head + 36) % Capacity) * Threads + col]
                : WarpInks[(col + col / 6) % WarpInks.Length];
            Rect(x - step * 0.45f, 88f, x + step * 0.45f, 93f, Rgba.Lerp(ink, Blue, 0.53f));
        }
        Rect(Left, 87f, Right, 88.5f, Rgba.Lerp(Linen, Blue, 0.52f));
    }

    private void PaintBackdrop()
    {
        for (int y = 0; y < _canvas.Height; y++)
        for (int x = 0; x < _canvas.Width; x++)
        {
            float u = (x + 0.5f - _canvas.Width * 0.5f) / _scaleX;
            float v = (y + 0.5f - _canvas.Height * 0.5f) / _scaleY;
            float light = 0.75f * (1f - Smooth(MathF.Sqrt((u + 46f) * (u + 46f) + (v + 58f) * (v + 58f)) / 235f));
            float grain = ((x * 51 ^ y * 73) & 15) / 500f;
            _backdrop[y * _canvas.Width + x] = Rgba.Lerp(Rgba.Hex(0x090912), Rgba.Hex(0x332128), light + grain);
        }
    }

    private void Gear(float x, float y, float radius, float phase)
    {
        Disc(x, y, radius * 0.84f, Shadow);
        for (int spoke = 0; spoke < 8; spoke++)
        {
            float a = phase + spoke * MathF.Tau / 8f;
            float dx = radius * MathF.Cos(a), dy = radius * MathF.Sin(a);
            Line(x + dx * 0.25f, y + dy * 0.25f, x + dx * 0.84f, y + dy * 0.84f, IronLight);
            Disc(x + dx * 0.86f, y + dy * 0.86f, 2.1f, Brass);
        }
        Bolt(x, y, 3.2f);
    }

    private void Bolt(float x, float y, float radius)
    {
        Disc(x, y, radius, Shadow);
        Disc(x - 0.35f, y - 0.45f, radius * 0.73f, Brass);
        Line(x - radius * 0.48f, y + radius * 0.25f, x + radius * 0.44f, y - radius * 0.30f, Iron);
    }

    private void Beam(float x0, float y0, float x1, float y1, Rgba ink)
    {
        Rect(x0, y0, x1, y1, ink);
        Rect(x0, y0, x1, y0 + 1.1f, Rgba.Lerp(ink, Linen, 0.51f));
        Rect(x0, y1 - 1.3f, x1, y1, Rgba.Lerp(ink, Shadow, 0.70f));
    }

    private void Capsule(float left, float right, float y, float radius, Rgba body, Rgba light)
    {
        for (float offset = -radius; offset <= radius; offset += 1f)
        {
            float cap = MathF.Sqrt(Math.Max(0f, radius * radius - offset * offset));
            float highlight = 1f - MathF.Abs((offset + radius * 0.42f) / (radius * 1.42f));
            Rect(left - cap, y + offset, right + cap, y + offset + 1f,
                Rgba.Lerp(body, light, Math.Clamp(highlight, 0f, 1f)));
        }
    }

    private void Disc(float x, float y, float radius, Rgba color)
    {
        for (float offset = -radius; offset <= radius; offset += 0.9f)
        {
            float half = MathF.Sqrt(Math.Max(0f, radius * radius - offset * offset));
            Rect(x - half, y + offset, x + half, y + offset + 1f, color);
        }
    }

    private void Rect(float x0, float y0, float x1, float y1, Rgba ink)
    {
        _canvas.FillRect(X(x0), Y(y0), X(x1), Y(y1), ink);
    }

    private void Line(float x0, float y0, float x1, float y1, Rgba ink)
    {
        var start = new Vector2(X(x0), Y(y0));
        var end = new Vector2(X(x1), Y(y1));
        int steps = (int)MathF.Max(MathF.Abs(end.X - start.X), MathF.Abs(end.Y - start.Y));
        for (int i = 0; i <= steps; i++)
        {
            Vector2 p = Vector2.Lerp(start, end, i / Math.Max(1f, steps));
            _canvas.Set((int)MathF.Round(p.X), (int)MathF.Round(p.Y), ink);
        }
    }

    private int X(float x) => (int)MathF.Round(_canvas.Width * 0.5f + x * _scaleX);
    private int Y(float y) => (int)MathF.Round(_canvas.Height * 0.5f + y * _scaleY);

    private static float Smooth(float x)
    {
        x = Math.Clamp(x, 0f, 1f);
        return x * x * (3f - 2f * x);
    }
}
