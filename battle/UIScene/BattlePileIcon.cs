using Godot;

// Draw in a fixed local space. Neither the hit area nor the card flight target moves.
public partial class BattlePileIcon : TextureRect {
    public enum PileSymbol { Draw, Discard, Exhaust }
    [Export] public PileSymbol Symbol { get; set; }

    public Color Accent => Symbol switch {
        PileSymbol.Draw => new Color("83ebed"),
        PileSymbol.Discard => new Color("a0c8ff"),
        _ => new Color("d6baff"),
    };

    private Button _button;
    private float _hover;
    private float _press;
    private float _phase;
    private float _pulse = 1f;
    private bool _down;
    private Color _restInk;
    private Color _hoverInk;

    public override void _Ready() {
        _button = GetParent<Button>();
        _button.MouseEntered += Wake;
        _button.FocusEntered += Wake;
        _button.ButtonDown += () => { _down = true; Wake(); };
        _button.ButtonUp += () => _down = false;
        VisibilityChanged += RefreshState;
        RefreshState();
    }

    private void Wake() => SetProcess(true);

    public void RefreshState() {
        if (_button == null) return;
        _restInk = _button.GetThemeColor(_button.Disabled ? "pile_icon_disabled" : "pile_icon_enabled");
        _hoverInk = _button.GetThemeColor("pile_icon_hover");
        if (_button.Disabled || !IsVisibleInTree()) _down = false;
        Wake();
    }

    public void Pulse() {
        if (_pulse < 0.4f || !IsVisibleInTree()) return;
        _pulse = 0f;
        Wake();
    }

    public override void _Process(double delta) {
        bool active = IsVisibleInTree() && !_button.Disabled && (_button.IsHovered() || _button.HasFocus());
        float dt = (float)delta;
        _hover = Mathf.MoveToward(_hover, active ? 1f : 0f, dt * 5.6f);
        _press = Mathf.MoveToward(_press, _down ? 1f : 0f, dt * 14f);
        _pulse = Mathf.Min(1f, _pulse + dt / 0.42f);
        if (active) _phase = (_phase + dt * 3.8f) % Mathf.Tau;
        else if (_hover == 0) _phase = 0;
        Modulate = _restInk.Lerp(_hoverInk, Mathf.Max(_hover, Mathf.Sin(Mathf.Pi * _pulse)));
        QueueRedraw();
        if (_hover == 0 && _press == 0 && _pulse >= 1f) SetProcess(false);
    }

    public override void _Draw() {
        float hover = Mathf.SmoothStep(0, 1, _hover);
        float flash = Mathf.Sin(Mathf.Pi * _pulse);
        float amount = Mathf.Max(hover, flash);
        float scale = 1f + 0.08f * hover - 0.13f * _press + 0.12f * flash;
        Vector2 center = Size * 0.5f;
        Vector2 unit = Size / 44f;
        Color ink = new Color("e3ebf2").Lerp(Colors.White, amount);
        Color color = ink.Lerp(Accent, amount);
        DrawSetTransform(center, 0, unit);

        if (amount > 0) {
            float angle = _phase * 0.5f + hover * 0.8f;
            float radius = 20 + 4 * amount - 3 * _press;
            for (int i = 0; i < 2; i++) {
                float start = angle + i * Mathf.Pi;
                DrawArc(Vector2.Zero, radius, start - 1.55f * amount, start, 32,
                    new Color(Accent, 0.64f * amount), 1, true);
                DrawCircle(Vector2.FromAngle(start) * radius, 1.65f, new Color(Accent, amount), true, -1, true);
            }
            if (_pulse < 1f)
                DrawCircle(Vector2.Zero, 15 + 21 * _pulse, new Color(Accent, 0.85f * (1 - _pulse)), false, 1.4f, true);
        }

        DrawSetTransform(center, 0, unit * scale);
        DrawPolyline([new(-17, 3), new(0, 13), new(17, 3)], ink, 1.7f, true);
        switch (Symbol) {
            case PileSymbol.Draw:
                float lift = amount * (4 + 1.5f * Mathf.Sin(_phase));
                if (lift > 0)
                    DrawPolyline([new(-16, -2), new(0, 7), new(16, -2)], new Color(Accent, 0.6f * amount), 1, true);
                DrawSetTransform(center + Vector2.Up * lift * unit, 0, unit * scale);
                DrawPolyline([new(-17, -3), new(0, -13), new(17, -3), new(0, 7), new(-17, -3)], color, 1.8f, true);
                DrawCircle(new(0, -3), 2 + amount * 0.7f, ink, true, -1, true);
                break;
            case PileSymbol.Discard:
                float angle = Mathf.LerpAngle(0, -_phase - 0.7f, amount);
                DrawSetTransform(center + Vector2.Up * (4 + 1.5f * amount) * unit * scale, angle, unit * scale);
                DrawArc(Vector2.Zero, 10, -2.85f, 1.45f, 48, color, 1.8f, true);
                DrawPolyline([new(-13, -9), new(-10, -2), new(-3, -5)], ink, 1.8f, true);
                break;
            case PileSymbol.Exhaust:
                DrawPolyline([new(-17, -3), new(0, 7), new(10, 1)], ink, 1.6f, true);
                DrawCircle(new(14, -1), 1.5f, color, true, -1, true);
                Vector2 origin = new(-1.5f, -8.5f);
                for (int i = 0; i < 4; i++) {
                    Vector2 axis = Vector2.FromAngle(Mathf.Pi * (0.25f + i * 0.5f) + amount * 0.20f);
                    float gap = amount * (2.4f + Mathf.Sin(_phase));
                    DrawLine(origin + axis * gap, origin + axis * (7.8f + gap), color, 1.9f, true);
                    if (amount > 0)
                        DrawCircle(origin + axis * (10 + gap * 1.9f), 1.25f, new Color(ink, amount), true, -1, true);
                }
                break;
        }
    }
}
