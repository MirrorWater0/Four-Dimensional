using Godot;

public partial class StarMapController {
    private static readonly Color Frost = new("#c7ebff");
    private static readonly Color Glacier = new("#74aaff");
    private static readonly Color Dawn = new("#ffe5a2");
    private static readonly Color Indigo = new("#07132a");
    private readonly Vector2[] _pentagon = new Vector2[5], _triangle = new Vector2[3];
    private readonly Color[] _pentagonTint = new Color[5], _triangleTint = new Color[3];
    private readonly Vector2[] _pentagonUvs = new Vector2[5], _triangleUvs = new Vector2[3];
    private readonly GradientTexture1D _reflection = GlassReflection.CreateTexture();

    private void DrawPrism() {
        // The map is a unit sphere; express it in the title glass's lighting scale.
        const float lightScale = 2.4f;
        Vector3 eye = CameraPosition;
        Vector3 lightEye = StarMapGeometry.Home * eye * lightScale;
        foreach (var (face, axis, apothem) in StarMapGeometry.Faces) {
            Vector3 normal = StarMapGeometry.Home * axis;
            float facing = (axis.Dot(eye) - apothem) * Perspective;
            if (facing <= .003f) continue;
            float visibility = Mathf.SmoothStep(0, .12f, facing);
            float grazing = (1 - facing) * (1 - facing);
            bool triangle = face.Length == 3;
            Vector2[] pane = triangle ? _triangle : _pentagon;
            Vector2[] uvs = triangle ? _triangleUvs : _pentagonUvs;
            Color[] colors = triangle ? _triangleTint : _pentagonTint;
            Color glass = new Color(.60f, .76f, .84f).Lerp(new Color(.78f, .72f, .82f), Mathf.Abs(normal.X));
            float silver = visibility * (.28f + .13f * grazing);
            for (int k = 0; k < face.Length; k++) {
                int slot = face[k];
                pane[k] = _points[slot];
                Vector3 point = StarMapGeometry.Home * StarMapGeometry.Direction(slot);
                uvs[k] = GlassReflection.GetUv(point * lightScale, normal, lightEye);
                colors[k] = new Color(glass, visibility * (.029f + .047f * grazing));
            }
            DrawPolygon(pane, colors);
            System.Array.Fill(colors, new Color(1, 1, 1, silver));
            DrawPolygon(pane, colors, uvs, _reflection);
        }
    }

    private void DrawLegendMarker(int slot, Color tint) {
        // Keep the locator readable on the rear hemisphere without overriding the glyph's depth.
        Vector2 center = _points[slot];
        float pulse = .5f + .5f * Mathf.Sin(_clock * 4f);
        float radius = EndpointRadius(slot) + 10f + 3f * pulse;
        Color light = tint.Lerp(Frost, .32f);
        for (int k = 0; k < 4; k++) {
            float angle = (.5f + k) * Mathf.Pi * .5f;
            DrawArc(center, radius, angle - .32f, angle + .32f, 16, new Color(tint, .20f), 7f, true);
            DrawArc(center, radius, angle - .32f, angle + .32f, 16, light, 2.4f, true);
        }
        Vector2 tip = center + Vector2.Up * radius;
        DrawLine(tip, tip + new Vector2(-7, -7), light, 2.8f, true);
        DrawLine(tip, tip + new Vector2(7, -7), light, 2.8f, true);
    }

    private void DrawMount(int i) {
        var node = _nodes[i];
        Vector2 p = _points[i];
        float scale = node.Scale.X;
        float alpha = node.Modulate.A * node.Color.A;
        if (alpha < .01f) return;
        bool hidden = node.State == LevelNode.LevelState.Locked;
        bool reveal = hidden && System.Array.IndexOf(_preview, i) >= 0;
        bool boss = i == GameInfo.BossSlot;
        Color color = hidden ? (reveal ? Dawn : Frost) : ((LevelProgress)GetParent()).GetNodeTypeRingColor(node.Type).Lerp(Frost, .56f);
        float radius = (hidden ? 19 : 31) * scale;
        float glow = .86f + .14f * Mathf.Sin(_clock * 1.35f + i);
        if (hidden && !reveal) alpha *= .78f;
        DrawCircle(p, radius, new Color(Indigo, alpha * (hidden ? .58f : .88f)), true, -1, true);
        if (!hidden || reveal) {
            DrawArc(p, radius, 0, Mathf.Tau, 64, new Color(color, alpha * glow * .08f), 10 * scale, true);
            DrawArc(p, radius, 0, Mathf.Tau, 64, new Color(color, alpha * glow * .17f), 4 * scale, true);
        }
        float finish = node.State != LevelNode.LevelState.Completed ? 0f : _completionSlot == i ? CompletionProgress : 1f;
        float gap = .48f * finish;
        DrawArc(p, radius, .85f + gap, .85f + Mathf.Tau - gap, 56,
            new Color(color, alpha * (hidden && !reveal ? .55f : .95f)), hidden ? 1f : 1.45f, true);
        if (hidden && !reveal) return;
        float angle = _clock * .26f + i * 1.67f;
        if (boss || reveal) {
            float outer = radius + (boss ? 12 : 8) * scale;
            for (int k = 0; k < 2; k++) {
                float a = angle + k * Mathf.Pi;
                DrawArc(p, outer, a - 1.75f, a, 35, new Color(color, alpha * .65f), 1.15f, true);
                DrawStarlight(p + Vector2.FromAngle(a) * outer, 6 * scale, new Color(color, alpha));
            }
        } else {
            DrawStarlight(p + Vector2.FromAngle(-2.23f) * radius, 5.5f * scale * glow, new Color(Colors.White, alpha));
        }
    }
}
