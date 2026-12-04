using Phosphor.Core;
using Phosphor.Scenes;

namespace Phosphor.ScenePacks;

/// <summary>Ночной город за запотевшим окном. Погода приходит по общей шине данных.</summary>
public sealed class NightWindowScene : IScene, ISceneParams, IDataScene, IPreferredRows
{
    public string Id => "nightwindow";
    public int PreferredRows => 128;

    private static readonly SceneParamSpec RainSpec = new("rain", SceneParamKind.Float, 0.76f, 0f, 1f, "интенсивность дождя");
    private static readonly SceneParamSpec FogSpec = new("fog", SceneParamKind.Float, 0.67f, 0f, 1f, "запотевание стекла");
    private static readonly SceneParamSpec[] Specs = { RainSpec, FogSpec };
    private static readonly string[] Keys = { "weather" };
    public IReadOnlyList<SceneParamSpec> Params => Specs;
    public IReadOnlyList<string> DataKeys => Keys;

    private static readonly Rgba Teal = Rgba.Hex(0x2AB6CD);
    private static readonly Rgba Amber = Rgba.Hex(0xECAF5C);
    private static readonly Rgba Coral = Rgba.Hex(0xDF586C);
    private static readonly Rgba Lilac = Rgba.Hex(0x646BB5);
    private static readonly Rgba WhiteGold = Rgba.Hex(0xF6D7A1);
    private static readonly Rgba Night = Rgba.Hex(0x121627);
    private static readonly Rgba Glint = Rgba.Hex(0xB3D4DA);
    private static readonly Rgba Frame = Rgba.Hex(0x0D111B);

    private readonly record struct Bead(float X, float Y, float Size, float Rank, float Seed);
    private readonly record struct Runoff(float X, float Offset, float Seconds, float Size, float Rank, float Seed);
    private readonly Bead[] _beads = new Bead[420];
    private readonly Runoff[] _runs = new Runoff[22];
    private RetroCanvas _canvas = null!;
    private Rgba[] _city = [];
    private Rgba[] _condensation = [];
    private byte[] _fogMask = [];
    private float _speed, _rainControl, _fogControl, _weatherRain, _weatherFog, _rain, _fog;
    private float _aspect, _unit;
    private double _time;
    private int _left, _bottom, _seed;

    public void Init(int cols, int rows, Random rng, SceneOptions options)
    {
        _canvas = new RetroCanvas(cols, rows, CanvasMode.Sextant);
        _aspect = Math.Clamp(options.CellAspect * 2f / 3f, 0.2f, 4f);
        _unit = Math.Min(_canvas.Width, _canvas.Height * _aspect);
        _left = (int)(_canvas.Width * 0.066f);
        _bottom = (int)(_canvas.Height * 0.963f);
        _speed = options.Speed;
        _rainControl = Math.Clamp(options.GetFloat(RainSpec.Name, RainSpec.Default), 0f, 1f);
        _fogControl = Math.Clamp(options.GetFloat(FogSpec.Name, FogSpec.Default), 0f, 1f);
        _weatherRain = 0.86f;
        _weatherFog = 1f;
        _rain = _rainControl * _weatherRain;
        _fog = _fogControl;
        _time = 0;
        _seed = rng.Next();

        PrepareCity(rng);
        for (int i = 0; i < _beads.Length; i++)
        {
            float x = 0.075f + 0.91f * rng.NextSingle();
            float y = 0.014f + 0.929f * rng.NextSingle();
            float size = 0.0018f + 0.012f * MathF.Pow(rng.NextSingle(), 4f);
            _beads[i] = new Bead(x, y, size, rng.NextSingle() * 0.90f, rng.NextSingle());
        }
        for (int i = 0; i < _runs.Length; i++)
        {
            float x = 0.11f + 0.85f * (i + rng.NextSingle()) / _runs.Length;
            float size = 0.010f + 0.019f * MathF.Pow(rng.NextSingle(), 1.6f);
            _runs[i] = new Runoff(x, rng.NextSingle(), 5f + 15f * rng.NextSingle(), size,
                0.82f * i / _runs.Length, rng.NextSingle());
        }
    }

