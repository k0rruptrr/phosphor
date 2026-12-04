using System.Numerics;
using Phosphor.Core;

namespace Phosphor.Scenes;

/// <summary>
/// Стеклянная призма по мотивам The Dark Side of the Moon.
/// Семь полос строятся из лучей, преломлённых на обеих гранях.
/// </summary>
public sealed class PrismScene : IScene, ISceneParams
{
    public string Id => "prism";

    private static readonly SceneParamSpec Sweep = new("sweep", SceneParamKind.Float, 1f, 0f, 3f, "скорость движения луча");
    private static readonly SceneParamSpec Spread = new("dispersion", SceneParamKind.Float, 1f, 0.35f, 1.6f, "разлёт спектра");
    private static readonly SceneParamSpec[] Specs = { Sweep, Spread };
    public IReadOnlyList<SceneParamSpec> Params => Specs;

    private const float HalfWidth = 0.183f, Base = 0.139f;
    private static readonly Vector2 Apex = new(0f, Base - HalfWidth * 1.7320508f);
    private static readonly Vector2 Left = new(-HalfWidth, Base), Right = new(HalfWidth, Base);
    private static readonly Vector2 LeftNormal = new(-0.8660254f, -0.5f), RightNormal = new(0.8660254f, -0.5f);
    private static readonly Rgba Dark = Rgba.Hex(0x090D0F);
    private static readonly Rgba Beam = Rgba.Hex(0xECF7F3);
    private static readonly Rgba Glass = Rgba.Hex(0x71CDD9);
    private static readonly Rgba[] Spectrum =
    {
        Rgba.Hex(0xEE2930), Rgba.Hex(0xFD8022), Rgba.Hex(0xF8D82D), Rgba.Hex(0x3FCE67),
        Rgba.Hex(0x24B6C6), Rgba.Hex(0x3D63C0), Rgba.Hex(0x8D4CAD),
    };

    private readonly record struct Ray(Vector2 Exit, Vector2 Direction);
    private readonly Ray[] _rays = new Ray[Spectrum.Length + 1];
    private RetroCanvas _canvas = null!;
    private float _unit, _aspect, _cx, _cy, _sweep, _spread, _phase;

    public void Init(int cols, int rows, Random rng, SceneOptions options)
    {
        _canvas = new RetroCanvas(cols, rows, CanvasMode.HalfBlock);
        _aspect = Math.Clamp(options.CellAspect, 0.5f, 4f) * 0.5f;
        _unit = MathF.Min(_canvas.Width, _canvas.Height * _aspect);
        _cx = _canvas.Width * 0.50f;
        _cy = _canvas.Height * 0.45f;
        _sweep = 0.6f * options.Speed * Math.Clamp(options.GetFloat(Sweep.Name, Sweep.Default), Sweep.Min, Sweep.Max);
        _spread = Math.Clamp(options.GetFloat(Spread.Name, Spread.Default), Spread.Min, Spread.Max);
        _phase = 0f;
    }

    public void Update(float dt)
    {
        if (dt > 0f && float.IsFinite(dt)) _phase = (_phase + MathF.Min(dt, 4f) * _sweep) % (2f * MathF.PI);
    }

    public void Draw(CharGrid grid)
    {
        _canvas.Clear(Dark);
        Vector2 entry = Vector2.Lerp(Apex, Left, 0.52f + 0.078f * MathF.Sin(_phase));
        Vector2 incoming = Vector2.Normalize(new Vector2(1f, -0.43f + 0.035f * MathF.Sin(_phase + 0.4f)));
        for (int i = 0; i < _rays.Length; i++)
        {
            float index = 1.49f + 0.055f * _spread * (2f * i / Spectrum.Length - 1f);
            Vector2 inGlass = Refract(incoming, LeftNormal, 1f / index);
            Vector2 rightEdge = Right - Apex;
            float distance = Cross(Apex - entry, rightEdge) / Cross(inGlass, rightEdge);
            _rays[i] = new Ray(entry + inGlass * distance, Refract(inGlass, -RightNormal, index));
        }

        DrawIncoming(entry, incoming);
        DrawSpectrum();
        DrawGlass(entry);
        _canvas.Present(grid);
    }

    private static float Cross(Vector2 a, Vector2 b) => a.X * b.Y - a.Y * b.X;

