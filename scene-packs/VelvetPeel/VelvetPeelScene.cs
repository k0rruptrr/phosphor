using System.Numerics;
using Phosphor.Core;
using Phosphor.Scenes;

namespace Phosphor.ScenePacks;

/// <summary>
/// Поп-арт по мотивам обложки The Velvet Underground &amp; Nico.
/// Жёлтая печатная кожура сворачивается в две ленты и открывает розовый плод.
/// В главе о памяти знакомый образ постепенно открывает второй слой.
/// </summary>
public sealed class VelvetPeelScene : IScene, ISceneParams
{
    public string Id => "velvetpeel";

    private static readonly SceneParamSpec SpeedSpec = new("peelSpeed", SceneParamKind.Float, 1f, 0f, 3f, "скорость раскрытия");
    private static readonly SceneParamSpec GrainSpec = new("grain", SceneParamKind.Float, 0.7f, 0f, 1f, "зерно печати");
    private static readonly SceneParamSpec[] Specs = { SpeedSpec, GrainSpec };
    public IReadOnlyList<SceneParamSpec> Params => Specs;

    private static readonly Vector2 Stem = new(0.116f, -0.320f);
    private static readonly Vector2 StemBend = new(0.364f, -0.131f);
    private static readonly Vector2 TipBend = new(0.223f, 0.322f);
    private static readonly Vector2 Tip = new(-0.335f, 0.239f);
    private static readonly Rgba Paper = Rgba.Hex(0xF2E6C9);
    private static readonly Rgba PaperShadow = Rgba.Hex(0xAB856D);
    private static readonly Rgba Ink = Rgba.Hex(0x332522);
    private static readonly Rgba PeelDark = Rgba.Hex(0xCB7815);
    private static readonly Rgba PeelLight = Rgba.Hex(0xFFD732);
    private static readonly Rgba FleshDark = Rgba.Hex(0xD95786);
    private static readonly Rgba FleshLight = Rgba.Hex(0xFFADBA);

    private const float CycleSeconds = 14f;
    private const int Sections = 52;
    private const int Across = 6;
    private enum Pigment { Ink, Shadow, Peel, Pith, Flesh }
    private readonly record struct Vertex(Vector2 Point, Vector2 Art);

    private RetroCanvas _canvas = null!;
    private Rgba[] _paper = Array.Empty<Rgba>();
    private Vector2 _origin;
    private float _aspect, _unit, _speed, _grain, _time;

    public void Init(int cols, int rows, Random rng, SceneOptions options)
    {
        _canvas = new RetroCanvas(cols, rows, CanvasMode.Sextant);
        _aspect = Math.Clamp(options.CellAspect * 2f / 3f, 0.2f, 4f);
        _unit = Math.Min(_canvas.Width, _canvas.Height * _aspect);
        _speed = options.Speed * Math.Clamp(options.GetFloat(SpeedSpec.Name, SpeedSpec.Default), SpeedSpec.Min, SpeedSpec.Max);
        _grain = Math.Clamp(options.GetFloat(GrainSpec.Name, GrainSpec.Default), GrainSpec.Min, GrainSpec.Max);
        _time = 0f;

        _paper = new Rgba[_canvas.Width * _canvas.Height];
        float strength = 0.027f * _grain;
        for (int i = 0; i < _paper.Length; i++)
            _paper[i] = Paper.Scale(1f - strength * Hash(i % _canvas.Width, i / _canvas.Width));
    }

    public void Update(float dt)
    {
        if (dt > 0f && float.IsFinite(dt)) _time = (_time + dt * _speed) % CycleSeconds;
    }

    public void Draw(CharGrid grid)
    {
        Array.Copy(_paper, _canvas.Pixels, _paper.Length);
        float cycle = _time / CycleSeconds;
        float peel = 0.90f * (Ease((cycle - 0.11f) / 0.42f) - Ease((cycle - 0.69f) / 0.26f));
        _origin = new Vector2(
            _canvas.Width * 0.515f + (MathF.Cos(cycle * MathF.Tau) - 1f) * _unit * 0.014f,
            _canvas.Height * 0.485f + MathF.Sin(cycle * MathF.Tau) * _unit / _aspect * 0.011f);

        DrawStrip(0f, 1f, -1.04f, 1.04f, Pigment.Shadow);
        DrawStrip(0f, 1f, -1f, 1f, Pigment.Ink);
        DrawStrip(0f, 1f, -0.91f, 0.91f, Pigment.Flesh);
        DrawStrip(peel, 1f, -0.98f, 0.98f, Pigment.Peel);

        if (peel > 0.004f)
        {
            DrawStrip(0f, peel, 0.02f, 0.98f, Pigment.Peel, peel, 1);
            DrawStrip(0f, peel, -0.98f, 0.02f, Pigment.Pith, peel, -1);
        }

        DrawStem(peel);
        _canvas.Present(grid);
    }

