using Godot;

public partial class PartyPanelHeader : Control {
    public Button Close => GetNode<Button>("Close");

    public void Bind(PlayerInfoStructure info, string title, string summary, bool showClose = true) {
        string key = TalentTree.ResolveCharacterKey(info);
        GetNode<Label>("Row/Title").Text = title;
        GetNode<Label>("Row/Owner").Text = I18n.Tr($"character.{key.ToLowerInvariant()}.name", info.CharacterName);
        GetNode<Label>("Row/Summary").Text = summary;
        Close.Visible = showClose;
        Close.AccessibilityName = Close.TooltipText = I18n.Tr("ui.party.close", "关闭");
    }

    // The mount owns viewport scaling; transitions only transform its child.
    public static void Fit(Control overlay, Control panel) {
        var size = overlay.Size;
        float left = overlay.GetNodeOrNull<PlayerResourceState>("/root/Map/PlayerResourceState")?.PartyPanelLeftInset ?? 24f;
        var available = new Vector2(size.X - left - 32f, size.Y - 32f);
        var mount = panel.GetParent<Control>();
        mount.Position = new Vector2(left + available.X * .5f, size.Y * .5f).Round();
        mount.Scale = Vector2.One * Mathf.Clamp(Mathf.Min(available.X / panel.Size.X, available.Y / panel.Size.Y), .01f, 1f);
    }

    public static Tween Enter(Control overlay, Control panel) {
        overlay.Modulate = Colors.White with { A = 0f };
        panel.PivotOffset = new Vector2(0f, panel.Size.Y * .5f);
        panel.Scale = Vector2.One * .985f;
        panel.Position = -panel.Size * .5f + new Vector2(-24f, 0f);
        var motion = overlay.CreateTween().SetParallel().SetTrans(Tween.TransitionType.Quart).SetEase(Tween.EaseType.Out);
        motion.TweenProperty(overlay, "modulate:a", 1f, .16f);
        motion.TweenProperty(panel, "scale", Vector2.One, .28f);
        motion.TweenProperty(panel, "position", -panel.Size * .5f, .28f);
        var rule = panel.GetNode<Control>("Header/Rule");
        motion.TweenProperty(rule, "scale:x", 1f, .36f).From(.08f);
        return motion;
    }

    public static Tween Exit(Control overlay, Control panel) {
        var motion = overlay.CreateTween().SetParallel().SetTrans(Tween.TransitionType.Quad);
        motion.TweenProperty(panel, "position:x", panel.Position.X - 16f, .13f).SetEase(Tween.EaseType.In);
        motion.TweenProperty(overlay, "modulate:a", 0f, .13f).SetEase(Tween.EaseType.Out);
        return motion;
    }
}