    public void OnData(string key, DataSnapshot snapshot)
    {
        if (key != "weather" || snapshot is not WeatherSnapshot weather) return;
        (_weatherRain, _weatherFog) = weather.Now.Code switch
        {
            0 or 1 => (0.23f, 0.63f),
            2 or 3 => (0.54f, 0.98f),
            45 or 48 => (0.46f, 1.40f),
            51 or 53 or 55 or 56 or 57 => (0.85f, 1.10f),
            61 or 63 or 66 or 80 or 81 => (1.12f, 1.07f),
            65 or 67 or 82 or 95 or 96 or 99 => (1.40f, 1.18f),
            _ => (0.86f, 1f)
        };
    }

    public void Update(float dt)
    {
        float ease = 1f - MathF.Exp(-dt * 1.4f);
        _rain += (_rainControl * _weatherRain - _rain) * ease;
        _fog += (_fogControl * _weatherFog - _fog) * ease;
        _time += dt * _speed * (0.68f + _rain * 0.54f);
    }

    private void PrepareCity(Random rng)
    {
        int w = _canvas.Width, h = _canvas.Height;
        _city = new Rgba[w * h];
        _condensation = new Rgba[_city.Length];
        _fogMask = new byte[_city.Length];
        var rooftops = new float[21];
        for (int i = 0; i < rooftops.Length; i++)
            rooftops[i] = 0.39f + 0.15f * rng.NextSingle();

        for (int y = 0; y < h; y++)
        for (int x = 0; x < w; x++)
        {
            float u = (x + 0.5f) / w, v = (y + 0.5f) / h;
            int building = Math.Min(rooftops.Length - 2, (int)(u * (rooftops.Length - 1)));
            float skyline = Smooth((v - rooftops[building]) * 18f) * (1f - 0.75f * Smooth((v - 0.57f) * 3f));
            float dusk = 0.15f + 0.70f * Noise(u * 4f, v * 3f) + 0.11f * v;
            Rgba sky = Rgba.Lerp(Night, Rgba.Hex(0x263753), dusk);
            _city[y * w + x] = Rgba.Lerp(sky, Rgba.Hex(0x131925), skyline * 0.66f);
        }

        for (int i = 0; i < 120; i++)
        {
            float u = rng.NextSingle(), v = 0.34f + 0.49f * MathF.Pow(rng.NextSingle(), 0.83f);
            float radius = 0.007f + 0.037f * MathF.Pow(rng.NextSingle(), 2.3f);
            float strength = 0.15f + 0.37f * rng.NextSingle();
            Rgba tint = i % 7 == 0 ? Coral : u > 0.57f ? Amber : i % 4 == 0 ? Lilac : Teal;
            AddBokeh(u, v, radius, tint, strength);
        }
        AddBokeh(0.29f, 0.52f, 0.079f, Teal, 0.89f);
        AddBokeh(0.37f, 0.59f, 0.048f, Teal, 0.78f);
        AddBokeh(0.64f, 0.48f, 0.087f, WhiteGold, 0.88f);
        AddBokeh(0.78f, 0.57f, 0.060f, Amber, 0.86f);
        AddBokeh(0.55f, 0.71f, 0.052f, Coral, 0.81f);
        AddBokeh(0.61f, 0.72f, 0.039f, Coral, 0.65f);
        AddBokeh(0.94f, 0.76f, 0.057f, Lilac, 0.59f);

        for (int y = 0; y < h; y++)
        for (int x = 0; x < w; x++)
        {
            float u = (x + 0.5f) / w, v = (y + 0.5f) / h;
            float vapor = 0.59f * Noise(u * 5f + 11f, v * 5f) + 0.26f * Noise(u * 13f, v * 11f + 7f)
                + 0.11f * Noise(u * 31f, v * 26f) + 0.04f * Noise(x, y);
            float edge = MathF.Abs(u - 0.52f) * 0.4f + MathF.Abs(v - 0.54f) * 0.8f;
            _fogMask[y * w + x] = (byte)(255f * Smooth((vapor + edge - 0.31f) * 1.42f));
            Rgba color = _city[y * w + x];
            Rgba veil = Rgba.Lerp(Rgba.Hex(0x34435A), Rgba.Hex(0x5B5361), Smooth(u));
            _condensation[y * w + x] = Rgba.Lerp(veil, color, 0.33f + 0.19f * vapor).Scale(0.93f + 0.13f * Noise(x, y + 2f));
        }
    }

