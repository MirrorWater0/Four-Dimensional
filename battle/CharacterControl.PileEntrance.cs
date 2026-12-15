using System.Collections.Generic;
using Godot;

public partial class CharacterControl {
    private const float PileEntranceDuration = 0.46f;
    private const float PileSlotDuration = 0.28f;
    private readonly Dictionary<Control, float> _enteringPileSlots = new();
    private Tween _pileEntranceTween;
    private Label _pileEntranceTitle;
    private Vector2 _pileEntranceSource;
    private Color _pileEntranceColor;
    private float _pileEntranceTime;
    private int _pileEntranceSide;

    private void StartPileEntrance(BattlePileKind kind) {
        var icon = GetPileButtonIcon(GetPileButtonForKind(kind));
        var title = GetPileOverlaySectionRoot(kind)?.GetNodeOrNull<Label>("Title");
        if (icon == null || title == null || !icon.IsVisibleInTree()) return;

        icon.Pulse();
        _pileEntranceSource = _pileOverlayMask.GetGlobalTransformWithCanvas().AffineInverse()
            * (icon.GetGlobalTransformWithCanvas() * (icon.Size * 0.5f));
        _pileEntranceSide = _pileEntranceSource.X < _pileOverlayMask.Size.X * 0.5f ? -1 : 1;
        _pileEntranceColor = icon.Accent;
        _pileEntranceTitle = title;
        _pileEntranceTitle.SelfModulate = new Color(Colors.White, 0f);
        _pileEntranceTitle.Draw += DrawPileTitleWings;
        _pileOverlayMask.Draw += DrawPileEntranceTrail;
        _pileEntranceTime = 0;
        _pileEntranceTween = _pileOverlayRoot.CreateTween();
        _pileEntranceTween.TweenMethod(Callable.From<float>(AdvancePileEntrance), 0f, PileEntranceDuration, PileEntranceDuration);
        _pileEntranceTween.TweenCallback(Callable.From(FinishPileEntrance));
    }

    // One clock for the whole opening, regardless of how many frames the grid takes to build.
    // Animate the holder, leaving the card's own hover transform and the grid's positions alone.
    private void RegisterPileEntranceSlot(Control holder, BattlePileKind kind, int index, int count) {
        if (_pileEntranceTween == null || index >= PileOverlayGridColumns * 3) return;
        int column = index % PileOverlayGridColumns;
        int row = index / PileOverlayGridColumns;
        int last = Mathf.Min(PileOverlayGridColumns, count - row * PileOverlayGridColumns) - 1;
        int order = kind == BattlePileKind.Draw ? column : last - column;
        float delay = 0.035f + 0.024f * order + 0.024f * row;
        if (_pileEntranceTime >= delay + PileSlotDuration) return;
        _enteringPileSlots[holder] = delay;
        holder.PivotOffset = PileCardHolderSize * 0.5f + new Vector2(390 * _pileEntranceSide, 490);
        ApplyPileEntranceSlot(holder, delay);
    }

    private void ApplyPileEntranceSlot(Control holder, float delay) {
        float t = Mathf.Clamp((_pileEntranceTime - delay) / PileSlotDuration, 0f, 1f);
        float rest = (1 - t) * (1 - t) * (1 - t);
        holder.Modulate = new Color(Colors.White, Mathf.SmoothStep(0, 0.58f, t));
        holder.Scale = Vector2.One * (1 - 0.24f * rest);
        holder.Rotation = 0.065f * _pileEntranceSide * rest;
    }

    private void AdvancePileEntrance(float elapsed) {
        _pileEntranceTime = elapsed;
        _pileEntranceTitle.SelfModulate = new Color(Colors.White, Mathf.SmoothStep(0, 0.16f, elapsed));
        _pileOverlayMask.QueueRedraw();
        _pileEntranceTitle.QueueRedraw();
        foreach (var (holder, delay) in _enteringPileSlots)
            ApplyPileEntranceSlot(holder, delay);
    }

