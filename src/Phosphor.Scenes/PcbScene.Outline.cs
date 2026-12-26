namespace Phosphor.Scenes;

public sealed partial class PcbScene
{
    private const byte InsideBoard = 0x80;
    private byte[] _outlineCells = Array.Empty<byte>();
    private string _outlineName = "";

    private void BuildOutline()
    {
        _outlineName = "";
        if (!_flexible || _W < 24 || _H < 14)
        {
            Array.Fill(_outlineCells, InsideBoard);
            return;
        }

        int shape = (_boardNo - 1) % 3;
        _outlineName = shape switch { 0 => "  ROUND", 1 => "  OCTAGON", _ => "  L-SHAPE" };
        float rx = _W * 0.23f, ry = _H * 0.34f;
        for (int y = 0; y < _H; y++)
        for (int x = 0; x < _W; x++)
        {
            byte mask = 0;
            if (InOutline(x, y))
            {
                if (!InOutline(x - 1, y)) mask |= 0b010101;
                if (!InOutline(x + 1, y)) mask |= 0b101010;
                if (!InOutline(x, y - 1)) mask |= 0b000011;
                if (!InOutline(x, y + 1)) mask |= 0b110000;
                if (mask == 0) mask = InsideBoard;
            }
            _outlineCells[y * _W + x] = mask;
        }

        bool InOutline(int x, int y)
        {
            if ((uint)x >= (uint)_W || (uint)y >= (uint)_H) return false;
            if (shape == 2) return x < _W * 0.71f || y >= _H * 0.38f;
            float dx = Math.Max(0f, 1f - (Math.Min(x, _W - 1 - x) + 0.5f) / rx);
            float dy = Math.Max(0f, 1f - (Math.Min(y, _H - 1 - y) + 0.5f) / ry);
            return shape == 0 ? dx * dx + dy * dy <= 1f : dx + dy <= 1f;
        }
    }

    private void PlaceCornerHole(int targetX, int targetY)
    {
        if (_outlineName.Length == 0) { PlaceHole(targetX, targetY); return; }

        int best = -1, distance = int.MaxValue;
        for (int y = 1; y < _H - 1; y++)
        for (int x = 1; x < _W - 1; x++)
        {
            int d = Math.Abs(x - targetX) + Math.Abs(y - targetY);
            if (d >= distance) continue;
            int cell = y * _W + x;
            if (_fp[cell] || _outlineCells[cell] != InsideBoard ||
                _outlineCells[cell - 1] != InsideBoard || _outlineCells[cell + 1] != InsideBoard ||
                _outlineCells[cell - _W] != InsideBoard || _outlineCells[cell + _W] != InsideBoard)
                continue;
            best = cell;
            distance = d;
        }
        if (best >= 0) PlaceHole(best % _W, best / _W);
    }
}
