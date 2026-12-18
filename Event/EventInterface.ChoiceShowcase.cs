using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;

public partial class EventInterface
{
    private const string ChoiceFoilPath = "res://shader/UI/ChoiceFoil.gdshader";
    private const string UiFontPath = "res://battle/UIScene/BattleUiFont.tres";

    private static readonly Vector2 ChoiceColumnSize = new(440, 680);
    private const float ShowcaseHeaderHeight = 124f;

    private bool IsChoiceShowcaseEvent =>
        ThisEvent != null && (ThisEvent.IsStarterBonus || ThisEvent.IsBossRelicChoice);

    private Color ShowcaseAccent => ThisEvent.IsBossRelicChoice
        ? new Color("baa8d7") : new Color("83bfbf");

    private sealed class ShowcaseCardRefs
    {
        public Control CardRoot;
        public ShaderMaterial Foil;
        public Control IconAnchor;
        public RewardSculpture Sculpture;
        public Label Title;
        public Color Accent;
        public int Cost;
        public RichTextLabel Effect;
        public Label Price;
        public string PriceText;
        public string OfferText;
        public string ActionText;
        public Label ActionLabel;
        public Button HitButton;
        public bool IsDisabled;
        public bool IsHovered;
        public Tween HoverTween;
    }

    private Control _choiceShowcaseRoot;
    private Control _showcaseHeaderBlock;
    private ShaderMaterial _starterFlow;
    private readonly List<ShowcaseCardRefs> _showcaseCards = new();
    private ShowcaseCardRefs _pendingPurchase;
    private Tween _showcaseDimming;
    private Color? _legacyBgColor;

    private void SyncChoiceShowcaseMode()
    {
        _legacyBgColor ??= Background?.Color ?? new Color(0.025f, 0.035f, 0.05f, 0.58f);

        if (!IsChoiceShowcaseEvent)
        {
            SetLegacyFrameElementsVisible(true);
            if (Background != null)
                Background.Color = _legacyBgColor.Value;
            ClearChoiceShowcase();
            return;
        }

        SetLegacyFrameElementsVisible(false);
        Background.Color = ThisEvent.IsBossRelicChoice
            ? new Color("060c1cf5") : new Color("050910");

        StyleOutcomeBannerForShowcase();
        RebuildChoiceShowcase();
    }

    private void StyleOutcomeBannerForShowcase()
    {
        if (OutcomeBanner is not Panel banner)
            return;

        var style = new StyleBoxFlat
        {
            BgColor = ThisEvent?.IsBossRelicChoice == true
                ? new Color(0.055f, 0.045f, 0.085f, 0.95f)
                : new Color(0.040f, 0.060f, 0.092f, 0.95f),
            BorderColor = ShowcaseAccent with { A = 0.78f },
            BorderWidthLeft = 3,
            BorderWidthTop = 1,
            BorderWidthRight = 1,
            BorderWidthBottom = 1,
            ShadowColor = new Color(0f, 0f, 0f, 0.55f),
            ShadowSize = 24,
            ShadowOffset = new Vector2(0f, 8f),
        };
        banner.AddThemeStyleboxOverride("panel", style);
    }

    private void SetLegacyFrameElementsVisible(bool visible)
    {
        if (GetNodeOrNull<Control>("Frame/HeaderBar") is Control headerBar)
            headerBar.Visible = visible;
        if (TitleLabel != null)
            TitleLabel.Visible = visible;
        if (Divider != null)
            Divider.Visible = visible;
        if (ContentRow != null)
            ContentRow.Visible = visible;
        OptionsTitle.Visible = visible;
        OptionsContainer.Visible = visible;
    }

    private void ClearChoiceShowcase()
    {
        _pendingPurchase = null;
        _starterFlow = null;
        _showcaseDimming?.Kill();
        _showcaseDimming = null;
        foreach (var card in _showcaseCards)
            card.HoverTween?.Kill();
        _showcaseCards.Clear();

        if (_choiceShowcaseRoot != null && GodotObject.IsInstanceValid(_choiceShowcaseRoot))
            _choiceShowcaseRoot.QueueFree();

        _choiceShowcaseRoot = null;
        _showcaseHeaderBlock = null;
    }

