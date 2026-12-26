using Phosphor.Core;
using Phosphor.Scenes;
using static System.MathF;

namespace Phosphor.ScenePacks;

// Pixel art in isotropic units. Center x=0, top y=0, bottom y=100.
internal sealed class WinterCanvas
{
    internal readonly RetroCanvas Canvas;
    internal readonly float W, Sx, Sy;
    internal float Time { get; private set; }
    private readonly float _speed;

    internal WinterCanvas(int cols, int rows, SceneOptions options)
    {
        Canvas = new(cols, rows, CanvasMode.HalfBlock);
        Sy = Canvas.Height * .01f;
        Sx = Sy * Math.Clamp(options.CellAspect * .5f, .4f, 2f);
        W = Canvas.Width / Sx * .5f;
        _speed = options.Speed;
    }

    internal void Update(float dt)
    {
        if (dt > 0 && float.IsFinite(dt)) Time += dt * _speed;
    }

    internal int X(float x) => (int)Round((x + W) * Sx);
    internal int Y(float y) => (int)Round(y * Sy);
    internal static float Frac(float n) => n - Floor(n);
    internal static float Rand(int i)
    {
        uint x = unchecked((uint)i * 0x9E3779B9u);
        x ^= x >> 16;
        x = unchecked(x * 0x85ebca6bu);
        return (x >> 8) / 16777216f;
    }

    internal void Dot(float x, float y, uint color) => Canvas.Set(X(x), Y(y), Rgba.Hex(color));

    internal void Box(float x, float y, float w, float h, uint color) =>
        Canvas.FillRect(X(x), Y(y), Math.Max(X(x)+1, X(x+w)), Math.Max(Y(y)+1, Y(y+h)), Rgba.Hex(color));

    internal void Line(float x, float y, float u, float v, uint color)
    {
        int n = Math.Max(1, (int)Ceiling(Max(Abs(u-x)*Sx, Abs(v-y)*Sy)));
        for (int i = 0; i <= n; i++) Dot(x + (u-x)*i/n, y + (v-y)*i/n, color);
    }

    internal void Oval(float x, float y, float a, float b, uint color)
    {
        for (int j = Y(y-b); j <= Y(y+b); j++)
        {
            float dy = (j/Sy-y)/b;
            float r = a * Sqrt(Max(0, 1-dy*dy));
            Canvas.FillRect(X(x-r), j, X(x+r)+1, j+1, Rgba.Hex(color));
        }
    }

    internal void Glow(float x, float y, float r, uint color, float amount)
    {
        for (int j = Math.Max(0,Y(y-r)); j <= Math.Min(Canvas.Height-1,Y(y+r)); j++)
        for (int i = Math.Max(0,X(x-r)); i <= Math.Min(Canvas.Width-1,X(x+r)); i++)
        {
            float dx = (i/Sx-W-x)/r, dy = (j/Sy-y)/r;
            float k = 1-dx*dx-dy*dy;
            if (k > 0) Canvas.Set(i, j, Rgba.Lerp(Canvas.Get(i,j), Rgba.Hex(color), k*k*k*amount));
        }
    }

    internal void Sky(uint top, uint horizon)
    {
        for (int j = 0; j < Canvas.Height; j++)
            Canvas.FillRect(0, j, Canvas.Width, j+1,
                Rgba.Lerp(Rgba.Hex(top), Rgba.Hex(horizon), j/(float)Canvas.Height));
    }

    internal void Snow(int count, float drift, float bottom = 100)
    {
        for (int i = 1; i <= count; i++)
        {
            float depth = Rand(i*29);
            float y = Frac(Rand(i*3) + Time*(.043f+.089f*depth))*bottom;
            float x = (Frac(Rand(i*7) + (drift*Time*(1+depth)+2*Sin(Time+i))/(2*W))*2-1)*W;
            Dot(x, y, depth < .55f ? 0x7F9ABCu : 0xE4F8FFu);
        }
    }

    internal void Fir(float x, float bottom, float h, uint shade, uint frost)
    {
        Box(x-h*.03f, bottom-h*.25f, h*.06f, h*.25f, shade);
        for (int tier = 0; tier < 4; tier++)
        {
            float top = bottom - h*(1-.17f*tier);
            float height = h*(.28f+.04f*tier);
            for (int j = Y(top); j <= Y(top+height); j++)
            {
                float t = Max(0,(j/Sy-top)/height);
                float r = t*h*(.09f+.043f*tier);
                Canvas.FillRect(X(x-r), j, X(x+r)+1, j+1, Rgba.Hex(t < .3f || t > .88f ? frost : shade));
            }
        }
    }
}
