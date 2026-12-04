using System.Numerics;
using Phosphor.Core;
using Phosphor.Scenes;

namespace Phosphor.ScenePacks;

/// <summary>Две половины шлема отражают свет воображаемой комнаты.</summary>
public sealed class RandomAccessScene : IScene, ISceneParams, IAudioReactive, IPreferredRows
{
    public string Id => "randomaccess";
    public int PreferredRows => 61;

    private static readonly SceneParamSpec Speed = new("sweepSpeed", SceneParamKind.Float, 1f, 0f, 4f, "скорость движения бликов");
    private static readonly SceneParamSpec Audio = new("audioGlow", SceneParamKind.Float, 0.7f, 0f, 1f, "реакция бликов на звук");
    private static readonly SceneParamSpec[] Specs = { Speed, Audio };
    public IReadOnlyList<SceneParamSpec> Params => Specs;

    private enum SurfaceKind : byte { Chrome, Gold, SilverGlass, AmberGlass, Graphite }

    private readonly record struct Surface(Vector3 Reflection, float Base, float Coverage, SurfaceKind Kind);
    private readonly record struct Inks(Rgba Dark, Rgba Middle, Rgba Light);

    private static readonly Inks Chrome = Ramp(0x12151B, 0x9FABB3, 0xF5F8F0);
    private static readonly Inks Gold = Ramp(0x241007, 0xB56828, 0xFFE7A3);
    private static readonly Inks SilverGlass = Ramp(0x07090C, 0x215167, 0xB7E1E3);
    private static readonly Inks AmberGlass = Ramp(0x090709, 0x714028, 0xEBA773);
    private static readonly Inks Graphite = Ramp(0x080A0D, 0x46535A, 0xA1B6BE);

    private static readonly Vector2[] SilverShell =
    {
        new(0.01f, -0.93f), new(-0.30f, -0.92f), new(-0.49f, -0.87f), new(-0.63f, -0.77f),
        new(-0.73f, -0.64f), new(-0.81f, -0.44f), new(-0.84f, -0.25f), new(-0.90f, -0.15f),
        new(-0.97f, -0.12f), new(-0.98f, 0.24f), new(-0.92f, 0.36f), new(-0.80f, 0.45f),
        new(-0.68f, 0.68f), new(-0.49f, 0.82f), new(-0.27f, 0.91f), new(0.01f, 0.93f),
    };

    private static readonly Vector2[] GoldShell =
    {
        new(-0.01f, -0.93f), new(0.19f, -0.93f), new(0.37f, -0.90f), new(0.54f, -0.84f),
        new(0.65f, -0.76f), new(0.74f, -0.65f), new(0.81f, -0.50f), new(0.85f, -0.31f),
        new(0.87f, -0.12f), new(0.87f, 0.13f), new(0.84f, 0.33f), new(0.76f, 0.55f),
        new(0.67f, 0.69f), new(0.53f, 0.80f), new(0.34f, 0.89f), new(0.17f, 0.92f), new(-0.01f, 0.93f),
    };

    private static readonly Vector2[] SilverVisor =
    {
        new(0.02f, -0.43f), new(-0.32f, -0.45f), new(-0.56f, -0.45f), new(-0.73f, -0.41f),
        new(-0.78f, -0.34f), new(-0.77f, -0.17f), new(-0.71f, -0.09f), new(-0.57f, -0.04f),
        new(-0.35f, -0.015f), new(0.02f, 0.01f),
    };

    private static readonly Vector2[] GoldVisor =
    {
        new(-0.02f, -0.57f), new(0.21f, -0.55f), new(0.39f, -0.51f), new(0.55f, -0.43f),
        new(0.65f, -0.31f), new(0.69f, -0.17f), new(0.70f, 0.03f), new(0.67f, 0.22f),
        new(0.61f, 0.38f), new(0.50f, 0.55f), new(0.37f, 0.66f), new(0.18f, 0.74f), new(-0.02f, 0.76f),
    };

