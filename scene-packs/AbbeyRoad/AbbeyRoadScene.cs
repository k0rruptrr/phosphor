using System.Numerics;
using Phosphor.Core;
using Phosphor.Scenes;

namespace Phosphor.ScenePacks;

/// <summary>Четыре фигуры переходят солнечную улицу со старым белым автомобилем и густой листвой.</summary>
public sealed class AbbeyRoadScene : IScene, ISceneParams
{
    private const float CameraHeight = 1.52f;
    private const float RoadHalfWidth = 3.7f;
    private const float CrossingDepth = 4.1f;
    private const float GaitLength = 1.18f;
    private const float WalkerSpacing = 1.18f;
    private static readonly SceneParamSpec Pace = new("pace", SceneParamKind.Float, 1f, 0f, 2.5f, "темп шага");
    private static readonly SceneParamSpec[] Specs = { Pace };

    private static readonly Rgba FoliageShade = Rgba.Hex(0x142F27);
    private static readonly Rgba FoliageLight = Rgba.Hex(0x829E44);
    private static readonly Rgba Sky = Rgba.Hex(0x78AFCA);
    private static readonly Rgba SkyHaze = Rgba.Hex(0xCED6B4);
    private static readonly Rgba Stone = Rgba.Hex(0xD3BF9D);
    private static readonly Rgba Asphalt = Rgba.Hex(0x55545B);
    private static readonly Rgba RoadMark = Rgba.Hex(0xF3EAD0);
    private static readonly Rgba RoadShadow = Rgba.Hex(0x222B35);
    private static readonly Rgba Brick = Rgba.Hex(0x9F684D);
    private static readonly Rgba Window = Rgba.Hex(0x38414B);
    private static readonly Rgba Tire = Rgba.Hex(0x22242D);

    private readonly record struct Walker(float Height, float Build, float Phase, Rgba Jacket, Rgba Trousers, Rgba Skin, Rgba Hair, Rgba Shoes);
    private static readonly Walker[] Walkers =
    {
        new(1.86f, 1.02f, 0.12f, Rgba.Hex(0xF2E5CF), Rgba.Hex(0xD3CCBE), Rgba.Hex(0xC69374), Rgba.Hex(0x553629), Rgba.Hex(0xCBBEAD)),
        new(1.71f, 0.94f, 0.44f, Rgba.Hex(0x303239), Rgba.Hex(0x282A32), Rgba.Hex(0xD1A080), Rgba.Hex(0x322521), Rgba.Hex(0x24252D)),
        new(1.84f, 1.04f, 0.84f, Rgba.Hex(0x464957), Rgba.Hex(0x383942), Rgba.Hex(0xD1A185), Rgba.Hex(0x473329), Rgba.Hex(0xB98970)),
        new(1.78f, 0.98f, 0.28f, Rgba.Hex(0x6388A1), Rgba.Hex(0x4C738D), Rgba.Hex(0xB88063), Rgba.Hex(0x392923), Rgba.Hex(0x75604F)),
    };

    private RetroCanvas _canvas = null!;
    private Rgba[] _street = Array.Empty<Rgba>();
    private float _focalX, _focalY, _center, _horizon;
    private float _distance, _loopLength, _speed;

    public string Id => "abbeyroad";
    public IReadOnlyList<SceneParamSpec> Params => Specs;

    public void Init(int cols, int rows, Random rng, SceneOptions options)
    {
        _canvas = new RetroCanvas(cols, rows, CanvasMode.HalfBlock);
        _focalY = _canvas.Height * 0.68f;
        _focalX = _focalY * Math.Clamp(options.CellAspect * 0.5f, 0.4f, 2.2f);
        _center = _canvas.Width * 0.50f;
        _horizon = _canvas.Height * 0.43f;
        float viewWidth = _canvas.Width * CrossingDepth / _focalX;
        // Целое число шагов в цикле сохраняет фазу походки за краем экрана.
        float groupWidth = WalkerSpacing * (Walkers.Length - 1);
        _loopLength = MathF.Ceiling((viewWidth + groupWidth + 0.75f) / GaitLength) * GaitLength;
        _distance = _loopLength * 0.5f + viewWidth * 0.21f;
        _speed = options.Speed * Math.Clamp(options.GetFloat(Pace.Name, Pace.Default), Pace.Min, Pace.Max);

        DrawStreet();
        DrawBuildings();
        DrawTrees(rng);
        DrawCar(-2.65f, 8.2f, 1.05f, Rgba.Hex(0xE2DED0));
        DrawCar(2.82f, 13.0f, 0.88f, Rgba.Hex(0x687D8B));
        DrawCar(-2.52f, 17.0f, 0.81f, Rgba.Hex(0x946959));
        _street = (Rgba[])_canvas.Pixels.Clone();
    }

