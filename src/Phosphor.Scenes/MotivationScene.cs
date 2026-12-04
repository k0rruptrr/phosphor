using System.Numerics;
using System.Runtime.CompilerServices;
using Phosphor.Core;

[assembly: InternalsVisibleTo("Phosphor.Scenes.Tests")]

namespace Phosphor.Scenes;

/// <summary>
/// Оранжевый шар прыгает по синей лестнице и катится по её длинным площадкам.
/// Камера сопровождает шар в неподвижной аксонометрии, стрелка отмечает пройденную дугу.
/// </summary>
public sealed class MotivationScene : IScene, ISceneParams, IAudioReactive
{
    public string Id => "motivation";

    private static readonly SceneParamSpec Speed = new("jumpSpeed", SceneParamKind.Float, 1f, 0.35f, 2.5f, "темп прыжков");
    private static readonly SceneParamSpec Arc = new("jumpHeight", SceneParamKind.Float, 0.78f, 0.64f, 1.35f, "высота параболы");
    private static readonly SceneParamSpec Arrow = new("arrow", SceneParamKind.Bool, 1f, 0f, 1f, "показывать след прыжка");
    private static readonly SceneParamSpec BeatSync = new("beatSync", SceneParamKind.Bool, 0f, 0f, 1f, "прыгать в такт музыке");
    private static readonly SceneParamSpec[] Specs = { Speed, Arc, Arrow, BeatSync };
    public IReadOnlyList<SceneParamSpec> Params => Specs;

    private const float Width = 9.4f, Rise = 0.65f, BallLane = 1.4f, Landing = 0.44f, Radius = 0.26f;
    private const int VisibleSteps = 18;
    internal const int StepsPerSection = 10;
    private const int PorchStep = 6;
    private const float PorchDepth = 7.2f, PorchEntry = 0.56f, PorchExit = PorchDepth - 0.55f;
    private static readonly Rgba Paper = Rgba.Hex(0xDFE1DB);
    private static readonly Rgba Tread = Rgba.Hex(0x1977BD);
    private static readonly Rgba Riser = Rgba.Hex(0x81B4D7);
    private static readonly Rgba Ink = Rgba.Hex(0x10151C);
    private static readonly Rgba OrangeShadow = Rgba.Hex(0xAE3021);
    private static readonly Rgba OrangeLight = Rgba.Hex(0xFF9F27);

    private readonly record struct Move(int Steps, float OriginShift, float EndZ, float Arc)
    {
        public bool IsRoll => Steps == 0;
    }

    private readonly record struct Trail(float FromZ, float ToZ, float FromY, float ToY, float Arc);

    private RetroCanvas _canvas = null!;
    private float[] _arrowMask = Array.Empty<float>();
    private Vector2 _across, _upstairs, _up;
    private Vector3 _camera;
    private long _step;
    private Move _move;
    private Trail? _lastTrail;
    private float _contactZ, _takeoffZ;
    private float _aspect, _scale, _tempo, _arcHeight, _rest, _elapsed, _duration, _bpm;
    private bool _showArrow, _sync, _moving, _audioActive, _beat, _hasLanded;

    public void Init(int cols, int rows, Random rng, SceneOptions options)
    {
        _canvas = new RetroCanvas(cols, rows, CanvasMode.HalfBlock);
        _arrowMask = new float[_canvas.Pixels.Length];
        _aspect = Math.Clamp(options.CellAspect, 0.5f, 4f) * 0.5f;
        _scale = MathF.Min(cols, 2f * rows * _aspect) * 0.132f;
        _across = new Vector2(0.94f * _scale, 0.245f * _scale / _aspect);
        _upstairs = new Vector2(0.60f * _scale, -0.40f * _scale / _aspect);
        _up = new Vector2(0f, -0.88f * _scale / _aspect);
        _tempo = MathF.Max(0.05f, options.Speed) * Math.Clamp(options.GetFloat(Speed.Name, Speed.Default), Speed.Min, Speed.Max);
        _arcHeight = Math.Clamp(options.GetFloat(Arc.Name, Arc.Default), Arc.Min, Arc.Max);
        _showArrow = options.GetBool(Arrow.Name, true);
        _sync = options.GetBool(BeatSync.Name, false);
        _step = 0;
        _contactZ = _takeoffZ = Landing;
        _move = PlanMove();
        _camera = new Vector3(BallLane, 0f, _contactZ);
        _lastTrail = null;
        _elapsed = _duration = _bpm = 0f;
        _moving = _audioActive = _beat = _hasLanded = false;
        _rest = _sync ? 0f : RecoveryDuration();
    }