    private static Vector2 Refract(Vector2 dir, Vector2 towardIncident, float ratio)
    {
        float cos = -Vector2.Dot(dir, towardIncident);
        float k = 1f - ratio * ratio * (1f - cos * cos);
        return ratio * dir + (ratio * cos - MathF.Sqrt(MathF.Max(0f, k))) * towardIncident;
    }

    private void DrawIncoming(Vector2 entry, Vector2 direction)
    {
        int end = Math.Min(_canvas.Width - 1, (int)MathF.Ceiling(_cx + entry.X * _unit));
        for (int x = 0; x <= end; x++)
        {
            float worldX = (x + 0.5f - _cx) / _unit;
            float y = _cy + (entry.Y + (worldX - entry.X) * direction.Y / direction.X) * _unit / _aspect;
            PaintBand(x, y - 0.56f, y + 0.56f, Beam);
        }
    }

    private void DrawSpectrum()
    {
        int start = Math.Max(0, (int)MathF.Floor(_cx + _rays[0].Exit.X * _unit));
        Span<float> edges = stackalloc float[Spectrum.Length + 1];
        for (int x = start; x < _canvas.Width; x++)
        {
            float worldX = (x + 0.5f - _cx) / _unit;
            for (int i = 0; i < _rays.Length; i++)
            {
                var ray = _rays[i];
                edges[i] = _cy + (ray.Exit.Y + (worldX - ray.Exit.X) * ray.Direction.Y / ray.Direction.X) * _unit / _aspect;
                edges[i] += 0.95f * (2f * i / Spectrum.Length - 1f);
            }
            for (int i = 0; i < Spectrum.Length; i++) PaintBand(x, edges[i], edges[i + 1], Spectrum[i]);
        }
    }

    private void PaintBand(int x, float top, float bottom, Rgba color)
    {
        for (int y = Math.Max(0, (int)MathF.Floor(top)); y <= Math.Min(_canvas.Height - 1, (int)MathF.Ceiling(bottom)); y++)
        {
            float coverage = Math.Clamp(MathF.Min(bottom, y + 1f) - MathF.Max(top, y), 0f, 1f);
            if (coverage > 0f) _canvas.Set(x, y, Rgba.Lerp(_canvas.Get(x, y), color, coverage));
        }
    }

    private void DrawGlass(Vector2 entry)
    {
        var middle = _rays[Spectrum.Length / 2].Exit;
        float slope = (middle.Y - entry.Y) / (middle.X - entry.X);
        int x0 = Math.Max(0, (int)MathF.Floor(_cx - HalfWidth * _unit - 2f));
        int x1 = Math.Min(_canvas.Width - 1, (int)MathF.Ceiling(_cx + HalfWidth * _unit + 2f));
        int y0 = Math.Max(0, (int)MathF.Floor(_cy + Apex.Y * _unit / _aspect - 2f));
        int y1 = Math.Min(_canvas.Height - 1, (int)MathF.Ceiling(_cy + Base * _unit / _aspect + 2f));
        for (int y = y0; y <= y1; y++)
        for (int x = x0; x <= x1; x++)
        {
            var p = new Vector2((x + 0.5f - _cx) / _unit, (y + 0.5f - _cy) * _aspect / _unit);
            float d = -MathF.Max(p.Y - Base, MathF.Max(Vector2.Dot(p - Apex, LeftNormal), Vector2.Dot(p - Apex, RightNormal)));
            float coverage = Math.Clamp(0.55f + d * _unit, 0f, 1f);
            if (coverage <= 0f) continue;
            float du = MathF.Max(d, 0f);
            float rim = 0.77f / (1f + du * 96f + du * du * 7200f);
            float facet = Math.Clamp(0.85f - p.X * 1.3f - (p.Y - Base) * 0.6f, 0.65f, 1f);
            var color = Rgba.Lerp(Dark, Glass, rim * facet);
            float travel = Math.Clamp((p.X - entry.X) / (middle.X - entry.X), 0f, 1f);
            float width = 0.007f + 0.022f * travel;
            float light = Math.Clamp(1f - MathF.Abs(p.Y - entry.Y - (p.X - entry.X) * slope) / width, 0f, 1f);
            color = Rgba.Lerp(color, Beam, light * (0.52f - 0.25f * travel));
            _canvas.Set(x, y, Rgba.Lerp(_canvas.Get(x, y), color, coverage));
        }
    }
}
