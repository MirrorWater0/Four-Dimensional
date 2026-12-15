using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;

public partial class PartyDeckView : CanvasLayer {
    private Control _shade, _panel;
    private ScrollContainer _scroll;
    private GridContainer _grid;
    private PartyPanelHeader _header;
    private readonly List<(Control Holder, Skill.SkillTypes Type, int Count)> _cards = [];
    private Tween _motion, _reveal;
    private Task _closing;
    internal event Action PanelClosing;
    internal bool IsClosing => _closing != null;

    public override void _Ready() {
        _shade = GetNode<Control>("Shade");
        _panel = _shade.GetNode<Control>("Mount/Panel");
        _header = _panel.GetNode<PartyPanelHeader>("Header");
        _scroll = _panel.GetNode<ScrollContainer>("Scroll");
        _grid = _scroll.GetNode<GridContainer>("Grid");
        _header.Close.Pressed += () => { _ = CloseAsync(); };
        _shade.Resized += FitPanel;
        FitPanel();
    }

    private void FitPanel() => PartyPanelHeader.Fit(_shade, _panel);

    public void ShowCharacter(int index) {
        var info = GameInfo.PlayerCharacters[index];
        string key = TalentTree.ResolveCharacterKey(info);
        int power = TalentTree.GetEffectivePower(info), survival = TalentTree.GetEffectiveSurvivability(info);
        foreach (var group in (info.GainedSkills ?? []).GroupBy(id => id)) {
            var holder = CardPileOverlayUi.CreateCardHolder(out var card);
            _grid.AddChild(holder);
            CardPileOverlayUi.ApplyPreviewCard(card, group.Key, info.CharacterName, key, power, survival, index, fitDescription: true);
            if (card.CurrentSkill == null) { holder.QueueFree(); continue; }
            int count = group.Count();
            if (count > 1) {
                var badge = CardPileOverlayUi.CreateCountBadge(count);
                badge.Text = $"×{count}";
                badge.Position = new Vector2(190f, 351f);
                badge.AddThemeColorOverride("font_color", new Color("f3d49c"));
                holder.AddChild(badge);
            }
            card.Modulate = SkillButton.EnabledModulate;
            _cards.Add((holder, card.CurrentSkill.SkillType, count));
        }
        int total = _cards.Sum(entry => entry.Count);
        _header.Bind(info, I18n.Tr("ui.party.deck", "牌堆"), I18n.Format("ui.party.deck_summary", "{count} 张  /  {unique} 种",
            ("count", total), ("unique", _cards.Count)));
        _motion = PartyPanelHeader.Enter(_shade, _panel);
        if (_cards.Count == 0) {
            var empty = _panel.GetNode<Label>("Empty");
            empty.Text = I18n.Tr("ui.party.deck_empty", "暂无卡牌");
            empty.Show();
            return;
        }
        var types = _cards.GroupBy(entry => entry.Type).OrderBy(group => group.Key).ToArray();
        if (types.Length > 1) {
            var tabs = new ButtonGroup();
            AddFilter(tabs, null, I18n.Tr("ui.common.all", "全部"), total);
            foreach (var group in types) {
                string label = group.Key == Skill.SkillTypes.Status
                    ? I18n.Tr("ui.encyclopedia.skill_type.status", "状态") : group.Key.GetDescription();
                AddFilter(tabs, group.Key, label, group.Sum(entry => entry.Count));
            }
        }
        Filter(null);
    }

    private void AddFilter(ButtonGroup tabs, Skill.SkillTypes? type, string label, int count) {
        var tab = new Button {
            Text = $"{label}  {count}", ToggleMode = true, ButtonGroup = tabs, ButtonPressed = type == null,
            MouseDefaultCursorShape = Control.CursorShape.PointingHand, CustomMinimumSize = new Vector2(74f, 0f)
        };
        _panel.GetNode<HBoxContainer>("Filters").AddChild(tab);
        tab.Toggled += active => { if (active && !IsClosing) Filter(type); };
    }

    private void Filter(Skill.SkillTypes? type) {
        _reveal?.Kill();
        _reveal = CreateTween().SetParallel().SetTrans(Tween.TransitionType.Quart).SetEase(Tween.EaseType.Out);
        _scroll.ScrollVertical = 0;
        int ordinal = 0;
        foreach (var (holder, kind, _) in _cards) {
            holder.Visible = type == null || kind == type;
            if (!holder.Visible) continue;
            // The grid positions holders. Animate their own drawing transform, not the scroll extent.
            holder.Modulate = Colors.White;
            holder.Scale = Vector2.One;
            if (ordinal >= CardPileOverlayUi.GridColumns * 2) continue;
            float delay = .017f * (ordinal % CardPileOverlayUi.GridColumns) + .042f * (ordinal / CardPileOverlayUi.GridColumns);
            ordinal++;
            holder.PivotOffset = new Vector2(holder.Size.X * .5f, holder.Size.Y);
            holder.Modulate = Colors.Transparent;
            _reveal.TweenProperty(holder, "modulate:a", 1f, .18f).SetDelay(delay);
            _reveal.TweenProperty(holder, "scale", Vector2.One, .27f).From(Vector2.One * .94f).SetDelay(delay);
        }
    }

    public Task CloseAsync() => _closing ??= PlayExitAsync();

    private async Task PlayExitAsync() {
        PanelClosing?.Invoke();
        _header.Close.Disabled = true;
        _motion?.Kill();
        _reveal?.Kill();
        _motion = PartyPanelHeader.Exit(_shade, _panel);
        await ToSignal(_motion, Tween.SignalName.Finished);
        QueueFree();
    }

    public override void _UnhandledInput(InputEvent inputEvent) {
        if (!MobilePlatform.IsCancelPress(inputEvent)) return;
        GetViewport().SetInputAsHandled();
        _ = CloseAsync();
    }
}