    public void OnAudio(in AudioFrame audio)
    {
        _audioActive = audio.Active;
        _beat = audio.Active && audio.Beat;
        _bpm = audio.Bpm > 0f ? Math.Clamp(audio.Bpm, 45f, 240f) : 0f;
    }

    public void Update(float dt)
    {
        if (!(dt > 0f) || !float.IsFinite(dt)) return;
        float remaining = MathF.Min(dt, 4f);
        bool launchOnBeat = _sync && _audioActive && _beat && !_moving;
        _beat = false;

        while (remaining > 0f)
        {
            if (_moving)
            {
                float flightLeft = _duration - _elapsed;
                if (remaining < flightLeft)
                {
                    _elapsed += remaining;
                    break;
                }
                remaining -= flightLeft;
                FinishMove();
                continue;
            }

            float wait = launchOnBeat || _move.IsRoll ? 0f : MathF.Max(0f, RestDuration() - _rest);
            if (remaining < wait)
            {
                _rest += remaining;
                break;
            }
            remaining -= wait;
            launchOnBeat = false;
            _rest += wait;
            _takeoffZ = GroundZ;
            _elapsed = 0f;
            _duration = _move.IsRoll ? Math.Clamp(2.85f / _tempo, 0.48f, 8f) : Math.Clamp(0.78f / _tempo, 0.19f, 2.6f);
            if (!_move.IsRoll && _sync && _audioActive && _bpm > 0f)
                _duration = MathF.Min(_duration, 0.79f * 60f / _bpm);
            _moving = true;
        }

        _camera = Vector3.Lerp(_camera, Baseline(), 1f - MathF.Exp(-5.6f * dt));
    }

    private void FinishMove()
    {
        bool rolled = _move.IsRoll;
        float rise = _move.Steps * Rise;
        float shift = _move.OriginShift;
        _lastTrail = rolled ? null : new Trail(_takeoffZ - shift, _move.EndZ - shift, -rise, 0f, _move.Arc);
        _step += _move.Steps;
        _contactZ = _move.EndZ - shift;
        // Перенос локального начала координат сохраняет положение камеры и всех видимых ступеней.
        _camera.Y -= rise;
        _camera.Z -= shift;
        _moving = false;
        _hasLanded = !rolled;
        _rest = rolled && !(_sync && _audioActive) ? RecoveryDuration() : 0f;
        _move = PlanMove();
    }

    private Move PlanMove()
    {
        float current = TreadDepth(_step), next = TreadDepth(_step + 1);
        if (current > 1f && _contactZ < PorchExit - 0.01f)
            return new Move(0, 0f, PorchExit, 0f);

        int steps = current > 1f || next > 1f ? 1 : 2;
        float shift = steps == 1 ? current : current + next;
        bool toPorch = TreadDepth(_step + steps) > 1f;
        return new Move(steps, shift, shift + (toPorch ? PorchEntry : Landing), _arcHeight);
    }

    internal static float TreadDepth(long step)
    {
        int index = (int)(step % StepsPerSection);
        if (index < 0) index += StepsPerSection;
        return index == PorchStep ? PorchDepth : 1f;
    }

    private float RestDuration() => _sync && _audioActive
        ? (_bpm > 0f ? MathF.Max(0.75f, 1.8f * 60f / _bpm) : 1.25f)
        : RecoveryDuration();

    private float RecoveryDuration()
    {
        float duration = Math.Clamp(0.22f / _tempo, 0.07f, 0.34f);
        return _sync && _audioActive && _bpm > 0f ? MathF.Min(duration, 0.19f * 60f / _bpm) : duration;
    }

