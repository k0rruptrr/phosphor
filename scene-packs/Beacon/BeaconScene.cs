using Phosphor.Core;
using Phosphor.Scenes;

namespace Phosphor.ScenePacks;

/// <summary>Янтарный круговой маяк с послесвечением на синей шкале.</summary>
public sealed class BeaconScene : IScene, ISceneParams
{
    public string Id => "beacon";

    private static readonly SceneParamSpec Speed = new("sweepSpeed", SceneParamKind.Float, 1f, 0f, 4f, "скорость вращения маяка");
    private static readonly SceneParamSpec[] Specs = { Speed };
    public IReadOnlyList<SceneParamSpec> Params => Specs;

    private RetroCanvas _canvas = null!;
    private float _phase, _speed, _aspect;

    public void Init(int cols, int rows, Random rng, SceneOptions options)
    {
        _canvas = new RetroCanvas(cols, rows, CanvasMode.HalfBlock);
        _aspect = options.CellAspect * 0.5f;
        _speed = options.Speed * Math.Clamp(options.GetFloat(Speed.Name, Speed.Default), Speed.Min, Speed.Max);
        _phase = 0f;
    }

    public void Update(float dt)
    {
        if (dt > 0f && float.IsFinite(dt)) _phase = (_phase + (dt * _speed)) % MathF.Tau;
    }

    public void Draw(CharGrid grid)
    {
        var dark = Rgba.Hex(0x080D19);
        var blue = Rgba.Hex(0x235D8D);
        var amber = Rgba.Hex(0xFFB047);
        float size = MathF.Min(_canvas.Width, _canvas.Height * _aspect);
        float scale = 1f / size;
        for (int y = 0; y < _canvas.Height; y++)
        for (int x = 0; x < _canvas.Width; x++)
        {
            float px = (x + 0.5f - _canvas.Width * 0.5f) * scale;
            float py = (y + 0.5f - _canvas.Height * 0.5f) * scale * _aspect;
            float radius = MathF.Sqrt(px * px + py * py);
            float azimuth = MathF.Atan2(py, px);
            float age = _phase - azimuth;
            age -= MathF.Floor(age / MathF.Tau) * MathF.Tau;
            float ring = Math.Clamp(1f - MathF.Abs(radius - 0.35f) * size * 0.72f, 0f, 1f);
            float graduations = Math.Clamp(MathF.Cos(24f * azimuth) * 6f - 5f, 0f, 1f);
            graduations *= Math.Clamp(1f - MathF.Abs(radius - 0.39f) * 95f, 0f, 1f);
            float afterglow = 1f / (1f + 12f * age + 60f * age * age);
            float inside = Math.Clamp(1f - radius / 0.35f, 0f, 1f);
            float center = Math.Clamp(1f - radius * 100f, 0f, 1f);
            var baseColor = Rgba.Lerp(dark, blue, MathF.Max(ring * 0.68f, graduations));
            _canvas.Set(x, y, Rgba.Lerp(baseColor, amber, MathF.Max(center, afterglow * MathF.Max(inside, ring))));
        }
        _canvas.Present(grid);
    }
}
