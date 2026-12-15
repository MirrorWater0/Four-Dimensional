using Godot;

public partial class StarMapController {
    private float _clock;

    private readonly Vector2[] _spark = new Vector2[8];

    private void DrawStarlight(Vector2 point, float size, Color light) {
        Vector2 y = Vector2.Down * size, x = Vector2.Right * size * .69f;
        _spark[0] = point - y;
        _spark[1] = point + (x - y) * .22f;
        _spark[2] = point + x;
        _spark[3] = point + (x + y) * .22f;
        _spark[4] = point + y;
        _spark[5] = point + (y - x) * .22f;
        _spark[6] = point - x;
        _spark[7] = point - (x + y) * .22f;
        DrawColoredPolygon(_spark, light);
    }

    private void DrawJumpCounter() {
        Vector2 center = _area.GetCenter();
        int remaining = Mathf.Max(0, GameInfo.RegionVisitLimit - GameInfo.RegionVisitsUsed);
        Color tint = remaining > 0 ? Frost : Glacier;
        // The spacing is independent of zoom so the jump counter reads as a single row.
        for (int i = 0; i < GameInfo.RegionVisitLimit; i++) {
            float x = i - (GameInfo.RegionVisitLimit - 1) * .5f;
            Vector2 p = center + new Vector2(x * 31, _area.Size.Y * .5f + 100);
            if (i >= remaining) {
                DrawCircle(p, 2.3f, new Color(tint, .37f), true, -1, true);
                continue;
            }
            DrawStarlight(p, 8.5f + 1.1f * Mathf.Sin(_clock * 1.44f + i * .58f), tint);
            DrawCircle(p, 1.65f, Colors.White, true, -1, true);
        }
    }

    private void DrawEmptyVertices() {
        // The six poles are geometry only, with no button or saved encounter.
        for (int i = Count; i < StarMapGeometry.VertexCount; i++) {
            Vector2 point = _points[i];
            foreach (int neighbor in StarMapGeometry.Neighbors(i)) {
                if (neighbor > i) continue;
                Vector2 dir = point.DirectionTo(_points[neighbor]);
                float gap = neighbor < Count ? EndpointRadius(neighbor) : 6;
                if (point.DistanceTo(_points[neighbor]) < gap + 6) continue;
                float light = .21f + .105f * (_depth[i] + _depth[neighbor]);
                DrawLine(point + dir * 6, _points[neighbor] - dir * gap, new Color(Frost, light), 1f, true);
            }
            float opacity = .50f + .32f * _depth[i];
            DrawArc(point, 5.5f, 0, Mathf.Tau, 5, new Color(Frost, opacity), 1.15f, true);
        }
    }
}
