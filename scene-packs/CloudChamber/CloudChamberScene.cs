using System.Numerics;
using Phosphor.Core;
using Phosphor.Scenes;

namespace Phosphor.ScenePacks;

public sealed class CloudChamberScene : IScene, ISceneParams, IAudioReactive, IPreferredRows
{
    public string Id => "cloudchamber";
    public int PreferredRows => 61;

    private static readonly SceneParamSpec Rate = new("trackRate", SceneParamKind.Float, 1.55f, 0.15f, 4f, "частота появления следов");
    private static readonly SceneParamSpec Sound = new("audioRate", SceneParamKind.Float, 0.45f, 0f, 1f, "влияние звука на частоту следов");
    private static readonly SceneParamSpec[] Specs = { Rate, Sound };
    public IReadOnlyList<SceneParamSpec> Params => Specs;

    private const float WindowRadius = 0.866f;
    private const int MaxTracks = 40;
    private static readonly Rgba MistLight = Rgba.Hex(0x81CDE7);
    private static readonly Rgba MistHighlight = Rgba.Hex(0xF2FFFF);

    private static readonly Vector2[] Screws =
    {
        new(-0.72f, -0.72f), new(0.72f, -0.72f), new(-0.72f, 0.72f), new(0.72f, 0.72f),
    };

    private enum TrailShape { Straight, Dense, Curled, Forked }

    private sealed record Trail(Droplet[] Droplets, float Lifetime, float Width, float Light, Vector2 Draft)
    {
        public float Age;
    }

    private readonly record struct Droplet(Vector2 Position, Vector2 Spread, float Light, float Size);

    private RetroCanvas _canvas = null!;
    private Random _random = null!;
    private Rgba[] _housing = Array.Empty<Rgba>();
    private float[] _window = Array.Empty<float>();
    private float[] _light = Array.Empty<float>();
    private readonly List<Trail> _trails = new(MaxTracks);
    private Vector2 _center;
    private float _aspect, _scale, _pixel, _speed, _rate, _audioRate, _audio, _targetAudio, _arrival, _phase;

    public void Init(int cols, int rows, Random rng, SceneOptions options)
    {
        _canvas = new RetroCanvas(cols, rows, CanvasMode.HalfBlock);
        _random = rng;
        _housing = new Rgba[_canvas.Pixels.Length];
        _window = new float[_housing.Length];
        _light = new float[_housing.Length];
        _aspect = Math.Max(0.25f, options.CellAspect) * 0.5f;
        _scale = 0.445f * Math.Min(_canvas.Width, _canvas.Height * _aspect);
        _pixel = Math.Max(1f, _aspect) / _scale;
        _center = new Vector2((_canvas.Width - 1) * 0.5f, (_canvas.Height - 1) * 0.5f);
        _speed = Math.Max(0f, options.Speed);
        _rate = Math.Clamp(options.GetFloat(Rate.Name, Rate.Default), Rate.Min, Rate.Max);
        _audioRate = Math.Clamp(options.GetFloat(Sound.Name, Sound.Default), Sound.Min, Sound.Max);
        _audio = _targetAudio = _phase = 0f;
        _arrival = 0.48f;
        _trails.Clear();
        _trails.Add(MakeTrail(TrailShape.Straight, new(-0.22f, 0.04f), -0.46f, 0.87f, 0.72f));
        _trails.Add(MakeTrail(TrailShape.Dense, new(0.29f, -0.2f), 2.22f, 0.34f, 1.28f));
        _trails.Add(MakeTrail(TrailShape.Forked, new(-0.41f, -0.39f), 0.43f, 0.51f, 2.36f));
        _trails.Add(MakeTrail(TrailShape.Curled, new(0.22f, 0.34f), 2.73f, 0.44f, 0.19f));
        BakeHousing();
    }

    public void OnAudio(in AudioFrame audio) =>
        _targetAudio = audio.Active ? Math.Clamp(0.65f * audio.Level + 0.35f * audio.BeatPulse, 0f, 1f) : 0f;

