using System.Numerics;
using Phosphor.Core;
using Phosphor.Scenes;

namespace Phosphor.ScenePacks;

public sealed class SierpinskyEchoScene : IScene, ISceneParams, IAudioReactive, IPreferredRows
{
    public string Id => "sierpinskyecho";
    public int PreferredRows => 112;

    private const float Altitude = 0.8660254f;
    private const float WaveInterval = 3.2f;
    private const float WaveSpeed = 0.46f;
    private static readonly SceneParamSpec Depth = new("depth", SceneParamKind.Int, 5, 1, 7, "глубина фрактала");
    private static readonly SceneParamSpec Audio = new("audioResponse", SceneParamKind.Float, 0.8f, 0f, 1f, "реакция на музыку");
    private static readonly SceneParamSpec[] Specs = [Depth, Audio];
    public IReadOnlyList<SceneParamSpec> Params => Specs;

    private static readonly Rgba Ink = Rgba.Hex(0x080B1A);
    private static readonly Rgba Glass = Rgba.Hex(0x21213E);
    private static readonly Rgba Violet = Rgba.Hex(0xAE77FF);
    private static readonly Rgba Amber = Rgba.Hex(0xFFC16C);
    private static readonly Rgba Cyan = Rgba.Hex(0x65F3EF);
    private static readonly Rgba White = Rgba.Hex(0xFFF4DB);

    private readonly record struct Sample(Rgba Background, Rgba Tint, Vector3 Distance, float Etching, float Edge, float Refraction);
    private readonly float[] _beatAges = new float[3];
    private RetroCanvas _canvas = null!;
    private Sample[] _samples = [];
    private float _phase, _speed, _response, _bass, _bassTarget, _beatCooldown;
    private int _source, _beatSource;
    private bool _beat;

    public void Init(int cols, int rows, Random rng, SceneOptions options)
    {
        _canvas = new RetroCanvas(cols, rows, CanvasMode.HalfBlock);
        _samples = new Sample[_canvas.Width * _canvas.Height];
        _speed = float.IsFinite(options.Speed) ? Math.Clamp(options.Speed, 0f, 8f) : 1f;
        float response = options.GetFloat(Audio.Name, Audio.Default);
        _response = float.IsFinite(response) ? Math.Clamp(response, 0f, 1f) : Audio.Default;
        _phase = 0.44f;
        _source = rng.Next(3);
        _beatSource = _source;
        _bass = _bassTarget = _beatCooldown = 0f;
        _beat = false;
        Array.Fill(_beatAges, WaveInterval);

        float aspect = float.IsFinite(options.CellAspect) && options.CellAspect > 0f ? options.CellAspect * 0.5f : 0.9f;
        float side = MathF.Min(_canvas.Width * 0.82f, _canvas.Height * aspect * 0.80f / Altitude);
        int depth = Math.Clamp(options.GetInt(Depth.Name, (int)Depth.Default), (int)Depth.Min, (int)Depth.Max);
        // Stop subdividing once a triangle is only a few samples wide.
        float pixel = MathF.Max(1f, aspect) / side;
        while (depth > 1 && MathF.ScaleB(1f, -depth) < 2.5f * pixel)
            depth--;

        for (int y = 0; y < _canvas.Height; y++)
        for (int x = 0; x < _canvas.Width; x++)
        {
            float px = (x + 0.5f - _canvas.Width * 0.5f) / side;
            float py = (y + 0.5f - _canvas.Height * 0.48f) * aspect / side + Altitude * 0.53f;
            _samples[y * _canvas.Width + x] = Etch(px, py, pixel, depth, (x * 17 ^ y * 29) & 15);
        }
    }

    public void OnAudio(in AudioFrame audio)
    {
        _bassTarget = audio.Active && float.IsFinite(audio.Bass) ? Math.Clamp(audio.Bass, 0f, 1f) : 0f;
        _beat = audio.Active && audio.Beat;
    }