    public void Update(float dt)
    {
        if (dt > 0f && float.IsFinite(dt))
            _distance = (_distance + dt * _speed) % _loopLength;
    }

    public void Draw(CharGrid grid)
    {
        _street.CopyTo(_canvas.Pixels, 0);
        for (int i = 0; i < Walkers.Length; i++)
        {
            float along = _distance - WalkerSpacing * i;
            float x = along % _loopLength - _loopLength * 0.5f;
            if (along < 0f) x += _loopLength;
            DrawWalker(Walkers[i], x, along, CrossingDepth + (i % 2) * 0.035f);
        }
        _canvas.Present(grid);
    }

    private Vector2 Project(float x, float height, float depth) =>
        new(_center + x * _focalX / depth, _horizon + (CameraHeight - height) * _focalY / depth);

    private void DrawStreet()
    {
        for (int y = 0; y < _canvas.Height; y++)
        {
            float yc = y + 0.5f - _horizon;
            if (yc <= 0f)
            {
                var color = Rgba.Lerp(SkyHaze, Sky, Math.Clamp(-yc / MathF.Max(1f, _horizon), 0f, 1f));
                _canvas.FillRect(0, y, _canvas.Width, y + 1, color);
                continue;
            }

            float depth = CameraHeight * _focalY / yc;
            float haze = Math.Clamp((depth - 9f) / 55f, 0f, 0.68f);
            for (int x = 0; x < _canvas.Width; x++)
            {
                float worldX = (x + 0.5f - _center) * depth / _focalX;
                float edge = MathF.Abs(worldX);
                Rgba color;
                if (edge < RoadHalfWidth)
                {
                    bool crossing = depth >= 2.35f && depth < 5.65f && edge < RoadHalfWidth - 0.20f;
                    float stripeX = (worldX + 3.5f) % 1.0f;
                    bool stripe = crossing && stripeX < 0.64f;
                    float centerDash = Math.Clamp(1f - MathF.Abs(worldX) * 18f, 0f, 1f);
                    bool dash = depth > 6.7f && depth % 5.5f < 2.25f;
                    float dapple = 0.5f + 0.5f * MathF.Sin(1.8f * worldX - 1.7f * depth + MathF.Sin(depth * 2.4f));
                    float shade = (0.11f + 0.37f * dapple) * Math.Clamp((edge - 0.8f) / 2.7f, 0f, 1f);
                    color = Rgba.Lerp(stripe ? RoadMark : Asphalt, RoadShadow, shade * (stripe ? 0.46f : 0.8f));
                    if (dash) color = Rgba.Lerp(color, RoadMark, centerDash * 0.72f);
                }
                else if (edge < RoadHalfWidth + 0.19f)
                    color = Rgba.Lerp(Stone, RoadShadow, 0.30f);
                else if (edge < RoadHalfWidth + 2.1f)
                {
                    bool joint = depth % 0.83f < 0.045f;
                    color = joint ? Rgba.Lerp(Stone, RoadShadow, 0.32f) : Stone;
                }
                else
                    color = FoliageShade;
                _canvas.Set(x, y, Rgba.Lerp(color, SkyHaze, haze));
            }
        }
    }

