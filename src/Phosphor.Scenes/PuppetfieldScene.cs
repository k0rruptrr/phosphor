using Phosphor.Core;

namespace Phosphor.Scenes;

/// <summary>
/// Пролёт вдоль рядов каменных крестов на закате.
/// Нити натянуты от рук в облаках, трава колышется у подножий.
/// </summary>
public sealed class PuppetfieldScene : IScene, ISceneParams
{
    public string Id => "puppetfield";

    private static readonly SceneParamSpec CameraSpeed = new("cameraSpeed", SceneParamKind.Float, 1f, 0f, 3f, "скорость пролёта");
    private static readonly SceneParamSpec Wind = new("wind", SceneParamKind.Float, 1f, 0f, 2f, "ветер в траве и нитях");
    private static readonly SceneParamSpec Threads = new("threads", SceneParamKind.Float, 0.8f, 0f, 1f, "видимость нитей");
    private static readonly SceneParamSpec[] Specs = { CameraSpeed, Wind, Threads };
    public IReadOnlyList<SceneParamSpec> Params => Specs;

    private const float EyeHeight = 1.58f;
    private const float Near = 0.35f;
    private const float Cycle = 42f;
    private const int RowCount = 36, ColumnCount = 21, BladesPerRow = 184;
    private static readonly Rgba Violet = Rgba.Hex(0x210D20);
    private static readonly Rgba Red = Rgba.Hex(0xA92929);
    private static readonly Rgba Amber = Rgba.Hex(0xF3A027);
    private static readonly Rgba Land = Rgba.Hex(0x201814);
    private static readonly Rgba Grass = Rgba.Hex(0x856D39);
    private static readonly Rgba Stone = Rgba.Hex(0xDBD1BD);
    private static readonly Rgba Haze = Rgba.Hex(0x95624B);
    private static readonly Rgba ThreadColor = Rgba.Hex(0xF4B4AC);

    private readonly record struct Marker(float X, float Z, float Height, float Shade);
    private readonly record struct Blade(float X, float Z, float Height, float Shade);
    private readonly record struct Finger(float X, float Y, float Width, float Height, float Tilt);
    private static readonly Finger[] Fingers =
    {
        new(-0.020f, 0.073f, 0.151f, 0.101f, -0.35f),
        new(0.078f, 0.047f, 0.112f, 0.025f, 0.34f),
        new(0.069f, 0.082f, 0.108f, 0.025f, 0.30f),
        new(0.057f, 0.119f, 0.100f, 0.023f, 0.24f),
        new(0.040f, 0.151f, 0.084f, 0.020f, 0.16f),
        new(0.155f, 0.016f, 0.040f, 0.052f, -0.57f),
    };

    private RetroCanvas _canvas = null!;
    private Marker[] _markers = Array.Empty<Marker>();
    private Blade[] _blades = Array.Empty<Blade>();
    private float _fx, _fy, _speed, _wind, _threads, _time, _phase;
    private float _cameraX, _cameraZ, _horizon;
    private bool _looped;

    public void Init(int cols, int rows, Random rng, SceneOptions options)
    {
        _canvas = new RetroCanvas(cols, rows, CanvasMode.HalfBlock);
        float aspect = Math.Clamp(options.CellAspect, 0.5f, 4f) * 0.5f;
        _fx = MathF.Min(_canvas.Width, _canvas.Height * aspect) * 0.91f;
        _fy = _fx / aspect;
        _speed = options.Speed * Read(options, CameraSpeed);
        _wind = Read(options, Wind);
        _threads = Read(options, Threads);
        _time = _phase = 0f;
        _looped = false;

        _markers = new Marker[RowCount * ColumnCount];
        _blades = new Blade[RowCount * BladesPerRow];
        for (int row = 0; row < RowCount; row++)
        {
            float z = 2.3f + row * 2.1f;
            for (int col = 0; col < ColumnCount; col++)
            {
                float x = (col - ColumnCount / 2) * 1.72f;
                _markers[row * ColumnCount + col] = new Marker(x, z, 1.11f + rng.NextSingle() * 0.15f,
                    0.78f + 0.22f * rng.NextSingle());
            }
            for (int i = 0; i < BladesPerRow; i++)
            {
                float x = (rng.NextSingle() - 0.5f) * 36f;
                float height = 0.12f + rng.NextSingle() * 0.48f;
                _blades[row * BladesPerRow + i] = new Blade(x, z - 0.10f - rng.NextSingle() * 1.65f, height, rng.NextSingle());
            }
        }
    }