    private void RebuildChoiceShowcase()
    {
        ClearChoiceShowcase();
        _choiceShowcaseRoot = new Control
        {
            Name = "ChoiceShowcaseRoot",
            MouseFilter = MouseFilterEnum.Stop,
            Theme = new Theme { DefaultFont = GD.Load<Font>(UiFontPath) },
        };
        AddChild(_choiceShowcaseRoot);
        _choiceShowcaseRoot.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        // The outcome and target overlays under Frame must stay above the cards.
        MoveChild(_choiceShowcaseRoot, GetNode<Control>("Frame").GetIndex());

        bool boss = ThisEvent.IsBossRelicChoice;
        var backdrop = new ShaderMaterial
        {
            Shader = GD.Load<Shader>(boss ? "res://shader/UI/RewardVault.gdshader"
                : "res://shader/UI/Start/DimensionalField.gdshader"),
        };
        if (boss)
            backdrop.SetShaderParameter("relic", true);
        var vault = new ColorRect
        {
            Name = "Vault", Material = backdrop, MouseFilter = MouseFilterEnum.Ignore,
            Color = boss ? Colors.White : new Color(0.70f, 0.76f, 0.82f),
        };
        _choiceShowcaseRoot.AddChild(vault);
        vault.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        var options = ThisEvent.Options ?? Array.Empty<EventOption>();
        float stride = ChoiceColumnSize.X + 16f;
        float rowWidth = Math.Max(1, options.Length) * stride - 16f;
        var stage = new Control
        {
            Name = "Stage",
            Size = new Vector2(Mathf.Max(900f, rowWidth), ShowcaseHeaderHeight + ChoiceColumnSize.Y),
            MouseFilter = MouseFilterEnum.Ignore,
        };
        _choiceShowcaseRoot.AddChild(stage);
        _choiceShowcaseRoot.Resized += () => FitShowcaseStage(stage);
        FitShowcaseStage(stage);
        if (!boss)
        {
            _starterFlow = new ShaderMaterial { Shader = GD.Load<Shader>("res://shader/UI/StarterFlow.gdshader") };
            // TweenProperty needs concrete values before the first draw of a runtime material.
            _starterFlow.SetShaderParameter("reveal", 1f);
            _starterFlow.SetShaderParameter("center", .5f);
            _starterFlow.SetShaderParameter("emphasis", 0f);
            _starterFlow.SetShaderParameter("tint", new Color("d6e8f7"));
            stage.AddChild(new ColorRect
            {
                Name = "Flow",
                Position = new Vector2(0, ShowcaseHeaderHeight),
                Size = new Vector2(stage.Size.X, 410),
                MouseFilter = MouseFilterEnum.Ignore,
                Material = _starterFlow,
            });
        }
        _showcaseHeaderBlock = BuildShowcaseHeader(stage.Size.X);
        stage.AddChild(_showcaseHeaderBlock);

        var foil = GD.Load<Shader>(ChoiceFoilPath);
        for (int i = 0; i < options.Length; i++)
        {
            var slot = new Control
            {
                Name = $"ShowcaseCardSlot_{i + 1}",
                Position = new Vector2((stage.Size.X - rowWidth) * 0.5f + i * stride, ShowcaseHeaderHeight),
                Size = ChoiceColumnSize,
                MouseFilter = MouseFilterEnum.Ignore,
            };
            stage.AddChild(slot);
            _showcaseCards.Add(BuildShowcaseCard(slot, i, options[i], foil));
        }
        if (!boss && _showcaseCards.Count > 0)
        {
            // Keep all prices on one baseline, even when one description wraps.
            float priceY = _showcaseCards.Max(card => card.Effect.Position.Y + card.Effect.GetContentHeight()) + 16;
            foreach (var card in _showcaseCards)
            {
                card.Price.Position = new Vector2(16, priceY);
                card.ActionLabel.Position = new Vector2(16, priceY + 38);
            }
        }
    }

    private static void FitShowcaseStage(Control stage)
    {
        // The map reserves the left party strip and the resource bar above the event.
        Vector2 viewport = stage.GetParent<Control>().Size;
        var hud = stage.GetNodeOrNull<PlayerResourceState>("/root/Map/PlayerResourceState");
        Vector2 inset = new(hud?.PartyPanelLeftInset ?? 24f, 110f);
        Vector2 space = viewport - inset - new Vector2(64f, 48f);
        float scale = Mathf.Clamp(Mathf.Min(space.X / stage.Size.X, space.Y / stage.Size.Y), 0.01f, 1f);
        stage.Scale = Vector2.One * scale;
        stage.Position = (inset + (space - stage.Size * scale) * 0.5f).Round();
    }

