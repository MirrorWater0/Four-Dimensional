using Godot;
using System;

// Local coordinates of the health line. Never modify the actual HP or delayed damage bars.
public partial class IncomingDamageReadout : Control {
    private static readonly Color Warning = new("ffc39c");
    private static readonly Color Danger = new("ff575f");
    private static readonly Color Guard = new("91dfff");
    private const float RowY = -45f;
    private const float RowSpacing = 31f;
    private const float ShieldWidth = 26f;
    private Font _font;
    private Control _tooltipArea;
    private int _incoming;
    private int _blockGained;
    private int _loss;
    private bool _lethal;
    private float _remainingX;
    private float _currentX;
    private string _text;
    private Vector2 _baseline;
    private float _leaderY;
    private string _secondLine;
    private Vector2 _secondBaseline;
    private int _fontSize;
    private float _phase;

    public override void _Ready() {
        MouseFilter = MouseFilterEnum.Ignore;
        ZIndex = 1;
        VisibilityChanged += () => SetProcess(IsVisibleInTree() && _loss > 0);
    }

    public void UpdateForecast(Character target, int incoming, int loss, int blockGained) {
        Vector2 size = target.LifeBar.Size;
        float unit = size.X / Math.Max(1, target.BattleMaxLife);
        float currentX = target.Life * unit;
        float remainingX = (target.Life - loss) * unit;
        if (Visible && _font != null && Size == size && _incoming == incoming && _loss == loss
            && _blockGained == blockGained && _currentX == currentX && _remainingX == remainingX) return;

        Size = size;
        _font ??= target.LifeLabel.GetThemeFont("font");
        _incoming = incoming;
        _blockGained = blockGained;
        _loss = loss;
        _lethal = _loss > 0 && _loss == target.Life;
        _remainingX = remainingX;
        _currentX = currentX;
        LayoutForecast(target.GetBlockPreviewRight(blockGained));
        Show();
        SetProcess(IsVisibleInTree() && _loss > 0);
        QueueRedraw();
    }

    internal void SetDamageTooltip(Battle.TurnEndAttackPreview outcome, int reflected, int blocked) {
        if (_tooltipArea == null) {
            _tooltipArea = new Control { MouseFilter = MouseFilterEnum.Pass };
            AddChild(_tooltipArea);
        }
        float left = _baseline.X - (_loss == 0 ? ShieldWidth : 0);
        if (_secondLine != null) left = Mathf.Min(left, _secondBaseline.X);
        _tooltipArea.Position = new Vector2(left, _leaderY - 14);
        _tooltipArea.Size = new Vector2(Size.X - 28 - left, 28 + (_secondLine == null ? 0 : RowSpacing));
        _tooltipArea.TooltipText = $"本轮结束前预计造成 {_incoming} 点伤害，失去 {_loss} 点生命{outcome?.Qualifier}"
            + (reflected > 0 ? $"\n其中镜面反射约造成 {reflected} 点伤害" : "")
            + (blocked > 0 ? $"\n格挡吸收 {blocked} 点伤害" : "")
            + (outcome?.CancelsIntention == true ? "\n预计本次意图不会执行" : "");
    }

    private void LayoutForecast(float blockRight) {
        string lossText = _loss == 0 ? "(0)" : $"(−{_loss})";
        _text = $"{_incoming} {lossText}";
        _secondLine = null;
        float textEnd = Size.X - 28;
        float fullWidth = textEnd - 4 - (_loss == 0 ? ShieldWidth : 0);
        _leaderY = RowY;
        float available = blockRight > 0 ? fullWidth - blockRight - 8 : fullWidth;
        float width = FitText(available, blockRight > 0 ? 21 : 16);
        if (blockRight > 0 && width > available) {
            _leaderY -= RowSpacing;
            width = FitText(fullWidth, 16);
        }
        // Even the full row may be too short for two very long values. Keep both exact.
        if (width > fullWidth) {
            _text = _incoming.ToString();
            _secondLine = lossText;
            _secondBaseline = new Vector2(textEnd - _font.GetStringSize(lossText, fontSize: _fontSize).X,
                _leaderY + _fontSize * 0.32f);
            _leaderY -= RowSpacing;
            width = _font.GetStringSize(_text, fontSize: _fontSize).X;
        }
        _baseline = new Vector2(textEnd - width, _leaderY + _fontSize * 0.32f);
    }

    private float FitText(float available, int minSize) {
        _fontSize = 25;
        float width = _font.GetStringSize(_text, fontSize: _fontSize).X;
        while (width > available && _fontSize > minSize)
            width = _font.GetStringSize(_text, fontSize: --_fontSize).X;
        return width;
    }

    public override void _Process(double delta) {
        _phase = (_phase + (float)delta * 0.8f) % 1f;
        QueueRedraw();
    }

    public override void _Draw() {
        Color color = _loss == 0 ? Guard : _lethal ? Danger : Warning;
        if (_lethal) color.A = 0.83f + 0.17f * Mathf.Cos(_phase * Mathf.Tau);
        if (_loss > 0) {
            DrawRect(new Rect2(_remainingX, 0, _currentX - _remainingX, Size.Y), new Color("411c28c0"));
            for (float x = _remainingX - 7 * _phase; x < _currentX; x += 7) {
                float a = Mathf.Max(_remainingX, x);
                float b = Mathf.Min(_currentX, x + Size.Y);
                if (b > a) DrawLine(new(a, Size.Y - (a - x)), new(b, Size.Y - (b - x)), color, 1.65f, true);
            }
        }
        float right = Size.X + 6;
        Vector2 anchor = new(_remainingX, 0);
        DrawPolyline([anchor, new(_remainingX, -4), new(right, -4), new(right, _leaderY + 14),
            new(right - 14, _leaderY), new(right - 29, _leaderY)], new Color(color, color.A * 0.85f), 1.1f, true);
        DrawCircle(anchor, 2.5f, color, true, -1, true);
        if (_loss == 0) {
            Vector2 c = new(_baseline.X - 15, _leaderY);
            DrawPolyline([c + new Vector2(0, -10), c + new Vector2(9, -7), c + new Vector2(8, 3),
                c + new Vector2(0, 11), c + new Vector2(-8, 3), c + new Vector2(-9, -7), c + new Vector2(0, -10)], color, 2, true);
        }
        DrawValue(_baseline, _text, color);
        if (_secondLine != null) DrawValue(_secondBaseline, _secondLine, color);
    }

    private void DrawValue(Vector2 baseline, string text, Color color) {
        DrawStringOutline(_font, baseline, text, fontSize: _fontSize, size: 4, modulate: new Color("0c1018eb"));
        DrawString(_font, baseline, text, fontSize: _fontSize, modulate: color);
    }
}