    private static readonly Vector2[] Jaw =
    {
        new(-0.81f, 0.08f), new(-0.66f, 0.14f), new(-0.54f, 0.25f), new(-0.43f, 0.44f),
        new(-0.25f, 0.54f), new(0.01f, 0.57f), new(0.01f, 0.88f), new(-0.28f, 0.84f),
        new(-0.50f, 0.74f), new(-0.65f, 0.61f), new(-0.79f, 0.36f),
    };

    private static readonly Vector2[] Faceplate =
    {
        new(0.02f, 0.06f), new(-0.39f, 0.079f), new(-0.58f, 0.12f), new(-0.46f, 0.21f),
        new(-0.37f, 0.40f), new(-0.23f, 0.48f), new(0.02f, 0.50f),
    };

    private RetroCanvas _canvas = null!;
    private Surface[] _surfaces = Array.Empty<Surface>();
    private float _phase, _speed, _audioAmount, _sound, _soundTarget;

    public void Init(int cols, int rows, Random rng, SceneOptions options)
    {
        _canvas = new RetroCanvas(cols, rows, CanvasMode.Sextant);
        _surfaces = new Surface[_canvas.Pixels.Length];
        _speed = options.Speed * Math.Clamp(options.GetFloat(Speed.Name, Speed.Default), Speed.Min, Speed.Max);
        _audioAmount = Math.Clamp(options.GetFloat(Audio.Name, Audio.Default), Audio.Min, Audio.Max);
        _phase = 0.38f;
        _sound = _soundTarget = 0f;

        float aspect = Math.Max(0.25f, options.CellAspect) * 2f / 3f;
        float scale = 0.409f * Math.Min(_canvas.Width, _canvas.Height * aspect);
        float pixel = Math.Max(1f, aspect) / scale;
        for (int y = 0; y < _canvas.Height; y++)
        for (int x = 0; x < _canvas.Width; x++)
        {
            var p = new Vector2((x + 0.5f - _canvas.Width * 0.50f) / scale,
                (y + 0.5f - _canvas.Height * 0.51f) * aspect / scale);
            _surfaces[y * _canvas.Width + x] = Rasterize(p, pixel);
        }
    }

    public void OnAudio(in AudioFrame audio)
    {
        _soundTarget = audio.Active ? 0.42f * audio.Level + 0.58f * audio.BeatPulse : 0f;
    }

    public void Update(float dt)
    {
        if (dt <= 0f || !float.IsFinite(dt)) return;
        _phase = (_phase + dt * _speed * 0.57f) % MathF.Tau;
        _sound += (_soundTarget - _sound) * (1f - MathF.Exp(-7f * dt));
    }

    public void Draw(CharGrid grid)
    {
        // Световые прямоугольники отражаются в выпуклой поверхности и проплывают по шлему.
        float travel = MathF.Sin(_phase);
        float ceiling = MathF.Cos(_phase);
        float audio = _sound * _audioAmount;
        for (int i = 0; i < _surfaces.Length; i++)
        {
            Surface surface = _surfaces[i];
            if (surface.Coverage <= 0f)
            {
                _canvas.Pixels[i] = Rgba.Black;
                continue;
            }

            Vector3 r = surface.Reflection;
            float strip = Band(r.X + 0.26f * r.Y, 0.05f + travel * 0.78f, 0.10f, 0.20f);
            float skylight = Band(r.Y - 0.14f * r.X, -0.79f + 0.19f * ceiling, 0.11f, 0.38f);
            float returnLight = Band(r.X - r.Y * 0.49f, -0.78f + travel * 0.22f, 0.043f, 0.16f);
            bool glass = surface.Kind is SurfaceKind.SilverGlass or SurfaceKind.AmberGlass;
            float moving = strip * (glass ? 0.24f : 0.28f) + skylight * (glass ? 0.12f : 0.39f) + returnLight * 0.14f;
            float strength = Math.Clamp(surface.Base + moving * (1f + audio * 0.62f), 0f, 1f);
            var palette = surface.Kind switch
            {
                SurfaceKind.Chrome => Chrome,
                SurfaceKind.Gold => Gold,
                SurfaceKind.SilverGlass => SilverGlass,
                SurfaceKind.AmberGlass => AmberGlass,
                _ => Graphite,
            };
            Rgba color = strength < 0.58f ? Rgba.Lerp(palette.Dark, palette.Middle, strength / 0.58f)
                : Rgba.Lerp(palette.Middle, palette.Light, (strength - 0.58f) / 0.42f);
            _canvas.Pixels[i] = color.Scale(surface.Coverage);
        }
        _canvas.Present(grid);
    }