    private bool InFlight => _moving && !_move.IsRoll;
    private float Progress => _moving ? _elapsed / _duration : 0f;
    private float LandingPhase => _hasLanded ? (_moving ? _elapsed : _rest) / RecoveryDuration() : 1f;
    private float GroundZ => _contactZ + (_hasLanded && !_move.IsRoll ? 0.16f * Math.Clamp(LandingPhase, 0f, 1f) : 0f);
    internal long StepIndex => _step;

    internal float BallScaleY => InFlight
        ? 1f + 0.21f * Pulse(Progress) * MathF.Abs(1f - 2f * Progress)
        : 1f - 0.34f * Pulse(LandingPhase / 0.31f) - 0.12f * Pulse((LandingPhase - 0.76f) / 0.24f);

    internal Vector3 BallPosition
    {
        get
        {
            if (InFlight) return PathPoint(CurrentTrail, Progress);
            var p = Baseline();
            p.Y += Radius;
            if (_hasLanded)
            {
                float rebound = Math.Clamp((LandingPhase - 0.28f) / 0.50f, 0f, 1f);
                p.Y += Radius * (BallScaleY - 1f) + 0.16f * 4f * rebound * (1f - rebound);
            }
            return p;
        }
    }

    private static float Pulse(float t) => t > 0f && t < 1f ? MathF.Sin(t * MathF.PI) : 0f;

    public void Draw(CharGrid grid)
    {
        _canvas.Clear(Rgba.Black);
        Vector2 anchor = new(_canvas.Width * 0.54f, _canvas.Height * 0.62f);
        Vector2 origin = Project(anchor, -_camera);
        DrawCourse(origin);

        var ball = BallPosition;
        DrawShadow(origin, ball);
        if (_showArrow) DrawTrail(origin);
        DrawBall(Project(origin, ball), BallScaleY);
        DrawFrame();
        _canvas.Present(grid);
    }

    private void DrawCourse(Vector2 origin)
    {
        float z = 0f;
        for (int i = 0; i <= VisibleSteps; i++) z += TreadDepth(_step + i);
        for (int i = VisibleSteps; i >= -VisibleSteps; i--)
        {
            float depth = TreadDepth(_step + i);
            z -= depth;
            var front = Project(origin, new Vector3(0f, i * Rise, z));
            var run = _upstairs * depth;
            Face(front + run, _across * Width, _up * Rise, Riser);
            Face(front, _across * Width, run, Tread);
        }
    }

    private Vector2 Project(Vector2 origin, Vector3 point) => origin + _across * point.X + _upstairs * point.Z + _up * point.Y;

    private Vector3 Baseline() => _moving
        ? new Vector3(BallLane, _move.Steps * Rise * Progress, Mix(_takeoffZ, _move.EndZ, Progress))
        : new Vector3(BallLane, 0f, GroundZ);

    private Trail CurrentTrail => new(_takeoffZ, _move.EndZ, 0f, _move.Steps * Rise, _move.Arc);

    private static Vector3 PathPoint(Trail trail, float t) => new(BallLane,
        Mix(trail.FromY, trail.ToY, t) + Radius + 4f * trail.Arc * t * (1f - t), Mix(trail.FromZ, trail.ToZ, t));

    private static float Mix(float a, float b, float t) => a + (b - a) * t;

