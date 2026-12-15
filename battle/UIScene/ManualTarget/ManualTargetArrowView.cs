using Godot;

public partial class ManualTargetArrowView : Control {
    [Export] public Color ArrowColor { get; set; } = new(0.64f, 0.89f, 1f);
    [Export] public Color FriendlyColor { get; set; } = new(0.49f, 0.96f, 0.79f);
    [Export] public float CurveLift { get; set; } = 115f;
    [Export] public Vector2 HeadSize { get; set; } = new(39f, 29f);
    [Export] public float HeadDefaultScale { get; set; } = 1f;
    [Export] public float HeadHoverScale { get; set; } = 1.13f;

    private Line2D ThreadLine => field ??= GetNode<Line2D>("Thread");
    private ColorRect HeadTip => field ??= GetNode<ColorRect>("HeadTip");
    private ColorRect TailTip => field ??= GetNode<ColorRect>("TailTip");
    private ShaderMaterial ThreadMaterial => field ??= (ShaderMaterial)ThreadLine.Material;
    private readonly Vector2[] _points = new Vector2[49];
    private Tween _headTipScaleTween;
    private float _headTipScale = 1f;
    private float _length;
    private Vector2 _headDirection = Vector2.Up;

    public Vector2 StartPosition { get; private set; }
    public Vector2 EndPosition { get; private set; }
    public Vector2 StartTangent { get; private set; } = Vector2.Right;
    public Vector2 EndTangent { get; private set; } = Vector2.Right;

    public override void _Ready() {
        MouseFilter = MouseFilterEnum.Ignore;
        ThreadLine.Hide();
        HeadTip.Hide();
        TailTip.Hide();
        SetHeadHighlighted(false);
    }

    public void SetHeadHighlighted(bool highlighted, bool friendly = false) {
        Color tint = highlighted && friendly ? FriendlyColor : ArrowColor;
        ThreadMaterial.SetShaderParameter("fill_color", tint);
        ThreadMaterial.SetShaderParameter("locked", highlighted);
        ((ShaderMaterial)HeadTip.Material).SetShaderParameter("fill_color", tint);
        ((ShaderMaterial)TailTip.Material).SetShaderParameter("fill_color", tint);

        _headTipScaleTween?.Kill();
        _headTipScaleTween = null;
        if (!highlighted || !IsInsideTree()) {
            SetHeadTipScale(highlighted ? HeadHoverScale : HeadDefaultScale);
            return;
        }
        _headTipScaleTween = CreateTween();
        _headTipScaleTween.TweenMethod(Callable.From<float>(SetHeadTipScale), _headTipScale, HeadHoverScale, 0.16f)
            .SetEase(Tween.EaseType.Out).SetTrans(Tween.TransitionType.Cubic);
    }

    public void SetEndpoints(Vector2 startPosition, Vector2 endPosition,
        Vector2 startTangent = default, Vector2 endTangent = default) {
        Vector2 chord = endPosition - startPosition;
        Vector2 direction = chord.Normalized();
        Vector2 start = startTangent.IsZeroApprox() ? direction : startTangent.Normalized();
        Vector2 end = endTangent.IsZeroApprox() ? direction : endTangent.Normalized();
        if (StartPosition.IsEqualApprox(startPosition) && EndPosition.IsEqualApprox(endPosition)
            && StartTangent.IsEqualApprox(start) && EndTangent.IsEqualApprox(end))
            return;

        StartPosition = startPosition;
        EndPosition = endPosition;
        StartTangent = start;
        EndTangent = end;
        float distance = chord.Length();
        if (distance < 3f) {
            // A zero pair clears the picker. At a card's socket keep the cursor visible.
            _length = startPosition == Vector2.Zero && endPosition == Vector2.Zero ? 0f : 1f;
            ThreadLine.Hide();
            TailTip.Hide();
            HeadTip.Visible = _length > 0f;
            SetHeadTipScale(_headTipScale);
            return;
        }

        // Blend back toward the chord when aiming behind the source to avoid a loop.
        float handle = Mathf.Min(distance * 0.37f, 280f);
        Vector2 lift = Vector2.Up * Mathf.Min(CurveLift, distance * 0.21f) * Mathf.Abs(direction.X);
        float departure = Mathf.SmoothStep(-0.55f, 0.55f, start.Dot(direction));
        Vector2 a = startPosition + direction.Lerp(start, departure) * handle + lift * 0.55f;
        Vector2 b = endPosition - direction.Lerp(end, Mathf.Max(0f, end.Dot(direction))) * handle + lift;
        _length = 0f;
        _points[0] = startPosition;
        for (int i = 1; i < _points.Length; i++) {
            float t = (float)i / (_points.Length - 1);
            _points[i] = startPosition.BezierInterpolate(a, b, endPosition, t);
            _length += _points[i - 1].DistanceTo(_points[i]);
        }

        // Stretch UVs follow arc length. The shader moves the crystals even with a stationary pointer.
        ThreadLine.Points = _points;
        ThreadMaterial.SetShaderParameter("path_length", _length);
        TailTip.Position = startPosition - TailTip.Size * 0.5f;
        _headDirection = (_points[^1] - _points[^2]).Normalized();
        SetHeadTipScale(_headTipScale);
    }

    private void SetHeadTipScale(float scale) {
        _headTipScale = scale;
        if (_length <= 0f)
            return;

        Vector2 size = HeadSize * scale * Mathf.Lerp(0.8f, 1.08f, Mathf.SmoothStep(40f, 560f, _length));
        // The right edge is the cursor hotspot, including throughout the lock-on tween.
        HeadTip.Size = size;
        HeadTip.PivotOffset = new Vector2(size.X, size.Y * 0.5f);
        HeadTip.Position = EndPosition - HeadTip.PivotOffset;
        HeadTip.Rotation = _headDirection.Angle();
        HeadTip.Show();

        float reveal = Mathf.SmoothStep(5f, 38f, _length - size.X);
        ThreadLine.Visible = TailTip.Visible = reveal > 0f;
        TailTip.SelfModulate = new Color(Colors.White, reveal);
        ThreadMaterial.SetShaderParameter("head_length", size.X);
        ThreadMaterial.SetShaderParameter("reveal", reveal);
    }
}