    private static Label ShowcaseLabel(Control parent, string text, int fontSize, Color color,
        Rect2 bounds, HorizontalAlignment alignment = HorizontalAlignment.Center)
    {
        var label = new Label
        {
            Text = text,
            Position = bounds.Position,
            Size = bounds.Size,
            HorizontalAlignment = alignment,
            VerticalAlignment = VerticalAlignment.Center,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        label.AddThemeFontSizeOverride("font_size", fontSize);
        label.AddThemeConstantOverride("outline_size", 0);
        label.AddThemeColorOverride("font_color", color);
        parent.AddChild(label);
        return label;
    }

    private Control BuildShowcaseHeader(float width)
    {
        var header = new Control
        {
            Name = "HeaderBlock",
            Size = new Vector2(width, ShowcaseHeaderHeight),
            MouseFilter = MouseFilterEnum.Ignore,
        };
        bool boss = ThisEvent.IsBossRelicChoice;
        if (boss)
            ShowcaseLabel(header, ThisEvent.BossRewardRegion == 2
                ? I18n.Tr("ui.boss_relic.chapter_2", "区域二  /  首领战利品")
                : I18n.Tr("ui.boss_relic.chapter", "区域一  /  首领战利品"), 17,
                ShowcaseAccent, new Rect2(0, 0, width, 24));
        ShowcaseLabel(header, ThisEvent.EventName, boss ? 39 : 42,
            boss ? new Color("d7dbe0") : new Color("e8f0f6"), new Rect2(0, 23, width, 56));
        string rule = boss ? I18n.Tr("ui.boss_relic.rule", "进入下一区域前，选择一件遗物带走。")
            : I18n.Tr("ui.starter_bonus.subtitle", "本次冒险只能保留一项");
        ShowcaseLabel(header, rule, 18, boss ? new Color("a2acb6") : new Color("bdc9d5"), new Rect2(0, 84, width, 30));
        return header;
    }

    private ShowcaseCardRefs BuildShowcaseCard(Control slot, int index, EventOption option, Shader shader)
    {
        bool boss = ThisEvent.IsBossRelicChoice;
        bool canUse = option != null && CanUseOption(option);
        Color accent = ResolveShowcaseCardAccent(option);
        var root = new Control
        {
            Name = "CardRoot",
            Size = slot.Size,
            PivotOffset = slot.Size * 0.5f,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        slot.AddChild(root);
        var foil = new ShaderMaterial { Shader = shader };
        foil.SetShaderParameter("ink", accent);
        foil.SetShaderParameter("starter", !boss);
        foil.SetShaderParameter("phase", index * 1.73f);
        foil.SetShaderParameter("impact", 0f);
        root.AddChild(new ColorRect
        {
            Name = "Foil",
            Size = root.Size,
            Material = shader != null ? foil : null,
            Color = shader != null ? Colors.White : Colors.Transparent,
            MouseFilter = MouseFilterEnum.Ignore,
        });

        var icon = new Control
        {
            Name = "RewardIcon",
            Position = new Vector2(15, 4),
            Size = new Vector2(410, 410),
            PivotOffset = new Vector2(205, 205),
            MouseFilter = MouseFilterEnum.Ignore,
        };
        root.AddChild(icon);
        var sculpture = PopulateShowcaseIcon(icon, option, accent);
        var title = ShowcaseLabel(root, option.Text, boss ? 34 : 32, new Color("ecedf0"), new Rect2(10, boss ? 422 : 399, 420, 66));
        title.PivotOffset = title.Size * 0.5f;
        title.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        if (title.GetLineCount() > 1)
            title.AddThemeFontSizeOverride("font_size", 23);
        var effect = new RichTextLabel
        {
            Name = "Effect",
            Position = new Vector2(20, boss ? 502 : 480),
            Size = new Vector2(400, boss ? 101 : 85),
            VerticalAlignment = VerticalAlignment.Top,
            BbcodeEnabled = true,
            ScrollActive = false,
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        effect.AddThemeColorOverride("default_color", new Color("c1c8d1"));
        effect.AddThemeConstantOverride("line_separation", 5);
        root.AddChild(effect);
        effect.Text = BuildShowcaseCardDescription(option);
        // Fit localized lines and the talent recipient list without moving the action row.
        for (int fontSize = 20; fontSize >= 15; fontSize--)
        {
            effect.AddThemeFontSizeOverride("normal_font_size", fontSize);
            effect.AddThemeFontSizeOverride("bold_font_size", fontSize);
            if (effect.GetContentHeight() <= effect.Size.Y)
                break;
        }

        float captionBottom = effect.Position.Y + effect.GetContentHeight() + 12;
        Label priceLabel = null;
        int cost = 0;
        if (!boss)
        {
            cost = GameInfo.GetStarterBonusElectricityCost(option.StarterBonusOption);
            string price = cost > 0 ? I18n.Format("ui.starter_bonus.cost", "{amount} 电力币", ("amount", cost.ToString()))
                : I18n.Tr("ui.starter_bonus.free", "免费");
            Color priceColor = cost > GameInfo.ElectricityCoin ? new Color("f3978c")
                : cost > 0 ? new Color("eed3a0") : new Color("adbec9");
            priceLabel = ShowcaseLabel(root, price, 19, priceColor, new Rect2(16, captionBottom, 408, 32));
        }
        var actionLabel = ShowcaseLabel(root, GetShowcaseCtaText(option, canUse), 18, canUse ? accent : new Color("ffad9d"),
            new Rect2(16, captionBottom, 408, 32));

        // Keep the input area still while the artwork lifts away from its slot.
        var hit = new Button
        {
            Name = "HitButton",
            Flat = true,
            Size = slot.Size,
            FocusMode = FocusModeEnum.All,
            AccessibilityName = option.Text,
        };
        var empty = new StyleBoxEmpty();
        foreach (string state in new[] { "normal", "hover", "pressed", "disabled", "focus", "hover_pressed" })
            hit.AddThemeStyleboxOverride(state, empty);
        slot.AddChild(hit);
        var card = new ShowcaseCardRefs
        {
            CardRoot = root,
            Foil = foil,
            IconAnchor = icon,
            Sculpture = sculpture,
            Title = title,
            Accent = accent,
            Cost = cost,
            Effect = effect,
            Price = priceLabel,
            PriceText = priceLabel?.Text,
            OfferText = effect.GetParsedText(),
            ActionText = actionLabel.Text,
            ActionLabel = actionLabel,
            HitButton = hit,
        };
        SetShowcaseAvailability(card, _optionSelectionLocked, canUse);
        hit.Pressed += () => PressShowcaseCard(card, index);
        if (!boss)
        {
            hit.GuiInput += input =>
            {
                if (input is InputEventMouseMotion motion && !_optionSelectionLocked)
                    sculpture.Tilt = (motion.Position / slot.Size * 2f - Vector2.One).LimitLength();
            };
            hit.MouseEntered += () => FocusStarterCard(card);
            hit.MouseExited += () => LeaveStarterCard(card);
            hit.FocusEntered += () => FocusStarterCard(card);
            hit.FocusExited += () => LeaveStarterCard(card);
            return card;
        }
        hit.MouseEntered += () => SetShowcaseCardHover(card, true);
        hit.MouseExited += () => SetShowcaseCardHover(card, hit.HasFocus());
        hit.FocusEntered += () => SetShowcaseCardHover(card, true);
        hit.FocusExited += () => SetShowcaseCardHover(card, hit.IsHovered());
        return card;
    }

    private RewardSculpture PopulateShowcaseIcon(Control anchor, EventOption option, Color accent)
    {
        var display = new RewardSculpture();
        anchor.AddChild(display);
        display.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        display.Build(option, ThisEvent.IsBossRelicChoice ? GetRolledRelicReward(option) : null, accent);
        return display;
    }

    private Color ResolveShowcaseCardAccent(EventOption option)
    {
        if (ThisEvent.IsBossRelicChoice)
            return GetRolledRelicReward(option) switch
            {
                RelicID.PhilosophersStone => new Color("b6a3ed"),
                RelicID.EternalGlass => new Color("97d6c9"),
                RelicID.KingsSword => new Color("ded1ae"),
                RelicID.PulseController => new Color("8bc8e4"),
                RelicID.ArrayExpander => new Color("bba4d9"),
                RelicID.FieldEquation => new Color("81ebd1"),
                RelicID.InfiniteEngine => new Color("ffbf7a"),
                RelicID.MirrorReflection => new Color("a6caff"),
                _ => ShowcaseAccent,
            };
        return option.StarterBonusOption switch
        {
            StarterBonusOption.Blessing => new Color("afe6d4"),
            StarterBonusOption.RandomRareSkill => new Color("f0d8ab"),
            StarterBonusOption.RandomTalentPoints => new Color("e4c4da"),
            StarterBonusOption.TransformTwoCards => new Color("c4c0f4"),
            StarterBonusOption.ExtraBattleSkillRewards => new Color("a9d2fc"),
            StarterBonusOption.RandomRelic => new Color("99e4e4"),
            _ => ShowcaseAccent,
        };
    }

    private string BuildShowcaseCardDescription(EventOption option)
    {
        string effect;
        if (ThisEvent.IsBossRelicChoice)
        {
            var id = GetRolledRelicReward(option);
            effect = id.HasValue ? Relic.Create(id.Value).RelicDescription : string.Empty;
        }
        else
        {
            effect = option.StarterBonusOption switch
            {
                StarterBonusOption.Blessing => I18n.Format("ui.starter_bonus.blessing",
                    "前 {count} 场战斗生效。\n{effect}",
                    ("count", Relic.GetAcquireAmount(RelicID.Blessing).ToString()),
                    ("effect", Relic.Create(RelicID.Blessing).RelicDescription)),
                StarterBonusOption.ExtraBattleSkillRewards => I18n.Tr("starter_bonus.extra_rewards.description",
                    "前 3 场战斗，每场多看 1 组卡牌奖励。"),
                StarterBonusOption.RandomRareSkill => I18n.Tr("starter_bonus.rare_skill.description",
                    "将 1 张随机稀有卡牌加入牌组。"),
                StarterBonusOption.RandomRelic => I18n.Tr("starter_bonus.random_relic.description", "随机获得 1 件遗物。"),
                StarterBonusOption.RandomTalentPoints => ShowcaseTalentPreview(),
                StarterBonusOption.TransformTwoCards => I18n.Tr("starter_bonus.transform_two_cards.description",
                    "选择 2 张卡牌，分别变为原角色的随机卡牌。"),
                _ => string.Empty,
            };
        }
        string formatted = GlobalFunction.ColorizeKeywords(GlobalFunction.ColorizeNumbers(effect));
        return "[center]" + formatted + "[/center]";
    }

    private static string ShowcaseTalentPreview()
    {
        var preview = GameInfo.PreviewStarterBonusTalentPointReward();
        if (!preview.Granted)
            return I18n.Tr("ui.starter_bonus.no_talent", "没有可获得天赋点的角色。");
        var names = string.Join("、", preview.CharacterNames.Where(name => !string.IsNullOrWhiteSpace(name)));
        return I18n.Format("starter_bonus.random_talent.description",
            "随机 2 名队员各获得 1 个天赋点。\n本局：[color=#f8c6d0]{names}[/color]", ("names", names));
    }

    private string GetShowcaseCtaText(EventOption option, bool canUse)
    {
        if (!canUse)
        {
            if (ThisEvent.IsStarterBonus && GameInfo.GetStarterBonusElectricityCost(option.StarterBonusOption) > GameInfo.ElectricityCoin)
                return I18n.Tr("ui.starter_bonus.insufficient", "电力币不足");
            return I18n.Tr("ui.choice.unavailable", "当前不可用");
        }
        if (ThisEvent.IsBossRelicChoice)
            return I18n.Tr("ui.boss_relic.take", "携带遗物");
        return option.StarterBonusOption switch
        {
            StarterBonusOption.TransformTwoCards => I18n.Tr("ui.starter_bonus.pick_cards", "选择卡牌"),
            StarterBonusOption.RandomTalentPoints => I18n.Tr("ui.starter_bonus.review", "确认花费"),
            _ => I18n.Tr("ui.starter_bonus.take", "选择增益"),
        };
    }

    private void PressShowcaseCard(ShowcaseCardRefs card, int index)
    {
        if (_isTransitioning || _optionSelectionLocked || card.HitButton.Disabled)
            return;

        // Transformation already has a cancellable selection step before payment.
        if (card.Cost > 0 && ThisEvent.Options[index].StarterBonusOption != StarterBonusOption.TransformTwoCards
            && _pendingPurchase != card)
        {
            FocusStarterCard(card);
            _pendingPurchase = card;
            ApplyShowcaseCardVisualState(card, true);
            return;
        }
        _pendingPurchase = null;
        OnOptionPressed(index);
    }

    public override void _UnhandledInput(InputEvent inputEvent)
    {
        if (_pendingPurchase == null || !IsVisibleInTree() || !MobilePlatform.IsCancelPress(inputEvent))
            return;
        FocusStarterCard(null);
        GetViewport().SetInputAsHandled();
    }

    private void LeaveStarterCard(ShowcaseCardRefs card)
    {
        card.Sculpture.Tilt = Vector2.Zero;
        if (card.IsHovered)
            FocusStarterCard(null);
    }

    private void FocusStarterCard(ShowcaseCardRefs active)
    {
        if (_isTransitioning || _optionSelectionLocked || _starterFlow == null)
            return;
        if (active?.IsDisabled == true)
            active = null;
        if (_pendingPurchase != active)
            _pendingPurchase = null;
        _showcaseDimming?.Kill();
        _showcaseDimming = CreateTween().SetParallel().SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
        _showcaseDimming.TweenProperty(_starterFlow, "shader_parameter/emphasis", active == null ? 0f : 1f, .24f);
        if (active != null)
        {
            var slot = active.HitButton.GetParent<Control>();
            float center = slot.GetRect().GetCenter().X / slot.GetParent<Control>().Size.X;
            _showcaseDimming.TweenProperty(_starterFlow, "shader_parameter/center", center, .36f);
            _showcaseDimming.TweenProperty(_starterFlow, "shader_parameter/tint", active.Accent, .24f);
        }
        foreach (var card in _showcaseCards)
        {
            SetShowcaseCardHover(card, card == active);
            float opacity = active != null && card != active ? 0.69f : 1f;
            _showcaseDimming.TweenProperty(card.IconAnchor, "modulate:a", opacity, 0.19f);
        }
    }

    private void ApplyShowcaseCardVisualState(ShowcaseCardRefs card, bool active)
    {
        bool starter = card.Price != null;
        card.Sculpture.Focused = starter && active;
        card.ActionLabel.Visible = card.IsDisabled || (starter && active && !_optionSelectionLocked);
        card.ActionLabel.Text = card == _pendingPurchase
            ? I18n.Tr("ui.starter_bonus.confirm", "再次选择以确认花费") : card.ActionText;
        if (card.Cost > 0)
        {
            int balance = GameInfo.ElectricityCoin;
            card.Price.Text = active && !card.IsDisabled && !_optionSelectionLocked
                ? I18n.Format("ui.starter_bonus.after_cost", "{price}    /    余额 {before} → {after}",
                    ("price", card.PriceText), ("before", balance.ToString()), ("after", (balance - card.Cost).ToString()))
                : card.PriceText;
        }
        card.HitButton.AccessibilityDescription = $"{card.OfferText}  {card.Price?.Text}  {card.ActionLabel.Text}";
        card.Title.AddThemeColorOverride("font_color", active ? Colors.White.Lerp(card.Accent, 0.42f)
            : card.IsDisabled ? new Color("a1a9b1") : new Color("ecedf0"));
        card.Title.Scale = active && !starter ? Vector2.One * 1.035f : Vector2.One;
    }

    private void RestoreShowcaseFocus()
    {
        if (ThisEvent.IsStarterBonus)
        {
            var active = _showcaseCards.FirstOrDefault(c => c.HitButton.IsHovered())
                ?? _showcaseCards.FirstOrDefault(c => c.HitButton.HasFocus());
            FocusStarterCard(active);
            return;
        }
        foreach (var card in _showcaseCards)
            SetShowcaseCardHover(card, card.HitButton.IsHovered() || card.HitButton.HasFocus());
    }

    private void SetShowcaseCardHover(ShowcaseCardRefs card, bool hovered)
    {
        if (_isTransitioning || _optionSelectionLocked || card.IsDisabled || card.IsHovered == hovered)
            return;

        card.IsHovered = hovered;
        card.HoverTween?.Kill();
        ApplyShowcaseCardVisualState(card, hovered);
        var tween = CreateTween().SetParallel().SetEase(Tween.EaseType.Out).SetTrans(Tween.TransitionType.Cubic);
        tween.TweenProperty(card.Foil, "shader_parameter/focus", hovered ? 1f : 0f, 0.22f);
        Vector2 offset = new(0, -8);
        if (card.Price != null)
            tween.TweenProperty(card.IconAnchor, "position", new Vector2(15, 4) + (hovered ? offset : Vector2.Zero), 0.18f);
        else
            tween.TweenProperty(card.CardRoot, "position", hovered ? offset : Vector2.Zero, 0.18f);
        tween.TweenProperty(card.IconAnchor, "scale", Vector2.One * (hovered ? 1.09f : 1f), 0.22f);
        card.HoverTween = tween;
    }

    private void SetShowcaseAvailability(ShowcaseCardRefs card, bool locked, bool canUse)
    {
        card.HoverTween?.Kill();
        card.IsHovered = false;
        card.IsDisabled = !canUse;
        card.Foil.SetShaderParameter("focus", 0f);
        card.HitButton.Disabled = locked || !canUse;
        card.HitButton.MouseDefaultCursorShape = !canUse ? CursorShape.Forbidden
            : locked ? CursorShape.Arrow : CursorShape.PointingHand;
        card.CardRoot.Position = Vector2.Zero;
        card.IconAnchor.Position = new Vector2(15, 4);
        card.IconAnchor.Modulate = Colors.White;
        card.IconAnchor.Scale = Vector2.One;
        card.CardRoot.Modulate = canUse ? Colors.White : new Color(0.85f, 0.86f, 0.89f, 0.82f);
        ApplyShowcaseCardVisualState(card, false);
    }

    private void SyncShowcaseCardsLockState(bool locked)
    {
        _pendingPurchase = null;
        _showcaseDimming?.Kill();
        for (int i = 0; i < _showcaseCards.Count; i++)
        {
            var card = _showcaseCards[i];
            var option = ThisEvent.Options[i];
            bool canUse = CanUseOption(option);
            if (locked && ThisEvent.IsStarterBonus)
            {
                // Keep the live pose through the first frame of the press, even on a fast click.
                card.HoverTween?.Kill();
                card.HitButton.Disabled = true;
                card.ActionLabel.Visible = false;
                continue;
            }
            card.ActionText = GetShowcaseCtaText(option, canUse);
            SetShowcaseAvailability(card, locked, canUse);
        }
        if (!locked)
            RestoreShowcaseFocus();
    }

    private Vector2? GetShowcaseCardIconCenter(int optionIndex)
    {
        if ((uint)optionIndex >= (uint)_showcaseCards.Count)
            return null;
        return _showcaseCards[optionIndex].IconAnchor.GetGlobalRect().GetCenter();
    }

    private async Task PlayShowcaseCardPressFeedbackAsync(int optionIndex)
    {
        if ((uint)optionIndex >= (uint)_showcaseCards.Count)
            return;

        var card = _showcaseCards[optionIndex];
        if (!GodotObject.IsInstanceValid(card.CardRoot) || !card.CardRoot.IsInsideTree())
            return;

        card.HoverTween?.Kill();
        ApplyShowcaseCardVisualState(card, true);
        card.ActionLabel.Visible = false;
        card.Foil.SetShaderParameter("focus", 1f);
        bool boss = ThisEvent.IsBossRelicChoice;
        Tween tween = CreateTween().SetParallel().SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
        tween.TweenProperty(card.Foil, "shader_parameter/impact", 1f, boss ? 0.46f : 0.34f).From(0f);
        if (boss)
            tween.TweenProperty(card.IconAnchor, "scale", Vector2.One, 0.32f)
                .From(Vector2.One * 1.32f).SetTrans(Tween.TransitionType.Back);
        else
        {
            tween.TweenProperty(card.IconAnchor, "scale", Vector2.One * .96f, .085f);
            tween.TweenProperty(card.IconAnchor, "scale", Vector2.One * 1.055f, .25f)
                .From(Vector2.One * .96f).SetDelay(.085f).SetTrans(Tween.TransitionType.Back);
            tween.TweenProperty(card.IconAnchor, "modulate:a", 1f, .12f);
            tween.TweenProperty(_starterFlow, "shader_parameter/emphasis", 0f, .31f);
        }
        foreach (var other in _showcaseCards)
            if (other != card)
                tween.TweenProperty(other.CardRoot, "modulate:a", 0.52f, 0.16f);

        await ToSignal(tween, Tween.SignalName.Finished);
    }

    private async Task PlayShowcaseAssembleAnimationAsync()
    {
        if (_isTransitioning)
            return;

        _isTransitioning = true;
        Modulate = Modulate with { A = 1.0f };
        SetControlAlpha(Background, 0.0f);
        if (_choiceShowcaseRoot != null)
            SetControlAlpha(_choiceShowcaseRoot, 0.0f);

        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);

        if (!IsInsideTree() || _choiceShowcaseRoot == null)
            return;
        SetControlAlpha(_choiceShowcaseRoot, 1.0f);
        if (_showcaseHeaderBlock != null)
            SetControlAlpha(_showcaseHeaderBlock, 0.0f);
        foreach (var card in _showcaseCards)
        {
            bool boss = ThisEvent.IsBossRelicChoice;
            card.CardRoot.Position = boss ? new Vector2(0, -56) : new Vector2(0, 32);
            card.CardRoot.Scale = boss ? new Vector2(0.93f, 1.02f) : Vector2.One;
            SetControlAlpha(card.CardRoot, 0.0f);
        }

        var tween = CreateTween();
        tween.SetParallel(true);
        tween.SetEase(Tween.EaseType.Out);
        tween.SetTrans(Tween.TransitionType.Cubic);

        tween.TweenProperty(Background, "modulate:a", 1.0f, IntroDuration(0.28f));
        if (_starterFlow != null)
            tween.TweenProperty(_starterFlow, "shader_parameter/reveal", 1f, IntroDuration(.86f)).From(0f);

        if (_showcaseHeaderBlock != null)
        {
            tween
                .TweenProperty(_showcaseHeaderBlock, "modulate:a", 1.0f, IntroDuration(0.26f))
                .SetDelay(IntroDuration(0.06f));
        }

        for (int i = 0; i < _showcaseCards.Count; i++)
        {
            var card = _showcaseCards[i];
            float side = i - (_showcaseCards.Count - 1) * .5f;
            float delay = IntroDuration(ThisEvent.IsStarterBonus ? .085f + Mathf.Abs(side) * .105f : .12f + i * .07f);
            if (ThisEvent.IsStarterBonus)
            {
                // Only the artwork unfolds; labels never travel across one another.
                tween.TweenProperty(card.IconAnchor, "position:x", 15f, IntroDuration(.71f))
                    .From(15f - side * 182f).SetDelay(delay).SetTrans(Tween.TransitionType.Quint);
                tween.TweenMethod(Callable.From<float>(card.Sculpture.SetUnfold), 0f, 1f, IntroDuration(.82f))
                    .SetDelay(delay).SetTrans(Tween.TransitionType.Quart);
            }
            float targetAlpha = card.IsDisabled ? 0.82f : 1.0f;
            tween
                .TweenProperty(card.CardRoot, "position", Vector2.Zero, IntroDuration(0.52f))
                .SetDelay(delay)
                .SetTrans(Tween.TransitionType.Quint);
            tween
                .TweenProperty(card.CardRoot, "scale", Vector2.One, IntroDuration(0.30f))
                .SetDelay(delay);
            tween
                .TweenProperty(card.CardRoot, "modulate:a", targetAlpha, IntroDuration(0.24f))
                .SetDelay(delay);
            tween.TweenProperty(card.Foil, "shader_parameter/impact", 1f, IntroDuration(0.54f))
                .From(0f).SetDelay(delay);
        }

        await ToSignal(tween, Tween.SignalName.Finished);
        _isTransitioning = false;
        RestoreShowcaseFocus();
    }

    private async Task PlayShowcaseDisassembleAnimationAsync()
    {
        var tween = CreateTween();
        tween.SetParallel(true);
        tween.SetEase(Tween.EaseType.In);
        tween.SetTrans(Tween.TransitionType.Cubic);

        if (_showcaseHeaderBlock != null)
            tween.TweenProperty(_showcaseHeaderBlock, "modulate:a", 0.0f, 0.18f);

        for (int i = 0; i < _showcaseCards.Count; i++)
        {
            var card = _showcaseCards[i];
            card.HoverTween?.Kill();
            tween.TweenProperty(card.CardRoot, "position:y", 22f, 0.22f).SetDelay(i * 0.025f);
            tween.TweenProperty(card.CardRoot, "modulate:a", 0.0f, 0.20f).SetDelay(i * 0.025f);
        }

        if (Background != null)
            tween.TweenProperty(Background, "modulate:a", 0.0f, 0.24f).SetDelay(0.06f);
        tween.TweenProperty(this, "modulate:a", 0.0f, 0.26f).SetDelay(0.08f);

        await ToSignal(tween, Tween.SignalName.Finished);
    }
}
