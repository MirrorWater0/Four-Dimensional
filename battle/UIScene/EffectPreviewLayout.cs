using Godot;

public partial class EffectPreviewLayout : VBoxContainer {
    [Export] public Vector2 TargetOffset { get; set; } = new(92f, -135f);
    [Export] public Vector2 LeaderOrigin { get; set; } = new(22f, -76f);
    [Export(PropertyHint.Range, "0.5,1,0.01")] public float CalloutScale { get; set; } = 0.72f;
    [Export] public float ViewportMargin { get; set; } = 12f;

    private Vector2 _origin;
    private Vector2 _elbow;
    private Vector2 _end;
    private Color _accent;
    private float _reveal;
    private Tween _revealTween;

    internal void PlaceCallout(Vector2 target, Color accent, bool animate) {
        // Keep line and rows in one local space so a pooled panel hides them together.
        Rect2 bounds = GetViewportRect().Grow(-ViewportMargin);
        float scale = Mathf.Min(CalloutScale, Mathf.Min(bounds.Size.X / Size.X, bounds.Size.Y / Size.Y));
        PivotOffset = Vector2.Zero;
        Scale = Vector2.One * scale;
        Vector2 extent = Size * scale;
        bool left = target.X - TargetOffset.X - extent.X >= bounds.Position.X
            || target.X > bounds.GetCenter().X;
        float side = left ? -1f : 1f;
        Vector2 desired = target + new Vector2(side * TargetOffset.X - (left ? extent.X : 0),
            TargetOffset.Y - extent.Y - 3f);
        Position = desired.Clamp(bounds.Position, bounds.End - extent);
        _origin = (target + new Vector2(side * LeaderOrigin.X, LeaderOrigin.Y) - Position) / scale;
        _elbow = new Vector2(left ? Size.X : 0, Size.Y + 3f / scale);
        _end = new Vector2(left ? 0 : Size.X, _elbow.Y);
        _accent = accent;

        if (animate) {
            _revealTween?.Kill();
            Reveal(0f);
            _revealTween = CreateTween();
            _revealTween.TweenMethod(Callable.From<float>(Reveal), 0f, 1f, 0.15f)
                .SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
        }
        QueueRedraw();
    }

    private void Reveal(float progress) {
        _reveal = progress;
        Modulate = new Color(1, 1, 1, Mathf.SmoothStep(0f, 0.75f, progress));
        QueueRedraw();
    }

    public override void _Draw() {
        if (_reveal <= 0f) return;
        var joint = _origin.Lerp(_elbow, Mathf.Min(1f, _reveal / 0.42f));
        var tip = _elbow.Lerp(_end, Mathf.Max(0f, (_reveal - 0.42f) / 0.58f));
        Vector2[] path = _reveal <= 0.42f ? [_origin, joint] : [_origin, joint, tip];
        var shadow = new Color("07101bc0");
        DrawPolyline(path, shadow, 4.6f, true);
        DrawPolyline(path, _accent, 2.1f, true);
        DrawCircle(_origin, 6f, shadow, true, -1, true);
        DrawCircle(_origin, 3.7f, _accent, true, -1, true);
    }
}