    private void DrawBuildings()
    {
        for (int side = -1; side <= 1; side += 2)
        {
            for (int depth = 46; depth >= 6; depth -= 4)
            {
                float near = depth, far = depth + 3.82f;
                float edge = side * (RoadHalfWidth + 2.8f);
                float height = 5.55f + ((depth / 4) % 3) * 0.42f;
                float haze = Math.Clamp((depth - 8f) / 55f, 0f, 0.49f);
                var facade = Rgba.Lerp(side > 0 ? Brick : Rgba.Hex(0x857366), SkyHaze, haze);
                PaintQuad(Project(edge, 0f, near), Project(edge, height, near), Project(edge, height, far), Project(edge, 0f, far), facade);
                PaintQuad(Project(edge, height, near), Project(edge, height + 0.72f, near + 0.36f),
                    Project(edge, height + 0.72f, far), Project(edge, height, far), Rgba.Lerp(RoadShadow, SkyHaze, haze));
                PaintQuad(Project(edge, 2.6f, near), Project(edge, 2.74f, near), Project(edge, 2.74f, far), Project(edge, 2.6f, far),
                    Rgba.Lerp(Stone, facade, 0.38f));
                for (int row = 0; row < 2; row++)
                for (int col = 0; col < 3; col++)
                {
                    float baseY = 0.87f + row * 2.22f;
                    float windowZ = near + 0.42f + col * 1.04f;
                    PaintQuad(Project(edge, baseY, windowZ), Project(edge, baseY + 1.19f, windowZ),
                        Project(edge, baseY + 1.19f, windowZ + 0.56f), Project(edge, baseY, windowZ + 0.56f),
                        Rgba.Lerp(Window, SkyHaze, haze));
                }
                float fenceX = side * (RoadHalfWidth + 2.15f);
                PaintQuad(Project(fenceX, 0.55f, near), Project(fenceX, 0.68f, near),
                    Project(fenceX, 0.68f, far), Project(fenceX, 0.55f, far), Rgba.Lerp(Stone, facade, 0.21f));
                PaintQuad(Project(fenceX, 0f, near), Project(fenceX, 0.8f, near),
                    Project(fenceX, 0.8f, near + 0.14f), Project(fenceX, 0f, near + 0.14f), facade);
            }
        }
    }

    private void DrawTrees(Random rng)
    {
        for (int i = 12; i >= 0; i--)
        for (int side = -1; side <= 1; side += 2)
        {
            float depth = 4.45f + i * 3.4f + rng.NextSingle() * 1.35f;
            float vergeX = side * (RoadHalfWidth + 1.65f + rng.NextSingle() * 0.65f);
            var root = Project(vergeX, 0.02f, depth);
            var crown = Project(vergeX, 4.6f + rng.NextSingle() * 1.18f, depth);
            float unit = _focalX / depth;
            float vertical = _focalY / depth;
            float haze = Math.Clamp((depth - 8f) / 62f, 0f, 0.51f);
            var bark = Rgba.Lerp(Rgba.Hex(0x574B36), SkyHaze, haze);
            PaintQuad(root - new Vector2(unit * 0.18f, 0f), crown - new Vector2(unit * 0.09f, 0f),
                crown + new Vector2(unit * 0.06f, 0f), root + new Vector2(unit * 0.18f, 0f), bark);
            var branch = crown + new Vector2(-side * unit * 0.84f, vertical * 1.12f);
            Line(root + (crown - root) * 0.55f, branch, 0.095f * unit, 0.06f * vertical, bark);
            Ellipse(crown, unit * 1.71f, vertical * 1.95f, Rgba.Lerp(FoliageShade, SkyHaze, haze * 0.85f));
            for (int clump = 0; clump < 48; clump++)
            {
                float angle = rng.NextSingle() * MathF.Tau;
                float offset = MathF.Sqrt(rng.NextSingle());
                float tx = MathF.Cos(angle) * offset, ty = MathF.Sin(angle) * offset;
                float extent = 0.20f + rng.NextSingle() * 0.55f;
                float light = Math.Clamp(0.20f + 0.15f * tx - 0.23f * ty + rng.NextSingle() * 0.46f, 0f, 1f);
                var leaves = Rgba.Lerp(Rgba.Lerp(FoliageShade, FoliageLight, light), SkyHaze, haze);
                Ellipse(crown + new Vector2(tx * unit * 1.76f, ty * vertical * 1.9f),
                    unit * extent, vertical * extent * 0.67f, leaves);
            }
        }
    }

    private void DrawCar(float worldX, float depth, float size, Rgba paint)
    {
        var see = Project(worldX, 0f, depth);
        float sx = size * _focalX / depth, sy = size * _focalY / depth;
        Vector2 At(float x, float y) => see + new Vector2(x * sx, y * sy);
        Ellipse(At(0.04f, 0.05f), sx * 0.91f, sy * 0.14f, RoadShadow);
        Ellipse(At(-0.55f, -0.15f), sx * 0.23f, sy * 0.20f, Tire);
        Ellipse(At(0.55f, -0.15f), sx * 0.23f, sy * 0.20f, Tire);
        Ellipse(At(0f, -0.39f), sx * 0.84f, sy * 0.41f, Rgba.Lerp(Window, paint, 0.83f));
        Ellipse(At(-0.04f, -0.73f), sx * 0.59f, sy * 0.63f, paint);
        Ellipse(At(-0.04f, -0.94f), sx * 0.40f, sy * 0.25f, Window);
        Ellipse(At(-0.57f, -0.41f), sx * 0.115f, sy * 0.12f, RoadMark);
        Ellipse(At(0.57f, -0.41f), sx * 0.115f, sy * 0.12f, RoadMark);
        Line(At(-0.68f, -0.21f), At(0.68f, -0.21f), 0.045f * sx, 0.036f * sy, Rgba.Hex(0xA0ABB2));
        Line(At(-0.20f, -0.28f), At(0.20f, -0.28f), 0.074f * sx, 0.060f * sy, Tire);
    }