    public void Update(float dt)
    {
        if (dt <= 0f || !float.IsFinite(dt)) return;
        _audio += (_targetAudio - _audio) * (1f - MathF.Exp(-4.5f * dt));
        float elapsed = Math.Min(dt * _speed, 0.5f);
        _phase = (_phase + elapsed * 0.55f) % MathF.Tau;
        foreach (Trail trail in _trails)
            trail.Age += elapsed;
        _trails.RemoveAll(static trail => trail.Age >= trail.Lifetime);

        _arrival -= elapsed * _rate * (1f + _audio * _audioRate * 1.6f);
        while (_arrival <= 0f)
        {
            if (_trails.Count < MaxTracks)
                _trails.Add(RandomTrail());
            _arrival += Next(0.30f, 1.70f);
        }
    }

    public void Draw(CharGrid grid)
    {
        Array.Clear(_light);
        DrawVapor();
        foreach (Trail trail in _trails)
            DrawTrail(trail);

        for (int i = 0; i < _housing.Length; i++)
        {
            Rgba backdrop = _housing[i];
            float glow = _light[i] * _window[i];
            if (glow <= 0.002f)
            {
                _canvas.Pixels[i] = backdrop;
                continue;
            }
            float exposure = glow / (1f + glow);
            var ice = Rgba.Lerp(MistLight, MistHighlight, Math.Min(glow * 0.40f, 1f));
            _canvas.Pixels[i] = Rgba.Lerp(backdrop, ice, exposure);
        }
        _canvas.Present(grid);
    }

    private void BakeHousing()
    {
        for (int y = 0; y < _canvas.Height; y++)
        for (int x = 0; x < _canvas.Width; x++)
        {
            int index = y * _canvas.Width + x;
            Vector2 p = new((x - _center.X) / _scale, (y - _center.Y) * _aspect / _scale);
            float r = p.Length();
            float grain = _random.NextSingle();
            _window[index] = 1f - Smooth(WindowRadius - _pixel, WindowRadius + _pixel * 0.35f, r);
            _housing[index] = Rgba.Lerp(FrameColor(p, r, grain), GlassColor(p, r, grain), _window[index]);
        }
    }

    private Rgba FrameColor(Vector2 p, float r, float grain)
    {
        float casing = (1f - Smooth(0.60f, 2.65f, r)) * (0.28f + 0.13f * grain);
        var color = Rgba.Lerp(Rgba.Hex(0x030709), Rgba.Hex(0x152431), casing);
        if (r > 1.12f) return color;

        float upperLight = Math.Clamp(0.56f - 0.41f * p.Y - 0.31f * p.X, 0f, 1f);
        float lowerLight = Smooth(0.19f, 0.88f, p.Y + p.X * 0.34f);
        float depth = 1f - Smooth(1.038f, 1.088f, r);
        color = Rgba.Lerp(color, Rgba.Hex(0x010407), Band(1.066f, 0.031f, r) * 0.7f);

        float metal = depth * (0.20f + 0.44f * upperLight + (grain - 0.5f) * 0.16f);
        color = Rgba.Lerp(color, Rgba.Hex(0x324B52), metal);
        color = Rgba.Lerp(color, Rgba.Hex(0x78A7AB), Band(1.037f, 0.008f, r) * upperLight * 0.60f);
        color = Rgba.Lerp(color, Rgba.Hex(0x071013), Band(1.010f, 0.010f, r) * 0.83f);
        color = Rgba.Lerp(color, Rgba.Hex(0x010609), Band(0.897f, 0.019f, r) * 0.92f);
        color = Rgba.Lerp(color, Rgba.Hex(0x699398), Band(0.878f, 0.008f, r) * upperLight * 0.58f);
        color = Rgba.Lerp(color, Rgba.Hex(0x80674F), Band(0.886f, 0.011f, r) * lowerLight * 0.50f);

        foreach (Vector2 screw in Screws)
        {
            Vector2 offset = p - screw;
            float distance = offset.Length();
            if (distance > 0.056f + _pixel) continue;
            color = Rgba.Lerp(color, Rgba.Hex(0x020507), 1f - Smooth(0.039f, 0.049f + _pixel, distance));
            float head = 1f - Smooth(0.021f, 0.029f + _pixel * 0.5f, distance);
            float bevel = Math.Clamp(0.60f - (offset.X + offset.Y) * 10f, 0f, 1f);
            color = Rgba.Lerp(color, Rgba.Hex(0x557175), head * bevel);
            float slot = 1f - Smooth(0.003f, _pixel + 0.005f, MathF.Abs(offset.Y - offset.X * 0.45f));
            color = Rgba.Lerp(color, Rgba.Hex(0x081013), head * slot);
        }
        return color;
    }

