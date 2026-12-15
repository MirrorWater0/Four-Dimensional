using System;
using Godot;

// A 4D hypercube projected through 3D into the title screen. Reuse all drawing buffers.
public partial class StartAtmosphere : Control {
    private readonly Vector2[] _points = new Vector2[16];
    private readonly Vector3[] _vertices = new Vector3[16];
    private readonly float[] _depths = new float[16];
    private readonly Vector2[] _face = new Vector2[4];
    private readonly Vector2[] _streamQuad = new Vector2[4];
    private readonly Vector2[] _streamUvs = new Vector2[4];
    private readonly Color[] _streamColors = new Color[1];
    private ImageTexture _streamTexture;
    private readonly Color[] _faceColors = new Color[4];
    private readonly int[,] _faces = new int[24, 4];
    private const int FaceCount = 24;
    private readonly int[] _drawOrder = new int[FaceCount + 32];
    private readonly float[] _sortDepth = new float[FaceCount + 32];
    private readonly Vector2[] _reflectionUvs = new Vector2[4];
    private GradientTexture1D _reflection;
    private readonly Vector2[] _ring = new Vector2[129];
    private readonly (int A, int B)[] _edges = new (int, int)[32];
    private readonly Comparison<int> _depthComparison;
    private float _time;

    public StartAtmosphere() {
        int edge = 0;
        for (int a = 0; a < 16; a++) {
            for (int axis = 0; axis < 4; axis++) {
                int b = a ^ (1 << axis);
                if (a >= b) continue;
                _edges[edge] = (a, b);
                edge++;
            }
        }
        int face = 0;
        for (int axisA = 0; axisA < 4; axisA++) {
            for (int axisB = axisA + 1; axisB < 4; axisB++) {
                int bitA = 1 << axisA, bitB = 1 << axisB;
                for (int origin = 0; origin < 16; origin++) {
                    if ((origin & (bitA | bitB)) != 0) continue;
                    _faces[face, 0] = origin;
                    _faces[face, 1] = origin | bitA;
                    _faces[face, 2] = origin | bitA | bitB;
                    _faces[face, 3] = origin | bitB;
                    face++;
                }
            }
        }
        for (int i = 0; i < _drawOrder.Length; i++)
            _drawOrder[i] = i;
        _depthComparison = (a, b) => {
            int byDepth = _sortDepth[b].CompareTo(_sortDepth[a]);
            return byDepth != 0 ? byDepth : a.CompareTo(b);
        };
    }
    public override void _Ready() {
        MouseFilter = MouseFilterEnum.Ignore;
        TextureFilter = TextureFilterEnum.Linear;
        _streamTexture = CreateStreamTexture();
        _reflection = GlassReflection.CreateTexture();
    }
    public override void _Process(double delta) { _time += (float)delta; QueueRedraw(); }
    private float EdgeDepth(int index) {
        var edge = _edges[index];
        return (_depths[edge.A] + _depths[edge.B]) * 0.5f;
    }
    private float FaceDepth(int index) {
        return (_depths[_faces[index, 0]] + _depths[_faces[index, 1]]
            + _depths[_faces[index, 2]] + _depths[_faces[index, 3]]) * 0.25f;
    }
    private static void RotatePlane(ref float a, ref float b, float angle) {
        float c = Mathf.Cos(angle), s = Mathf.Sin(angle);
        (a, b) = (a * c - b * s, a * s + b * c);
    }
    public override void _Draw() {
        float scale = Size.Y / 1080f * 0.76f;
        Vector2 center = Size * new Vector2(0.50f, 0.38f);
        center.Y += Mathf.Sin(_time * 0.33f) * 8f * scale;
        for (int i = 0; i < 16; i++) {
            float x = (i & 1) == 0 ? -1f : 1f, y = (i & 2) == 0 ? -1f : 1f;
            float z = (i & 4) == 0 ? -1f : 1f, w = (i & 8) == 0 ? -1f : 1f;
            RotatePlane(ref x, ref w, 0.4f + _time * 0.095f);
            RotatePlane(ref z, ref w, 0.22f + _time * 0.037f);
            RotatePlane(ref y, ref z, 0.57f);
            RotatePlane(ref x, ref z, 0.4f + _time * 0.027f);
            float p4 = 2.8f / (3.3f - w);
            x *= p4; y *= p4; z *= p4;
            _vertices[i] = new Vector3(x, y, z);
            _points[i] = center + new Vector2(x, y) * (5f / (5f + z)) * 158f * scale;
            _depths[i] = z;
        }
        DrawProjectionRing(center, scale);
        // Interleave glass and wire so highlights on the back do not sit on top of the front panes.
        for (int i = 0; i < FaceCount; i++)
            _sortDepth[i] = FaceDepth(i);
        for (int i = 0; i < _edges.Length; i++)
            _sortDepth[FaceCount + i] = EdgeDepth(i);
        Array.Sort(_drawOrder, _depthComparison);
        foreach (int item in _drawOrder) {
            if (item < FaceCount)
                DrawGlassFace(item, scale);
            else
                DrawGlassEdge(item - FaceCount, scale);
        }
    }

