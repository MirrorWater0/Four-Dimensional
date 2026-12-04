using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

/// <summary>Left-to-right action readout. Only consecutive effects with the same glyph fold together.</summary>
public partial class EnemyIntentQueue : HBoxContainer {
    private enum Mark { Attack, Block, Empower, Debuff, InsertCard }
    private readonly record struct Chip(Mark Kind, string Damage);
    private static readonly Dictionary<Mark, Texture2D> Textures = new();
    private Chip[] _chips = [];

    private static Mark? Classify(Character owner, Skill.PreviewEffectEntry e) {
        bool friendly = e.Target.IsPlayer == owner.IsPlayer;
        return e.Kind switch {
            Skill.PreviewEffectKind.Damage when !friendly => Mark.Attack,
            Skill.PreviewEffectKind.Block when friendly && e.Value > 0 => Mark.Block,
            Skill.PreviewEffectKind.Heal when friendly => Mark.Empower,
            Skill.PreviewEffectKind.Property when friendly && e.Value > 0 => Mark.Empower,
            Skill.PreviewEffectKind.Property when !friendly && e.Value < 0 => Mark.Debuff,
            Skill.PreviewEffectKind.Buff when e.BuffName is { } buff && e.Value > 0 =>
                friendly && !Buff.IsDebuff(buff) ? Mark.Empower : !friendly && Buff.IsDebuff(buff) ? Mark.Debuff : null,
            Skill.PreviewEffectKind.Disrupt when !friendly => Mark.Debuff,
            Skill.PreviewEffectKind.InsertCards => Mark.InsertCard,
            _ => null,
        };
    }

    private static string Caption(Mark kind) => kind switch {
        Mark.Attack => I18n.Tr("ui.intent.attack", "攻击"),
        Mark.Block => I18n.Tr("ui.intent.block", "获得格挡"),
        Mark.Empower => I18n.Tr("ui.intent.empower", "强化"),
        Mark.Debuff => I18n.Tr("ui.intent.debuff", "给予负面"),
        _ => I18n.Tr("ui.intent.insert_cards", "塞牌"),
    };

    private static string FormatDamage(IEnumerable<Skill.PreviewEffectEntry> entries) {
        // Compare targets, don't add area damage together. Never invent an average hit.
        return string.Join(" / ", entries.GroupBy(e => e.Target).Select(target => {
            var hits = target.Sum(e => e.HitCount);
            var total = target.Sum(e => e.Value);
            var first = target.First();
            if (hits > 1 && first.Value % first.HitCount == 0
                && target.All(e => e.Value == first.Value / first.HitCount * e.HitCount))
                return $"{first.Value / first.HitCount}×{hits}";
            return total.ToString();
        }).Distinct());
    }

    internal void Present(Character owner, Skill.PreviewEffectEntry[] effects) {
        var chips = new List<Chip>();
        var damage = new List<Skill.PreviewEffectEntry>();
        Mark? previous = null;
        void Flush() {
            if (previous is { } kind)
                chips.Add(new(kind, kind == Mark.Attack ? FormatDamage(damage) : ""));
            damage.Clear();
        }
        foreach (var effect in effects) {
            if (Classify(owner, effect) is not { } mark) continue;
            if (previous != mark) Flush();
            previous = mark;
            if (mark == Mark.Attack) damage.Add(effect);
        }
        Flush();
        Visible = chips.Count != 0;
        TooltipText = string.Join(" → ", chips.Select(c => Caption(c.Kind)));
        if (_chips.SequenceEqual(chips)) return;
        _chips = chips.ToArray();
        foreach (var child in GetChildren()) {
            RemoveChild(child);
            child.QueueFree();
        }
        foreach (var chip in chips) {
            if (!Textures.TryGetValue(chip.Kind, out var texture))
                Textures[chip.Kind] = texture = GD.Load<Texture2D>($"res://asset/UI/Intent/{chip.Kind}.svg");
            AddChild(new TextureRect {
                Texture = texture, CustomMinimumSize = new Vector2(52, 52),
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
                MouseFilter = MouseFilterEnum.Ignore,
            });
            if (chip.Kind != Mark.Attack) continue;
            var value = new Label { Text = chip.Damage, MouseFilter = MouseFilterEnum.Ignore };
            value.AddThemeFontSizeOverride("font_size", 30);
            value.AddThemeColorOverride("font_color", new Color("ffe3d6"));
            value.AddThemeColorOverride("font_outline_color", new Color("10151f"));
            value.AddThemeConstantOverride("outline_size", 5);
            AddChild(value);
        }
        Size = GetCombinedMinimumSize();
        PivotOffset = Size * 0.5f;
        Position = -PivotOffset;
        // Formation anchors are 180 units apart. Long multi-target readouts must not overlap.
        Scale = Vector2.One * Math.Min(1f, 170f / Math.Max(1f, Size.X));
    }
}
