using System.Numerics;

namespace Phosphor.Scenes;

public sealed partial class PcbScene
{
    private const int StretchX = 8;
    private const int StretchY = 4;
    private const int MoveCells = 3;
    private int _movingComponent = -1;
    private Vector2[] _flexPoints = Array.Empty<Vector2>();
    private int _freeAngleSegments;

    private Vector2 SubCenter(int cell) => new(2 * (cell % _W) + 1f, 3 * (cell / _W) + 1.5f);

    private void FitFlexiblePath(int tag)
    {
        const int LookAhead = 12;
        for (int first = 0; first < _pathLen; )
        {
            int layer = _pathLayer[first], last = first;
            while (last + 1 < _pathLen && _pathLayer[last + 1] == layer) last++;
            int[] occupied = layer == 0 ? _occTop : _occBot;
            _flexPoints[first] = SubCenter(_pathCell[first]);

            for (int start = first; start < last;)
            {
                Vector2 a = _flexPoints[start];
                int end = Math.Min(start + LookAhead, last);
                while (end > start + 1 && !ChordFits(occupied, tag, a, SubCenter(_pathCell[end]))) end--;
                Vector2 b = SubCenter(_pathCell[end]);
                Vector2 delta = b - a;
                if (delta.X != 0f && delta.Y != 0f && MathF.Abs(delta.X * 3f) != MathF.Abs(delta.Y * 2f))
                    _freeAngleSegments++;
                for (int k = start + 1; k <= end; k++)
                    _flexPoints[k] = Vector2.Lerp(a, b, (k - start) / (float)(end - start));
                start = end;
            }
            first = last + 1;
        }
    }

    private bool ChordFits(int[] occupied, int tag, Vector2 a, Vector2 b)
    {
        // Обходим пересечения границ ячеек по порядку, включая оба соседа при проходе через угол.
        int x = (int)a.X / 2, y = (int)a.Y / 3, endX = (int)b.X / 2, endY = (int)b.Y / 3;
        int dx = endX - x, dy = endY - y;
        int stepX = Math.Sign(dx), stepY = Math.Sign(dy);
        float width = dx == 0 ? float.PositiveInfinity : 1f / Math.Abs(dx);
        float height = dy == 0 ? float.PositiveInfinity : 1f / Math.Abs(dy);
        float crossX = width * 0.5f, crossY = height * 0.5f;
        while (x != endX || y != endY)
        {
            if (MathF.Abs(crossX - crossY) < 0.00001f)
            {
                if (!Owns(x + stepX, y) || !Owns(x, y + stepY)) return false;
                x += stepX;
                y += stepY;
                crossX += width;
                crossY += height;
            }
            else if (crossX < crossY) { x += stepX; crossX += width; }
            else { y += stepY; crossY += height; }
            if (!Owns(x, y)) return false;
        }
        return true;

        bool Owns(int cx, int cy) => Math.Abs(occupied[cy * _W + cx]) == tag;
    }

    private void RevealFlexible(byte[] pixels, int k)
    {
        int layer = _pathLayer[k];
        int[] occupied = layer == 0 ? _occTop : _occBot;
        int tag = _netIdx + 1;
        Vector2 a = _flexPoints[k - 1];
        Vector2 b = _flexPoints[k];
        Vector2 middle = (a + b) * 0.5f;

        // Скругляем поворот внутри уже зарезервированного коридора, включая углы диагоналей.
        if (k > 1 && _pathLayer[k - 2] == layer)
        {
            Vector2 entry = (_flexPoints[k - 2] + a) * 0.5f;
            if (!DrawFlexCurve(pixels, occupied, tag, entry, a, middle))
            {
                DrawFlexLine(pixels, occupied, tag, entry, a);
                DrawFlexLine(pixels, occupied, tag, a, middle);
            }
        }
        else DrawFlexLine(pixels, occupied, tag, a, middle);

        // У площадки и перехода дорожка приходит точно в центр.
        if (k == _pathLen - 1 || _pathLayer[k + 1] != layer)
            DrawFlexLine(pixels, occupied, tag, middle, b);
    }

    private void DrawFlexLine(byte[] pixels, int[] occupied, int tag, Vector2 start, Vector2 end)
        => DrawFlexCurve(pixels, occupied, tag, start, (start + end) * 0.5f, end);

    private bool DrawFlexCurve(byte[] pixels, int[] occupied, int tag, Vector2 start, Vector2 bend, Vector2 end)
    {
        Span<(int Cell, int Bit)> samples = stackalloc (int, int)[13];
        for (int i = 0; i < samples.Length; i++)
        {
            float t = i / 12f;
            Vector2 point = Vector2.Lerp(Vector2.Lerp(start, bend, t), Vector2.Lerp(bend, end, t), t);
            int px = Subpixel(point.X), py = Subpixel(point.Y);
            int cell = CellFromSubpixel(px, py);
            if (Math.Abs(occupied[cell]) != tag) return false;
            samples[i] = (cell, 1 << ((py % 3) * 2 + px % 2));
        }
        foreach (var (cell, bit) in samples) pixels[cell] |= (byte)bit;
        return true;
    }

