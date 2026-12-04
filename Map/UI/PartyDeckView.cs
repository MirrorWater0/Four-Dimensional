using System;
using System.Linq;
using System.Threading.Tasks;
using Godot;

public partial class PartyDeckView : CanvasLayer {
    private Control _shade;
    private Control _panel;
    private ScrollContainer _scroll;
    private GridContainer _grid;
    private Button _close;
    private Tween _motion;
    private Task _closing;
    private float _panelTop;
    internal event Action PanelClosing;
    internal bool IsClosing => _closing != null;

    public override void _Ready() {
        _shade = GetNode<Control>("Shade");
        _panel = GetNode<Control>("Shade/Panel");
        _panelTop = _panel.OffsetTop;
        _close = GetNode<Button>("Shade/Panel/Body/Header/Close");
        _scroll = GetNode<ScrollContainer>("Shade/Panel/Body/Scroll");
        _grid = _scroll.GetNode<GridContainer>("Margin/Grid");
        _close.Text = I18n.Tr("ui.party.close", "关闭");
        _close.Pressed += () => { _ = CloseAsync(); };
        _shade.Resized += FitPanel;
        FitPanel();
        _scroll.Resized += FitColumns;
        FitColumns();
    }

    private void FitPanel() {
        var hud = GetNodeOrNull<PlayerResourceState>("/root/Map/PlayerResourceState");
        if (hud != null) _panel.OffsetLeft = hud.PartyPanelLeftInset;
    }

    private void FitColumns() {
        var margin = _scroll.GetNode<MarginContainer>("Margin");
        float width = _scroll.Size.X - margin.GetThemeConstant("margin_left") - margin.GetThemeConstant("margin_right")
            - _scroll.GetVScrollBar().GetCombinedMinimumSize().X;
        int gap = _grid.GetThemeConstant("h_separation");
        _grid.Columns = Math.Clamp((int)((width + gap) / (CardPileOverlayUi.CardHolderSize.X + gap)), 1, CardPileOverlayUi.GridColumns);
    }

    public void ShowCharacter(int index) {
        var info = GameInfo.PlayerCharacters[index];
        var cards = info.GainedSkills;
        GetNode<Label>("Shade/Panel/Body/Header/Title").Text = I18n.Format("ui.party.deck_title", "{name} · 牌堆（{count} 张）",
            ("name", info.CharacterName), ("count", cards?.Count ?? 0));
        _shade.Modulate = Colors.White with { A = 0f };
        _panel.OffsetTop = _panelTop + CardPileOverlayUi.ContentSlideOffset;
        _motion = CreateTween().SetParallel(true).SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
        _motion.TweenProperty(_shade, "modulate:a", 1f, 0.22f);
        _motion.TweenProperty(_panel, "offset_top", _panelTop, CardPileOverlayUi.ContentMoveDuration);
        if (cards == null) return;
        int ordinal = 0;
        foreach (var group in cards.GroupBy(id => id)) {
            var holder = CardPileOverlayUi.CreateCardHolder(out var card);
            _grid.AddChild(holder);
            CardPileOverlayUi.ApplyPreviewCard(card, group.Key, info.CharacterName, TalentTree.ResolveCharacterKey(info),
                TalentTree.GetEffectivePower(info), TalentTree.GetEffectiveSurvivability(info), index);
            if (card.CurrentSkill == null) { holder.QueueFree(); continue; }
            int count = group.Count();
            if (count > 1) holder.AddChild(CardPileOverlayUi.CreateCountBadge(count));
            holder.Show();
            CardPileOverlayUi.PlayCardEntryAnimation(card, ordinal++);
        }
    }

    public Task CloseAsync() => _closing ??= PlayExitAsync();

    private async Task PlayExitAsync() {
        PanelClosing?.Invoke();
        _close.Disabled = true;
        _motion?.Kill();
        _motion = CreateTween().SetParallel(true).SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.In);
        int ordinal = 0;
        Rect2 visible = _scroll.GetGlobalRect();
        for (int i = _grid.GetChildCount() - 1; i >= 0; i--) {
            var holder = _grid.GetChild<Control>(i);
            if (!visible.Intersects(holder.GetGlobalRect())) continue;
            float delay = Math.Min(ordinal++, 8) * 0.012f;
            holder.PivotOffset = holder.Size * 0.5f;
            _motion.TweenProperty(holder, "modulate:a", 0f, 0.12f).SetDelay(delay);
            _motion.TweenProperty(holder, "scale", Vector2.One * 0.93f, 0.14f).SetDelay(delay);
        }
        _motion.TweenProperty(_panel, "offset_top", _panelTop + 18f, 0.20f);
        _motion.TweenProperty(_shade, "modulate:a", 0f, 0.18f).SetDelay(0.055f);
        await ToSignal(_motion, Tween.SignalName.Finished);
        QueueFree();
    }

    public override void _UnhandledInput(InputEvent inputEvent) {
        if (!MobilePlatform.IsCancelPress(inputEvent)) return;
        GetViewport().SetInputAsHandled();
        _ = CloseAsync();
    }
}