    private void DrawGlassEdge(int index, float scale) {
        var edge = _edges[index];
        Vector2 a = _points[edge.A], b = _points[edge.B];
        Vector2 direction = (b - a).Normalized();
        if (direction == Vector2.Zero) return;
        float near = Mathf.SmoothStep(-1.9f, 1.55f, -EdgeDepth(index));
        bool link = (edge.A ^ edge.B) == 8;
        float strength = (0.21f + near * 0.72f) * (link ? 0.69f : 1f);
        float incidence = Mathf.Abs(direction.Dot(new Vector2(0.50f, -0.866f)));
        Color tint = new Color(0.67f, 0.83f, 0.89f).Lerp(new Color(0.98f, 0.94f, 0.91f), incidence * near);
        // Refraction reads as a fine dark lip adjacent to the lit edge.
        Vector2 lip = direction.Orthogonal() * (0.9f * scale);
        DrawLine(a + lip, b + lip, new Color(0.08f, 0.15f, 0.20f, strength * 0.58f), 1.55f * scale, true);
        DrawLine(a, b, new Color(tint, strength), (0.85f + near * 0.65f) * scale, true);
        if (link) {
            float phase = Mathf.PosMod(_time * 0.12f + (edge.A & 3) * 0.19f, 1f);
            DrawEdgeStream(a, b, phase, near, scale);
        }
    }

    private static ImageTexture CreateStreamTexture() {
        // One continuous lance: a fading narrow tail, a bright shoulder, and a zero-width tip.
        // Bake the smooth coverage once so moving highlights have no overlapping line caps.
        const int width = 512, height = 64;
        using Image image = Image.CreateEmpty(width, height, false, Image.Format.Rgba8);
        for (int x = 0; x < width; x++) {
            float t = x / (width - 1f);
            float profile = t < 0.72f ? Mathf.Pow(t / 0.72f, 1.25f) : (1f - t) / 0.28f;
            float longitudinal = Mathf.SmoothStep(0f, 0.72f, t) * (1f - Mathf.SmoothStep(0.97f, 1f, t));
            for (int y = 0; y < height; y++) {
                float across = Mathf.Abs(y / (height - 1f) * 2f - 1f);
                float core = 1f - Mathf.SmoothStep(profile * 0.36f, profile * 0.49f, across);
                float halo = 1f - Mathf.SmoothStep(profile * 0.43f, Mathf.Max(0.001f, profile), across);
                float alpha = (core * 0.91f + halo * 0.09f) * longitudinal;
                Color tint = new Color(0.72f, 0.85f, 1f).Lerp(new Color(0.97f, 0.99f, 1f), core);
                image.SetPixel(x, y, new Color(tint, profile > 0f ? alpha : 0f));
            }
        }
        return ImageTexture.CreateFromImage(image);
    }

