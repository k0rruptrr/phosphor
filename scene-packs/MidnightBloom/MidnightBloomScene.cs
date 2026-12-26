using Phosphor.Core;
using Phosphor.Scenes;
using static System.MathF;

namespace Phosphor.ScenePacks;

public sealed class MidnightBloomScene : IScene, IPreferredRows, IAudioReactive
{
    public string Id => "midnightbloom";
    public int PreferredRows => 72;
    private static readonly uint[] Colors = [0xFF527D, 0x67FFE1, 0xFFD76E, 0x83A8FF, 0xFF8FF1];
    private RetroCanvas _sky = null!;
    private Rgba[] _backdrop = [];
    private float _aspect, _speed, _time, _energy, _target;
    private int _shore, _seed;

    public void Init(int cols, int rows, Random rng, SceneOptions options)
    {
        _sky = new(cols, rows, CanvasMode.HalfBlock);
        _aspect = Max(.25f, options.CellAspect / 2);
        _speed = Max(0, options.Speed);
        _time = _target = _energy = 0;
        _seed = rng.Next(1000);
        _shore = (int)(_sky.Height * .72f);
        for (int y = 0; y < _shore; y++)
            _sky.FillRect(0, y, cols, y + 1, Rgba.Lerp(Rgba.Hex(0x050721), Rgba.Hex(0x583061), Pow((float)y / _shore, 2)));
        for (int i = 0; i < cols * rows / 90; i++)
            _sky.Set(rng.Next(cols), rng.Next(_shore), Rgba.Hex(0xAFD6FF).Scale(.25f + .42f * rng.NextSingle()));
        for (int layer = 0; layer < 2; layer++)
        for (int x = 0; x < cols;)
        {
            int w = rng.Next(4, 15), top = _shore - (int)((.06f + .18f * rng.NextSingle()) * _shore / (layer + 1));
            var facade = Rgba.Hex(layer == 0 ? 0x22193Eu : 0x0B0D25u);
            _sky.FillRect(x, top, x + w, _shore, facade);
            if (w % 3 == 0)
            {
                _sky.FillRect(x + 2, top - 2, x + w - 2, top, facade);
                _sky.FillRect(x + w / 2, top - 7, x + w / 2 + 1, top, facade);
                _sky.Set(x + w / 2, top - 7, Rgba.Hex(0xFF525F));
            }
            for (int j = top + 1; j < _shore; j += 3)
            for (int i = x + 1; i < x + w - 1; i += 2)
                if (rng.Next(3) == 0)
                    _sky.Set(i, j, Rgba.Hex(rng.Next(4) == 0 ? 0x5D9AACu : 0xFFB569u).Scale(.45f + rng.NextSingle() * .55f));
            x += w;
        }
        _backdrop = (Rgba[])_sky.Pixels.Clone();
    }

    public void OnAudio(in AudioFrame audio) => _target = audio.Active ? Math.Clamp(audio.BeatPulse, 0, 1) : 0;

    public void Update(float dt)
    {
        if (dt <= 0 || !float.IsFinite(dt)) return;
        _time = (_time + dt * _speed) % 1275;
        _energy += (_target - _energy) * (1 - Exp(-14 * dt));
    }

    public void Draw(CharGrid grid)
    {
        _backdrop.CopyTo(_sky.Pixels, 0);
        // Staggered cohorts include the tails of bursts that started before Init.
        int last = (int)Floor(_time / .85f);
        for (int i = last - 4; i <= last; i++)
            Burst((i + _seed + 1500) % 1500, _time - .85f * i);

        for (int y = _shore; y < _sky.Height; y++)
        {
            float depth = (float)(y - _shore) / (_sky.Height - _shore);
            int source = (int)((1 - depth) * (_shore - 1));
            float wave = Sin(y * 17.4f + _time * 3);
            for (int x = 0; x < _sky.Width; x++)
            {
                int offset = (int)((1 + depth * 5) * (wave + Sin(x * .23f + y + _time * 2)));
                var reflected = _sky.Get(Math.Clamp(x + offset, 0, _sky.Width - 1), source);
                _sky.Set(x, y, Rgba.Lerp(Rgba.Hex(0x060E24), reflected, .45f + .24f * wave));
            }
        }
        _sky.Present(grid);
    }

    private void Burst(int index, float age)
    {
        float cx = (.16f + index * 37 % 69 * .01f) * _sky.Width;
        float cy = (.32f + index * 11 % 24 * .01f) * _shore;
        float size = Min(_sky.Width * .27f, _shore * _aspect * .37f);
        float t = age - .8f;
        if (t < 0)
        {
            for (int i = 0; i < 12; i++)
            {
                float u = 1 - Min(1, age / .8f - i * .014f);
                _sky.Set((int)(cx + size * .15f * u), (int)(cy + (_shore - cy) * u * u), Rgba.Hex(0xFFE8A0).Scale(1 - i / 12f));
            }
            return;
        }
        Rgba color = Rgba.Hex(Colors[index % Colors.Length]);
        for (int i = 0; i < 48; i++)
        {
            float angle = i * Tau / 48 + index + .04f * Sin(i * 17);
            float power = .3f + .76f * ((i * 31 + i * i * 7 + index * 5) % 97) / 97f;
            float vx = Cos(angle) * power, vy = Sin(angle) * power;
            float fade = Math.Clamp(1.5f - t * (.55f + .05f * (i % 5)), 0, 1);
            if (fade <= 0) continue;
            // Sample the full curved trajectory, keeping the incandescent leading edge.
            for (int j = 40; j >= 0; j--)
            {
                float tail = j / 41f;
                float s = t * (1 - tail);
                float radius = size * (1 - Exp(-1.65f * t)) * (1 - tail);
                int x = (int)(cx + radius * vx);
                int y = (int)(cy + (vy * radius + .15f * size * s * s) / _aspect);
                if (y >= _shore * .87f) continue;
                float light = fade * (1 - tail) * (.85f + .14f * Sin(i + t * 21) + .32f * _energy);
                var spark = Rgba.Lerp(color, Rgba.White, j == 0 ? .47f : 0);
                _sky.Set(x, y, Rgba.Lerp(_sky.Get(x, y), spark, Min(1, light)));
            }
        }
    }
}
