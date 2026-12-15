using Godot;

public partial class Menu {
    private Control SettingsField => field ??= GetNode<Control>("SettingsField");
    private Control SettingsRail => field ??= GetNode<Control>("CenterPanel/Margin/VBox/Body/Rail");
    private static readonly Color ActiveInk = new("c4dcd9");

    private void SetSettingsPage(bool active) {
        SettingsField.Visible = active;
        SettingsField.ProcessMode = active ? ProcessModeEnum.Inherit : ProcessModeEnum.Disabled;
        SettingsLayout.Visible = active;
        SettingsLayout.ProcessMode = SettingsField.ProcessMode;
        CenterPanel.AnchorLeft = active ? 0.057f : 0.09f;
        CenterPanel.AnchorRight = 1f - CenterPanel.AnchorLeft;
        CenterPanel.AnchorTop = active ? 0.082f : 0.15f;
        CenterPanel.AnchorBottom = 1f - CenterPanel.AnchorTop;
        CenterPanel.PivotOffset = CenterPanel.Size * 0.5f;
    }

    private void SetupSettingsControls() {
        foreach (Node item in SettingsPanel.GetNode("SettingsColumns/LeftColumn").GetChildren()) {
            if (item is CheckBox check) BindSwitch(check);
        }
        BindVolume(MasterVolumeSlider);
        BindVolume(SfxVolumeSlider);
    }

    // Keep the native controls in charge of input, focus and saved values.
    private static void BindSwitch(CheckBox check) {
        float progress = check.ButtonPressed ? 1f : 0f;
        Tween motion = null;
        check.Toggled += on => {
            motion?.Kill();
            motion = check.CreateTween().SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
            motion.TweenMethod(Callable.From<float>(amount => {
                progress = amount;
                check.QueueRedraw();
            }), progress, on ? 1f : 0f, 0.20);
        };
        check.Draw += () => {
            var start = new Vector2(check.Size.X - 50f, Mathf.Round(check.Size.Y * 0.5f));
            var end = start + new Vector2(27f, 0f);
            var tint = new Color("818b94").Lerp(ActiveInk, progress);
            if (check.IsHovered() || check.HasFocus()) tint = tint.Lerp(Colors.White, 0.28f);
            check.DrawLine(start, end, tint, 20f, true);
            check.DrawCircle(start, 10f, tint, antialiased: true);
            check.DrawCircle(end, 10f, tint, antialiased: true);
            check.DrawCircle(start.Lerp(end, progress), 7f, new Color("252c32"), antialiased: true);
        };
    }

    private static void BindVolume(HSlider slider) {
        slider.Draw += () => {
            var start = new Vector2(9f, Mathf.Round(slider.Size.Y / 2f));
            var end = new Vector2(slider.Size.X - 9f, start.Y);
            var active = new Rect2(Vector2.Zero, slider.Size).HasPoint(slider.GetLocalMousePosition()) || slider.HasFocus() ? Colors.White : ActiveInk;
            var knob = start.Lerp(end, (float)slider.Ratio);
            slider.DrawLine(start, end, new Color(1, 1, 1, 0.22f), 2f);
            slider.DrawLine(start, knob, active, 3f);
            for (int i = 0; i <= 20; i++) {
                var p = start.Lerp(end, i / 20f);
                slider.DrawLine(p + Vector2.Down * 7f, p + Vector2.Down * (i % 5 == 0 ? 14f : 10f),
                    active with { A = i % 5 == 0 ? 0.57f : 0.25f });
            }
            slider.DrawCircle(knob, 9f, active, antialiased: true);
            slider.DrawCircle(knob, 4f, new Color("353e46"), antialiased: true);
        };
    }

    private void RevealPreferences() {
        FadeMenuPart(TitleLabel, 0f);
        FadeMenuPart(DescriptionLabel, 0.07f);
        var crystal = SettingsRail.GetNode<Control>("Figure/Crystal");
        crystal.PivotOffset = crystal.Size * 0.5f;
        _pageTween.TweenProperty(crystal, "scale", Vector2.One, 0.75).From(Vector2.One * 0.74f);
        _pageTween.TweenProperty(crystal, "modulate:a", 0.9f, 0.68).From(0f);
        foreach (Control column in SettingsPanel.GetNode("SettingsColumns").GetChildren()) {
            int row = 0;
            foreach (Control item in column.GetChildren()) {
                if (!item.Visible) continue;
                float delay = 0.035f * row++ + column.GetIndex() * 0.065f;
                item.Modulate = item.Modulate with { A = 0f };
                _pageTween.TweenProperty(item, "modulate:a", 1f, 0.33).SetDelay(delay);
                if (item is ColorRect)
                    _pageTween.TweenProperty(item, "scale:x", 1f, 0.55).From(0f).SetDelay(delay);
            }
        }
        FadeMenuPart(SettingsPanel.GetNode<Control>("Footer"), 0.48f);
    }
}
