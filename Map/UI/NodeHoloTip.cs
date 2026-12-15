using Godot;

public partial class NodeHoloTip : Control {
    internal readonly record struct Entry(string Title, string Status, string Body, Color Accent);

    internal static string StatRow(string label, double current, double? after = null) {
        string before = after.HasValue ? $"+{current:0.#}%" : "";
        string arrow = after.HasValue ? "→" : "";
        return $"[cell=5][color=#b0c1cd]{label}[/color][/cell]" +
            $"[cell=2][right]{before}[/right][/cell][cell][color=#8196a5]{arrow}[/color][/cell]" +
            $"[cell=2][right][color=#ffdb9e]+{after ?? current:0.#}%[/color][/right][/cell]";
    }

    private LevelNode _source;
    private ColorRect _glass;
    private RichTextLabel _record;
    private Label _title, _index;
    private Control _header;
    private ColorRect _rule;
    private Control _window;
    private const float OpenDuration = 0.32f;
    private const float CloseDuration = 0.10f;
    private float _closing, _radius;
    private ShaderMaterial _glassMaterial;
    private Vector2 _anchor, _joint, _end;
    private float _time, _wire, _pageTime;
    private int _page, _pages;
    private Entry _entry;
    private bool _left;
    private int _pageStride;

    public override void _Ready() {
        _glass = GetNode<ColorRect>("Glass");
        _record = GetNode<RichTextLabel>("Glass/Window/Record");
        _header = GetNode<Control>("Glass/Header");
        _title = GetNode<Label>("Glass/Header/Title");
        _index = GetNode<Label>("Glass/Header/Index");
        _rule = GetNode<ColorRect>("Glass/Rule");
        _window = GetNode<Control>("Glass/Window");
        _glassMaterial = (ShaderMaterial)_glass.Material;
        SetProcess(false);
    }

    public bool Tracks(LevelNode node) => Visible && _closing == 0f && _source == node;

    internal void Present(LevelNode node, Entry entry) {
        if (Tracks(node) && entry == _entry) return;
        if (_source != node) _time = 0f;
        _source = node;
        _entry = entry;
        _closing = 0f;
        Modulate = Colors.White;
        _title.Text = entry.Title;
        _title.AddThemeColorOverride("font_color", entry.Accent);
        _title.AddThemeFontSizeOverride("font_size", UserSettings.ScaleTextFontSize(25));
        _index.AddThemeFontSizeOverride("font_size", UserSettings.ScaleTextFontSize(14));
        _glassMaterial.SetShaderParameter("accent", entry.Accent);
        _rule.Color = entry.Accent with { A = 0.32f };
        int font = UserSettings.ScaleTextFontSize(18);
        _record.AddThemeFontSizeOverride("normal_font_size", font);
        _record.AddThemeFontSizeOverride("bold_font_size", font);
        _page = 0;
        _pageTime = 0;
        Visible = true;
        SetProcess(true);
        LayoutPage();
        Animate(0f);
    }

    public void Dismiss(LevelNode node, bool animate = false) {
        if (_source != node) return;
        if (animate && _time >= 0.12f) {
            _closing = CloseDuration;
            return;
        }
        Clear();
    }

    private void Clear() {
        _closing = 0f;
        _source = null;
        Hide();
        SetProcess(false);
    }

    // Keep the panel non-interactive. Overflow records page while the pointer stays on the node.
    private void LayoutPage() {
        Vector2 view = GetViewportRect().Size;
        float width = Mathf.Min(92f + UserSettings.ScaleTextFontSize(18) * 18f, Mathf.Max(1f, view.X - 28f));
        float maxHeight = Mathf.Max(88f, view.Y - 32f);
        _glass.Size = new Vector2(width, maxHeight);
        _record.Text = _entry.Body;
        int content = _record.GetContentHeight();
        _record.Size = new Vector2(_record.Size.X, content + 3f);
        float capacity = Mathf.Max(1f, _window.Size.Y - 3f);
        _pageStride = Mathf.Max(1, Mathf.FloorToInt(capacity) - UserSettings.ScaleTextFontSize(24));
        _pages = 1 + Mathf.CeilToInt(Mathf.Max(0, content - capacity) / _pageStride);
        _page = Mathf.Min(_page, _pages - 1);
        _glass.Size = new Vector2(width, Mathf.Clamp(content + maxHeight - capacity, 88f, maxHeight));
        PositionRecord();
        UpdateIndex();
        _glassMaterial.SetShaderParameter("panel_size", _glass.Size);
    }

    private void UpdateIndex() {
        _index.Text = $"{_entry.Status}   /   {_source.SelfCoordinate.X + 1:00}.{_source.SelfCoordinate.Y + 1:00}" +
            (_pages > 1 ? $"       {_page + 1} / {_pages}" : "");
    }

    private void PositionRecord() {
        // Clip the full BBCode layout, with a line of overlap so a split line is never lost.
        _record.Position = new Vector2(0, -Mathf.Min(_page * _pageStride,
            Mathf.Max(0f, _record.Size.Y - _window.Size.Y)));
    }

