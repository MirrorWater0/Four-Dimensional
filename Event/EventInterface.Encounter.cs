using System;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Godot;

public partial class EventInterface {
    private bool IsEmptyCache => ThisEvent?.IsTreasureChest == true
        && ThisEvent.Options is [{ ActionType: EventOptionActionType.GainRelic } chest]
        && !GetRolledRelicReward(chest).HasValue;

    private void ConfigureEncounter() {
        var paper = GetNode<Control>("Paper");
        paper.Visible = Horizon.Visible = !IsChoiceShowcaseEvent;
        Background.Visible = IsChoiceShowcaseEvent;
        if (IsChoiceShowcaseEvent) return;

        // Restore the instanced backdrop anchors after release scene conversion.
        paper.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        FitEventFrame();
        ((Label)OptionsTitle).Text = I18n.Tr("ui.event.choices", "抉择");
        GetNode<Label>("Frame/OutcomeOverlay/Banner/ResultTitle").Text = I18n.Tr("ui.event.result", "结果");
        GetNode<Label>("Frame/OutcomeOverlay/Banner/DismissHint").Text = I18n.Tr("ui.event.continue", "点击继续");
        var accent = ThisEvent.IsTreasureChest ? "ffce92" : ThisEvent.IsRestSite ? "98e2ca" : "a3d9e6";
        var shader = (ShaderMaterial)Horizon.Material;
        shader.SetShaderParameter("accent", new Color(accent));
        shader.SetShaderParameter("bearing", Math.Max(0, Array.IndexOf(GameEvent.Catalog, ThisEvent)) * .137f);
        int count = Math.Min(OptionButtons.Count, ThisEvent.Options?.Length ?? 0);
        for (int i = 0; i < count; i++) {
            var button = OptionButtons[i];
            var option = ThisEvent.Options[i];
            button.Position = new Vector2(0, (OptionsContainer.Size.Y - button.Size.Y) * .5f + (i - (count - 1) * .5f) * 170f);
            button.GetNode<Label>("Body/Index").Text = (i + 1).ToString("D2");
            var text = button.GetNode<RichTextLabel>("Body/Effect");
            text.Text = i == _fallbackLeaveOptionIndex
                ? I18n.Tr("ui.event.no_available_choices", "当前没有可执行的选项。离开不会完成该节点。")
                : DescribeChoice(option, button.Disabled);
            if (IsEmptyCache) {
                button.Disabled = false;
                button.Text = I18n.Tr("ui.event.leave", "离开");
            }
            button.GetNode<Label>("Body/Action").Text = button.Text;
            button.AccessibilityName = $"{button.Text} {text.GetParsedText()}";
            button.Text = "";
            button.GetNode<Line2D>("Body/Arrow").Visible = !button.Disabled;
            button.GetNode<Label>("Body/Action").Modulate = Colors.White with { A = button.Disabled ? .48f : 1f };
            button.MouseDefaultCursorShape = button.Disabled ? CursorShape.Arrow : CursorShape.PointingHand;
        }
    }

    private void FitEventFrame() {
        if (IsChoiceShowcaseEvent || !IsInsideTree()) return;
        float left = GetNodeOrNull<PlayerResourceState>("/root/Map/PlayerResourceState")?.PartyPanelLeftInset ?? 24f;
        var available = Size - new Vector2(left + 32f, 32f);
        float scale = Mathf.Clamp(Mathf.Min(available.X / EventFrame.Size.X, available.Y / EventFrame.Size.Y), .01f, 1f);
        EventFrame.Scale = Vector2.One * scale;
        EventFrame.Position = (new Vector2(left, 16f) + (available - EventFrame.Size * scale) * .5f).Round();
    }