    private static float Read(SceneOptions options, SceneParamSpec spec) =>
        Math.Clamp(options.GetFloat(spec.Name, spec.Default), spec.Min, spec.Max);

    public void Update(float dt)
    {
        if (!(dt > 0f) || !float.IsFinite(dt)) return;
        _phase = (_phase + dt * 0.9f) % (MathF.PI * 2f);
        _time += dt * _speed;
        if (_time >= Cycle)
        {
            _time %= Cycle;
            _looped = true;
        }
    }

    public void Draw(CharGrid grid)
    {
        _cameraX = 0.15f + 0.30f * MathF.Sin(_time * 0.16f);
        _cameraZ = -0.48f + 0.68f * _time;
        _horizon = _canvas.Height * (0.477f + 0.012f * MathF.Sin(_time * 0.28f));

        DrawLandscape();
        DrawHands();
        if (_threads > 0f) DrawThreads();
        for (int row = RowCount - 1; row >= 0; row--)
        {
            for (int col = 0; col < ColumnCount; col++) DrawMarker(_markers[row * ColumnCount + col]);
            for (int i = 0; i < BladesPerRow; i++) DrawBlade(_blades[row * BladesPerRow + i]);
        }
        float fade = Math.Clamp((Cycle - _time) / 2f, 0f, 1f);
        if (_looped) fade = MathF.Min(fade, _time / 1.5f);
        if (fade < 1f)
            for (int i = 0; i < _canvas.Pixels.Length; i++) _canvas.Pixels[i] = _canvas.Pixels[i].Scale(fade);
        _canvas.Present(grid);
    }

    private void DrawLandscape()
    {
        int w = _canvas.Width, h = _canvas.Height;
        float drift = MathF.Sin(_phase) * 0.22f * _wind;
        for (int y = 0; y < h; y++)
        {
            float v = (y + 0.5f - _horizon) / h;
            for (int x = 0; x < w; x++)
            {
                float u = (x + 0.5f - w * 0.5f) / _fx;
                float heat = 1f / (1f + 7f * u * u);
                float ridge = -0.012f - 0.017f * (1f - heat) * (1f + MathF.Sin(9f * u) * MathF.Cos(23f * u));
                Rgba color;
                if (v < ridge)
                {
                    float warp = Noise(4f * u + drift, 10f * v) - 0.5f;
                    float cloud = 0.68f * Noise(7f * u + drift, 21f * v + warp) +
                        0.32f * Noise(16f * u - drift, 46f * v + 2f * warp);
                    cloud = Math.Clamp((cloud - 0.24f) * 1.8f, 0f, 1f);
                    var sky = Rgba.Lerp(Violet, Red, cloud * (0.48f + 0.52f * heat));
                    float glow = Math.Clamp(1f + v * 6.5f, 0f, 1f) * heat;
                    color = Rgba.Lerp(sky, Amber, glow * glow * (1f - 0.32f * cloud));
                }
                else if (v < 0f) color = Rgba.Lerp(Land, Haze, heat * 0.59f);
                else
                {
                    float depth = MathF.Min(80f, EyeHeight * _fy / MathF.Max(0.01f, y + 0.5f - _horizon));
                    int tileX = (int)MathF.Floor((_cameraX + u * depth) * 11f);
                    int tileZ = (int)MathF.Floor((_cameraZ + depth) * 11f);
                    float grain = Hash(tileX, tileZ);
                    float fog = Math.Clamp(1f - v * 7f, 0f, 1f);
                    color = Rgba.Lerp(Rgba.Lerp(Land, Grass, grain * 0.24f), Haze, fog * heat * 0.54f);
                }
                _canvas.Pixels[y * w + x] = color;
            }
        }
    }

