using System.Globalization;
using System.Numerics;
using Phosphor.Core;

namespace Phosphor.Scenes;

public sealed partial class TorusScene
{
    private const int MaxModelBytes = 2 * 1024 * 1024;
    private const int MaxTriangles = 4096;

    private readonly record struct Triangle(int A, int B, int C);
    private sealed record ObjModel(Vector3[] Vertices, Triangle[] Triangles);

    private ObjModel? _model;
    private Vector3[] _rotated = Array.Empty<Vector3>();
    private Vector3[] _projected = Array.Empty<Vector3>();
    private float _modelYScale;

    private void InitModel(SceneOptions options)
    {
        _model = ReadModel(options.GetString("modelFile", ""));
        int count = _model?.Vertices.Length ?? 0;
        _rotated = new Vector3[count];
        _projected = new Vector3[count];
        _modelYScale = 1f / Math.Clamp(options.CellAspect, 0.5f, 4f);
    }

    private static ObjModel? ReadModel(string path)
    {
        if (!string.Equals(Path.GetExtension(path), ".obj", StringComparison.OrdinalIgnoreCase)) return null;
        try
        {
            using var stream = File.OpenRead(Path.GetFullPath(path, AppContext.BaseDirectory));
            if (stream.Length > MaxModelBytes) return null;
            using var reader = new StreamReader(stream);
            var vertices = new List<Vector3>();
            var triangles = new List<Triangle>();
            while (reader.ReadLine() is { } line)
            {
                int comment = line.IndexOf('#');
                var parts = (comment < 0 ? line : line[..comment]).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
                if (parts.Length == 0) continue;
                if (parts[0] == "v")
                {
                    if (parts.Length < 4 || vertices.Count == MaxTriangles * 3 ||
                        !TryCoordinate(parts[1], out float x) || !TryCoordinate(parts[2], out float y) ||
                        !TryCoordinate(parts[3], out float z)) return null;
                    vertices.Add(new Vector3(x, y, z));
                }
                else if (parts[0] == "f")
                {
                    if (parts.Length < 4 || parts.Length - 3 > MaxTriangles - triangles.Count) return null;
                    int a = VertexIndex(parts[1], vertices.Count), b = VertexIndex(parts[2], vertices.Count);
                    if (a < 0 || b < 0) return null;
                    for (int i = 3; i < parts.Length; i++)
                    {
                        int c = VertexIndex(parts[i], vertices.Count);
                        if (c < 0) return null;
                        if (a != b && b != c && c != a) triangles.Add(new Triangle(a, b, c));
                        b = c;
                    }
                }
            }

            if (triangles.Count == 0) return null;
            var min = vertices[0];
            var max = min;
            foreach (var vertex in vertices)
            {
                min = Vector3.Min(min, vertex);
                max = Vector3.Max(max, vertex);
            }
            var center = min * 0.5f + max * 0.5f;
            var span = max * 0.5f - min * 0.5f;
            float extent = Math.Max(span.X, Math.Max(span.Y, span.Z));
            if (extent <= 0f) return null;
            float radius = 0f;
            for (int i = 0; i < vertices.Count; i++)
            {
                vertices[i] = (vertices[i] * 0.5f - center * 0.5f) / extent;
                radius = Math.Max(radius, vertices[i].Length());
            }
            if (radius <= 0f) return null;
            for (int i = 0; i < vertices.Count; i++) vertices[i] = vertices[i] / radius * 2.5f;
            triangles.RemoveAll(t => Vector3.Cross(vertices[t.B] - vertices[t.A], vertices[t.C] - vertices[t.A]).LengthSquared() <= 1e-16f);
            return triangles.Count == 0 ? null : new ObjModel(vertices.ToArray(), triangles.ToArray());
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return null;
        }
    }

    private static bool TryCoordinate(string value, out float result) =>
        float.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out result) && float.IsFinite(result);

    private static int VertexIndex(string token, int count)
    {
        var value = token.AsSpan();
        int slash = value.IndexOf('/');
        if (slash >= 0) value = value[..slash];
        if (!int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int index) || index == 0) return -1;
        int resolved = index > 0 ? index - 1 : count + index;
        return (uint)resolved < (uint)count ? resolved : -1;
    }

    private void RasterModel(ObjModel model, float sa, float ca, float sb, float cb)
    {
        float zoom = MathF.Min(1.4f, _r2 / R2Base);
        for (int i = 0; i < model.Vertices.Length; i++)
        {
            var v = model.Vertices[i];
            float y = ca * v.Y - sa * v.Z;
            var p = new Vector3(cb * v.X - sb * y, sb * v.X + cb * y, sa * v.Y + ca * v.Z);
            p *= zoom;
            _rotated[i] = p;
            float depth = 1f / (K2 + p.Z);
            _projected[i] = new Vector3(_cols * 0.5f + _k1 * depth * p.X,
                _rows * 0.5f - _modelYScale * _k1 * depth * p.Y, depth);
        }

        foreach (var t in model.Triangles)
        {
            var normal = Vector3.Normalize(Vector3.Cross(_rotated[t.B] - _rotated[t.A], _rotated[t.C] - _rotated[t.A]));
            if (normal.Z > 0f) normal = -normal;
            float light = Math.Clamp((normal.Y - normal.Z) * InvSqrt2, 0f, 1f);
            int hue = t.A * 53 % Hues;
            RasterTriangle(_projected[t.A], _projected[t.B], _projected[t.C], light, hue);
        }
    }

    private void RasterTriangle(Vector3 a, Vector3 b, Vector3 c, float light, int hue)
    {
        float area = Edge(a, b, c.X, c.Y);
        if (MathF.Abs(area) < 1e-4f) return;
        int minX = Math.Max(0, (int)MathF.Floor(MathF.Min(a.X, MathF.Min(b.X, c.X))));
        int maxX = Math.Min(_cols - 1, (int)MathF.Ceiling(MathF.Max(a.X, MathF.Max(b.X, c.X))));
        int minY = Math.Max(0, (int)MathF.Floor(MathF.Min(a.Y, MathF.Min(b.Y, c.Y))));
        int maxY = Math.Min(_rows - 1, (int)MathF.Ceiling(MathF.Max(a.Y, MathF.Max(b.Y, c.Y))));
        float invArea = 1f / area;
        for (int y = minY; y <= maxY; y++)
        for (int x = minX; x <= maxX; x++)
        {
            float wa = Edge(b, c, x + 0.5f, y + 0.5f) * invArea;
            float wb = Edge(c, a, x + 0.5f, y + 0.5f) * invArea;
            float wc = 1f - wa - wb;
            if (wa < 0f || wb < 0f || wc < 0f) continue;
            float depth = wa * a.Z + wb * b.Z + wc * c.Z;
            int i = y * _cols + x;
            if (depth <= _zbuf[i]) continue;
            _zbuf[i] = depth;
            _lum[i] = light;
            _tag[i] = hue;
        }
    }

    private static float Edge(Vector3 a, Vector3 b, float x, float y) =>
        (b.X - a.X) * (y - a.Y) - (b.Y - a.Y) * (x - a.X);
}
