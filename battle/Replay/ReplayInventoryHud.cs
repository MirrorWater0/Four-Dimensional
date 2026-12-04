using System.Collections.Generic;
using Godot;

// Presentation only. Never call AddItem/IconAdd: those are live inventory operations.
public partial class ReplayInventoryHud : CanvasLayer {
    private Battle _battle;
    private HBoxContainer _items;
    private readonly List<(ItemID Id, ColorRect Icon)> _itemViews = new();
    private readonly List<(Relic Relic, Label Counter, int LastCount)> _relicViews = new();

    public override void _Ready() {
        _battle = GetParent<Battle>();
        _items = GetNode<HBoxContainer>("ItemsDock/Icons");
        var relics = GetNode<VFlowContainer>("RelicsDock/Icons");
        GetNode<Label>("ItemsDock/Title").Text = I18n.Tr("ui.statistics.items", "道具");
        GetNode<Label>("RelicsDock/Title").Text = I18n.Tr("ui.statistics.relics", "遗物");
        foreach (var relic in _battle.BattleRelics) {
            var icon = Relic.IconScene.Instantiate<ColorRect>();
            Relic.ApplyIconVisual(icon, relic.ID);
            icon.GetNodeOrNull<Control>("Panel")?.Hide();
            icon.MouseFilter = Control.MouseFilterEnum.Ignore;
            var counter = icon.GetNode<Label>("Label");
            counter.Text = Relic.FormatCountLabel(relic.Num);
            _relicViews.Add((relic, counter, relic.Num));
            relics.AddChild(icon);
        }
        relics.GetNode<Label>("Empty").Visible = _relicViews.Count == 0;
        SyncItems();
        // The final inventory must still sync when the simulation freezes at verification.
        ProcessMode = ProcessModeEnum.Always;
    }

    public override void _Process(double delta) {
        SyncItems();
        for (int i = 0; i < _relicViews.Count; i++) {
            var view = _relicViews[i];
            if (view.LastCount == view.Relic.Num) continue;
            view.Counter.Text = Relic.FormatCountLabel(view.Relic.Num);
            _relicViews[i] = (view.Relic, view.Counter, view.Relic.Num);
        }
    }

    private void SyncItems() {
        var inventory = _battle.RunItems;
        for (int i = _itemViews.Count - 1; i >= inventory.Count; i--) {
            var icon = _itemViews[i].Icon;
            _items.RemoveChild(icon);
            icon.QueueFree();
            _itemViews.RemoveAt(i);
        }
        for (int i = 0; i < inventory.Count; i++) {
            var id = inventory[i];
            if (i < _itemViews.Count && _itemViews[i].Id == id) continue;
            if (i == _itemViews.Count) {
                var icon = ConsumeItem.IconSence.Instantiate<ColorRect>();
                icon.MouseFilter = Control.MouseFilterEnum.Ignore;
                _items.AddChild(icon);
                _itemViews.Add((id, icon));
            }
            var slot = _itemViews[i].Icon;
            ConsumeItem.ConfigureIcon(slot, id);
            _itemViews[i] = (id, slot);
        }
        _items.GetNode<Label>("Empty").Visible = inventory.Count == 0;
    }
}
