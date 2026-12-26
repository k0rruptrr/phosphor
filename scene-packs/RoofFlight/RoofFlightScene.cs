using Phosphor.Core;
using static System.MathF;
using static Phosphor.ScenePacks.WinterCanvas;

namespace Phosphor.ScenePacks;

public sealed class RoofFlightScene : IScene, IPreferredRows
{
    public string Id => "roofflight";
    public int PreferredRows => 84;
    private WinterCanvas _art = null!;

    public void Init(int cols, int rows, Random rng, SceneOptions options) => _art = new(cols, rows, options);
    public void Update(float dt) => _art.Update(dt);

    public void Draw(CharGrid grid)
    {
        var p = _art;
        float t = p.Time;
        p.Sky(0x17122Eu, 0xAA769Au);
        for (int i = 1; i < 150; i++)
        {
            float x = (2*Frac(Rand(i)-t*.002f)-1)*p.W;
            float y = Rand(i*37)*65;
            p.Dot(x, y, 0xCDCBE4u);
            if (i%12==1) p.Glow(x, y, 3, 0xFFFFD0u, .5f+.45f*Sin(t*2+i));
        }
        float moon = .35f*p.W-7*Sin(t*.13f);
        p.Glow(moon, 29, 39, 0xFFD9A7u, .59f);
        p.Oval(moon, 29, 17, 17, 0xFFE9BAu);
        for (int i = 0; i < 7; i++)
            p.Oval(moon+12*Sin(5*i), 29+9*Cos(3*i), 1+Rand(i)*2, 1+Rand(i)*2, 0xFADDAEu);

        for (int layer = 0; layer < 2; layer++)
        {
            float width = 16+12*layer, shift = (5+8*layer)*t;
            int first = (int)Floor((shift-p.W)/width)-1;
            for (int i = first; i*width-shift < p.W+width; i++)
            {
                float x = i*width-shift, y = 68+layer*13-Rand(i+39*layer)*10;
                uint body = layer==0 ? 0x44395Du : i%2==0 ? 0x1A213Du : 0x2A2440u;
                uint frost = layer==0 ? 0x978DB2u : 0xD8E7FAu;
                p.Box(x-width*.5f, y, width, 100-y, body);
                p.Box(x+width*.2f, y-11, 3, 11, body);
                p.Box(x+width*.2f-1, y-11, 5, 1, frost);
                for (int j = 0; j <= 10; j++)
                {
                    float r = j*width*.05f;
                    p.Box(x-r, y-10+j, r*2, 1.1f, body);
                }
                for (int j = 0; j <= layer; j++)
                {
                    p.Line(x-width*.5f, y+j, x, y-10+j, frost);
                    p.Line(x+width*.5f, y+j, x, y-10+j, frost);
                }
                for (int j = -1; j <= 1; j++)
                for (int row = 0; row < 2; row++)
                {
                    float wx = x+j*width*.29f, wy = y+5+row*10;
                    if (Rand(i*13+j+row*17) < .29f) continue;
                    p.Box(wx-1.5f, wy, 3, 5, layer==0 ? 0xBB8593u : 0xFFAF58u);
                    p.Line(wx-2, wy+2, wx+1, wy+2, body);
                }
            }
        }

        float s = Min(1, p.W/64);
        float cx = -36*s + (p.W-56*s)*Sin(t*.31f)*.8f;
        float cy = 38+4*Sin(t*.98f);
        const uint ink = 0x170E28u;
        for (int i = 1; i < 60; i++)
        {
            float a = Frac(Rand(i)+t*.5f);
            p.Dot(cx-s*(11+48*a), cy+s*(6+7*a*Sin(i*8+t)), i%2==0 ? 0xFFD476u : 0xD77E66u);
        }
        for (int i = 0; i < 4; i++)
        {
            float x = cx+(i*5-10)*s;
            float h = (7+4*Sin(4*i))*s;
            p.Box(x, cy-h, 5*s, h, i%2==0 ? 0x278074u : 0xC53E41u);
            p.Box(x+2*s, cy-h, s, h, 0xFFCF64u);
        }
        p.Oval(cx, cy+s, 13*s, 5*s, ink);
        p.Oval(cx, cy, 12*s, 4*s, 0xB52B3Fu);
        p.Line(cx-12*s, cy, cx-14*s, cy-7*s, 0xFFBA53u);
        p.Line(cx-12*s, cy+7*s, cx+12*s, cy+7*s, 0xFFBA53u);
        p.Line(cx+12*s, cy+7*s, cx+16*s, cy+3*s, 0xFFBA53u);
        for (int side = -1; side <= 1; side+=2)
            p.Line(cx+side*6*s, cy+3*s, cx+side*6*s, cy+7*s, ink);
        float prevX = cx+10*s, prevY = cy;
        for (int i = 0; i < 3; i++)
        {
            float x = cx+(25+22*i)*s, y = cy+s*(-4-i*3+2*Sin(4*t-i));
            float kick = 3*Sin(t*6-i);
            p.Line(prevX, prevY, x+5*s, y, 0xF3AE5Fu);
            p.Oval(x, y, 7*s, 3*s, ink);
            for (int j = 0; j < 3; j++)
                p.Line(x+(3+j)*s, y, x+(6+j)*s, y-7*s, ink);
            p.Oval(x+8*s, y-7*s, 3*s, 1.8f*s, ink);
            p.Line(x+7*s, y-8*s, x+s, y-14*s, ink);
            p.Line(x+4*s, y-11*s, x+4*s, y-15*s, ink);
            p.Line(x+7*s, y-8*s, x+8*s, y-13*s, ink);
            p.Line(x-5*s, y, x-9*s, y-3*s, ink);
            for (int side = -1; side <= 1; side+=2)
            for (int leg = -1; leg <= 1; leg+=2)
            {
                float end = x+(side*6+leg*kick)*s;
                p.Line(x+side*4*s, y+s, end, y+5*s, ink);
                p.Line(end, y+5*s, end-2*s, y+8*s, ink);
            }
            p.Dot(x+5*s, y-3*s, 0xFFD555u);
            prevX = x+8*s;
            prevY = y-3*s;
            if (i==2)
            {
                p.Glow(x+11*s, y-7*s, 5*s, 0xF51D39u, .8f);
                p.Dot(x+11*s, y-7*s, 0xFF7959u);
            }
        }
        p.Snow(86, -5);
        p.Canvas.Present(grid);
    }
}