    private void DrawEdgeStream(Vector2 a, Vector2 b, float phase, float front, float scale) {
        float length = a.DistanceTo(b);
        if (length < 2f * scale || _streamTexture == null) return;
        Vector2 normal = ((b - a) / length).Orthogonal();
        const float trailLength = 0.42f;
        // Clip UVs with the geometry, so a tail leaving an edge never restarts across it.
        float head = phase * (1f + trailLength);
        float tail = head - trailLength;
        float start = Mathf.Max(tail, 0f), end = Mathf.Min(head, 1f);
        if ((end - start) * length < 0.01f) return;
        Vector2 from = a.Lerp(b, start), to = a.Lerp(b, end);
        Vector2 halfWidth = normal * (6.5f * scale);
        _streamQuad[0] = from - halfWidth;
        _streamQuad[1] = to - halfWidth;
        _streamQuad[2] = to + halfWidth;
        _streamQuad[3] = from + halfWidth;
        float u0 = (start - tail) / trailLength, u1 = (end - tail) / trailLength;
        _streamUvs[0] = new Vector2(u0, 0f);
        _streamUvs[1] = new Vector2(u1, 0f);
        _streamUvs[2] = new Vector2(u1, 1f);
        _streamUvs[3] = new Vector2(u0, 1f);
        _streamColors[0] = new Color(1f, 1f, 1f, 0.58f + front * 0.42f);
        DrawPrimitive(_streamQuad, _streamColors, _streamUvs, _streamTexture);
    }
    private void DrawGlassFace(int index, float scale) {
        int first = _faces[index, 0];
        Vector3 a = _vertices[first];
        Vector3 normal = (_vertices[_faces[index, 1]] - a).Cross(_vertices[_faces[index, 3]] - a).Normalized();
        // The 12 faces spanning W are partitions inside the glass.
        bool partition = (first ^ _faces[index, 2]) >= 8;
        float grazing = Mathf.Pow(1f - Mathf.Abs(normal.Z), 2f);
        float depth = Mathf.SmoothStep(-1.7f, 1.4f, -FaceDepth(index));
        Color glass = new Color(0.64f, 0.78f, 0.82f).Lerp(
            new Color(0.83f, 0.73f, 0.80f), Mathf.SmoothStep(0.25f, 0.88f, Mathf.Abs(normal.X)));
        for (int i = 0; i < 4; i++) {
            int v = _faces[index, i];
            _face[i] = _points[v];
            _reflectionUvs[i] = GlassReflection.GetUv(_vertices[v], normal, new Vector3(0f, 0f, -5f));
            _faceColors[i] = new Color(glass,
                (0.024f + grazing * 0.065f + depth * 0.020f) * (partition ? 0.43f : 1f));
        }
        if (Mathf.Abs((_face[2] - _face[0]).Cross(_face[3] - _face[1])) < scale * scale)
            return;
        DrawPolygon(_face, _faceColors);
        if (partition) return;
        float silvering = 0.26f + depth * 0.31f + grazing * 0.17f;
        for (int i = 0; i < 4; i++)
            _faceColors[i] = new Color(1f, 1f, 1f, silvering);
        DrawPolygon(_face, _faceColors, _reflectionUvs, _reflection);
    }
    private void DrawProjectionRing(Vector2 center, float scale) {
        Vector2 floor = new(center.X, Size.Y * 0.64f);
        for (int i = 0; i < _ring.Length; i++) {
            float angle = i * Mathf.Tau / (_ring.Length - 1);
            _ring[i] = floor + new Vector2(Mathf.Cos(angle) * 325f, Mathf.Sin(angle) * 52f) * scale;
        }
        DrawPolyline(_ring, new Color(0.42f, 0.63f, 0.75f, 0.19f), 1f * scale, true);
        for (int i = 0; i < 60; i++) {
            float angle = i * Mathf.Tau / 60f;
            Vector2 direction = new(Mathf.Cos(angle), Mathf.Sin(angle) * 0.16f);
            float brightness = 0.12f + Mathf.Max(0f, Mathf.Cos(angle - _time * 0.22f)) * 0.30f;
            DrawLine(floor + direction * 333f * scale, floor + direction * (i % 5 == 0 ? 347f : 339f) * scale,
                new Color(0.58f, 0.76f, 0.87f, brightness), 1f * scale, true);
        }
    }
}