    public void Update(float dt)
    {
        if (!(dt > 0f) || !float.IsFinite(dt)) return;

        _phase += dt * _speed;
        if (_phase >= WaveInterval)
        {
            _phase -= WaveInterval;
            _source = (_source + 1) % 3;
        }

        _bass += (_bassTarget - _bass) * (1f - MathF.Exp(-dt * 7f));
        _beatCooldown -= dt;
        for (int i = 0; i < _beatAges.Length; i++)
            _beatAges[i] = MathF.Min(WaveInterval, _beatAges[i] + dt);

        if (_response > 0f && _beat && _beatCooldown <= 0f)
        {
            _beatAges[_beatSource] = 0f;
            _beatSource = (_beatSource + 1) % 3;
            _beatCooldown = 0.48f;
        }
        _beat = false;
    }

    public void Draw(CharGrid grid)
    {
        float bass = _bass * _response;
        for (int y = 0; y < _canvas.Height; y++)
        for (int x = 0; x < _canvas.Width; x++)
        {
            var sample = _samples[y * _canvas.Width + x];
            float light = Wave(sample.Distance[_source], _phase, 0.73f);
            for (int i = 0; i < _beatAges.Length; i++)
                light = MathF.Max(light, Wave(sample.Distance[i], _beatAges[i], _response * 0.84f));

            float exposure = sample.Etching + (light + bass * 0.19f) * sample.Refraction;
            var color = Rgba.Lerp(sample.Background, sample.Tint, Math.Clamp(exposure, 0f, 1f));
            float core = sample.Edge * Math.Clamp(light * 0.82f + bass * 0.28f, 0f, 1f);
            _canvas.Set(x, y, Rgba.Lerp(color, White, core));
        }
        _canvas.Present(grid);
    }

    private static float Wave(float distance, float age, float strength)
    {
        float behind = age * WaveSpeed - distance;
        float front = Math.Clamp(1f - MathF.Abs(behind) / 0.045f, 0f, 1f);
        float afterglow = Math.Clamp(1f - behind / 0.29f, 0f, 1f)
            * Math.Clamp(1f + behind / 0.045f, 0f, 1f);
        return strength * (0.53f * front + 0.47f * afterglow * afterglow);
    }

    private static Sample Etch(float x, float y, float pixel, int depth, int grain)
    {
        // Barycentric weights of the three vertices. Only the corner triangles
        // have a weight >= 1/2; the remaining middle is an inverted aperture.
        float top = 1f - y / Altitude;
        float left = (1f - top) * 0.5f - x;
        float right = 1f - top - left;
        var distances = new Vector3(
            new Vector2(x, y).Length(),
            new Vector2(x + 0.5f, y - Altitude).Length(),
            new Vector2(x - 0.5f, y - Altitude).Length());
        float edgeDistance = Altitude * MathF.Min(top, MathF.Min(left, right));
        float halo = Math.Clamp(1f - MathF.Max(0f, -edgeDistance) * 11f, 0f, 1f);
        var background = Rgba.Lerp(Ink, Glass, 0.22f * halo + grain * 0.004f);
        if (edgeDistance < 0f)
        {
            float fringe = Math.Clamp(1f + edgeDistance / (1.5f * pixel), 0f, 1f);
            return new(background, Violet, distances, 0.27f * fringe, 0.33f * fringe, 0.28f * fringe + 0.09f * halo);
        }

        var tint = Rgba.Lerp(Rgba.Lerp(Violet, Amber, left / MathF.Max(0.001f, top + left)), Cyan, right);
        float height = Altitude;
        for (int level = 0; level < depth; level++)
        {
            float largest = MathF.Max(top, MathF.Max(left, right));
            edgeDistance = MathF.Min(edgeDistance, height * MathF.Abs(largest - 0.5f));
            if (largest < 0.5f)
            {
                float rim = Math.Clamp(1f - edgeDistance / (1.65f * pixel), 0f, 1f);
                float detail = 1f / (1f + 0.3f * level);
                return new(background, tint, distances, rim * 0.47f * detail, rim * 0.95f, rim * 0.76f);
            }

            bool topCorner = top == largest;
            bool leftCorner = !topCorner && left == largest;
            top = top * 2f - (topCorner ? 1f : 0f);
            left = left * 2f - (leftCorner ? 1f : 0f);
            right = 1f - top - left;
            height *= 0.5f;
        }

        float edge = Math.Clamp(1f - edgeDistance / (1.35f * pixel), 0f, 1f);
        float facet = MathF.Max(top, MathF.Max(left, right));
        return new(background, tint, distances, 0.10f + 0.12f * facet + 0.19f * edge, 0.62f * edge, 0.42f + 0.49f * edge);
    }
}