    private static Surface Rasterize(Vector2 p, float pixel)
    {
        if (MathF.Abs(p.X) > 1f + pixel || MathF.Abs(p.Y) > 0.96f + pixel) return default;
        bool silver = p.X < 0f;
        float shell = SignedDistance(p, silver ? SilverShell : GoldShell);
        // Стык половин проходит внутри силуэта и остаётся непрозрачным.
        if (MathF.Abs(p.X) < pixel && MathF.Abs(p.Y) < 0.91f)
            shell = MathF.Min(-pixel, shell);
        float coverage = Math.Clamp(0.5f - shell / pixel, 0f, 1f);
        if (coverage == 0f) return default;

        float visor = SignedDistance(p, silver ? SilverVisor : GoldVisor);
        var kind = silver ? SurfaceKind.Chrome : SurfaceKind.Gold;
        float rim = Band(MathF.Abs(shell), 0.029f, 0.015f, 0.032f);
        float visorRim = Band(visor, 0.023f, 0.009f, 0.023f);
        float value = 0.23f + 0.22f * rim + 0.22f * visorRim;

        // Статичная граница светлого потолка и тёмной стены читается даже при нулевой скорости.
        float horizon = p.Y + (silver ? p.X * 0.15f : -p.X * 0.27f) + 0.07f;
        value += 0.14f * (1f - Smooth(-0.036f, 0.055f, horizon));
        Vector3 normal = Normal(p, new Vector2(0f, -0.075f), new Vector2(silver ? 1.07f : 0.97f, 1.02f));

        if (visor < 0f)
        {
            kind = silver ? SurfaceKind.SilverGlass : SurfaceKind.AmberGlass;
            normal = Normal(p, new Vector2(0f, silver ? -0.23f : 0.08f), new Vector2(0.97f, silver ? 0.57f : 0.92f));
            value = 0.025f + 0.091f * normal.Z + 0.24f * Band(visor, -0.011f, 0.007f, 0.011f);
            float stripe = silver ? p.Y + p.X * p.X * 0.09f + 0.32f : p.Y + p.X * p.X * 0.71f + 0.40f;
            value += 0.10f * Band(stripe, 0f, 0.012f, 0.056f);
        }
        else if (silver)
        {
            ShadeSilver(p, ref kind, ref value, ref normal);
        }
        else
        {
            ShadeGold(p, ref kind, ref value, ref normal);
        }

        float split = 1f - Smooth(0.001f, 0.016f, MathF.Abs(p.X));
        value *= 1f - 0.31f * split;
        var reflected = new Vector3(2f * normal.Z * normal.X, 2f * normal.Z * normal.Y, 2f * normal.Z * normal.Z - 1f);
        return new Surface(reflected, value, coverage, kind);
    }

