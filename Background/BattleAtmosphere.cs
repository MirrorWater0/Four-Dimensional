using Godot;

// Grades the 3D stage composite without touching the foreground battle HUD.
public partial class BattleAtmosphere : TextureRect {
    [Export] public Color NormalTint { get; set; } = new(0.62f, 0.63f, 0.66f);
    [Export] public Color EliteTint { get; set; } = new(0.67f, 0.64f, 0.62f);
    [Export] public Color BossTint { get; set; } = new(0.72f, 0.65f, 0.61f);
    [Export] public Color EnemyPhaseTint { get; set; } = new(0.67f, 0.60f, 0.59f);

    private Battle _battle;
    private SubViewport _view;
    private ShaderMaterial _grade;
    private CanvasLayer _tipLayer;
    private float _time;
    private float _focus;
    private float _impact;
    private float _impactCooldown;
    private float _pollTime;
    private bool _inspecting;
    private bool _focused = true;

    public float FocusAmount => _focus;
    public float ImpactAmount => _impact;

    public override void _Ready() {
        _battle = GetParent()?.GetParent() as Battle;
        _view = GetNode<SubViewport>("../SanctumViewport");
        _grade = Material as ShaderMaterial; // Resource-local to this instance in Battle.tscn.
        if (_battle == null || _battle.WarmupMode) {
            _view.RenderTargetUpdateMode = SubViewport.UpdateMode.Disabled;
            SetProcess(false);
            return;
        }

        _focused = GetWindow()?.HasFocus() ?? true;
        UpdatePresentation();
    }

    public void SetMaxSaturation(float value) {
        if (Material is ShaderMaterial grade)
            grade.SetShaderParameter("max_saturation", value);
    }

    public override void _Notification(int what) {
        if (what == MainLoop.NotificationApplicationFocusIn || what == MainLoop.NotificationApplicationFocusOut)
            _focused = what == MainLoop.NotificationApplicationFocusIn;
    }

    public override void _Process(double delta) {
        if (!_focused || _grade == null)
            return;
        float dt = Mathf.Min((float)delta, 0.1f);
        _pollTime -= dt;
        if (_pollTime <= 0f) {
            _pollTime = 0.1f;
            UpdatePresentation();
        }
        _focus = Mathf.Lerp(_focus, _inspecting ? 1f : 0f, 1f - Mathf.Exp(-dt * 5f));
        _time += dt * Mathf.Lerp(0.48f, 0.10f, _focus);
        _impact = Mathf.MoveToward(_impact, 0f, dt * 0.85f);
        _impactCooldown = Mathf.Max(0f, _impactCooldown - dt);
        _grade.SetShaderParameter("atmosphere_time", _time);
        _grade.SetShaderParameter("focus_amount", _focus);
        _grade.SetShaderParameter("impact_amount", _impact);
    }

    public void Pulse(float strength) {
        if (_battle?.WarmupMode != false || _impactCooldown > 0f || !_focused)
            return;
        float intensity = Mathf.Clamp(UserSettings.GetBattleShakeMultiplier(), 0f, 1f);
        _impact = Mathf.Max(_impact, Mathf.Clamp(strength, 0f, 0.8f) * intensity);
        _impactCooldown = 0.8f;
    }

    private void UpdatePresentation() {
        _inspecting = _battle.CharacterControl.IsInspectingBattlePresentation || _battle.IsBattleRecordOpen;
        if (!GodotObject.IsInstanceValid(_tipLayer))
            _tipLayer = GetTree().Root.GetNodeOrNull<CanvasLayer>(Tip.TipLayerName);
        if (!_inspecting && GodotObject.IsInstanceValid(_tipLayer)) {
            foreach (Node child in _tipLayer.GetChildren()) {
                if (child is Tip tip && tip.IsVisibleInTree() && tip.Modulate.A > 0.05f) {
                    _inspecting = true;
                    break;
                }
            }
        }
        Color tint = _battle.CurrentLevelNode?.Type switch {
            LevelNode.LevelType.Elite => EliteTint,
            LevelNode.LevelType.Boss => BossTint,
            _ => NormalTint,
        };
        if (_battle.CharacterControl?.EndTurnButton is { } endTurn && endTurn.Disabled)
            tint = tint.Lerp(EnemyPhaseTint, 0.4f);
        _grade?.SetShaderParameter("atmosphere_tint", tint);
    }
}
