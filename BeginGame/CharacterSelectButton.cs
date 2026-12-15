using Godot;

public partial class CharacterSelectButton : Button
{
    private Tween _hoverTween;
    private Color _accent;
    private Control Content => field ??= GetNode<Control>("Content");
    private TextureRect IconRect => field ??= GetNode<TextureRect>("Content/Icon");
    private Label NameLabel => field ??= GetNode<Label>("Content/TextStack/NameLabel");
    private Label StatsLabel => field ??= GetNode<Label>("Content/TextStack/StatsLabel");
    private Label SelectedBadge => field ??= GetNode<Label>("SelectedBadge");

    public void SetCharacter(Texture2D art, Texture2D fallback, PlayerInfoStructure info, string callsign,
        Color accent)
    {
        _accent = accent;
        IconRect.Texture = art ?? fallback;
        var portrait = (ShaderMaterial)IconRect.Material;
        portrait.SetShaderParameter("miniature", art != null);
        portrait.SetShaderParameter("face_center", callsign switch {
            "Mariya" => new Vector2(.437f, .268f),
            "Nightingale" => new Vector2(.52f, .26f),
            _ => new Vector2(.515f, .26f),
        });
        NameLabel.Text = info.CharacterName ?? I18n.Tr("ui.common.character", "Character");
        StatsLabel.Text = string.Equals(NameLabel.Text, callsign, System.StringComparison.OrdinalIgnoreCase)
            ? info.PassiveName : callsign?.ToUpperInvariant();
        var hover = RowStyle(.105f);
        AddThemeStyleboxOverride("hover", hover);
        AddThemeStyleboxOverride("pressed", hover);
    }

    private StyleBoxFlat RowStyle(float strength) => new() {
        BgColor = _accent with { A = strength },
        BorderWidthLeft = strength > .05f ? 2 : 0,
        BorderColor = _accent,
    };

    public void SetState(int position, bool focused, bool hovered)
    {
        bool active = focused || hovered;
        SelectedBadge.Text = position >= 0 ? (position + 1).ToString("00") : "+";
        SelectedBadge.AddThemeColorOverride("font_color", active ? _accent : new Color("b6c3cf"));
        NameLabel.AddThemeColorOverride("font_color", active ? _accent : new Color("e2e7ec"));
        Content.Modulate = Colors.White with { A = active ? 1f : position >= 0 ? .88f : .68f };
        AddThemeStyleboxOverride("normal", RowStyle(focused ? .085f : 0f));
    }

    public void SetHoverMotion(bool hovered)
    {
        _hoverTween?.Kill();
        _hoverTween = CreateTween().SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
        _hoverTween.TweenProperty(Content, "offset_left", hovered ? 18f : 10f, .18f);
    }
}