    private static float Hash(int x, int y)
    {
        uint hash = unchecked((uint)(x * 1597334677 ^ y * 747796405));
        hash = unchecked((hash ^ hash >> 15) * 3266489917u);
        return (hash >> 24) / 255f;
    }

    private static float Noise(float x, float y)
    {
        int ix = (int)MathF.Floor(x), iy = (int)MathF.Floor(y);
        float dx = x - ix, dy = y - iy;
        dx *= dx * (3f - 2f * dx);
        dy *= dy * (3f - 2f * dy);
        float top = Hash(ix, iy), bottom = Hash(ix, iy + 1);
        top += (Hash(ix + 1, iy) - top) * dx;
        bottom += (Hash(ix + 1, iy + 1) - bottom) * dx;
        return top + (bottom - top) * dy;
    }

    private void DrawHands()
    {
        int w = _canvas.Width, h = _canvas.Height;
        int width = Math.Min(w / 2, (int)(0.23f * _fx));
        int height = (int)(0.19f * h);
        for (int y = 0; y < height; y++)
        for (int x = 0; x < width; x++)
        {
            float u = (x + 0.5f) / _fx, v = (y + 0.5f) / h;
            foreach (var finger in Fingers)
            {
                float dx = u - finger.X;
                float fy = (v - finger.Y - dx * finger.Tilt) / finger.Height;
                float fx = dx / finger.Width;
                float weight = 1f - fx * fx - fy * fy;
                if (weight <= 0f) continue;
                var color = Rgba.Lerp(Violet, Red, Math.Clamp(0.12f + 0.56f * weight - 0.19f * fy, 0f, 1f));
                Blend(x, y, color, Math.Clamp(weight * 6f, 0f, 0.88f));
                Blend(w - 1 - x, y, color, Math.Clamp(weight * 6f, 0f, 0.88f));
            }
        }
    }

    private void DrawThreads()
    {
        for (int row = 0; row < RowCount; row++)
        {
            for (int side = -1; side <= 1; side += 2)
            {
                int col = ColumnCount / 2 + side * (1 + row % 6);
                var marker = _markers[row * ColumnCount + col];
                float z = marker.Z - _cameraZ;
                if (z < 0.9f || z > 31f) continue;

                float x = ProjectX(marker.X, z), y = ProjectY(marker.Height, z);
                if (x < 0f || x >= _canvas.Width || y >= _canvas.Height) continue;
                float grip = _fx * (0.157f + row % 4 * 0.015f);
                float anchorX = side < 0 ? grip : _canvas.Width - grip;
                float anchorY = _canvas.Height * (0.085f + row % 4 * 0.013f);
                float bend = _wind * _fx * 0.017f * MathF.Sin(_phase + col * 0.32f);
                float midX = (anchorX + x) * 0.5f + bend, midY = (anchorY + y) * 0.5f;
                float opacity = _threads * (0.38f - 0.008f * z);
                Stroke(anchorX, anchorY, midX, midY, ThreadColor, opacity);
                Stroke(midX, midY, x, y, ThreadColor, opacity);
            }
        }
    }

