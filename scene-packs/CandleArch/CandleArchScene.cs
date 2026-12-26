using Phosphor.Core;
using static System.MathF;
using static Phosphor.ScenePacks.WinterCanvas;

namespace Phosphor.ScenePacks;

public sealed class CandleArchScene : IScene, IPreferredRows
{
    public string Id => "candlearch";
    public int PreferredRows => 84;
    private WinterCanvas _art = null!;

    public void Init(int cols, int rows, Random rng, SceneOptions options) => _art = new(cols, rows, options);
    public void Update(float dt) => _art.Update(dt);

    public void Draw(CharGrid grid)
    {
        var p = _art;
        float t = p.Time;
        p.Sky(0x08162Du, 0x498EABu);
        for (int i = 1; i <= 65; i++)
        {
            float x = (Rand(i)*2-1)*p.W;
            float y = Rand(i*13)*23+47;
            p.Glow(x, y, Rand(i*23)*5+2, i%2==0 ? 0xFCC28Cu : 0x7AE6F5u, .38f);
        }
        p.Snow(190, -.82f, 80);
        for (float x = -3*p.W/4; x < p.W; x += p.W/2)
        {
            p.Box(x-2, 0, 4, 80, 0x100F1Fu);
            p.Box(x+2, 0, 1, 80, 0x505065u);
        }
        p.Box(-p.W, 22, 2*p.W, 4, 0x100F1Fu);
        p.Box(-p.W, 26, 2*p.W, 1, 0x505065u);
        p.Box(-p.W, 78, 2*p.W, 22, 0x311C26u);
        p.Box(-p.W, 78, 2*p.W, 2, 0xA4613Cu);
        float s = Min(1, p.W/65);
        // Polished red wood with gold inlay.
        for (int side = -1; side <= 1; side+=2)
        {
            for (float j = 0; j <= 7; j += .5f / Max(1, p.Sy))
                p.Line(0, 78-(34-j)*s, 51*s*side, 78-(5-j)*s, j < .75f || j is >= 5 and < 5.75f ? 0xFBB950u : 0xA0272Eu);
            p.Box((side*49-8)*s, 78-4*s, 16*s, 6*s, 0x691627u);
        }
        for (int i = -3; i <= 3; i++)
        {
            float x = i*16*s;
            float baseY = 78-(34-9*Abs(i))*s;
            float y = baseY-21*s;
            float shimmer = Sin(t*5.5f+i*1.8f)*.09f+.09f*Sin(t*8.1f-i);
            float tip = x + s*(1.2f*Sin(3*t+i)+.7f*Cos(t*5));
            p.Glow(x, y-5*s, 23*s, 0xF5832Au, .51f+shimmer);
            p.Box(x-3*s, y, 6*s, 21*s, 0xD7824Cu);
            p.Box(x-2*s, y, 4*s, 21*s, 0xFFD594u);
            p.Box(x-2*s, y, 4*s, 2*s, 0xFFF1B8u);
            p.Box(x-4*s, baseY-3*s, 8*s, 4*s, 0xAB5625u);
            p.Box(x-5*s, baseY-4*s, 10*s, s, 0xFFCB6Du);
            p.Line(x, y, x, y-3*s, 0x361B28u);
            p.Glow(x, y-5*s, 9*s, 0xFFBA32u, .87f);
            for (int j = 0; j < 9; j++)
            {
                float f = j/8f;
                float r = s*(1-f)*2;
                p.Box(x+(tip-x)*f-r, y-(5+f*(5+shimmer*8))*s, r*2, 1.3f*s, 0xFFCB37u);
            }
            p.Oval(x, y-5*s, 1.7f*s, 3*s, 0xFFFBD0u);
            p.Glow(x, 84, 11*s, 0xED7832u, .48f+shimmer);
            for (int j = 0; j < 8; j++)
            {
                float r = s*(1+Rand(i*137+j)*4);
                p.Box(x-r, 81+1.9f*j, 2*r, .6f, j%3==0 ? 0xBC6236u : 0x78402Fu);
            }
        }
        // Evergreen branches frame the sill.
        for (int side = -1; side <= 1; side+=2)
        for (int i = 0; i < 45; i++)
        {
            float x = side*(p.W-i*.014f*p.W), y = 88+9*i/45f;
            p.Line(x, y, x-side*(3+Rand(i)*6), y-6+Rand(i*17)*14, i%2==0 ? 0x17544Au : 0x28725Cu);
            if (i%9==2)
            {
                p.Oval(x, y, 2, 2, 0xB62531u);
                p.Dot(x-.6f, y-.6f, 0xFFC17Cu);
            }
        }
        p.Canvas.Present(grid);
    }
}
