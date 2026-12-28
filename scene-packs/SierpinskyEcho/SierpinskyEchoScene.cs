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
    private const float ZoomPeriod = 12f;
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

    private readonly record struct Sample(Rgba Background, Rgba Tint, Vector3 Distance);
    private readonly float[] _beatAges = new float[3];
    private RetroCanvas _canvas = null!;
    private Sample[] _samples = [];
    private float _phase, _zoomPhase, _speed, _response, _bass, _bassTarget, _beatCooldown;
    private float _aspect, _rootSide, _pixel, _minHeight;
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
        _zoomPhase = 0f;
        _source = rng.Next(3);
        _beatSource = _source;
        _bass = _bassTarget = _beatCooldown = 0f;
        _beat = false;
        Array.Fill(_beatAges, WaveInterval);

        _aspect = float.IsFinite(options.CellAspect) && options.CellAspect > 0f ? options.CellAspect * 0.5f : 0.9f;
        float side = MathF.Min(_canvas.Width * 0.82f, _canvas.Height * _aspect * 0.80f / Altitude);
        _rootSide = 6f * MathF.Max(_canvas.Width, _canvas.Height * _aspect);
        int depth = Math.Clamp(options.GetInt(Depth.Name, (int)Depth.Default), (int)Depth.Min, (int)Depth.Max);
        _pixel = MathF.Max(1f, _aspect);
        _minHeight = MathF.Max(2.4f * _pixel, MathF.ScaleB(side * Altitude, -depth - 1));

        for (int y = 0; y < _canvas.Height; y++)
        for (int x = 0; x < _canvas.Width; x++)
        {
            float px = (x + 0.5f - _canvas.Width * 0.5f) / side;
            float py = (y + 0.5f - _canvas.Height * 0.48f) * _aspect / side + Altitude * 0.53f;
            float tintY = Math.Clamp(py / Altitude, 0f, 1f);
            var tint = Rgba.Lerp(Violet, Rgba.Lerp(Amber, Cyan, Math.Clamp(px + 0.5f, 0f, 1f)), tintY);
            int grain = (x * 17 ^ y * 29) & 15;
            var background = Rgba.Lerp(Ink, Glass, 0.14f + grain * 0.004f);
            _samples[y * _canvas.Width + x] = new(background, tint, new Vector3(
                new Vector2(px, py).Length(),
                new Vector2(px + 0.5f, py - Altitude).Length(),
                new Vector2(px - 0.5f, py - Altitude).Length()));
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

        _zoomPhase += dt * _speed / ZoomPeriod;
        _zoomPhase -= MathF.Floor(_zoomPhase);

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
        float side = _rootSide * MathF.Pow(2f, 3f * (1f - _zoomPhase));
        float height = side * Altitude;
        // The top → left → right descendant contracts by 1/8 around (4, 2, 1)/7.
        // At the wrap its projection matches the outgoing root, including the screen-space detail cutoff.
        for (int y = 0; y < _canvas.Height; y++)
        {
            float top = 4f / 7f - (y + 0.5f - _canvas.Height * 0.5f) * _aspect / height;
            for (int x = 0; x < _canvas.Width; x++)
            {
                float left = 2f / 7f + (4f / 7f - top) * 0.5f - (x + 0.5f - _canvas.Width * 0.5f) / side;
                var (etching, edge, refraction) = Etch(top, left, height);
                var sample = _samples[y * _canvas.Width + x];
                float light = Wave(sample.Distance[_source], _phase, 0.73f);
                for (int i = 0; i < _beatAges.Length; i++)
                    light = MathF.Max(light, Wave(sample.Distance[i], _beatAges[i], _response * 0.84f));

                float exposure = etching + (light + bass * 0.19f) * refraction;
                var color = Rgba.Lerp(sample.Background, sample.Tint, Math.Clamp(exposure, 0f, 1f));
                float core = edge * Math.Clamp(light * 0.82f + bass * 0.28f, 0f, 1f);
                _canvas.Set(x, y, Rgba.Lerp(color, White, core));
            }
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

    private (float Etching, float Edge, float Refraction) Etch(float top, float left, float height)
    {
        float right = 1f - top - left;
        float edge = 0f;
        while (height * 0.5f > _minHeight)
        {
            // Only a corner with barycentric weight >= 1/2 survives this subdivision.
            float fade = Math.Clamp(height * 0.5f / _minHeight - 1f, 0f, 1f);
            float largest = MathF.Max(top, MathF.Max(left, right));
            float rim = Math.Clamp(1f - height * MathF.Abs(largest - 0.5f) / (1.65f * _pixel), 0f, 1f);
            edge = MathF.Max(edge, rim * fade);
            if (largest < 0.5f)
            {
                float glass = 1f - fade;
                return (0.17f * glass + edge * 0.29f, edge * 0.85f, 0.48f * glass + edge * 0.67f);
            }

            bool topCorner = top == largest;
            bool leftCorner = !topCorner && left == largest;
            top = top * 2f - (topCorner ? 1f : 0f);
            left = left * 2f - (leftCorner ? 1f : 0f);
            right = 1f - top - left;
            height *= 0.5f;
        }

        return (0.17f + edge * 0.29f, edge * 0.85f, 0.48f + edge * 0.67f);
    }
}
