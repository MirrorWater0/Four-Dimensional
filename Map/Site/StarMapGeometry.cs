using System.Linq;
using Godot;

internal static class StarMapGeometry {
    private const float Phi = 1.618034f;
    private const float Inv = Phi - 1f;
    private const float Half = .5f, Long = Phi * Half, Short = Inv * Half;
    internal const int VertexCount = 30;
    internal const int PlayableDegree = 3;
    internal const int OpeningSlot = 9;

    // The 24 signed cyclic permutations are encounters. The six poles form an
    // inscribed octahedron: three antipodal pairs with perpendicular axes.
    private static readonly Vector3[] Vertices = [
        new(-Long, -Short, -Half),
        new(-Short, -Half, Long),
        new(-Long, Short, -Half),
        new(-Half, -Long, -Short),
        new(Long, -Short, -Half),
        new(Long, Short, Half),
        new(Long, Short, -Half),
        new(-Half, -Long, Short),
        new(-Half, Long, -Short),
        new(-Short, Half, Long), // Opening battle
        new(-Short, -Half, -Long),
        new(Short, -Half, -Long),
        new(-Half, Long, Short),
        new(Half, -Long, -Short),
        new(-Short, Half, -Long),
        new(Short, Half, -Long),
        new(Half, -Long, Short),
        new(Short, Half, Long),
        new(-Long, -Short, Half), // Rest
        new(Short, -Half, Long), // Boss
        new(Long, -Short, Half),
        new(Half, Long, -Short),
        new(Half, Long, Short),
        new(-Long, Short, Half),
        new(-1, 0, 0), // Non-interactive poles
        new(1, 0, 0),
        new(0, 0, -1),
        new(0, 0, 1),
        new(0, 1, 0),
        new(0, -1, 0),
    ];

    private static readonly int[][] Links = Vertices.Select(v => Enumerable.Range(0, VertexCount)
        .Where(i => Mathf.IsEqualApprox(v.Dot(Vertices[i]), Long)).ToArray()).ToArray();
    private static readonly int[][] PlayableLinks = Links.Take(GameInfo.RegionNodeCount)
        .Select(row => row.Where(IsPlayable).ToArray()).ToArray();

    // Enumerate each polygon once, starting at its smallest slot in a single winding.
    private static readonly int[][] Triangles = (
        from a in Enumerable.Range(0, VertexCount)
        from b in Links[a] where b > a
        from c in Links[b] where c > b && Links[c].Contains(a)
        select new[] { a, b, c }).ToArray();
    private static readonly int[][] Pentagons = (
        from a in Enumerable.Range(0, VertexCount)
        from b in Links[a] where b > a
        from c in Links[b] where c > a
        from d in Links[c] where d > a && d != b
        from e in Links[d] where e > b && e != c && Links[e].Contains(a)
        select new[] { a, b, c, d, e }).ToArray();
    internal static readonly (int[] Slots, Vector3 Normal, float Apothem)[] Faces = (
        from slots in Pentagons.Concat(Triangles)
        let normal = slots.Aggregate(Vector3.Zero, (sum, i) => sum + Vertices[i]).Normalized()
        select (slots, normal, normal.Dot(Vertices[slots[0]]))).ToArray();

    // A vertex has two opposite pentagons. Their centers define its reflection axes.
    private static Quaternion Upright(int slot, Vector3 faceNormal) {
        Vector3 z = Direction(slot);
        Vector3 y = z.Cross(faceNormal).Normalized();
        return new Basis(y.Cross(z), y, z).Transposed().GetRotationQuaternion();
    }

    internal static readonly Quaternion Home = new(Vector3.Up, Mathf.DegToRad(21f));
    private static readonly Quaternion[][] Frames = Enumerable.Range(0, VertexCount).Select(i => (
        from face in Faces where face.Slots.Length == 5 && face.Slots.Contains(i)
        select Upright(i, face.Normal)).ToArray()).ToArray();
    private static readonly Quaternion[] RestTilts = [
        Home, Home.Inverse(),
        new(Vector3.Up, Mathf.DegToRad(-39f)), new(Vector3.Up, Mathf.DegToRad(39f)),
    ];
    private static readonly Quaternion[] RestViews = (
        from frames in Frames
        from frame in frames
        // At these inclinations the projected front and rear layers stay separated.
        from tilt in RestTilts
        let view = tilt * frame
        where HasClearance(view)
        from turn in Enumerable.Range(0, 4)
        select (new Quaternion(Vector3.Back, turn * Mathf.Pi * .5f) * view).Normalized()).ToArray();

    internal const float Perspective = .25f;
    private static bool HasClearance(Quaternion view) {
        System.Span<Vector2> projected = stackalloc Vector2[GameInfo.RegionNodeCount];
        for (int i = 0; i < projected.Length; i++) {
            Vector3 v = view * Vertices[i];
            projected[i] = new Vector2(v.X, v.Y) / (1 - Perspective * v.Z);
            for (int j = 0; j < i; j++)
                if (projected[i].DistanceSquaredTo(projected[j]) < .17f * .17f) return false;
        }
        return true;
    }

    internal static Vector2 ScreenTurn(Quaternion from, Quaternion to) {
        var q = to * from.Inverse();
        return new Vector2(q.Y, -q.X) * (q.W < 0 ? -2f : 2f);
    }

    internal static Quaternion RestView(Quaternion release, Quaternion coast, Vector2 travel) {
        // Keep the natural landing if the nearest symmetrical view needs a large correction.
        float reach = Mathf.Lerp(5f, 12f, Mathf.SmoothStep(.02f, .25f, travel.Length()));
        float best = Mathf.Cos(Mathf.DegToRad(reach) * .5f);
        Quaternion nearest = coast;
        foreach (var view in RestViews) {
            float similarity = Mathf.Abs(coast.Dot(view));
            if (similarity <= best) continue;
            if (travel.LengthSquared() > .0004f) {
                Vector2 turn = ScreenTurn(release, view);
                if (turn.Dot(travel) < .35f * travel.LengthSquared() ||
                    turn.Normalized().Dot(travel.Normalized()) < .65f) continue;
            }
            best = similarity;
            nearest = view;
        }
        return nearest;
    }

    internal static Quaternion FocusView(Quaternion orbit, int slot, bool centered) {
        // For a manual lookup keep the antipode just outside the focused button.
        Quaternion pitch = centered ? Quaternion.Identity : new Quaternion(Vector3.Up, Mathf.DegToRad(-5.25f));
        return (from frame in Frames[slot]
                from turn in Enumerable.Range(0, 4)
                select (new Quaternion(Vector3.Back, turn * Mathf.Pi * .5f) * pitch * frame).Normalized())
            .MaxBy(view => Mathf.Abs(orbit.Dot(view)));
    }

    internal static Vector3 Direction(int slot) => Vertices[slot];
    internal static bool IsPlayable(int slot) => (uint)slot < GameInfo.RegionNodeCount;
    internal static int[] Neighbors(int slot) => Links[slot];
    internal static int[] PlayableNeighbors(int slot) => IsPlayable(slot) ? PlayableLinks[slot] : [];
}
