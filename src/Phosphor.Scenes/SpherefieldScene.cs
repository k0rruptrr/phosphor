using Phosphor.Core;

namespace Phosphor.Scenes;

/// <summary>Автоматический пролёт над полем сфер к световому проёму.</summary>
public sealed class SpherefieldScene : IScene, ISceneParams, IAudioReactive
{
    public string Id => "spherefield";

    private static readonly SceneParamSpec[] Specs =
    {
        new("cameraSpeed", SceneParamKind.Float, 1f, 0f, 3f, "скорость камеры"),
        new("density", SceneParamKind.Float, 1f, 0.6f, 1.6f, "плотность поля сфер"),
        new("sphereSize", SceneParamKind.Float, 1f, 0.6f, 1.25f, "размер сфер"),
        new("lighting", SceneParamKind.Float, 1f, 0.3f, 2f, "яркость проёма и подсветки"),
    };

    public IReadOnlyList<SceneParamSpec> Params => Specs;

    private const float CameraHeight = 1.55f;
    private const float GateZ = 24f;
    private const float GateHalfWidth = 3.8f;
    private const float GateHeight = 10.7f;
    private const float CycleSeconds = 24f;
    private static readonly Rgba Dark = Rgba.Hex(0x090A16);
    private static readonly Rgba WallBlue = Rgba.Hex(0x143259);
    private static readonly Rgba SkyTop = Rgba.Hex(0x233E77);
    private static readonly Rgba SkyBottom = Rgba.Hex(0xC8EBFD);
    private static readonly Rgba RimBlue = Rgba.Hex(0x4B8DC2);

    private readonly record struct Sphere(float X, float Y, float Z, float Radius);
    private static readonly Sphere[] FarSpheres = { new(1.9f, 6.4f, 31f, 0.54f), new(-2.7f, 3.6f, 34f, 0.46f) };

    private RetroCanvas _canvas = null!;
    private float[] _depth = Array.Empty<float>();
    private Sphere[] _spheres = Array.Empty<Sphere>();
    private float _fx, _fy, _speed, _lighting, _time, _audio, _audioTarget;
    private bool _audioEnabled, _hasLooped;

    public void Init(int cols, int rows, Random rng, SceneOptions options)
    {
        _canvas = new RetroCanvas(cols, rows, CanvasMode.HalfBlock);
        _depth = new float[_canvas.Pixels.Length];
        float aspect = Math.Clamp(options.CellAspect, 0.5f, 4f) * 0.5f;
        _fx = MathF.Min(_canvas.Width, _canvas.Height * aspect) * 0.96f;
        _fy = _fx / aspect;
        _speed = options.Speed * Read(options, Specs[0]);
        _lighting = Read(options, Specs[3]);
        _audioEnabled = options.GetBool("audio", false);
        _time = _audio = _audioTarget = 0f;
        _hasLooped = false;

        float step = 1.25f / Read(options, Specs[1]);
        float size = Read(options, Specs[2]);
        var spheres = new List<Sphere>();
        for (int row = 0; row * step < 48f; row++)
        for (float x = -24f; x <= 24f; x += step)
        {
            float radius = (0.51f + rng.NextSingle() * 0.12f) * size;
            float px = x + (row % 2) * step * 0.5f + (rng.NextSingle() - 0.5f) * 0.22f;
            float pz = row * step + (rng.NextSingle() - 0.5f) * 0.24f;
            spheres.Add(new Sphere(px, radius, pz, radius));
        }
        _spheres = spheres.ToArray();
    }

    private static float Read(SceneOptions options, SceneParamSpec spec) =>
        Math.Clamp(options.GetFloat(spec.Name, spec.Default), spec.Min, spec.Max);

    public void Update(float dt)
    {
        if (!(dt > 0f) || !float.IsFinite(dt)) return;
        _time += dt * _speed;
        if (_time >= CycleSeconds)
        {
            _time %= CycleSeconds;
            _hasLooped = true;
        }
        _audio += (_audioTarget - _audio) * (1f - MathF.Exp(-4f * dt));
    }

    public void OnAudio(in AudioFrame audio) =>
        _audioTarget = _audioEnabled && audio.Active ? Math.Clamp(audio.Bass, 0f, 1f) : 0f;