    private void AddBokeh(float u, float v, float radius, Rgba color, float strength)
    {
        float cx = u * _canvas.Width, cy = v * _canvas.Height;
        float rx = radius * _unit, ry = rx / _aspect;
        int w = _canvas.Width;
        for (int y = Math.Max(0, (int)(cy - 2.4f * ry)); y < Math.Min(_canvas.Height, cy + 2.4f * ry); y++)
        for (int x = Math.Max(0, (int)(cx - 2.4f * rx)); x < Math.Min(w, cx + 2.4f * rx); x++)
        {
            float dx = (x + 0.5f - cx) / rx, dy = (y + 0.5f - cy) / ry;
            float r = MathF.Sqrt(dx * dx + dy * dy);
            float disk = 1f - Smooth((r - 0.39f) * 1.40f);
            float halo = (1f - Smooth(r / 2.4f)) * 0.37f;
            float bloom = disk * 0.84f + halo;
            _city[y * w + x] = Add(_city[y * w + x], color, strength * bloom);
        }
    }

    public void Draw(CharGrid grid)
    {
        Rgba[] pixels = _canvas.Pixels;
        for (int i = 0; i < pixels.Length; i++)
            pixels[i] = Rgba.Lerp(_city[i], _condensation[i], _fog * (_fogMask[i] / 255f));

        foreach (Runoff run in _runs)
        {
            float amount = Smooth((_rain - run.Rank) * 9f);
            if (amount <= 0f) continue;
            double progress = _time / run.Seconds + run.Offset;
            float age = (float)(progress - Math.Floor(progress));
            float y = -0.13f + 1.42f * MathF.Pow(age, 1.28f);
            DrawRun(run, y, amount);
        }

        foreach (Bead bead in _beads)
        {
            float amount = Smooth((_rain - bead.Rank) * 11f);
            if (amount > 0f) DrawDrop(bead.X, bead.Y, bead.Size, 0.92f + 0.46f * bead.Seed, bead.Seed, amount);
        }

        DrawFrame();
        _canvas.Present(grid);
    }

    private void DrawRun(Runoff run, float v, float amount)
    {
        float length = 0.10f + 0.18f * run.Seed;
        int end = Math.Min(_bottom, (int)(v * _canvas.Height));
        int start = Math.Max(0, (int)((v - length) * _canvas.Height));
        for (int y = start; y < end; y++)
        {
            float lineV = (y + 0.5f) / _canvas.Height;
            float endFade = Smooth((lineV - v + length) * 18f);
            float cx = RunX(run, lineV) * _canvas.Width;
            float half = Math.Max(0.76f, run.Size * _unit * (0.21f + endFade * 0.12f));
            for (int x = Math.Max(_left, (int)(cx - half)); x < Math.Min(_canvas.Width, cx + half); x++)
            {
                int index = y * _canvas.Width + x;
                float edge = 1f - MathF.Abs(x + 0.5f - cx) / half;
                float clear = Smooth(edge) * amount * endFade;
                Rgba wet = Rgba.Lerp(_city[index].Scale(0.72f), Glint, 0.049f);
                _canvas.Pixels[index] = Rgba.Lerp(_canvas.Pixels[index], wet, clear * 0.78f);
            }
        }
        DrawDrop(RunX(run, v), v, run.Size, 1.43f, run.Seed, amount);
    }

    private static float RunX(Runoff run, float v) =>
        run.X + MathF.Sin(v * 15f + run.Seed * 16f) * 0.008f + MathF.Sin(v * 39f) * 0.0024f;

