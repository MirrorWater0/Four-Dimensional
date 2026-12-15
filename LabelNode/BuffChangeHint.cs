using System.Linq;
using Godot;

/// <summary>One short-lived status row above a combatant's intent and damage numbers.</summary>
public partial class BuffChangeHint : HBoxContainer {
    private const float RowGap = 5f;
    private const float EdgeFade = 23f;
    private static readonly Font BattleFont = GD.Load<Font>("res://battle/UIScene/BattleUiFont.tres");
    private static readonly GradientTexture1D Band = new() {
        Gradient = new Gradient {
            Offsets = [0f, 0.22f, 0.78f, 1f],
            Colors = [new Color(1, 1, 1, 0), Colors.White, Colors.White, new Color(1, 1, 1, 0)],
        },
    };

    private Buff.BuffName _buff;
    private int? _change;
    private Label _amount;
    private Color _accent;
    private Tween _lifetime;
    private Tween _move;

    // Null denotes expiration. A repeated application reports the delta, never the total on the icon.
    internal static void ShowChange(Character target, Buff.BuffName buff, int? change) {
        if (!target.IsInsideTree() || target.IsQueuedForDeletion())
            return;

        var rows = target.GetChildren().OfType<BuffChangeHint>()
            .Where(row => !row.IsQueuedForDeletion()).ToList();
        var current = rows.Find(row => row._buff == buff);
        if (current == null) {
            current = new BuffChangeHint {
                TopLevel = true, ZAsRelative = false, ZIndex = 31,
                MouseBehaviorRecursive = MouseBehaviorRecursiveEnum.Disabled,
                MouseFilter = MouseFilterEnum.Ignore,
            };
            target.AddChild(current);
            current.Setup(buff);
        } else {
            rows.Remove(current);
            target.MoveChild(current, -1);
        }
        current.Play(change);
        rows.Add(current);

        float bottom = target.GlobalPosition.Y - 278f;
        if (target is EnemyCharacter enemy && enemy.IntentionControl.IsVisibleInTree())
            bottom = Mathf.Min(bottom, enemy.IntentionControl.GlobalPosition.Y - 54f);
        Rect2 bounds = current.GetCanvasTransform().AffineInverse() * current.GetViewportRect();
        // Keep the newest row visible without pushing the stack down across the intent.
        float top = bounds.Position.Y + 12f;
        bottom = Mathf.Max(bottom, top + current.Size.Y);
        for (int i = rows.Count - 1; i >= 0; --i) {
            var row = rows[i];
            float half = row.Size.X / 2f;
            float x = Mathf.Clamp(target.GlobalPosition.X, bounds.Position.X + half + EdgeFade, bounds.End.X - half - EdgeFade);
            bottom -= row.Size.Y;
            if (bottom < top - 0.01f)
                row.QueueFree();
            else
                row.Place(new Vector2(x - half, bottom).Round(), row == current);
            bottom -= RowGap;
        }
    }

    private void Setup(Buff.BuffName buff) {
        _buff = buff;
        AddThemeConstantOverride("separation", 6);
        if (Buff.CreateBuffTooltipIcon(buff) is { } icon) {
            icon.CustomMinimumSize = Vector2.One * Buff.IconBaseSize;
            icon.SizeFlagsVertical = SizeFlags.ShrinkCenter;
            AddChild(icon);
        }
        AddChild(MakeLabel(Buff.GetBuffDisplayName(buff), 27));
        _amount = MakeLabel("", 29);
        AddChild(_amount);
    }

    private static Label MakeLabel(string text, int size) {
        var label = new Label { Text = text, MouseFilter = MouseFilterEnum.Ignore };
        label.AddThemeFontOverride("font", BattleFont);
        label.AddThemeFontSizeOverride("font_size", size);
        label.AddThemeColorOverride("font_color", new Color("f7f5ef"));
        label.AddThemeColorOverride("font_outline_color", new Color("090e1be0"));
        label.AddThemeConstantOverride("outline_size", 3);
        return label;
    }

    private void Play(int? change) {
        if (_lifetime != null) {
            if (_lifetime.GetTotalElapsedTime() < 0.2 && change > 0 && _change > 0)
                change += _change;
            _lifetime.Kill();
        }
        _change = change;
        _accent = change == null ? new Color("bdc7d8")
            : Buff.IsDebuff(_buff) ? new Color("ffab96") : new Color("87ebd0");
        _amount.Text = change?.ToString("+0;-0") ?? I18n.Tr("ui.battle.buff_expired", "消失");
        _amount.AddThemeColorOverride("font_color", _accent);
        _amount.AddThemeFontSizeOverride("font_size", change == null ? 22 : 29);
        ResetSize();
        PivotOffset = Size / 2;
        QueueRedraw();
        Scale = Vector2.One * 0.92f;
        Modulate = new Color(1, 1, 1, _lifetime == null ? 0f : Modulate.A);
        _lifetime = CreateTween();
        _lifetime.TweenProperty(this, "modulate:a", 1f, 0.08);
        _lifetime.Parallel().TweenProperty(this, "scale", Vector2.One, 0.14)
            .SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
        _lifetime.TweenInterval(0.76);
        _lifetime.TweenProperty(this, "modulate:a", 0f, 0.22);
        _lifetime.TweenCallback(Callable.From(QueueFree));
    }

    private void Place(Vector2 position, bool entering) {
        _move?.Kill();
        if (entering)
            GlobalPosition = position + Vector2.Down * 8f;
        else if (Modulate.A == 0f) {
            GlobalPosition = position;
            return;
        }
        _move = CreateTween();
        _move.TweenProperty(this, "global_position", position, 0.14)
            .SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
    }

    public override void _Draw() {
        var rect = new Rect2(-EdgeFade, 0, Size.X + EdgeFade * 2, Size.Y);
        DrawTextureRect(Band, rect, false, new Color("080f20db"));
        DrawTextureRect(Band, new Rect2(rect.Position.X, Size.Y - 1f, rect.Size.X, 1f), false, new Color(_accent, 0.6f));
    }
}