    public void Draw(CharGrid grid)
    {
        float cameraZ = 2.5f + _time * 0.33f;
        float cameraX = MathF.Sin(_time * 0.12f) * 0.42f;
        float light = _lighting * (1f + 0.24f * _audio);
        // В конце пролёта свет гаснет и камера возвращается к началу.
        float fade = Math.Clamp((CycleSeconds - _time) / 2f, 0f, 1f);
        if (_hasLooped) fade = MathF.Min(fade, _time / 1.5f);
        DrawBackdrop(cameraX, cameraZ, light);
        foreach (var sphere in FarSpheres) DrawSphere(sphere, cameraX, cameraZ, light);
        foreach (var sphere in _spheres) DrawSphere(sphere, cameraX, cameraZ, light);
        if (fade < 1f)
            for (int i = 0; i < _canvas.Pixels.Length; i++) _canvas.Pixels[i] = _canvas.Pixels[i].Scale(fade);
        _canvas.Present(grid);
    }

    private void DrawBackdrop(float cameraX, float cameraZ, float light)
    {
        float z = GateZ - cameraZ;
        float center = _canvas.Width * 0.5f - _fx * cameraX / z;
        float half = _fx * GateHalfWidth / z;
        float top = Horizon + _fy * (CameraHeight - GateHeight) / z;
        float bottom = Horizon + _fy * CameraHeight / z;
        for (int y = 0; y < _canvas.Height; y++)
        {
            float sampleY = y + 0.5f;
            bool aboveFloor = sampleY < bottom;
            float height = Math.Clamp((sampleY - top) / (bottom - top), 0f, 1f);
            float spillFalloff = aboveFloor ? 1f : 1f / (1f + 10f * (sampleY - bottom) / _canvas.Height);
            var sky = Rgba.Lerp(SkyTop, SkyBottom, height * height).Scale(light);
            for (int x = 0; x < _canvas.Width; x++)
            {
                int i = y * _canvas.Width + x;
                float edge = MathF.Abs(x + 0.5f - center) - half;
                bool open = aboveFloor && edge < 0f && sampleY >= top;
                bool wall = aboveFloor && !open;
                float spill = Math.Clamp(1f - MathF.Abs(edge) / (half * 1.6f), 0f, 1f) * height * spillFalloff;
                _canvas.Pixels[i] = open ? sky : Rgba.Lerp(Dark, WallBlue.Scale(light), 0.65f * spill * spill);
                _depth[i] = wall ? z : float.PositiveInfinity;
            }
        }
    }

    private float Horizon => _canvas.Height * 0.47f;

    private void DrawSphere(Sphere sphere, float cameraX, float cameraZ, float light)
    {
        float z = sphere.Z - cameraZ;
        if (z <= sphere.Radius) return;
        float cx = _canvas.Width * 0.5f + _fx * (sphere.X - cameraX) / z;
        float cy = Horizon + _fy * (CameraHeight - sphere.Y) / z;
        float rx = _fx * sphere.Radius / z, ry = _fy * sphere.Radius / z;
        int left = Math.Max(0, (int)MathF.Floor(cx - rx)), right = Math.Min(_canvas.Width - 1, (int)MathF.Ceiling(cx + rx));
        int top = Math.Max(0, (int)MathF.Floor(cy - ry)), bottom = Math.Min(_canvas.Height - 1, (int)MathF.Ceiling(cy + ry));
        if (left > right || top > bottom) return;

        float fog = Math.Clamp(z / 38f, 0f, 1f);
        float gateDistance = MathF.Abs(sphere.Z - GateZ) + MathF.Abs(sphere.X) * 1.4f;
        float bounce = light * (0.44f + 0.79f / (1f + gateDistance * 0.10f));
        float lightX = Math.Clamp(-sphere.X * 0.11f - 0.21f, -0.65f, 0.65f);
        for (int y = top; y <= bottom; y++)
        {
            float ny = (cy - y - 0.5f) / ry;
            for (int x = left; x <= right; x++)
            {
                float nx = (x + 0.5f - cx) / rx;
                float nz2 = 1f - nx * nx - ny * ny;
                if (nz2 < 0f) continue;
                float nz = MathF.Sqrt(nz2);
                float front = z - nz * sphere.Radius;
                int i = y * _canvas.Width + x;
                if (front >= _depth[i]) continue;

                float rim = Math.Clamp(nx * lightX + ny * 0.81f - nz * 0.30f, 0f, 1f);
                float shade = Math.Clamp((0.035f + 0.92f * rim * rim) * bounce, 0f, 1f);
                var color = Rgba.Lerp(Dark, RimBlue, shade);
                _canvas.Pixels[i] = Rgba.Lerp(color, WallBlue.Scale(light * 1.4f), 0.46f * fog * fog);
                _depth[i] = front;
            }
        }
    }
}