    private void DrawDrop(float u, float v, float size, float stretch, float seed, float amount)
    {
        int w = _canvas.Width;
        float cx = u * w, cy = v * _canvas.Height;
        float rx = Math.Max(0.88f, size * _unit), ry = Math.Max(0.91f, rx * stretch / _aspect);
        for (int y = Math.Max(0, (int)(cy - 1.55f * ry)); y < Math.Min(_bottom, cy + 1.10f * ry); y++)
        for (int x = Math.Max(_left, (int)(cx - 1.12f * rx)); x < Math.Min(w, cx + 1.12f * rx); x++)
        {
            float ny = (y + 0.5f - cy) / ry;
            float nx = (x + 0.5f - cx) / rx - ny * (seed - 0.5f) * 0.30f;
            float narrow = 1f + 0.25f * MathF.Min(0f, ny);
            float squashedY = ny < 0f ? ny * 0.81f : ny * 1.09f;
            float d = MathF.Sqrt(nx * nx / (narrow * narrow) + squashedY * squashedY);
            if (d >= 1.06f) continue;

            // Маленькая линза переворачивает и приближает участок фона, а по краю отражает соседний источник света.
            int ix = Math.Clamp((int)(cx - nx * rx * 1.96f + rx * (seed - 0.45f) * 4.6f), 0, w - 1);
            int iy = Math.Clamp((int)(cy - ny * ry * 2.18f - ry * 0.75f), 0, _canvas.Height - 1);
            Rgba refracted = _city[iy * w + ix];
            Rgba glass = Rgba.Lerp(refracted, Night, 0.17f);
            float rim = Smooth((d - 0.65f) * 3.0f);
            glass = Rgba.Lerp(glass, Night.Scale(0.34f), rim * (0.41f + 0.26f * Smooth(ny + 0.35f)));
            float spec = Spot(nx, ny, -0.39f, -0.49f, 0.31f, 0.32f);
            float bounce = Spot(nx, ny, 0.26f, 0.64f, 0.48f, 0.17f);
            Rgba light = Rgba.Lerp(Glint, WhiteGold, Smooth((u - 0.35f) * 2.15f));
            glass = Add(glass, light, 0.78f * spec + 0.50f * bounce);

            int index = y * w + x;
            _canvas.Pixels[index] = Rgba.Lerp(_canvas.Pixels[index], glass, amount * Smooth((1.05f - d) * Math.Min(12f, rx * 1.85f)));
        }
    }

    private void DrawFrame()
    {
        _canvas.FillRect(0, 0, _left, _canvas.Height, Frame);
        _canvas.FillRect(_left, _bottom, _canvas.Width, _canvas.Height, Frame);
        int bevel = Math.Max(1, (int)(_unit * 0.0045f));
        _canvas.FillRect(_left - bevel, 0, _left, _bottom, Rgba.Hex(0x263444));
        _canvas.FillRect(_left, _bottom, _canvas.Width, _bottom + bevel, Rgba.Hex(0x30313C));
    }

    private static Rgba Add(Rgba a, Rgba b, float intensity) => new(
        (byte)Math.Min(255f, a.R + b.R * intensity),
        (byte)Math.Min(255f, a.G + b.G * intensity),
        (byte)Math.Min(255f, a.B + b.B * intensity));

    private static float Spot(float x, float y, float cx, float cy, float rx, float ry)
    {
        float dx = (x - cx) / rx, dy = (y - cy) / ry;
        return 1f - Smooth(dx * dx + dy * dy);
    }

    private static float Smooth(float t)
    {
        t = Math.Clamp(t, 0f, 1f);
        return t * t * (3f - 2f * t);
    }

    private float Noise(float x, float y)
    {
        int ix = (int)MathF.Floor(x), iy = (int)MathF.Floor(y);
        float fx = Smooth(x - ix), fy = Smooth(y - iy);
        float a = Lerp(Hash(ix, iy), Hash(ix + 1, iy), fx);
        float b = Lerp(Hash(ix, iy + 1), Hash(ix + 1, iy + 1), fx);
        return Lerp(a, b, fy);
    }

    private float Hash(int x, int y)
    {
        uint n = unchecked((uint)(x * 374761393 + y * 668265263 + _seed));
        n = (n ^ (n >> 13)) * 1274126177u;
        return (n >> 16) / 65535f;
    }

    private static float Lerp(float a, float b, float t) => a + (b - a) * t;
}