    private static Rgba GlassColor(Vector2 p, float r, float grain)
    {
        float side = p.Y + p.X * 0.34f;
        float vignette = 1f - Smooth(0.44f, 0.91f, r);
        float slant = Band(-0.44f, 0.44f, side + 0.075f * MathF.Sin(p.X * 7f));
        float clouds = Noise(p * 3.8f + new Vector2(3.1f, 0.7f));
        clouds = clouds * 0.72f + Noise(p * 11.25f) * 0.28f;
        float ink = vignette * (0.08f + 0.31f * clouds * clouds) + 0.20f * slant * clouds;
        ink += Band(0.842f, 0.075f, r) * Math.Max(0f, -p.Y - p.X * 0.37f) * 0.14f;
        ink += (grain - 0.4f) * 0.06f + MathF.Pow(grain, 16f) * 0.046f;
        return Rgba.Lerp(Rgba.Hex(0x050D12), Rgba.Hex(0x24515C), Math.Clamp(ink, 0f, 1f));
    }

    private Trail RandomTrail()
    {
        float pick = _random.NextSingle();
        TrailShape shape = pick < 0.26f ? TrailShape.Straight
            : pick < 0.54f ? TrailShape.Dense : pick < 0.88f ? TrailShape.Curled : TrailShape.Forked;
        float angle = Next(0f, MathF.Tau);
        float radius = 0.69f * MathF.Sqrt(_random.NextSingle());
        Vector2 origin = Direction(angle) * radius;
        float heading = Next(0f, MathF.Tau);
        float length = shape switch
        {
            TrailShape.Straight => Next(0.53f, 1.18f),
            TrailShape.Dense => Next(0.22f, 0.48f),
            TrailShape.Curled => Next(0.25f, 0.64f),
            _ => Next(0.39f, 0.78f),
        };
        return MakeTrail(shape, origin, heading, length, 0f);
    }

    private Trail MakeTrail(TrailShape shape, Vector2 center, float heading, float length, float age)
    {
        var droplets = new List<Droplet>(200);
        Vector2 start = center - Direction(heading) * (length * 0.53f);
        float width = shape == TrailShape.Dense ? 0.025f : 0.007f;
        Vector2 fork = SamplePath(droplets, shape, start, heading, length, width, 1f);
        if (shape == TrailShape.Forked)
        {
            heading += Next(0.38f, 0.99f) * (_random.Next(2) == 0 ? -1f : 1f);
            SamplePath(droplets, TrailShape.Curled, fork, heading, length * 0.39f, width, 0.82f);
        }
        float illumination = shape switch
        {
            TrailShape.Dense => 1.09f,
            TrailShape.Straight => 0.56f,
            _ => 0.88f,
        };
        return new Trail(droplets.ToArray(), Next(3.8f, 7.4f), width, illumination,
            new Vector2(Next(-0.009f, 0.019f), Next(0.006f, 0.027f))) { Age = age };
    }

    private Vector2 SamplePath(List<Droplet> droplets, TrailShape shape, Vector2 start, float angle, float length,
        float width, float strength)
    {
        int steps = Math.Max(2, (int)(length / 0.0085f));
        float distance = length / steps;
        float bend = shape == TrailShape.Curled ? Next(1.3f, 4.5f) * (_random.Next(2) == 0 ? -1f : 1f) : 0f;
        float jitter = shape == TrailShape.Curled ? 0.23f : 0.016f;
        Vector2 point = start, midpoint = start;
        for (int i = 0; i <= steps; i++)
        {
            float t = (float)i / steps;
            Vector2 tangent = Direction(angle);
            var across = new Vector2(-tangent.Y, tangent.X);
            float taper = Math.Min(Smooth(-0.035f, 0.16f, t), 1f - Smooth(0.78f, 1.04f, t));
            float brightness = strength * taper * Next(0.42f, 1.05f);
            Vector2 center = point + across * Next(-width, width) * (shape == TrailShape.Dense ? 0.52f : 0.28f);
            droplets.Add(new Droplet(center, across * Next(-0.64f, 0.64f), brightness, Next(0.68f, 1.25f)));
            if (i % 2 == 0 || shape == TrailShape.Dense)
                droplets.Add(new Droplet(center + across * Next(-width, width), across * Next(-1.4f, 1.4f),
                    brightness * 0.37f, Next(0.70f, 1.46f)));

            if (i == steps / 2) midpoint = point;
            point += tangent * distance;
            angle += bend * distance + Next(-jitter, jitter);
        }
        return midpoint;
    }