    private static void ShadeSilver(Vector2 p, ref SurfaceKind kind, ref float value, ref Vector3 normal)
    {
        float jaw = SignedDistance(p, Jaw);
        float plate = SignedDistance(p, Faceplate);
        if (jaw < 0f)
        {
            value *= 0.82f;
            normal = Normal(p, new Vector2(-0.22f, 0.39f), new Vector2(0.89f, 0.81f));
        }
        if (plate < 0f)
        {
            value = 0.52f;
            normal = Normal(p, new Vector2(-0.23f, 0.28f), new Vector2(0.77f, 0.42f));
        }
        value += 0.18f * Band(jaw, 0.013f, 0.008f, 0.024f);
        value += 0.21f * Band(plate, 0.008f, 0.007f, 0.027f);

        float lip = p.Y - (0.67f - 0.16f * p.X * p.X);
        if (p.X > -0.43f)
        {
            value -= 0.19f * Band(lip, 0.001f, 0.012f, 0.016f);
            value += 0.20f * Band(lip, 0.029f, 0.007f, 0.021f);
        }

        float earpiece = Ellipse(p, new Vector2(-0.866f, 0.10f), new Vector2(0.103f, 0.242f));
        if (earpiece < 1f)
        {
            float grooves = Band(p.Y, -0.036f, 0.013f, 0.012f) + Band(p.Y, 0.063f, 0.013f, 0.012f)
                + Band(p.Y, 0.163f, 0.013f, 0.012f);
            kind = SurfaceKind.Graphite;
            value = 0.13f + 0.47f * Band(earpiece, 0.87f, 0.075f, 0.10f) + 0.31f * grooves;
            normal = Normal(p, new Vector2(-0.863f, 0.08f), new Vector2(0.22f, 0.28f));
        }
        float brow = p.Y + 0.63f + 0.16f * p.X * p.X;
        value += 0.10f * Band(brow, 0f, 0.007f, 0.031f);
    }

    private static void ShadeGold(Vector2 p, ref SurfaceKind kind, ref float value, ref Vector3 normal)
    {
        float earpiece = Ellipse(p, new Vector2(0.764f, 0.092f), new Vector2(0.102f, 0.228f));
        if (earpiece < 1f)
        {
            kind = SurfaceKind.Gold;
            value = 0.25f + 0.37f * Band(earpiece, 0.79f, 0.12f, 0.12f);
            normal = Normal(p, new Vector2(0.756f, 0.08f), new Vector2(0.16f, 0.36f));
        }
        float brow = p.Y + 0.70f - 0.30f * p.X * p.X;
        value += 0.19f * Band(brow, 0f, 0.013f, 0.049f);
        float chin = p.Y - 0.842f + 0.31f * p.X * p.X;
        value += 0.20f * Band(chin, 0f, 0.012f, 0.035f);
    }

    private static Inks Ramp(uint dark, uint middle, uint light) => new(Rgba.Hex(dark), Rgba.Hex(middle), Rgba.Hex(light));

    private static float Band(float x, float center, float width, float feather) =>
        1f - Smooth(width, width + feather, MathF.Abs(x - center));

    private static float Smooth(float from, float to, float v)
    {
        float t = Math.Clamp((v - from) / (to - from), 0f, 1f);
        return t * t * (3f - 2f * t);
    }

    private static Vector3 Normal(Vector2 p, Vector2 center, Vector2 radii)
    {
        Vector2 q = (p - center) / radii;
        return Vector3.Normalize(new Vector3(q, MathF.Sqrt(MathF.Max(0.02f, 1f - q.LengthSquared()))));
    }

    private static float Ellipse(Vector2 p, Vector2 center, Vector2 radii) => ((p - center) / radii).Length();

    private static float SignedDistance(Vector2 point, Vector2[] contour)
    {
        bool inside = false;
        float nearestSquared = float.PositiveInfinity;
        Vector2 a = contour[^1];
        foreach (Vector2 b in contour)
        {
            Vector2 edge = b - a;
            Vector2 relative = point - a;
            float t = Math.Clamp(Vector2.Dot(edge, relative) / edge.LengthSquared(), 0f, 1f);
            nearestSquared = MathF.Min(nearestSquared, (relative - edge * t).LengthSquared());
            if ((a.Y > point.Y) != (b.Y > point.Y) && relative.X < edge.X * relative.Y / edge.Y)
                inside = !inside;
            a = b;
        }
        return (inside ? -1f : 1f) * MathF.Sqrt(nearestSquared);
    }
}