    private static float Ease(float t)
    {
        t = Math.Clamp(t, 0f, 1f);
        return t * t * (3f - 2f * t);
    }

    private static Vector2 Center(float t)
    {
        float one = 1f - t;
        return Stem * (one * one * one) + StemBend * (3f * one * one * t)
            + TipBend * (3f * one * t * t) + Tip * (t * t * t);
    }

    private static Vector2 Tangent(float t)
    {
        float one = 1f - t;
        return Vector2.Normalize((StemBend - Stem) * (one * one) +
            (TipBend - StemBend) * (2f * one * t) + (Tip - TipBend) * (t * t));
    }

    private static Vector2 Normal(Vector2 tangent) => new(-tangent.Y, tangent.X);

    private static float HalfWidth(float t) =>
        (0.008f + 0.077f * MathF.Pow(MathF.Max(0f, MathF.Sin(MathF.PI * t)), 0.70f)) * (1f - 0.15f * t);

    private Vector2 Screen(Vector2 point) => _origin + new Vector2(point.X * _unit, point.Y * _unit / _aspect);

    private static Vector2 CurlSheet(float t, float across, float hinge, int side)
    {
        Vector2 tangent = Tangent(hinge);
        Vector2 normal = Normal(tangent);
        float distance = hinge - t;
        float turn = distance * (side < 0 ? 4.2f : 3.5f);
        float lift = 1f - MathF.Cos(turn);
        float scale = 1f - 0.22f * MathF.Abs(MathF.Sin(turn));
        // Касательная начинается вдоль плода. По мере отрыва лист перегибается и уходит в сторону.
        Vector2 fold = Center(hinge) - tangent * (0.19f * MathF.Sin(turn))
            + normal * (side * 0.15f * lift)
            + new Vector2(0f, -0.095f * lift);
        Vector2 cross = normal * (1f + 0.2f * lift) + tangent * (side * 0.52f * MathF.Sin(turn));
        return fold + cross * (HalfWidth(t) * across * scale);
    }

    private Vertex MakeVertex(float t, float across, Pigment pigment, float hinge, int side)
    {
        Vector2 point = side == 0
            ? Center(t) + Normal(Tangent(t)) * (HalfWidth(t) * across)
            : CurlSheet(t, across, hinge, side);
        if (pigment == Pigment.Shadow) point += new Vector2(0.010f, 0.016f);
        return new Vertex(Screen(point), new Vector2(t, across));
    }

    private void DrawStrip(float start, float end, float left, float right, Pigment pigment, float hinge = 0f, int side = 0)
    {
        int count = Math.Max(1, (int)MathF.Ceiling((end - start) * Sections));
        Span<Vertex> previous = stackalloc Vertex[Across + 1];
        for (int k = 0; k <= Across; k++)
            previous[k] = MakeVertex(start, left + (right - left) * k / Across, pigment, hinge, side);

        for (int i = 1; i <= count; i++)
        {
            float t = start + (end - start) * i / count;
            Vertex nextLeft = MakeVertex(t, left, pigment, hinge, side);
            for (int k = 0; k < Across; k++)
            {
                Vertex nextRight = MakeVertex(t, left + (right - left) * (k + 1) / Across, pigment, hinge, side);
                Triangle(previous[k], previous[k + 1], nextRight, pigment);
                Triangle(previous[k], nextRight, nextLeft, pigment);
                previous[k] = nextLeft;
                nextLeft = nextRight;
            }
            previous[Across] = nextLeft;
        }
    }