    private void DrawTrail(Trail trail)
    {
        float life = trail.Age / trail.Lifetime;
        float arrival = Smooth(0f, 0.14f, trail.Age);
        float visibility = arrival * (1f - Smooth(0.02f, 1f, life));
        float condensation = MathF.Sqrt(trail.Age);
        float expansion = 0.006f + 0.022f * life;
        float flash = 1f + 0.54f * (1f - Smooth(0.12f, 0.74f, trail.Age));
        float exposure = trail.Light * visibility;
        float coreWidth = Math.Max(_pixel * 0.68f, trail.Width * (0.69f + 0.22f * life));
        Vector2 drift = trail.Draft * trail.Age;
        foreach (Droplet drop in trail.Droplets)
        {
            Vector2 p = drop.Position + drift + drop.Spread * (0.005f * condensation + life * expansion);
            float intensity = drop.Light * exposure;
            Deposit(p, (coreWidth + expansion) * drop.Size, intensity * (0.33f - life * 0.15f));
            Deposit(p, coreWidth * drop.Size, intensity * flash);
        }
    }

    private void DrawVapor()
    {
        for (int i = 0; i < 14; i++)
        {
            float t = i / 13f;
            float wave = _phase + t * 6f;
            var p = new Vector2(-0.86f + 1.66f * t, 0.60f - t * 0.62f + 0.16f * MathF.Sin(wave));
            Deposit(p, 0.17f + 0.043f * MathF.Cos(wave * 2f), 0.023f + 0.009f * MathF.Sin(wave));
        }
    }

    private void Deposit(Vector2 position, float radius, float intensity)
    {
        if (position.LengthSquared() > (WindowRadius + radius) * (WindowRadius + radius)) return;
        float cx = _center.X + position.X * _scale;
        float cy = _center.Y + position.Y * _scale / _aspect;
        float rx = radius * _scale + 0.5f;
        float ry = radius * _scale / _aspect + 0.5f;
        int left = Math.Max((int)MathF.Ceiling(cx - rx), 0);
        int right = Math.Min((int)(cx + rx), _canvas.Width - 1);
        int top = Math.Max((int)MathF.Ceiling(cy - ry), 0);
        int bottom = Math.Min((int)(cy + ry), _canvas.Height - 1);
        for (int y = top; y <= bottom; y++)
        {
            float qy = (y - cy) / ry;
            for (int x = left; x <= right; x++)
            {
                float qx = (x - cx) / rx;
                float drop = Math.Max(0f, 1f - qx * qx - qy * qy);
                _light[y * _canvas.Width + x] += intensity * drop * drop;
            }
        }
    }

    private float Next(float a, float b) => a + (b - a) * _random.NextSingle();
    private static Vector2 Direction(float angle) => new(MathF.Cos(angle), MathF.Sin(angle));
    private static float Smooth(float a, float b, float x)
    {
        float t = Math.Clamp((x - a) / (b - a), 0f, 1f);
        return t * t * (3f - 2f * t);
    }
    private static float Band(float center, float radius, float x) =>
        1f - Smooth(radius * 0.14f, radius, MathF.Abs(x - center));

    private static float Noise(Vector2 p)
    {
        int x = (int)MathF.Floor(p.X), y = (int)MathF.Floor(p.Y);
        float fx = Smooth(0f, 1f, p.X - x), fy = Smooth(0f, 1f, p.Y - y);
        float top = Hash(x, y) * (1f - fx) + Hash(x + 1, y) * fx;
        float bottom = Hash(x, y + 1) * (1f - fx) + Hash(x + 1, y + 1) * fx;
        return top * (1f - fy) + bottom * fy;
    }

    private static float Hash(int x, int y)
    {
        uint hash = unchecked((uint)x * 1597334677u ^ (uint)y * 3812015801u);
        hash = unchecked((hash ^ (hash >> 13)) * 2246822519u);
        return (hash >> 8) / 16777215f;
    }
}