    private void DrawWalker(Walker walker, float x, float along, float depth)
    {
        var feet = Project(x, 0f, depth);
        float sx = _focalX / depth * walker.Height;
        float sy = _focalY / depth * walker.Height;
        if (feet.X + sx * 0.45f < 0f || feet.X - sx * 0.45f >= _canvas.Width) return;

        float gait = along / GaitLength + walker.Phase;
        float phase = gait - MathF.Floor(gait);
        float swing = MathF.Cos(MathF.Tau * phase);
        float bob = 0.015f * (1f - MathF.Cos(2f * MathF.Tau * phase));
        DrawShadow(feet + new Vector2(0.14f * sx, 0.038f * sy), sx * 0.32f, sy * 0.051f);

        Vector2 At(float u, float v) => feet + new Vector2(u * sx, -v * sy);
        var hip = At(0f, 0.47f + bob);
        var shoulder = At(0.046f, 0.76f + bob);
        DrawLeg(hip + new Vector2(-0.024f * sx, 0f), feet,
            (phase + 0.5f) % 1f, sx, sy, Rgba.Lerp(walker.Trousers, Tire, 0.3f), walker.Shoes);
        DrawArm(shoulder + new Vector2(0.03f * sx, 0f), At(0.15f * swing, 0.47f + bob), sx, sy,
            Rgba.Lerp(walker.Jacket, Tire, 0.35f), walker.Skin);
        DrawLeg(hip, feet, phase, sx, sy, walker.Trousers, walker.Shoes);

        float build = walker.Build;
        PaintQuad(At((-0.044f * build), 0.79f + bob), At(0.118f * build, 0.76f + bob),
            At(0.076f * build, 0.46f + bob), At(-0.083f * build, 0.49f + bob), walker.Jacket);
        PaintQuad(At(0.054f, 0.773f + bob), At(0.109f, 0.75f + bob), At(0.088f, 0.602f + bob),
            At(0.063f, 0.718f + bob), Rgba.Lerp(walker.Jacket, RoadMark, 0.29f));
        DrawArm(shoulder, At(-0.16f * swing, 0.48f + bob), sx, sy, walker.Jacket, walker.Skin);
        Line(At(0.071f, 0.768f + bob), At(0.079f, 0.87f + bob), sx * 0.039f, sy * 0.045f, walker.Skin);
        Ellipse(At(0.086f, 0.911f + bob), sx * 0.074f, sy * 0.092f, walker.Hair);
        Ellipse(At(0.113f, 0.887f + bob), sx * 0.049f, sy * 0.065f, walker.Skin);
        Ellipse(At(0.151f, 0.881f + bob), sx * 0.023f, sy * 0.024f, walker.Skin);
    }

    private void DrawLeg(Vector2 hip, Vector2 feet, float phase, float sx, float sy, Rgba cloth, Rgba shoe)
    {
        // Опорная стопа откатывается со скоростью корпуса, перенос возвращает её вперёд.
        const float stance = 0.58f;
        float transfer = (phase - stance) / (1f - stance);
        float footX = phase < stance ? 0.191f - 0.633f * phase : -0.176f + 0.367f * Smooth(transfer);
        float lift = phase < stance ? 0f : 0.107f * MathF.Sin(transfer * MathF.PI);
        var ankle = feet + new Vector2(footX * sx, -(0.032f + lift) * sy);
        var knee = Vector2.Lerp(hip, ankle, 0.47f) + new Vector2(sx * (0.035f + lift * 0.42f), 0f);
        Line(hip, knee, sx * 0.048f, sy * 0.046f, cloth);
        Line(knee, ankle, sx * 0.037f, sy * 0.039f, cloth);
        Line(ankle, ankle + new Vector2(0.081f * sx, 0.007f * sy), sx * 0.025f, sy * 0.022f, shoe);
    }