    private void DrawStem(float peel)
    {
        float join = Ease(peel / 0.039f);
        Vector2 foldedBase = CurlSheet(0f, 0.23f, peel, 1);
        Vector2 basePoint = Vector2.Lerp(Stem, foldedBase, join);
        Vector2 foldedDirection = Vector2.Normalize(foldedBase - CurlSheet(0.012f, 0.23f, peel, 1));
        Vector2 forward = Vector2.Normalize(Vector2.Lerp(-Tangent(0f), foldedDirection, join));
        Vector2 tip = basePoint + forward * 0.108f + Normal(forward) * 0.012f;
        Vector2 side = Normal(forward) * 0.012f;
        Vertex a = new(Screen(basePoint - side), new Vector2(0.04f, -0.6f));
        Vertex b = new(Screen(basePoint + side), new Vector2(0.04f, 0.6f));
        Vertex c = new(Screen(tip + side * 0.48f), new Vector2(0f, 0.95f));
        Vertex d = new(Screen(tip - side * 0.48f), new Vector2(0f, -0.95f));
        Triangle(a, b, c, Pigment.Peel);
        Triangle(a, c, d, Pigment.Peel);
        Vector2 mid = Vector2.Lerp(basePoint, tip, 0.79f);
        a = new Vertex(Screen(mid - side * 0.65f), Vector2.Zero);
        b = new Vertex(Screen(mid + side * 0.65f), Vector2.Zero);
        Triangle(a, b, c, Pigment.Ink);
        Triangle(a, c, d, Pigment.Ink);
    }

    private static float Cross(Vector2 a, Vector2 b) => a.X * b.Y - a.Y * b.X;

    private void Triangle(Vertex a, Vertex b, Vertex c, Pigment pigment)
    {
        Vector2 ab = b.Point - a.Point, ac = c.Point - a.Point;
        float determinant = Cross(ab, ac);
        if (MathF.Abs(determinant) < 0.00001f) return;
        float inverse = 1f / determinant;
        Vector2 low = Vector2.Min(a.Point, Vector2.Min(b.Point, c.Point));
        Vector2 high = Vector2.Max(a.Point, Vector2.Max(b.Point, c.Point));
        for (int y = Math.Max(0, (int)MathF.Floor(low.Y)); y < Math.Min(_canvas.Height, (int)MathF.Ceiling(high.Y)); y++)
        for (int x = Math.Max(0, (int)MathF.Floor(low.X)); x < Math.Min(_canvas.Width, (int)MathF.Ceiling(high.X)); x++)
        {
            Vector2 offset = new(x + 0.5f - a.Point.X, y + 0.5f - a.Point.Y);
            float u = Cross(offset, ac) * inverse;
            float v = Cross(ab, offset) * inverse;
            if (u < 0f || v < 0f || u + v > 1f) continue;
            Vector2 art = a.Art + (b.Art - a.Art) * u + (c.Art - a.Art) * v;
            _canvas.Set(x, y, Color(pigment, art));
        }
    }

    private Rgba Color(Pigment pigment, Vector2 art)
    {
        if (pigment == Pigment.Ink) return Ink;
        if (pigment == Pigment.Shadow) return Rgba.Lerp(Paper, PaperShadow, 0.21f);
        float t = art.X, cross = art.Y;
        float shade = Ease((cross + 0.85f) * 0.82f);
        float grain = _grain * Hash((int)(t * 237f), (int)((cross + 1f) * 39f));

        if (pigment == Pigment.Flesh)
        {
            float spine = 1f - Ease(MathF.Abs(cross - 0.26f) * 1.9f);
            return Rgba.Lerp(FleshDark, FleshLight, (0.30f + 0.55f * spine + 0.13f * shade) - 0.13f * grain);
        }

        if (pigment == Pigment.Pith)
        {
            if (cross < -0.90f) return Ink;
            float shine = 0.36f + 0.46f * Ease((cross + 0.92f) * 2f) - 0.16f * grain;
            return Rgba.Lerp(PeelDark, Rgba.Hex(0xFFE7A0), shine);
        }

        float scar = MathF.Abs(cross - (-0.73f + 0.18f * MathF.Sin(t * 9f)));
        float dried = 1f - Ease((t - 0.86f) * 15f);
        if (MathF.Abs(cross) > 0.91f || t < 0.027f || (t > 0.955f && grain > 0.28f))
            return Ink;
        if (scar < 0.041f && Hash((int)(t * 48f), 7) > 0.27f) return Rgba.Hex(0x674029);
        if (grain > 0.60f && Hash((int)(t * 67f), (int)(cross * 16f)) > 0.84f)
            return Rgba.Hex(0x9D5919);
        return Rgba.Lerp(PeelDark, PeelLight, 0.20f + (0.77f * shade * dried) - 0.12f * grain);
    }

    private static float Hash(int x, int y)
    {
        uint h = unchecked((uint)(x * 374761393 + y * 668265263 + 941));
        h = (h ^ (h >> 13)) * 1274126177u;
        return (h >> 16) / 65535f;
    }
}
