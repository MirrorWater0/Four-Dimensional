using Godot;

// Battle-only presentation. Existing controls retain their input and gameplay wiring.
public partial class BattleHudChrome : Control {
    private Battle _battle;
    private Button _endTurn;
    private ShaderMaterial _endTurnGlass;
    private ShaderMaterial _energyDial;
    private float _glassHover;
    private float _glassPress;
    private int _lastPlayerEnergy = -1;
    private float _energyPulse; // Positive for gains, negative for spending.
    private float _energyActivity = 1f;
    private Label _round;
    private Label _phase;
    private int _lastPhase = -1;

    public override void _Ready() {
        _battle = GetParent()?.GetParent() as Battle;
        var layer = GetParent();
        _energyDial = layer.GetNode<ColorRect>("EnergyBG").Material as ShaderMaterial;
        _endTurn = layer.GetNode<Button>("BattleActionButtons/EndTurnButton");
        _endTurnGlass = _endTurn.GetNode<ColorRect>("CrystalSurface").Material as ShaderMaterial;
        _endTurn.GetNode<Panel>("EndTurnKeyHint").Visible = !MobilePlatform.IsMobile;
        _endTurn.GetNode<Label>("EndTurnKeyHint/Label").Text = "E";
        _round = _battle.GetNode<Label>("UI/RoundLabel");
        _round.Draw += DrawRoundWings;
        _phase = _round.GetNode<Label>("Phase");
    }

    private void DrawRoundWings() {
        var center = _round.Size / 2;
        var ice = new Color("bde4f1");
        for (int side = -1; side <= 1; side += 2) {
            Vector2 step = new(side, 0);
            Vector2 point = center + step * 89;
            _round.DrawLine(point + step * 8, point + step * 94, new Color(ice, 0.38f), 1, true);
            _round.DrawCircle(point, 2.4f, ice, true, -1, true);
        }
    }

    public override void _Process(double delta) {
        if (GodotObject.IsInstanceValid(_energyDial) && GodotObject.IsInstanceValid(_battle)) {
            int energy = _battle.PlayerEnergy;
            int phase = _battle.IsResolvingEnemyTeamActionPhase ? 2 : _battle.IsResolvingPlayerTeamActionPhase ? 1 : 0;
            if (_lastPhase != phase) {
                _lastPhase = phase;
                _phase.Visible = phase != 0;
                _phase.Text = phase == 1 ? I18n.Tr("ui.battle.player_phase", "我方行动")
                    : I18n.Tr("ui.battle.enemy_phase", "敌方行动");
                _phase.SelfModulate = phase == 1 ? new Color("c2d5e4") : new Color("edc1bc");
            }
            if (energy != _lastPlayerEnergy) {
                _energyDial.SetShaderParameter("energy", (float)energy);
                if (_lastPlayerEnergy >= 0) {
                    _energyPulse = energy > _lastPlayerEnergy ? 1f : -1f;
                    _energyDial.SetShaderParameter("previous_energy", (float)_lastPlayerEnergy);
                }
                _lastPlayerEnergy = energy;
            }
            if (_energyPulse != 0f) {
                _energyPulse = Mathf.MoveToward(_energyPulse, 0f, (float)delta / 0.52f);
                _energyDial.SetShaderParameter("change_pulse", _energyPulse);
            }
            float activity = energy > 0 ? 1f : 0f;
            if (_energyActivity != activity) {
                _energyActivity = Mathf.MoveToward(_energyActivity, activity, (float)delta * 2.5f);
                _energyDial.SetShaderParameter("energy_activity", _energyActivity);
            }
        }
        if (GodotObject.IsInstanceValid(_endTurn) && _endTurnGlass != null) {
            float blend = 1f - Mathf.Exp(-12f * (float)delta);
            _glassHover = Mathf.Lerp(_glassHover, _endTurn.IsHovered() && !_endTurn.Disabled ? 1f : 0f, blend);
            _glassPress = Mathf.Lerp(_glassPress, _endTurn.ButtonPressed ? 1f : 0f, blend);
            _endTurnGlass.SetShaderParameter("panel_size", _endTurn.Size);
            _endTurnGlass.SetShaderParameter("hover_amount", _glassHover);
            _endTurnGlass.SetShaderParameter("press_amount", _glassPress);
            _endTurnGlass.SetShaderParameter("disabled_amount", _endTurn.Disabled ? 1f : 0f);
        }
    }

}