    public override void _Process(double delta) {
        if (!GodotObject.IsInstanceValid(_source) || !_source.IsVisibleInTree()) {
            Clear(); return;
        }
        if (_closing > 0f) {
            _closing -= (float)delta;
            if (_closing <= 0f || _source.GetParent() is StarMapController { IsDragging: true }) {
                Clear(); return;
            }
            Modulate = Colors.White with { A = Mathf.SmoothStep(0, CloseDuration, _closing) };
            return;
        }
        if (_pages > 1 && (_pageTime += (float)delta) >= 5f) {
            _pageTime = 0; _page = (_page + 1) % _pages; PositionRecord(); UpdateIndex();
        }
        Animate((float)delta);
    }

    public override void _Notification(int what) {
        if (what == NotificationResized && Visible && GodotObject.IsInstanceValid(_source) && _record != null) LayoutPage();
    }

    private void Animate(float dt) {
        float previousTime = _time;
        _time = Mathf.Min(OpenDuration, _time + dt);
        Vector2 oldAnchor = _anchor, oldEnd = _end;
        bool wasLeft = _left;
        var toCanvas = GetGlobalTransformWithCanvas().AffineInverse();
        var nodeTransform = toCanvas * _source.GetGlobalTransformWithCanvas();
        _anchor = nodeTransform * (_source.Size * 0.5f);
        _radius = nodeTransform.X.Length() * (_source.State == LevelNode.LevelState.Locked ? 19f : _source.Size.X * 0.49f);
        Vector2 view = GetViewportRect().Size;
        Vector2 size = _glass.Size;
        _left = _anchor.X + 120f + size.X > view.X - 14f && _anchor.X > view.X * 0.5f;
        float sign = _left ? -1f : 1f;
        float x = Mathf.Clamp(_left ? _anchor.X - 120f - size.X : _anchor.X + 120f, 14f, Mathf.Max(14f, view.X - size.X - 14f));
        bool above = _anchor.Y >= size.Y + 40f;
        float y = above ? _anchor.Y - size.Y - 24f : _anchor.Y + 24f;
        float portY = above ? size.Y - 26f : 26f;
        _glass.Position = new Vector2(x, Mathf.Clamp(y, 14f, Mathf.Max(14f, view.Y - size.Y - 14f)));
        _end = _glass.Position + new Vector2(_left ? size.X : 0, portY);
        _joint = _end - new Vector2(sign * 32f, 0);
        bool moved = !oldAnchor.IsEqualApprox(_anchor) || !oldEnd.IsEqualApprox(_end);
        if (previousTime < OpenDuration || dt == 0f || wasLeft != _left || moved) {
            // Expand the shader mask without stretching the text.
            _wire = 1f - Mathf.Pow(1f - Mathf.Clamp(_time / 0.085f, 0f, 1f), 2f);
            _glassMaterial.SetShaderParameter("deploy", _time / OpenDuration);
            _glassMaterial.SetShaderParameter("port_uv", new Vector2(_left ? 1f : 0f, portY / size.Y));
            float heading = Mathf.SmoothStep(0.13f, 0.225f, _time);
            float copy = Mathf.SmoothStep(0.17f, 0.28f, _time);
            _header.Modulate = Colors.White with { A = heading };
            _rule.PivotOffset = new Vector2(_left ? _rule.Size.X : 0, 0);
            _rule.Scale = new Vector2(Mathf.Max(0.001f, heading), 1);
            _rule.Modulate = Colors.White with { A = heading };
            _window.Modulate = Colors.White with { A = copy };
            // Move the type inside its existing clip, leaving overflow pagination intact.
            _record.Position = new Vector2(sign * (1f - copy) * 9f, _record.Position.Y);
            QueueRedraw();
        }
    }

    public override void _Draw() {
        if (!Visible || _wire <= 0f) return;
        Color light = _entry.Accent with { A = 0.87f };
        Vector2 from = _anchor + _anchor.DirectionTo(_joint) * _radius;
        float first = from.DistanceTo(_joint);
        float length = (first + _joint.DistanceTo(_end)) * _wire;
        DrawLine(from, from.MoveToward(_joint, Mathf.Min(length, first)), light, 1.5f, true);
        if (length > first) DrawLine(_joint, _joint.MoveToward(_end, length - first), light, 1.5f, true);
        DrawCircle(from, 3.5f, new Color("19212b"));
        DrawCircle(from, 2.2f, light);
        if (_time >= OpenDuration) return;
        // A single travelling contact, then two opposed brackets snap onto the port.
        Vector2 tip = length < first ? from.MoveToward(_joint, length) : _joint.MoveToward(_end, length - first);
        DrawCircle(tip, 2.8f, new Color(0.87f, 0.95f, 0.98f, 1f - Mathf.SmoothStep(0.085f, 0.16f, _time)));
        float lockIn = Mathf.SmoothStep(0.065f, 0.15f, _time);
        float ink = lockIn * (1f - Mathf.SmoothStep(0.18f, OpenDuration, _time));
        if (ink > 0f) {
            float radius = Mathf.Lerp(10f, 3f, lockIn);
            for (int side = -1; side <= 1; side += 2) {
                Vector2 point = _end + new Vector2(0, radius * side);
                Color edge = new(0.80f, 0.91f, 0.96f, ink);
                DrawLine(point + new Vector2(-4f, 3f * side), point, edge, 1.4f, true);
                DrawLine(point, point + new Vector2(4f, 3f * side), edge, 1.4f, true);
            }
        }
    }
}