    private static void ResetPileEntranceSlot(Control holder) {
        holder.Modulate = Colors.White;
        holder.Scale = Vector2.One;
        holder.Rotation = 0f;
        holder.PivotOffset = Vector2.Zero;
    }

    private void FinishPileEntranceSlot(Control holder) {
        if (_enteringPileSlots.Remove(holder)) ResetPileEntranceSlot(holder);
    }

    private void FinishPileEntrance() {
        foreach (Control holder in _enteringPileSlots.Keys)
            ResetPileEntranceSlot(holder);
        _enteringPileSlots.Clear();
        _pileEntranceTween = null;
        _pileEntranceTitle.SelfModulate = Colors.White;
        _pileOverlayMask.Draw -= DrawPileEntranceTrail;
        _pileOverlayMask.QueueRedraw();
    }

    private void ClearPileEntrance() {
        if (_pileEntranceTween != null) {
            _pileEntranceTween.Kill();
            FinishPileEntrance();
        }
        if (_pileEntranceTitle == null) return;
        _pileEntranceTitle.Draw -= DrawPileTitleWings;
        _pileEntranceTitle.QueueRedraw();
        _pileEntranceTitle = null;
    }

    private float PileTitleGap() {
        Font font = _pileEntranceTitle.GetThemeFont("font");
        int size = _pileEntranceTitle.GetThemeFontSize("font_size");
        return 20 + font.GetStringSize(_pileEntranceTitle.Text, fontSize: size).X * 0.5f;
    }

    private void DrawPileTitleWings() {
        float t = Mathf.SmoothStep(0.045f, 0.36f, _pileEntranceTime);
        float gap = PileTitleGap();
        var center = _pileEntranceTitle.Size * 0.5f;
        for (int side = -1; side <= 1; side += 2) {
            var direction = Vector2.Right * side;
            var start = center + direction * gap;
            var end = start + direction * (8 + 102 * t);
            _pileEntranceTitle.DrawLine(start, end, new Color(_pileEntranceColor, t * 0.58f), 1f, true);
            _pileEntranceTitle.DrawLine(start, start + direction * 12, new Color(_pileEntranceColor, t), 2f, true);
            _pileEntranceTitle.DrawCircle(end + direction * 6, 2.2f, new Color(_pileEntranceColor, t), true, -1, true);
        }
    }

    private void DrawPileEntranceTrail() {
        if (!_pileEntranceTitle.IsVisibleInTree()) return;
        float head = Mathf.SmoothStep(0, 0.32f, _pileEntranceTime);
        float fade = 1 - Mathf.SmoothStep(0.24f, 0.43f, _pileEntranceTime);
        if (fade <= 0) return;
        Vector2 target = _pileOverlayMask.GetGlobalTransformWithCanvas().AffineInverse()
            * (_pileEntranceTitle.GetGlobalTransformWithCanvas() * (_pileEntranceTitle.Size * 0.5f));
        target.X += _pileEntranceSide * (PileTitleGap() + 115);
        Vector2 source = _pileEntranceSource;
        Vector2 bend = new(source.X, target.Y);
        // Leave the lower HUD diagonally to clear the energy dial and end-turn control.
        Vector2 launch = new(Mathf.Lerp(source.X, target.X, 0.38f), Mathf.Lerp(source.Y, target.Y, 0.42f));
        Vector2 Point(float t) => source.BezierInterpolate(launch, bend.Lerp(target, 0.12f), target, t);
        var tip = Point(head);
        var previous = tip;
        for (int i = 1; i <= 28; i++) {
            float t = Mathf.Max(0, head - i * 0.016f);
            Vector2 next = Point(t);
            float strength = 1f - i / 29f;
            _pileOverlayMask.DrawLine(previous, next, new Color(_pileEntranceColor, fade * strength), 1 + strength, true);
            if (t == 0) break;
            previous = next;
        }
        _pileOverlayMask.DrawCircle(tip, 6, new Color(_pileEntranceColor, 0.24f * fade), true, -1, true);
        _pileOverlayMask.DrawCircle(tip, 2.6f, new Color(Colors.White, fade), true, -1, true);
    }
}