    private void DrawArm(Vector2 shoulder, Vector2 hand, float sx, float sy, Rgba sleeve, Rgba skin)
    {
        var elbow = Vector2.Lerp(shoulder, hand, 0.52f) - new Vector2(sx * 0.041f, 0f);
        Line(shoulder, elbow, sx * 0.040f, sy * 0.042f, sleeve);
        Line(elbow, hand, sx * 0.032f, sy * 0.030f, sleeve);
        Ellipse(hand, sx * 0.028f, sy * 0.031f, skin);
    }

    private static float Smooth(float amount) => amount * amount * (3f - 2f * amount);

    private void DrawShadow(Vector2 center, float rx, float ry)
    {
        for (int y = Math.Max(0, (int)MathF.Floor(center.Y - ry));
             y < Math.Min(_canvas.Height, (int)MathF.Ceiling(center.Y + ry)); y++)
        for (int x = Math.Max(0, (int)MathF.Floor(center.X - rx));
             x < Math.Min(_canvas.Width, (int)MathF.Ceiling(center.X + rx)); x++)
        {
            float dx = (x + 0.5f - center.X) / rx, dy = (y + 0.5f - center.Y) / ry;
            float opacity = 0.58f * MathF.Max(0f, 1f - dx * dx - dy * dy);
            _canvas.Set(x, y, Rgba.Lerp(_canvas.Get(x, y), RoadShadow, opacity));
        }
    }

    private void Line(Vector2 a, Vector2 b, float rx, float ry, Rgba color)
    {
        var delta = b - a;
        int count = Math.Max(1, (int)MathF.Ceiling(delta.Length() / MathF.Max(0.5f, MathF.Min(rx, ry) * 0.55f)));
        for (int i = 0; i <= count; i++)
            Ellipse(a + delta * (i / (float)count), rx, ry, color);
    }

    private void Ellipse(Vector2 center, float rx, float ry, Rgba color)
    {
        rx = MathF.Max(0.42f, rx);
        ry = MathF.Max(0.42f, ry);
        int top = Math.Clamp((int)MathF.Ceiling(center.Y - ry - 0.5f), 0, _canvas.Height);
        int bottom = Math.Clamp((int)MathF.Floor(center.Y + ry - 0.5f) + 1, 0, _canvas.Height);
        for (int y = top; y < bottom; y++)
        {
            float dy = (y + 0.5f - center.Y) / ry;
            float span = rx * MathF.Sqrt(MathF.Max(0f, 1f - dy * dy));
            int left = (int)MathF.Ceiling(center.X - span - 0.5f);
            int right = (int)MathF.Floor(center.X + span - 0.5f) + 1;
            _canvas.FillRect(left, y, right, y + 1, color);
        }
    }

    private void PaintQuad(Vector2 a, Vector2 b, Vector2 c, Vector2 d, Rgba color)
    {
        float minY = MathF.Min(MathF.Min(a.Y, b.Y), MathF.Min(c.Y, d.Y));
        float maxY = MathF.Max(MathF.Max(a.Y, b.Y), MathF.Max(c.Y, d.Y));
        int top = Math.Clamp((int)MathF.Ceiling(minY - 0.5f), 0, _canvas.Height);
        int bottom = Math.Clamp((int)MathF.Floor(maxY - 0.5f) + 1, 0, _canvas.Height);
        for (int y = top; y < bottom; y++)
        {
            float left = float.PositiveInfinity, right = float.NegativeInfinity;
            CrossEdge(a, b, y + 0.5f, ref left, ref right);
            CrossEdge(b, c, y + 0.5f, ref left, ref right);
            CrossEdge(c, d, y + 0.5f, ref left, ref right);
            CrossEdge(d, a, y + 0.5f, ref left, ref right);
            if (left <= right)
                _canvas.FillRect((int)MathF.Ceiling(left - 0.5f), y, (int)MathF.Floor(right - 0.5f) + 1, y + 1, color);
        }
    }

    private static void CrossEdge(Vector2 a, Vector2 b, float y, ref float left, ref float right)
    {
        if (y < MathF.Min(a.Y, b.Y) || y >= MathF.Max(a.Y, b.Y)) return;
        float x = a.X + (b.X - a.X) * ((y - a.Y) / (b.Y - a.Y));
        left = MathF.Min(left, x);
        right = MathF.Max(right, x);
    }
}