    private void Face(Vector2 o, Vector2 a, Vector2 b, Rgba color)
    {
        float det = a.X * b.Y - a.Y * b.X;
        float inv = 1f / det;
        float sizeU = MathF.Abs(det) / b.Length(), sizeV = MathF.Abs(det) / a.Length();
        int left = Math.Max(0, (int)MathF.Floor(o.X + MathF.Min(0f, a.X) + MathF.Min(0f, b.X)));
        int right = Math.Min(_canvas.Width - 1, (int)MathF.Ceiling(o.X + MathF.Max(0f, a.X) + MathF.Max(0f, b.X)));
        int top = Math.Max(0, (int)MathF.Floor(o.Y + MathF.Min(0f, a.Y) + MathF.Min(0f, b.Y)));
        int bottom = Math.Min(_canvas.Height - 1, (int)MathF.Ceiling(o.Y + MathF.Max(0f, a.Y) + MathF.Max(0f, b.Y)));
        for (int y = top; y <= bottom; y++)
        for (int x = left; x <= right; x++)
        {
            float dx = x + 0.5f - o.X, dy = y + 0.5f - o.Y;
            float u = (dx * b.Y - dy * b.X) * inv, v = (dy * a.X - dx * a.Y) * inv;
            float edge = MathF.Min(MathF.Min(u, 1f - u) * sizeU, MathF.Min(v, 1f - v) * sizeV);
            if (edge < 0f) continue;
            uint grain = unchecked((uint)(x * 1597334677 ^ y * 747796405));
            float tone = 0.967f + 0.066f * ((grain ^ grain >> 14) & 31) / 31f;
            _canvas.Set(x, y, color.Scale(tone * Math.Clamp(0.32f + edge, 0f, 1f)));
        }
    }

    private void DrawShadow(Vector2 origin, Vector3 ball)
    {
        float first = TreadDepth(_step);
        float ground = ball.Z < first ? 0f : ball.Z < first + TreadDepth(_step + 1) ? Rise : 2f * Rise;
        Vector2 p = Project(origin, new Vector3(ball.X, ground, ball.Z));
        float rx = _scale * 0.37f, ry = rx * 0.32f / _aspect;
        float opacity = Math.Clamp(0.50f - 0.18f * (ball.Y - ground - Radius), 0.12f, 0.50f);
        for (int y = (int)MathF.Floor(p.Y - ry); y <= (int)MathF.Ceiling(p.Y + ry); y++)
        for (int x = (int)MathF.Floor(p.X - rx); x <= (int)MathF.Ceiling(p.X + rx); x++)
        {
            float dx = (x + 0.5f - p.X) / rx, dy = (y + 0.5f - p.Y) / ry;
            float weight = 1f - dx * dx - dy * dy;
            var under = _canvas.Get(x, y);
            if (weight > 0f && under.B > 80 && under.R < 74)
                _canvas.Set(x, y, Rgba.Lerp(under, Ink, weight * opacity));
        }
    }

    private void DrawTrail(Vector2 origin)
    {
        if (InFlight && Progress >= 0.29f)
            DrawArrow(origin, CurrentTrail, Progress - 0.11f, 1f);
        else if (_lastTrail is { } trail)
        {
            float age = _moving && _move.IsRoll ? _elapsed : _rest;
            float opacity = Math.Clamp(1f - age * 2.7f, 0f, 1f);
            if (opacity > 0f) DrawArrow(origin, trail, 0.91f, opacity);
        }
    }

    private void DrawArrow(Vector2 origin, Trail trail, float end, float opacity)
    {
        const int segments = 12;
        Array.Clear(_arrowMask);
        Vector2 from = Project(origin, PathPoint(trail, 0f));
        for (int i = 1; i <= segments; i++)
        {
            Vector2 to = Project(origin, PathPoint(trail, end * i / segments));
            ArrowSegment(from, to);
            from = to;
        }
        Vector2 tip = Project(origin, PathPoint(trail, end));
        Vector2 tangent = Vector2.Normalize(tip - Project(origin, PathPoint(trail, end - 0.04f)));
        Vector2 normal = new(-tangent.Y, tangent.X);
        Vector2 headBase = tip - tangent * (_scale * 0.24f);
        Vector2 wing = normal * (_scale * 0.13f);
        ArrowSegment(headBase + wing, tip);
        ArrowSegment(headBase - wing, tip);
        for (int i = 0; i < _arrowMask.Length; i++)
        {
            if (_arrowMask[i] <= 0f) continue;
            var under = _canvas.Pixels[i];
            _canvas.Pixels[i] = Rgba.Lerp(under, under.B > 50 ? Ink : Paper, _arrowMask[i] * opacity);
        }
    }

