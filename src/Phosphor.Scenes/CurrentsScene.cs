using System.Numerics;
using Phosphor.Core;

namespace Phosphor.Scenes;

/// <summary>
/// Диагональные линии огибают металлическую сферу и закручиваются в её следе.
/// Поле и блики вычисляются процедурно по мотивам обложки Currents.
/// </summary>
public sealed class CurrentsScene : IScene, ISceneParams
{
    public string Id => "currents";

    private static readonly SceneParamSpec Speed = new("flowSpeed", SceneParamKind.Float, 1f, 0f, 3f, "скорость потока");
    private static readonly SceneParamSpec Wake = new("wake", SceneParamKind.Float, 1f, 0f, 1.55f, "сила вихрей за сферой");
    private static readonly SceneParamSpec Density = new("density", SceneParamKind.Float, 1f, 0.65f, 1.35f, "плотность линий потока");
    private static readonly SceneParamSpec[] Specs = { Speed, Wake, Density };
    public IReadOnlyList<SceneParamSpec> Params => Specs;

    private const float Radius = 0.128f;
    private static readonly Vector2 Downstream = Vector2.Normalize(new Vector2(0.66f, 0.75f));
    private static readonly Vector2 Across = new(-Downstream.Y, Downstream.X);
    private static readonly Rgba Dark = Rgba.Hex(0x110D18);
    private static readonly Rgba Thread = Rgba.Hex(0xD3AAE1);
    private static readonly Rgba Red = Rgba.Hex(0xEC324E);
    private static readonly Rgba Pink = Rgba.Hex(0xF270B7);
    private static readonly Rgba Amber = Rgba.Hex(0xFDB646);

    private readonly record struct Vortex(Vector2 Center, float Radius, float Rotation);
    private readonly Vortex[] _vortices = new Vortex[4];
    private RetroCanvas _canvas = null!;
    private float _aspect, _unit, _spacing, _wake, _speed, _time;

    public void Init(int cols, int rows, Random rng, SceneOptions options)
    {
        _canvas = new RetroCanvas(cols, rows, CanvasMode.Sextant);
        _aspect = Math.Clamp(options.CellAspect, 0.5f, 4f) * (2f / 3f);
        _unit = MathF.Min(_canvas.Width, _canvas.Height * _aspect);
        _spacing = MathF.Max(0.015f, 2.3f / _unit) / Math.Clamp(options.GetFloat(Density.Name, Density.Default), Density.Min, Density.Max);
        _wake = Math.Clamp(options.GetFloat(Wake.Name, Wake.Default), Wake.Min, Wake.Max);
        _speed = options.Speed * Math.Clamp(options.GetFloat(Speed.Name, Speed.Default), Speed.Min, Speed.Max);
        _time = 0f;
    }

    public void Update(float dt)
    {
        if (dt > 0f && float.IsFinite(dt)) _time = (_time + MathF.Min(dt, 4f) * _speed) % 240f;
    }

    public void Draw(CharGrid grid)
    {
        float phase = _time * (MathF.PI * 2f / 12f);
        float centerX = _canvas.Width * 0.55f + _unit * 0.022f * MathF.Sin(phase);
        float centerY = _canvas.Height * 0.60f + _unit / _aspect * 0.016f * MathF.Sin(phase * 2f);
        float grainWidth = Math.Clamp(1.03f / (_unit * _spacing), 0.11f, 0.44f);
        for (int i = 0; i < _vortices.Length; i++)
        {
            float travel = _time * 0.25f + i / (float)_vortices.Length;
            travel -= MathF.Floor(travel);
            float side = (i & 1) == 0 ? -1f : 1f;
            float envelope = Math.Clamp(travel * 7f, 0f, 1f) * (1f - travel);
            var center = new Vector2(0.115f + 0.66f * travel, side * (0.072f + 0.08f * travel));
            _vortices[i] = new Vortex(center, 0.108f + 0.17f * travel, side * _wake * (4.7f * envelope));
        }

        for (int y = 0; y < _canvas.Height; y++)
        for (int x = 0; x < _canvas.Width; x++)
        {
            Vector2 p = new((x + 0.5f - centerX) / _unit, (y + 0.5f - centerY) * _aspect / _unit);
            Vector2 flow = new(Vector2.Dot(p, Downstream), Vector2.Dot(p, Across));
            float distance = p.LengthSquared();
            float edge = Radius - MathF.Sqrt(distance);
            float curl = flow.Y / Radius;
            float front = Radius * (0.88f + 0.075f * MathF.Sin(8f * curl - phase * 3f));
            float coverage = Math.Clamp(0.5f + MathF.Min(edge, front - flow.X) * _unit, 0f, 1f);
            Vector2 water = edge > 0f ? flow * (1f + 2f * edge / Radius) : flow;
            var color = coverage < 1f ? FlowColor(water, phase, grainWidth) : Dark;
            if (coverage > 0f) color = Rgba.Lerp(color, Chrome(p / Radius, phase), coverage);
            _canvas.Pixels[y * _canvas.Width + x] = color;
        }
        _canvas.Present(grid);
    }

