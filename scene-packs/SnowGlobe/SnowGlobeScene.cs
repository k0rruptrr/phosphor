using Phosphor.Core;
using static System.MathF;
using static Phosphor.ScenePacks.WinterCanvas;

namespace Phosphor.ScenePacks;

public sealed class SnowGlobeScene : IScene, IPreferredRows
{
    public string Id => "snowglobe";
    public int PreferredRows => 84;
    private WinterCanvas _art = null!;

    public void Init(int cols, int rows, Random rng, SceneOptions options) => _art = new(cols, rows, options);
    public void Update(float dt) => _art.Update(dt);

    public void Draw(CharGrid grid)
    {
        var p = _art;
        float t = p.Time;
        float s = Min(1, p.W / 43);
        float cy = 49 - 4*s;
        p.Sky(0x080D21u, 0x343558u);
        p.Glow(0, cy, 63*s, 0x679BCDu, .42f);
        for (int i = 1; i <= 55; i++)
        {
            float x = (Rand(i*7)*2-1)*p.W;
            float y = Rand(i*5)*87;
            p.Glow(x, y, 1+Rand(i*11)*4, 0xF6AB65u, .18f+.1f*Sin(i+t));
        }
        p.Oval(0, cy+47*s, 42*s, 3*s, 0x0E1025u);
        p.Oval(0, cy, 39*s, 39*s, 0x172D51u);
        p.Glow(0, cy+6*s, 33*s, 0x6099B8u, .77f);
        p.Glow(-11*s, cy-17*s, 15*s, 0xEDC193u, .4f);
        p.Oval(-11*s, cy-17*s, 5*s, 5*s, 0xFFF0B3u);
        p.Oval(-9*s, cy-19*s, 4*s, 4*s, 0x354B65u);
        p.Fir(-13*s, cy+16*s, 24*s, 0x215063u, 0x7AB3CEu);
        p.Fir(22*s, cy+16*s, 31*s, 0x164055u, 0x9ADBE4u);
        p.Oval(0, cy+18*s, 32*s, 6*s, 0x9BC9DEu);
        for (int j = p.Y(cy+18*s); j <= p.Y(cy+31*s); j++)
        {
            float y = (j/p.Sy-cy)/s;
            float r = Sqrt(Max(0, 37*37-y*y))*s;
            p.Canvas.FillRect(p.X(-r), j, p.X(r)+1, j+1, Rgba.Hex(0x92B2D3u));
        }

        // A small chalet, lit from within.
        p.Box(-6*s, cy, 21*s, 17*s, 0x853836u);
        p.Box(10*s, cy-10*s, 3*s, 9*s, 0x8B4B45u);
        for (int i = 0; i < 12; i++)
        {
            float age = Frac(i/12f + t*.24f);
            p.Glow((11+age*(6+3*Sin(t+age*5)))*s, cy-(10+16*age)*s, (2+4*age)*s, 0xDDEAFBu, .35f*(1-age));
        }
        for (int j = 0; j <= 12; j++)
            p.Box((4-j)*s, cy+(j-10)*s, (2*j+1)*s, 1.1f*s, 0x582939u);
        for (float j = 0; j < 2.6f; j += .5f / Max(1, p.Sy))
        {
            p.Line(-9*s, cy+(j+1)*s, 4*s, cy+(j-11)*s, 0xE4FAFFu);
            p.Line(4*s, cy+(j-11)*s, 17*s, cy+(j+1)*s, 0xE4FAFFu);
        }
        p.Box(2*s, cy+7*s, 5*s, 10*s, 0x371F32u);
        for (int i = -1; i <= 1; i += 2)
        {
            float x = (4+i*7)*s;
            p.Glow(x, cy+8*s, 10*s, 0xFF8A38u, .65f+.12f*Sin(t*3+i));
            p.Box(x-2*s, cy+5*s, 4*s, 6*s, 0xFFE893u);
            p.Line(x, cy+5*s, x, cy+11*s, 0x9E4832u);
            p.Line(x-2*s, cy+8*s, x+2*s, cy+8*s, 0x9E4832u);
        }
        p.Fir(-21*s, cy+19*s, 36*s, 0x103747u, 0xC5F1EFu);
        p.Oval(-5*s, cy+21*s, 24*s, 4*s, 0xCCE8F1u);
        for (int i = 1; i <= 138; i++)
        {
            float y = Frac(Rand(i) + t*(.045f+.085f*Rand(i*5)))*67-37;
            float x = 35*Sin(i*89f + .28f*Sin(t*1.1f + y*.08f + i));
            if (x*x+y*y < 36*36) p.Dot(x*s, cy+y*s, i%3==0 ? 0x91BBD9u : 0xFFFFFFu);
        }
        for (int i = 0; i < 600; i++)
        {
            float a = Tau*i/600;
            p.Dot(39*s*Cos(a), cy+39*s*Sin(a), 0xA2CAE0u);
            if (a is > 3.5f and < 4.28f or > 5.6f and < 5.9f)
                p.Dot(36*s*Cos(a), cy+36*s*Sin(a), 0xE5FAFFu);
        }
        p.Box(-26*s, cy+30*s, 52*s, 14*s, 0x5B2534u);
        p.Box(-28*s, cy+30*s, 56*s, 2*s, 0xFFC170u);
        p.Box(-30*s, cy+42*s, 60*s, 4*s, 0x341829u);
        p.Box(-30*s, cy+42*s, 60*s, 1*s, 0xDB814Cu);
        for (int i = -3; i <= 3; i++)
        {
            p.Line((7*i-3)*s, cy+39*s, 7*i*s, cy+34*s, 0xD8844Du);
            p.Line(7*i*s, cy+34*s, (7*i+3)*s, cy+39*s, 0xD8844Du);
        }
        p.Canvas.Present(grid);
    }
}
