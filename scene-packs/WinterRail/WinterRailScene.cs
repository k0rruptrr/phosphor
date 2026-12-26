using Phosphor.Core;
using static System.MathF;
using static Phosphor.ScenePacks.WinterCanvas;

namespace Phosphor.ScenePacks;

public sealed class WinterRailScene : IScene, IPreferredRows
{
    public string Id => "winterrail";
    public int PreferredRows => 84;
    private WinterCanvas _art = null!;

    public void Init(int cols, int rows, Random rng, SceneOptions options) => _art = new(cols, rows, options);
    public void Update(float dt) => _art.Update(dt);

    public void Draw(CharGrid grid)
    {
        var p = _art;
        float t = p.Time;
        p.Sky(0x100F30u, 0xD78381u);
        p.Glow(p.W*.55f, 24, 30, 0xFFBE8Fu, .48f);
        p.Oval(p.W*.55f, 24, 10, 10, 0xFFE5ADu);
        for (int i = 1; i < 110; i++)
            p.Dot((Rand(i)*2-1)*p.W, Rand(i*11)*40, 0xC9C6DFu);

        // Distant mountains, several layers of firs and the moving rail bed.
        for (int j = 0; j < p.Canvas.Width; j++)
        {
            float x = j/p.Sx+t*1.4f;
            float y = 34 + 7*Sin(x*.082f)+6*Sin(x*.18f)+1.4f*Sin(x*.63f);
            p.Canvas.FillRect(j, p.Y(y), j+1, p.Y(68), Rgba.Hex(0xA8A3BFu));
            p.Canvas.FillRect(j, p.Y(y+3+2*Sin(x*.44f)), j+1, p.Y(68), Rgba.Hex(0x514574u));
        }
        for (int layer = 0; layer < 2; layer++)
        {
            float d = 6+5*layer, shift = t*(4+8*layer);
            int first = (int)Floor((shift-p.W-10)/d);
            for (int i = first; i*d-shift < p.W+10; i++)
                p.Fir(i*d-shift, 65+4*layer, 14+Rand(i+371*layer)*21,
                    layer==0 ? 0x37375Du : 0x202642u, layer==0 ? 0x887FA1u : 0x657498u);
        }
        p.Box(-p.W, 67, 2*p.W, 33, 0x8CA0BCu);
        p.Box(-p.W, 75, 2*p.W, 5, 0x1A1D32u);
        p.Box(-p.W, 75, 2*p.W, 1, 0xC8DAEEu);
        for (float x = -p.W-6*Frac(t*4); x < p.W; x+=6)
            p.Box(x, 79, 4, 2, 0x4E455Au);
        float front = p.W*.46f+Min(p.W*.13f,12)*Sin(.43f*t);
        for (float car = front-82; car > -p.W-42; car-=42)
        {
            p.Box(car, 56, 40, 15, 0x6D213Bu);
            p.Box(car-1, 54, 42, 3, 0x19172Eu);
            p.Box(car, 53, 40, 1, 0xBDD1EBu);
            p.Box(car, 66, 40, 1, 0xE59451u);
            p.Box(car, 69, 43, 2, 0x18152Bu);
            for (int j = 0; j < 6; j++)
                p.Box(car+3+j*6, 59, 4, 5, j==2 ? 0xD16737u : 0xFFD887u);
            for (int j = 0; j < 2; j++) p.Oval(car+6+j*28, 72, 3, 3, 0x14172Cu);
        }
        for (int i = 0; i < 28; i++)
        {
            float u = Frac(i/28f+t*.29f);
            p.Glow(front-6-69*u, 49-22*Sqrt(u)+2*Sin(u*15+t*2), 4+u*10, 0xF4DAD1u, .52f*(1-u));
        }
        p.Box(front-41, 51, 15, 19, 0xA9303Fu);
        p.Box(front-43, 49, 19, 3, 0x241B30u);
        p.Box(front-39, 54, 9, 8, 0xFFBE5Fu);
        p.Box(front-35, 54, 1, 8, 0x5D2739u);
        p.Box(front-26, 58, 25, 11, 0x151C33u);
        p.Box(front-26, 58, 25, 2, 0x48607Au);
        p.Box(front-8, 50, 5, 9, 0x131A30u);
        p.Box(front-10, 49, 9, 3, 0x231E31u);
        p.Box(front-41, 67, 42, 3, 0xBC4139u);
        for (int i = 0; i < 4; i++)
        {
            float x = front-36+9*i;
            p.Oval(x, 71, 4, 4, 0x121529u);
            p.Oval(x, 71, 3, 3, 0xA7423Au);
            p.Oval(x, 71, 2, 2, 0x2C2536u);
        }
        float dx = 2*Cos(t*6), dy = 2*Sin(t*6);
        p.Line(front-36+dx, 71+dy, front-9+dx, 71+dy, 0xFFE0ABu);
        p.Glow(front, 62, 15, 0xFFA445u, .8f);
        p.Oval(front, 62, 1.8f, 2, 0xFFFBC5u);
        for (int i = 0; i < 2; i++)
        {
            float x = (Frac(.5f*i-t*.105f)*(2*p.W+40))-p.W-20;
            p.Fir(x, 102, 52, 0x11172Bu, 0x45567Bu);
        }
        p.Snow(145, -16);
        p.Canvas.Present(grid);
    }
}
