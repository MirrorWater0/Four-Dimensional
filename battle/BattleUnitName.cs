using Godot;

public partial class BattleUnitName : Label {
    [Export] public Color PlayerColor { get; set; } = new("dae6ef");
    [Export] public Color EnemyColor { get; set; } = new("edc1bc");

    public override void _Ready() {
        if (GetParent()?.GetParent() is Character character) {
            Text = character.CharacterName;
            SelfModulate = character.IsPlayer ? PlayerColor : EnemyColor;
        }
    }
}
