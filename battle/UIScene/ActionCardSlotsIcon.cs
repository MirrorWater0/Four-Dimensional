using Godot;

public partial class ActionCardSlotsIcon : TextureRect {
    private PlayerCharacter _owner;
    private Label CountLabel => field ??= GetNode<Label>("Label");
    private int _shownCapacity = -1;
    private int _shownInstalled = -1;

    public override void _Ready() {
        _owner = GetParent()?.GetParent() as PlayerCharacter;
        Visible = _owner != null && !_owner.IsSummon;
        SetProcess(Visible);
        if (Visible)
            RefreshCount();
    }

    public override void _Process(double delta) {
        RefreshCount();
    }

    private void RefreshCount() {
        if (_owner == null || !GodotObject.IsInstanceValid(_owner))
            return;

        Battle battle = _owner.BattleNode;
        bool hasBattle = battle != null && GodotObject.IsInstanceValid(battle);
        int capacity = hasBattle ? battle.EffectiveActionCardSlotsPerCharacter : Battle.InitialActionCardSlotsPerCharacter;
        int installed = hasBattle ? battle.GetInstalledActionCardCount(_owner) : 0;
        if (_shownCapacity == capacity && _shownInstalled == installed)
            return;

        _shownCapacity = capacity;
        _shownInstalled = installed;
        CountLabel.Text = capacity.ToString();
        TooltipText = I18n.Format(
            "battle.action_card_slots.tooltip",
            "常驻卡槽\n已安装：{installed}/{capacity}\n槽位上限：{maximum}\n槽位已满时，新牌会替换最早安装的牌。",
            ("installed", installed),
            ("capacity", capacity),
            ("maximum", hasBattle ? battle.EffectiveMaxActionCardSlotsPerCharacter : Battle.MaxActionCardSlotsPerCharacter)
        );
    }
}