    private Rgba FlowColor(Vector2 flow, float phase, float grainWidth)
    {
        Vector2 sample = flow;
        if (flow.X > 0f && MathF.Abs(flow.Y) < 0.52f && _wake > 0f)
        {
            float width = 0.13f + 0.58f * flow.X;
            float fade = Math.Clamp(1f - MathF.Abs(flow.Y) / width, 0f, 1f);
            fade *= Math.Clamp(flow.X * 7f, 0f, 1f);
            sample.Y += _wake * fade * (0.068f * MathF.Sin(flow.X * 19f - phase * 3f)
                + 0.027f * MathF.Sin(flow.X * 34f + flow.Y * 40f - phase * 5f));
            foreach (var vortex in _vortices)
            {
                var offset = sample - vortex.Center;
                float falloff = 1f - offset.LengthSquared() / (vortex.Radius * vortex.Radius);
                if (falloff <= 0f) continue;
                (float sin, float cos) = MathF.SinCos(vortex.Rotation * falloff * falloff);
                sample = vortex.Center + new Vector2(offset.X * cos - offset.Y * sin, offset.X * sin + offset.Y * cos);
            }
        }

        // Функция тока потенциального обтекания с локальным закручиванием в следе.
        float r2 = MathF.Max(Radius * Radius * 1.015f, sample.LengthSquared());
        float stream = sample.Y * (1f - Radius * Radius / r2);
        float wave = stream / _spacing;
        float distance = MathF.Abs(wave - MathF.Round(wave));
        float line = Math.Clamp((0.20f + grainWidth * 0.5f - distance) / grainWidth, 0f, 1f);
        float fadeAcross = Math.Clamp(0.93f + flow.Y * 0.81f, 0.18f, 0.98f);
        float edge = Math.Clamp(0.92f - MathF.Abs(flow.Y) * 0.67f, 0.40f, 0.96f);
        var color = Rgba.Lerp(Dark, Thread, line * fadeAcross * edge);

        float core = MathF.Abs(stream) / _spacing;
        if (core < 0.90f)
        {
            float glow = Math.Clamp((0.59f - core) * 3f, 0f, 1f);
            float f = Math.Clamp((flow.X + 0.27f) * 2.9f, 0f, 1f);
            var ribbon = Rgba.Lerp(Rgba.Lerp(Red, Pink, f), Amber, Math.Clamp((flow.X - 0.16f) * 3.2f, 0f, 1f));
            color = Rgba.Lerp(Dark, ribbon, glow);
        }

        return color;
    }

    private static Rgba Chrome(Vector2 p, float phase)
    {
        float z = MathF.Sqrt(MathF.Max(0f, 1f - p.LengthSquared()));
        float key = Math.Clamp(-0.58f * p.X - 0.52f * p.Y + 0.62f * z, 0f, 1f);
        float light = 0.10f + 0.60f * key + 0.06f * (1f - z);
        float glint = Math.Clamp((-0.48f + 0.055f * MathF.Sin(phase)) * p.X - 0.37f * p.Y + 0.80f * z, 0f, 1f);
        float second = Math.Clamp(0.12f * p.X - 0.58f * p.Y + 0.81f * z, 0f, 1f);
        light += 0.35f * MathF.Pow(glint, 17f) + 0.27f * MathF.Pow(second, 37f);
        return Rgba.Lerp(Rgba.Hex(0x161923), Rgba.Hex(0xF5F4EB), Math.Clamp(light, 0f, 1f));
    }
}