    private void DrawMarker(Marker marker)
    {
        float z = marker.Z - _cameraZ;
        if (z < Near) return;
        float x = ProjectX(marker.X, z);
        float half = _fx * 0.37f / z;
        if (x + half < 0f || x - half >= _canvas.Width) return;

        float fog = Math.Clamp((z - 6f) / 60f, 0f, 0.85f);
        var face = Rgba.Lerp(Stone.Scale(marker.Shade), Haze, fog);
        DrawCrossBar(marker.X, z, 0.13f, 0f, marker.Height, face);
        DrawCrossBar(marker.X, z, 0.37f, marker.Height * 0.56f, marker.Height * 0.76f, face);
    }

    private void DrawCrossBar(float x, float z, float half, float low, float high, Rgba face)
    {
        float back = z + 0.19f;
        float l = ProjectX(x - half, z), r = ProjectX(x + half, z);
        float top = ProjectY(high, z), bottom = ProjectY(low, z);
        float rearL = ProjectX(x - half, back), rearR = ProjectX(x + half, back);
        float rearTop = ProjectY(high, back);
        _canvas.FillRect((int)MathF.Floor(MathF.Min(l, rearL)), (int)MathF.Floor(rearTop),
            (int)MathF.Ceiling(MathF.Max(r, rearR)), (int)MathF.Ceiling(bottom), face.Scale(0.65f));
        _canvas.FillRect((int)MathF.Round(l), (int)MathF.Round(top),
            (int)MathF.Round(r), (int)MathF.Round(bottom), face);
    }

    private void DrawBlade(Blade blade)
    {
        float z = blade.Z - _cameraZ;
        if (z < Near || z > 24f) return;
        float x = ProjectX(blade.X, z), y = ProjectY(0f, z);
        float top = ProjectY(blade.Height, z);
        if (x < -8f || x > _canvas.Width + 8f || top > _canvas.Height || y - top < 1f) return;
        float lean = blade.Height * (blade.Shade - 0.5f + 0.4f * _wind * MathF.Sin(_phase + blade.X * 0.34f));
        var color = Rgba.Lerp(Land, Grass, 0.32f + blade.Shade * 0.68f);
        float tipX = ProjectX(blade.X + lean, z);
        float midX = x + (tipX - x) * 0.30f, midY = y + (top - y) * 0.56f;
        Stroke(x, y, midX, midY, color.Scale(0.72f), 0.83f);
        Stroke(midX, midY, tipX, top, color, 0.83f);
    }

    private float ProjectX(float x, float depth) => 0.5f * _canvas.Width + _fx * (x - _cameraX) / depth;
    private float ProjectY(float y, float depth) => _horizon + _fy * (EyeHeight - y) / depth;

    private void Stroke(float x0, float y0, float x1, float y1, Rgba color, float opacity)
    {
        bool steep = MathF.Abs(y1 - y0) > MathF.Abs(x1 - x0);
        if (steep) { (x0, y0) = (y0, x0); (x1, y1) = (y1, x1); }
        if (x0 > x1) { (x0, x1) = (x1, x0); (y0, y1) = (y1, y0); }
        float slope = (y1 - y0) / MathF.Max(1f, x1 - x0);
        int start = Math.Max(0, (int)MathF.Ceiling(x0));
        int end = Math.Min((steep ? _canvas.Height : _canvas.Width) - 1, (int)MathF.Floor(x1));
        for (int x = start; x <= end; x++)
        {
            float sample = y0 + (x - x0) * slope;
            int y = (int)MathF.Floor(sample);
            float fraction = sample - y;
            if (steep)
            {
                Blend(y, x, color, opacity * (1f - fraction));
                Blend(y + 1, x, color, opacity * fraction);
            }
            else
            {
                Blend(x, y, color, opacity * (1f - fraction));
                Blend(x, y + 1, color, opacity * fraction);
            }
        }
    }

    private void Blend(int x, int y, Rgba color, float opacity)
    {
        if ((uint)x >= (uint)_canvas.Width || (uint)y >= (uint)_canvas.Height) return;
        int index = y * _canvas.Width + x;
        _canvas.Pixels[index] = Rgba.Lerp(_canvas.Pixels[index], color, opacity);
    }
}
