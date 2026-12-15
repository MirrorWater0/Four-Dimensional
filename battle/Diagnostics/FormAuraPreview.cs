using System.Linq;
using Godot;
using Form = Buff.BuffName;

/// <summary>F6: the five persistent forms, plus both of Echo's forms at once.</summary>
public partial class FormAuraPreview : Node2D {
    public override void _Ready() {
        ShowForm(0, "Kasiya/kasiya", "恶魔形态", Form.Demon);
        ShowForm(1, "Mariya/Mariya", "圣域形态", Form.Sanctuary);
        ShowForm(2, "Nightingale/Nightingale", "暗影形态", Form.Shadow);
        ShowForm(3, "Echo/Echo", "虚无形态", Form.Void);
        ShowForm(4, "Echo/Echo", "回响形态", Form.Echo);
        var both = ShowForm(5, "Echo/Echo", "虚无 + 回响", Form.Void, Form.Echo);
        if (OS.GetCmdlineUserArgs().Contains("--check-form-auras"))
            CheckForms(both);
    }

    private Character ShowForm(int slot, string path, string caption, params Form[] forms) {
        var actor = GD.Load<PackedScene>($"res://character/PlayerCharacter/{path}.tscn").Instantiate<Character>();
        actor.Position = new Vector2(320 + slot % 3 * 640, 230 + slot / 3 * 540);
        actor.Scale = Vector2.One * 0.85f;
        actor.IsPlayer = true;
        AddChild(actor);
        foreach (var control in actor.GetChildren().OfType<Control>())
            control.Visible = control is CharacterShadow;
        CharacterPlateColors.TryGetColor(path.Split('/')[0], out var color);
        actor.CharacterShadow.ApplyCharacterColor(color);
        foreach (var form in forms) {
            if (form == Form.Shadow)
                actor.AttackBuffs.Add(new AttackBuff(actor, form, 1));
            else if (form == Form.Echo)
                actor.SkillBuffs.Add(new SkillBuff(actor, form, 1));
            else
                actor.EndActionBuffs.Add(new EndActionBuff(actor, form, 1));
        }
        actor.RefreshBuffDrivenVisualState();
        var label = new Label {
            Text = caption, HorizontalAlignment = HorizontalAlignment.Center,
            Position = actor.Position + new Vector2(-220, 225), Size = new Vector2(440, 48),
            Modulate = color.Lerp(Colors.White, 0.55f),
        };
        label.AddThemeFontSizeOverride("font_size", 30);
        AddChild(label);
        return actor;
    }

    private async void CheckForms(Character both) {
        var tree = GetTree();
        await ToSignal(tree.CreateTimer(0.8), SceneTreeTimer.SignalName.Timeout);
        int Count() => both.GetChildren().OfType<FormAuraVfx>().Count(aura => aura.Visible);
        bool ok = GetChildren().OfType<Character>().Sum(c => c.GetChildren().OfType<FormAuraVfx>().Count()) == 7;
        var echo = both.GetNode<FormAuraVfx>("EchoAura");
        both.SkillBuffs.Single(b => b.ThisBuffName == Form.Echo).Stack++;
        both.InvalidateBuffTooltipCache();
        ok &= Count() == 2 && both.GetNode<FormAuraVfx>("EchoAura") == echo;
        both.EndActionBuffs.Single(b => b.ThisBuffName == Form.Void).Stack = 0;
        both.InvalidateBuffTooltipCache();
        ok &= Count() == 1 && echo.Visible;
        both.State = Character.CharacterState.Dying;
        await ToSignal(tree, SceneTree.SignalName.ProcessFrame);
        ok &= !both.GetChildren().OfType<FormAuraVfx>().Any();
        GD.Print($"[FormAuraPreview] styles, stacking, independent removal and death: {ok}");
        tree.Quit(ok ? 0 : 1);
    }
}
