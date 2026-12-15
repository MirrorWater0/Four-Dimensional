using Godot;

[Tool]
public partial class WorldLineProbabilityRow : HBoxContainer {
    [Export] public LevelNode.LevelType EncounterType { get; set; }
    private StyleBoxFlat _fill;
    private ProgressBar Bar => field ??= GetNode<ProgressBar>("Bar");

    public override void _Ready() {
        _fill = (StyleBoxFlat)Bar.GetThemeStylebox("fill").Duplicate();
        Bar.AddThemeStyleboxOverride("fill", _fill);
        GetNode<Label>("Name").Text = LevelProgress.GetNodeTypeDisplayName(EncounterType);
        var icon = (ShaderMaterial)GetNode<ColorRect>("Icon").Material;
        icon.SetShaderParameter("symbol", (int)EncounterType);
    }

    public void ShowCounts(int remaining, int total, Color color) {
        GetNode<Label>("Value").Text = $"{remaining} / {total}";
        Bar.MaxValue = Mathf.Max(1, total);
        Bar.Value = remaining;
        _fill.BgColor = new Color(color, 0.85f);
        ((ShaderMaterial)GetNode<ColorRect>("Icon").Material).SetShaderParameter("ring_color", color);
    }
}
