using Phosphor.Core;

namespace Phosphor.Scenes;

/// <summary>
/// Каскад импульсов по мотивам Unknown Pleasures.
/// Новые профили входят сверху, а ближние гребни закрывают дальние линии.
/// </summary>
public sealed class PulsarScene : IScene, ISceneParams
{
    public string Id => "pulsar";

    private static readonly SceneParamSpec Speed = new("scroll", SceneParamKind.Float, 1f, 0f, 3f, "скорость прокрутки профилей");
    private static readonly SceneParamSpec Height = new("amplitude", SceneParamKind.Float, 1f, 0.35f, 1.65f, "высота импульсов");
    private static readonly SceneParamSpec[] Specs = { Speed, Height };
    public IReadOnlyList<SceneParamSpec> Params => Specs;

    private static readonly Rgba Paper = Rgba.Hex(0xEEEAE0);
    private RetroCanvas _canvas = null!;
    private float[] _crest = Array.Empty<float>();
    private int _left, _top, _width, _lineCount, _seed;
    private float _gap, _height, _speed, _offset;

    public void Init(int cols, int rows, Random rng, SceneOptions options)
    {
        _canvas = new RetroCanvas(cols, rows, CanvasMode.Sextant);
        float aspect = Math.Clamp(options.CellAspect, 0.5f, 4f) * (2f / 3f);
        float unit = MathF.Min(_canvas.Width, _canvas.Height * aspect);
        _width = Math.Clamp((int)MathF.Round(unit * 0.46f), 2, _canvas.Width);
        float height = MathF.Max(1f, unit * 0.54f / aspect);
        _left = (_canvas.Width - _width) / 2;
        _top = (int)((_canvas.Height - height) * 0.51f);
        _lineCount = Math.Clamp((int)(height / 2.15f), 1, 74);
        _gap = height / _lineCount;
        _crest = new float[_width];
        _seed = rng.Next();
        _height = height * 0.153f * Math.Clamp(options.GetFloat(Height.Name, Height.Default), Height.Min, Height.Max);
        _speed = Math.Clamp(options.GetFloat(Speed.Name, Speed.Default), Speed.Min, Speed.Max) * options.Speed * 3.8f;
        _offset = 0f;
    }

    public void Update(float dt)
    {
        if (dt > 0f && float.IsFinite(dt)) _offset = (_offset + MathF.Min(dt, 4f) * _speed) % 4096f;
    }

    public void Draw(CharGrid grid)
    {
        _canvas.Clear(Rgba.Black);
        Array.Fill(_crest, float.PositiveInfinity);
        int head = (int)_offset;
        float phase = _offset - head;
        for (int row = _lineCount; row >= -1; row--)
        {
            float position = row + phase;
            float fade = Math.Clamp(MathF.Min(position + 0.15f, _lineCount - position + 0.15f), 0f, 1f);
            if (fade <= 0f) continue;
            int id = (row - head) & 4095;
            float baseline = _top + position * _gap;
            float peak = 0.39f + 0.13f * Hash(id, 1);
            float main = 0.34f + 0.66f * Hash(id, 2);
            float shoulder = 0.11f + 0.34f * Hash(id, 3);
            float asymmetry = 0.23f * Hash(id, 4);
            float rightPeak = 0.05f + 0.21f * Hash(id, 5);
            float previous = baseline;
            for (int x = 0; x < _width; x++)
            {
                float u = x / (float)(_width - 1);
                float envelope = Math.Clamp(1f - MathF.Abs(u - 0.51f) * 3.45f, 0f, 1f);
                float roughness = Hash(id, x + 13) * 0.060f;
                float signal = Peak(u - peak, 0.10f + asymmetry * 0.2f) * main
                    + Peak(u - peak - 0.10f, 0.11f) * shoulder
                    + Peak(u - 0.63f, 0.10f) * rightPeak;
                float y = baseline - _height * (signal + envelope * roughness);
                float edge = _crest[x];
                float from = x == 0 ? y : (previous + y) * 0.5f;
                float top = MathF.Min(y, from), bottom = MathF.Min(edge, MathF.Max(y, from));
                if (top < edge)
                {
                    float power = fade * (0.89f + 0.11f * envelope);
                    for (int py = Math.Max(0, (int)MathF.Floor(top - 0.70f));
                         py <= Math.Min(_canvas.Height - 1, (int)MathF.Ceiling(bottom + 0.70f)); py++)
                    {
                        float sample = py + 0.5f;
                        if (sample > edge) continue;
                        float distance = MathF.Max(top - sample, MathF.Max(0f, sample - bottom));
                        float coverage = Math.Clamp(1f - distance * 1.47f, 0f, 1f) * power;
                        int index = py * _canvas.Width + _left + x;
                        var ink = Paper.Scale(coverage);
                        if (ink.R > _canvas.Pixels[index].R) _canvas.Pixels[index] = ink;
                    }
                }
                _crest[x] = MathF.Min(edge, y);
                previous = y;
            }
        }
        _canvas.Present(grid);
    }

    private static float Peak(float offset, float width)
    {
        float q = MathF.Max(0f, 1f - MathF.Abs(offset) / width);
        return q * q;
    }

    private float Hash(int row, int column)
    {
        uint h = unchecked((uint)(_seed ^ row * 1597334677 ^ column * 747796405));
        h = unchecked((h ^ h >> 15) * 3266489917u);
        return (h >> 24) / 255f;
    }
}
