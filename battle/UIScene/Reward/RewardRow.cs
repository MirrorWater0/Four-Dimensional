using Godot;

public partial class RewardRow : CardSlot {
    private Control Wash => field ??= GetNode<Control>("Wash");
    private Label Title => field ??= GetNode<Label>("Panel/Title");
    private string _detail;
    private Line2D Arrow => field ??= GetNode<Line2D>("Panel/Arrow");
    private Tween _hover;
    private Tween _arrival;
    private Tip _tip;
    private bool _showingTip;

    public override void _Ready() {
        base._Ready();
        var panel = GetNode<Panel>("Panel");
        panel.MouseEntered += () => Hover(true);
        panel.MouseExited += () => Hover(false);
        VisibilityChanged += () => { if (!IsVisibleInTree()) Hover(false); };
    }

    public void Bind(string title, string detail, string action, Tip tip, bool rare = false) {
        Title.Text = title;
        if (rare) Title.AddThemeColorOverride("font_color", new Color("ffda94"));
        _detail = detail;
        GetNode<Label>("Panel/Action").Text = action;
        _tip = tip;
        AccessibilityName = $"{title}   {action}";
        if (!string.IsNullOrWhiteSpace(detail)) AccessibilityDescription = detail;
    }

    public void Enter(float delay) {
        _arrival?.Kill();
        _arrival = CreateTween().SetParallel().SetTrans(Tween.TransitionType.Quart).SetEase(Tween.EaseType.Out);
        Modulate = Colors.White with { A = 0f };
        _arrival.TweenProperty(this, "modulate:a", 1f, .21f).SetDelay(delay);
        _arrival.TweenProperty(this, "position:x", 0f, .28f).From(22f).SetDelay(delay);
    }

    public void NumberGroup(int number) {
        Title.Text += $"   {number:00}";
        AccessibilityName = $"{Title.Text}   {GetNode<Label>("Panel/Action").Text}";
    }

    private void Hover(bool active) {
        if (active && !string.IsNullOrWhiteSpace(_detail) && IsInstanceValid(_tip)) {
            _tip.SetText($"[b]{Title.Text}[/b]\n{_detail}");
            _showingTip = true;
        } else if (!active && _showingTip) {
            if (IsInstanceValid(_tip)) _tip.HideTooltip();
            _showingTip = false;
        }
        _hover?.Kill();
        if (!IsVisibleInTree()) {
            Wash.Modulate = Colors.White with { A = 0f };
            Arrow.Position = new Vector2(755, Arrow.Position.Y);
            return;
        }
        _hover = CreateTween().SetParallel().SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
        _hover.TweenProperty(Wash, "modulate:a", active ? 1f : 0f, .15f);
        _hover.TweenProperty(Arrow, "position:x", active ? 764f : 755f, .17f);
    }
}
