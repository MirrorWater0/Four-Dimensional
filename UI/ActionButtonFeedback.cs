using Godot;

// A child scene defines the underline in the editor without
// replacing the parent button's script or gameplay signals.
public partial class ActionButtonFeedback : Control {
    private const float RevealDuration = 0.16f;
    private const float RetractDuration = 0.12f;
    private Button _button;
    private ColorRect _underline;
    private bool _pressed;
    private float _hoverAmount;
    private float _pressAmount;

    public override void _Ready() {
        _button = GetParent() as Button;
        _underline = GetNode<ColorRect>("Underline");
        if (_button == null) {
            SetProcess(false);
            return;
        }
        _button.MouseExited += OnMouseExited;
        _button.ButtonDown += OnButtonDown;
        _button.ButtonUp += OnButtonUp;
        UpdateFeedback(0f);
    }

    public override void _Process(double delta) => UpdateFeedback((float)delta);

    private void UpdateFeedback(float delta) {
        bool enabled = !_button.Disabled && _button.IsVisibleInTree();
        if (!enabled) {
            _pressed = false;
        }
        bool activeInput = enabled && (_button.IsHovered() || _button.HasFocus() || _pressed);
        if (!activeInput && _hoverAmount == 0f && _pressAmount == 0f && _underline.Visible == false)
            return;

        _hoverAmount = enabled ? Mathf.MoveToward(_hoverAmount, activeInput ? 1f : 0f,
            delta / (activeInput ? RevealDuration : RetractDuration)) : 0f;
        _pressAmount = enabled ? Mathf.MoveToward(_pressAmount, _pressed ? 1f : 0f,
            delta / (_pressed ? 0.06f : 0.10f)) : 0f;
        float reveal = 1f - (1f - _hoverAmount) * (1f - _hoverAmount);
        _underline.Visible = reveal > 0f;
        Color active = _button.GetThemeColor("font_hover_color");
        _underline.Scale = new Vector2(reveal, 1f);
        _underline.OffsetTop = -2f - _pressAmount;
        _underline.Color = active with { A = reveal * (0.78f + 0.22f * _pressAmount) };
    }

    public override void _ExitTree() {
        if (!GodotObject.IsInstanceValid(_button))
            return;
        _button.MouseExited -= OnMouseExited;
        _button.ButtonDown -= OnButtonDown;
        _button.ButtonUp -= OnButtonUp;
    }

    private void OnMouseExited() => _pressed = false;
    private void OnButtonDown() => _pressed = true;
    private void OnButtonUp() => _pressed = false;

    // Event card selection creates its action buttons dynamically.
    public static void ApplyTo(Button button) {
        button.Theme = GD.Load<Theme>("res://UI/ActionButtonTheme.tres");
        button.ThemeTypeVariation = "";
        foreach (string state in new[] { "normal", "hover", "pressed", "hover_pressed", "disabled", "focus" })
            button.RemoveThemeStyleboxOverride(state);
        button.Alignment = HorizontalAlignment.Left;
        button.ClipText = true;
        button.MouseDefaultCursorShape = CursorShape.PointingHand;
        if (!button.HasNode("ActionFeedback"))
            button.AddChild(GD.Load<PackedScene>("res://UI/ActionButtonFeedback.tscn").Instantiate());
    }
}