    private void ArrowSegment(Vector2 a, Vector2 b)
    {
        Vector2 ab = b - a;
        float length2 = ab.LengthSquared();
        if (length2 < 1e-6f) return;
        int left = Math.Max(0, (int)MathF.Floor(MathF.Min(a.X, b.X) - 1f));
        int right = Math.Min(_canvas.Width - 1, (int)MathF.Ceiling(MathF.Max(a.X, b.X) + 1f));
        int top = Math.Max(0, (int)MathF.Floor(MathF.Min(a.Y, b.Y) - 1f));
        int bottom = Math.Min(_canvas.Height - 1, (int)MathF.Ceiling(MathF.Max(a.Y, b.Y) + 1f));
        for (int y = top; y <= bottom; y++)
        for (int x = left; x <= right; x++)
        {
            Vector2 point = new(x + 0.5f, y + 0.5f);
            float t = Math.Clamp(Vector2.Dot(point - a, ab) / length2, 0f, 1f);
            float distance = Vector2.Distance(point, a + ab * t);
            if (distance >= 0.94f) continue;
            int index = y * _canvas.Width + x;
            _arrowMask[index] = MathF.Max(_arrowMask[index], Math.Clamp((0.94f - distance) * 1.16f, 0f, 1f));
        }
    }

    private void DrawBall(Vector2 center, float scaleY)
    {
        float radius = Radius * _scale;
        float rx = radius / MathF.Sqrt(scaleY), ry = radius * scaleY / _aspect;
        for (int y = (int)MathF.Floor(center.Y - ry - 1); y <= (int)MathF.Ceiling(center.Y + ry + 1); y++)
        for (int x = (int)MathF.Floor(center.X - rx - 1); x <= (int)MathF.Ceiling(center.X + rx + 1); x++)
        {
            float dx = (x + 0.5f - center.X) / rx, dy = (y + 0.5f - center.Y) / ry;
            float q = dx * dx + dy * dy;
            float alpha = Math.Clamp((1f - MathF.Sqrt(q)) * MathF.Min(rx, ry) + 0.50f, 0f, 1f);
            if (alpha <= 0f) continue;
            float depth = MathF.Sqrt(MathF.Max(0f, 1f - q));
            float light = Math.Clamp(-0.48f * dx - 0.63f * dy + 0.61f * depth, 0f, 1f);
            float rim = Math.Clamp((1f - MathF.Sqrt(q)) * MathF.Min(rx, ry) * 2f, 0f, 1f);
            float specular = MathF.Pow(Math.Clamp(-0.35f * dx - 0.48f * dy + 0.80f * depth, 0f, 1f), 24f);
            var lit = Rgba.Lerp(Rgba.Lerp(OrangeShadow, OrangeLight, light), Paper, 0.96f * specular);
            var color = Rgba.Lerp(Ink, lit, rim);
            _canvas.Set(x, y, Rgba.Lerp(_canvas.Get(x, y), color, alpha));
        }
    }

    private void DrawFrame()
    {
        int w = _canvas.Width, h = _canvas.Height;
        if (w < 40 || h < 36) return;
        int mx = (int)MathF.Max(2f, _scale * 0.40f), my = (int)MathF.Max(2f, _scale * 0.40f / _aspect);
        _canvas.FillRect(0, 0, w, my + 3, Rgba.Black);
        _canvas.FillRect(0, h - my - 3, w, h, Rgba.Black);
        _canvas.FillRect(0, 0, mx + 3, h, Rgba.Black);
        _canvas.FillRect(w - mx - 3, 0, w, h, Rgba.Black);
        DrawRule(mx, my, Paper.Scale(0.81f));
        DrawRule(mx + 2, my + 2, Paper.Scale(0.59f));
    }

    private void DrawRule(int x, int y, Rgba color)
    {
        int r = _canvas.Width - 1 - x, b = _canvas.Height - 1 - y;
        _canvas.FillRect(x, y, r + 1, y + 1, color);
        _canvas.FillRect(x, b, r + 1, b + 1, color);
        _canvas.FillRect(x, y + 1, x + 1, b, color);
        _canvas.FillRect(r, y + 1, r + 1, b, color);
    }
}
