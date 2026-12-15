using Godot;

public partial class DossierRadar : Control {
    private static readonly Vector2[] Axes = {
        Vector2.Up, new(0.8660254f, 0.5f), new(-0.8660254f, 0.5f)
    };
    private static readonly Color[] Facets = {
        new(0.60f, 0.83f, 0.92f, 0.65f), new(0.28f, 0.52f, 0.68f, 0.60f),
        new(0.80f, 0.91f, 0.97f, 0.80f)
    };
    private Vector3 _values;
    public Color Accent { get; set; } = Colors.LightCyan;

    public void SetValues(Vector3 values) {
        _values = values;
        QueueRedraw();
    }

    public Vector3 Values => _values;

    public override void _Draw() {
        float radius = Mathf.Min(Size.Y * 0.37f, Size.X * 0.20f);
        if (radius < 1f)
            return;
        var center = new Vector2(Size.X * 0.5f, Size.Y * 0.58f);
        var grid = new Color(0.68f, 0.84f, 0.89f, 0.27f);
        DrawArc(center, radius, 0f, Mathf.Tau, 96, grid, 1.4f, true);
        for (int tick = 0; tick < 48; tick++) {
            var direction = Vector2.Up.Rotated(Mathf.Tau * tick / 48f);
            DrawLine(center + direction * (radius + 3f),
                center + direction * (radius + (tick % 4 == 0 ? 9f : 5f)), grid, 1f, true);
        }
        for (int i = 0; i < 3; i++) {
            int next = (i + 1) % 3;
            for (int step = 1; step <= 4; step++) {
                float distance = radius * step / 4f;
                DrawLine(center + Axes[i] * distance, center + Axes[next] * distance, grid, 1f, true);
            }
            DrawLine(center, center + Axes[i] * radius, grid, 1f, true);
            var a = center + Axes[i] * radius * _values[i];
            var b = center + Axes[next] * radius * _values[next];
            if (Mathf.Abs((a - center).Cross(b - center)) > 0.01f)
                DrawColoredPolygon(new[] { center, a, b }, Facets[i].Lerp(Accent, 0.38f));
            DrawLine(a, b, Accent, 2f, true);
            DrawCircle(a, 2.8f, Colors.White);
        }
        var font = GetThemeDefaultFont();
        var ink = new Color(0.82f, 0.90f, 0.94f);
        for (int i = 0; i < 3; i++) {
            var pos = center + Axes[i] * radius;
            pos += i == 0 ? new Vector2(0, -12) : new Vector2(22 * Mathf.Sign(Axes[i].X), 6);
            string label = i switch {
                0 => I18n.Tr("ui.common.life", "生命"),
                1 => I18n.Tr("property.power", "力量"),
                _ => I18n.Tr("property.survivability", "生存")
            };
            float width = font.GetStringSize(label, fontSize: 16).X;
            float offset = i == 0 ? width * 0.5f : i == 2 ? width : 0f;
            DrawString(font, pos - new Vector2(offset, 0), label, HorizontalAlignment.Left, -1, 16, ink);
        }
    }
}