    private static int Subpixel(float value) => (int)(value + 0.0001f);

    private int CellFromSubpixel(int x, int y) => (y / 3) * _W + x / 2;

    private void ChooseMovingComponent()
    {
        int best = 0;
        for (int i = 0; i < _compCount; i++)
        {
            int left = _fbX0[i], right = _fbX1[i], top = _fbY0[i], bottom = _fbY1[i];
            if (left < StretchX || right + StretchX >= _W || top < StretchY || bottom + StretchY >= _H)
                continue;

            bool free = true;
            for (int y = top - StretchY + 1; y < bottom + StretchY && free; y++)
            for (int x = left - StretchX + 1; x <= right + StretchX; x++)
            {
                int cell = y * _W + x;
                bool selected = x >= left && x <= right && y >= top && y <= bottom;
                free &= _outlineCells[cell] == InsideBoard && (selected || !_fp[cell]);
            }
            if (!free) continue;

            int connections = 0;
            for (int pad = 0; pad < _padCount; pad++)
            {
                int net = _padNet[pad];
                if (_padComp[pad] == i && net >= 0 && _routedFlag[net]) connections++;
            }
            if (connections <= best) continue;
            best = connections;
            _movingComponent = i;
        }
    }

    private float ComponentShift() => _movingComponent < 0 ? 0f : MoveCells * SmoothStep((_pourT - 1f) / 2.5f);

    private float RowShift(int y, float shift)
    {
        int top = _fbY0[_movingComponent], bottom = _fbY1[_movingComponent];
        int distance = Math.Max(top - y, y - bottom);
        return shift * (1f - SmoothStep(distance / (float)StretchY));
    }

    private int SourceColumn(int column, float shift) => (int)SourceX(column + 0.5f, shift);

    private float SourceX(float destination, float shift)
    {
        if (shift == 0f) return destination;
        int left = _fbX0[_movingComponent], right = _fbX1[_movingComponent] + 1;
        if (destination <= left - StretchX || destination >= right + StretchX) return destination;
        if (destination >= left + shift && destination <= right + shift) return destination - shift;

        // Обратное преобразование монотонного поля. Одна карта для корпуса, площадок и обоих слоёв.
        // Сдвиг меньше зоны растяжения, поэтому линии не могут поменяться местами.
        float lo = destination - shift, hi = destination;
        for (int i = 0; i < 8; i++)
        {
            float x = (lo + hi) * 0.5f;
            float distance = MathF.Max(left - x, x - right);
            float mapped = x + shift * (1f - SmoothStep(distance / StretchX));
            if (mapped < destination) lo = x; else hi = x;
        }
        return (lo + hi) * 0.5f;
    }

    private (byte Top, byte Bottom) TrackPixels(int x, int y, float shift, int source)
    {
        if (shift == 0f || x < _fbX0[_movingComponent] - StretchX || x > _fbX1[_movingComponent] + StretchX)
            return (_subTop[source], _two ? _subBot[source] : (byte)0);

        // Карта одинакова для двух слоёв и переходов. Переносим дорожки точнее, чем целая ячейка.
        float left = 2f * SourceX(x, shift);
        float middle = 2f * SourceX(x + 0.5f, shift);
        float right = 2f * SourceX(x + 1f, shift);
        int row = y * _W;
        return (WarpPixels(_subTop, row, left, middle, right), _two ? WarpPixels(_subBot, row, left, middle, right) : (byte)0);
    }

    private static byte WarpPixels(byte[] pixels, int row, float left, float middle, float right)
        => (byte)(SampleColumn(pixels, row, left, middle) | (SampleColumn(pixels, row, middle, right) << 1));

    private static int SampleColumn(byte[] pixels, int row, float from, float to)
    {
        const int LeftBits = 0b010101;
        int first = (int)MathF.Ceiling(from - 0.5f);
        int end = (int)MathF.Ceiling(to - 0.5f);
        // При растяжении берём ближайший исходный столбец, при сжатии сохраняем все линии в интервале.
        if (first == end)
        {
            first = (int)((from + to) * 0.5f);
            end = first + 1;
        }
        int bits = 0;
        for (int x = first; x < end; x++)
            bits |= pixels[row + x / 2] >> (x & 1);
        return bits & LeftBits;
    }

    private static float SmoothStep(float t)
    {
        t = Math.Clamp(t, 0f, 1f);
        return t * t * (3f - 2f * t);
    }
}