    private string DescribeChoice(EventOption option, bool disabled) {
        // Use the same cached rolls as the transaction. Browsing must never advance the run RNG.
        if (option.PropertyChange is { Count: > 0 }) {
            string target = option.RandomChange ? I18n.Tr("ui.event.random", "随机一人") : I18n.Tr("ui.event.choose", "指定一人");
            string stats = string.Join("  ", option.PropertyChange.Select(pair => $"{Skill.GetPropertyLabel(pair.Key)} {FormatSigned(pair.Value)}"));
            int cost = GetRolledPropertyChangeCost(option);
            string price = cost > 0 ? I18n.Format("ui.event.price", "电力币 −{n}", ("n", cost)) : "";
            if (disabled) price += "  " + I18n.Tr("ui.event.short", "余额不足");
            return $"{target}   [color=#a0e3d1]{stats}[/color]     [color=#f0ba94]{price}[/color]";
        }
        if (option.CoinRule == EventCoinRule.BlackBox) return EventOption.BlackBoxOdds;
        if (option.ActionType is EventOptionActionType.PartyPower or EventOptionActionType.PartyVitality) {
            string effect = DescribePartyTraining(option);
            int price = -GetRolledElectricityChange(option);
            if (price <= 0) return effect;
            string shortfall = disabled ? "  " + I18n.Tr("ui.event.short", "余额不足") : "";
            return $"{effect}    [color=#f0ba94]电力币 −{price}{shortfall}[/color]";
        }
        if (disabled) {
            return option.ActionType switch {
                EventOptionActionType.GainRelic => I18n.Tr("ui.event.no_relic", "暂无可获得的遗物"),
                EventOptionActionType.GainTalentPoint => I18n.Tr("ui.event.no_talent", "所有角色的天赋点已满"),
                _ => I18n.Tr("ui.event.no_card", "没有符合条件的卡牌")
            };
        }
        if (option.ActionType == EventOptionActionType.GainRelic && GetRolledRelicReward(option) is RelicID id) {
            string name = $"[color=#f2d197]{Relic.Create(id).RelicName}[/color]";
            if (_relicLifeCostPercent == 0) return name;
            string cost = I18n.Format("ui.event.relic_cost", "全队失去 {n}% 最大生命值", ("n", _relicLifeCostPercent));
            return $"{name}    [color=#ffa397]{cost}[/color]";
        }
        if (option.ActionType == EventOptionActionType.GainTalentPoint)
            return I18n.Format("ui.event.talent_gain", "随机一人获得 [color=#f2d197]{n}[/color] 个天赋点", ("n", Math.Max(1, option.TalentPointAmount)));
        if (option.ActionType is EventOptionActionType.RestHeal or EventOptionActionType.RestSingleHeal or EventOptionActionType.RestMaxLife) {
            var text = new StringBuilder();
            AppendActionTipText(text, option, null, WhichNode);
            return text.ToString().TrimEnd();
        }
        if (option.HasElectricityChange || option.HasPartyHealPercent) {
            string coins = option.HasElectricityChange
                ? I18n.Format("ui.event.coins", "电力币 [color=#f2d197]{n}[/color]", ("n", FormatSigned(GetRolledElectricityChange(option)))) : "";
            string heal = option.HasPartyHealPercent
                ? I18n.Format("ui.rest.heal_description", "恢复全队 {percent}% 最大生命。", ("percent", GetRolledPartyHealPercent(option))) : "";
            return $"{heal}  {coins}".Trim();
        }
        return option.ActionType switch {
            EventOptionActionType.CopyCard => I18n.Tr("ui.event.copy", "选择一张已有卡牌，获得其副本"),
            EventOptionActionType.TransformCard => I18n.Tr("ui.event.transform", "将一张卡牌替换为同角色的随机卡牌"),
            EventOptionActionType.RemoveCard => I18n.Tr("ui.event.remove", "从牌组中永久移除一张卡牌"),
            _ => ""
        };
    }

    private void BindChoiceFeedback(Button button, int index) {
        Tween hover = null;
        void Update() {
            if (IsChoiceShowcaseEvent || !button.Visible) return;
            bool active = !button.Disabled && (button.IsHovered() || button.HasFocus());
            hover?.Kill();
            hover = button.CreateTween().SetParallel().SetTrans(Tween.TransitionType.Quart).SetEase(Tween.EaseType.Out);
            hover.TweenProperty(button.GetNode<Control>("Wash"), "modulate:a", active ? 1f : 0f, .19f);
            hover.TweenProperty(button.GetNode<Control>("Body"), "position:x", active ? 10f : 0f, .2f);
            if (active && !IsEmptyCache && index != _fallbackLeaveOptionIndex && ThisEvent.Options[index].ActionType == EventOptionActionType.GainRelic) ShowOptionTip(index);
            else HideOptionTip();
        }
        button.MouseEntered += Update;
        button.MouseExited += Update;
        button.FocusEntered += Update;
        button.FocusExited += Update;
    }

    private async Task ShowEncounterAsync() {
        _isTransitioning = true;
        var tween = CreateTween().SetParallel().SetTrans(Tween.TransitionType.Quart).SetEase(Tween.EaseType.Out);
        tween.TweenProperty(this, "modulate:a", 1f, IntroDuration(.28f)).From(0f);
        tween.TweenProperty(Divider, "scale:x", 1f, IntroDuration(.54f)).From(.04f);
        tween.TweenProperty(Horizon, "scale", Vector2.One, IntroDuration(.68f)).From(Vector2.One * .86f);
        tween.TweenProperty(TitleLabel, "position:y", TitleLabel.Position.Y, IntroDuration(.42f)).From(TitleLabel.Position.Y + 20f);
        tween.TweenProperty(ContentRow, "modulate:a", 1f, IntroDuration(.52f)).From(0f);
        for (int i = 0; i < OptionButtons.Count; i++) {
            var button = OptionButtons[i];
            if (!button.Visible) continue;
            float delay = IntroDuration(.07f + .068f * i);
            SetControlAlpha(button, 0f);
            tween.TweenProperty(button, "modulate:a", 1f, IntroDuration(.28f)).SetDelay(delay);
            tween.TweenProperty(button, "position:x", 0f, IntroDuration(.42f)).From(32f).SetDelay(delay);
        }
        await ToSignal(tween, Tween.SignalName.Finished);
        _isTransitioning = false;
    }

    private async Task HideEncounterAsync() {
        var tween = CreateTween().SetParallel().SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.In);
        tween.TweenProperty(this, "modulate:a", 0f, .18f);
        tween.TweenProperty(Horizon, "scale", Vector2.One * .94f, .18f);
        tween.TweenProperty(OptionsContainer, "position:x", OptionsContainer.Position.X + 20f, .18f);
        await ToSignal(tween, Tween.SignalName.Finished);
    }
}
