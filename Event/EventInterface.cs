using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Godot;

public partial class EventInterface : Control
{
    private const int EventResourceRandomSalt = unchecked((int)0x75a0f19b);
    private const int MinRelicLifeCostPercent = 8;
    private const int MaxRelicLifeCostPercent = 20;
    private int _relicLifeCostPercent;
    private const float OptionPressPulseDuration = 0.11f;
    private const float OutcomeOverlayFadeDuration = 0.16f;
    private const float OutcomeBannerEnterDuration = 0.22f;
    private const float OutcomeOverlayDismissDuration = 0.12f;

    [Export(PropertyHint.Range, "0.2,4.0,0.05,or_greater")]
    public float IntroAnimationSpeed = 1.0f;

    private Control OptionsTitle => field ??= GetNode<Control>("Frame/OptionsTitle");
    private Control OptionsContainer => field ??= GetNode<Control>("Frame/Options");
    private Label TitleLabel => field ??= GetNode<Label>("Frame/Title");
    private RichTextLabel StoryText =>
        field ??= GetNode<RichTextLabel>("Frame/ContentGroup/StoryText");
    private ColorRect Background => field ??= GetNode<ColorRect>("BG");
    private Label HeaderTitle => field ??= GetNode<Label>("Frame/HeaderBar/HeaderTitle");
    private Control EventFrame => field ??= GetNode<Control>("Frame");
    private ColorRect Horizon => field ??= GetNode<ColorRect>("Frame/Horizon");
    private Control Divider => field ??= GetNode<Control>("Frame/Divider");
    private Control ContentRow => field ??= GetNode<Control>("Frame/ContentGroup");
    private Tip OptionTooltip => field ??= GetTree().Root.GetNodeOrNull<Tip>("TipLayer/EventTip");
    private TargetSelectOverlay TargetSelectOverlay =>
        field ??= GetNode<TargetSelectOverlay>("Frame/TargetSelectOverlay");
    private Control OutcomeOverlay => field ??= GetNodeOrNull<Control>("Frame/OutcomeOverlay");
    private Control OutcomeBanner => field ??= GetNodeOrNull<Control>("Frame/OutcomeOverlay/Banner");
    private RichTextLabel OutcomeText =>
        field ??= GetNodeOrNull<RichTextLabel>("Frame/OutcomeOverlay/Banner/OutcomeText");

    private IReadOnlyList<Button> OptionButtons =>
        field ??= OptionsContainer.GetChildren().OfType<Button>().ToArray();

    public GameEvent ThisEvent;
    public LevelNode WhichNode;
    internal Action<RelicID> PracticeRelicSelected { get; set; }

    private bool _isTransitioning;
    private bool _assembled;
    private bool _isShowingOutcomeOverlay;
    private bool _optionSelectionLocked;
    private string[] _optionTipTexts = Array.Empty<string>();
    private EventOption _pendingTargetOption;
    private EventOption _pendingRestSingleHealOption;
    private EventOption _pendingCardOption;
    private TaskCompletionSource<bool> _outcomeDismissSource;
    private Vector2 _outcomeBannerBasePosition;
    private bool _outcomeBannerBasePositionCached;
    private readonly Dictionary<EventOption, int> _electricityRolls = new();
    private readonly Dictionary<EventOption, int> _partyHealPercentRolls = new();
    private readonly Dictionary<EventOption, int> _propertyChangeCostRolls = new();
    private readonly Dictionary<EventOption, RelicID?> _relicRewardRolls = new();
    private EventCardSelectOverlay _cardSelectOverlay;
    private Random _resourceRandom;
    private List<string> _pendingStarterBonusTalentCharacterNames;
    private int _fallbackLeaveOptionIndex = -1;

    private readonly struct AppliedResourceChanges(int partyHealPercent, int electricityChange, int propertyChangeElectricityCost = 0)
    {
        public int PartyHealPercent { get; } = partyHealPercent;
        public int ElectricityChange { get; } = electricityChange;
        public int PropertyChangeElectricityCost { get; } = propertyChangeElectricityCost;
        public bool HasAny => PartyHealPercent != 0 || ElectricityChange != 0 || PropertyChangeElectricityCost != 0;
    }

    private float IntroSpeed => MathF.Max(0.05f, IntroAnimationSpeed);
    private float IntroDuration(float baseSeconds) => baseSeconds / IntroSpeed;

    public override void _Ready()
    {
        if (PracticeRelicSelected == null)
            EnsureTipLayer();
        Resized += FitEventFrame;
        TargetSelectOverlay.Visible = false;
        if (OutcomeOverlay != null)
        {
            OutcomeOverlay.Visible = false;
            SetControlAlpha(OutcomeOverlay, 0.0f);
            OutcomeOverlay.GuiInput += OnOutcomeOverlayGuiInput;
        }
        BindOptionButtons();
        TargetSelectOverlay.CharacterSelected += OnTargetCharacterSelected;
        TargetSelectOverlay.SelectionCanceled += OnTargetSelectionCanceled;
        EnsureCardSelectOverlay();
        _resourceRandom = CreateResourceRandom();
        ApplyEventData(ThisEvent ?? GameEvent.Catalog?.FirstOrDefault());
        CallDeferred(nameof(StartAnimation));
    }

    public override void _ExitTree()
    {
        TargetSelectOverlay.CharacterSelected -= OnTargetCharacterSelected;
        TargetSelectOverlay.SelectionCanceled -= OnTargetSelectionCanceled;
        if (_cardSelectOverlay != null)
        {
            _cardSelectOverlay.CardSelected -= OnCardSelected;
            _cardSelectOverlay.SelectionCanceled -= OnCardSelectionCanceled;
        }
        if (OutcomeOverlay != null)
            OutcomeOverlay.GuiInput -= OnOutcomeOverlayGuiInput;
        _outcomeDismissSource?.TrySetResult(false);
        _outcomeDismissSource = null;
        ClearChoiceShowcase();
    }

    public async void StartAnimation()
    {
        if (_assembled)
            return;
        _assembled = true;
        if (IsChoiceShowcaseEvent) await PlayShowcaseAssembleAnimationAsync();
        else await ShowEncounterAsync();
    }

    public void ApplyEventData(GameEvent gameEvent)
    {
        ThisEvent = gameEvent;
        _optionSelectionLocked = false;
        _fallbackLeaveOptionIndex = -1;
        if (ThisEvent == null)
            return;

        if (TitleLabel != null && !string.IsNullOrWhiteSpace(ThisEvent.EventName))
            TitleLabel.Text = ThisEvent.EventName;
        HeaderTitle.Text = ThisEvent.IsStarterBonus ? "启程"
            : ThisEvent.IsBossRelicChoice ? "区域奖励"
            : ThisEvent.IsRestSite ? I18n.Tr("ui.event.rest", "休憩")
            : ThisEvent.IsTreasureChest ? I18n.Tr("ui.event.treasure", "补给")
            : I18n.Tr("ui.event.voyage", "航程事件");
        if (StoryText != null && !string.IsNullOrWhiteSpace(ThisEvent.Text))
            StoryText.Text = ThisEvent.Text;

        var options = ThisEvent.Options ?? Array.Empty<EventOption>();
        RollOptionResourceRewards(options);
        _optionTipTexts = new string[options.Length];
        bool hasUsableOption = false;
        for (int i = 0; i < OptionButtons.Count; i++)
        {
            var button = OptionButtons[i];
            bool exists = i < options.Length;
            button.Visible = exists;
            bool canUse = exists && CanUseOption(options[i]);
            hasUsableOption |= canUse;
            button.Disabled = _optionSelectionLocked || !exists || !canUse;
            if (exists)
            {
                button.Text = string.IsNullOrWhiteSpace(options[i].Text)
                    ? $"选项 {i + 1}"
                    : options[i].Text;
                _optionTipTexts[i] = BuildOptionTipText(
                    options[i],
                    GetRolledElectricityChange(options[i]),
                    GetRolledPartyHealPercent(options[i]),
                    GetRolledPropertyChangeCost(options[i]),
                    GetRolledRelicReward(options[i]),
                    WhichNode,
                    _relicLifeCostPercent
                );
            }
        }

        if (!IsChoiceShowcaseEvent && !IsEmptyCache && options.Length > 0 && !hasUsableOption && OptionButtons.Count > 0)
        {
            _fallbackLeaveOptionIndex = 0;
            var leaveButton = OptionButtons[_fallbackLeaveOptionIndex];
            leaveButton.Visible = true;
            leaveButton.Disabled = _optionSelectionLocked;
            leaveButton.Text = I18n.Tr("ui.event.leave", "离开");
            if (_optionTipTexts.Length > 0)
                _optionTipTexts[0] = I18n.Tr(
                    "ui.event.no_available_choices",
                    "当前没有可执行的选项。离开不会完成该节点。"
                );
        }

        SyncChoiceShowcaseMode();
        ConfigureEncounter();
    }

    private void BindOptionButtons()
    {
        for (int i = 0; i < OptionButtons.Count; i++)
        {
            int capturedIndex = i;
            OptionButtons[i].Pressed += () => OnOptionPressed(capturedIndex);
            BindChoiceFeedback(OptionButtons[i], capturedIndex);
        }
    }

    private void LockOptionSelection()
    {
        _optionSelectionLocked = true;
        foreach (Button button in OptionButtons)
        {
            if (GodotObject.IsInstanceValid(button))
                button.Disabled = true;
        }
        if (IsChoiceShowcaseEvent)
            SyncShowcaseCardsLockState(true);
    }

    private void UnlockOptionSelection()
    {
        _optionSelectionLocked = false;
        var options = ThisEvent?.Options ?? Array.Empty<EventOption>();
        for (int i = 0; i < OptionButtons.Count; i++)
        {
            Button button = OptionButtons[i];
            if (!GodotObject.IsInstanceValid(button))
                continue;

            bool canUse = i < options.Length && CanUseOption(options[i]);
            if (i == _fallbackLeaveOptionIndex)
                canUse = true;
            button.Disabled = !canUse;
        }
        if (IsChoiceShowcaseEvent)
            SyncShowcaseCardsLockState(false);
    }


    private async void OnOptionPressed(int optionIndex)
    {
        if (
            _isTransitioning
            || _optionSelectionLocked
            || _isShowingOutcomeOverlay
            || TargetSelectOverlay.Visible
            || (_cardSelectOverlay?.Visible == true)
            || ThisEvent?.Options == null
        )
            return;
        if ((uint)optionIndex >= (uint)ThisEvent.Options.Length)
            return;

        HideOptionTip();
        if (optionIndex == _fallbackLeaveOptionIndex)
        {
            await PlayCloseAnimationAsync(false);
            return;
        }

        if (IsEmptyCache)
        {
            await PlayCloseAnimationAsync(true);
            return;
        }
        var option = ThisEvent.Options[optionIndex];
        if (option == null)
            return;
        if (!CanUseOption(option))
            return;

        Button optionButton = optionIndex < OptionButtons.Count ? OptionButtons[optionIndex] : null;
        Vector2 clickPosition = (IsChoiceShowcaseEvent ? GetShowcaseCardIconCenter(optionIndex) : null)
            ?? GetViewport()?.GetMousePosition()
            ?? optionButton?.GetGlobalRect().GetCenter()
            ?? Vector2.Zero;
        LockOptionSelection();
        if (IsChoiceShowcaseEvent)
            await PlayShowcaseCardPressFeedbackAsync(optionIndex);
        else if (optionButton != null)
            await PlayOptionPressFeedbackAsync(optionButton);

        // Practice only returns a selection. Never run the campaign grant or checkpoint path.
        if (ThisEvent.IsBossRelicChoice && PracticeRelicSelected != null) {
            if (GetRolledRelicReward(option) is RelicID selected)
                PracticeRelicSelected(selected);
            QueueFree();
            return;
        }

        if (option.PropertyChange != null && option.PropertyChange.Count > 0)
        {
            if (option.RandomChange)
            {
                int randomIndex = PickRandomPlayerIndex();
                if (randomIndex >= 0)
                {
                    ApplyPropertyChangesToPlayer(randomIndex, option.PropertyChange);
                    RefreshPartyLifeResource();
                    ShowPropertyHint(randomIndex, option.PropertyChange, true);
                }

                await ResolveOptionOutcomeAsync(option, randomIndex, true);
                return;
            }

            ShowTargetSelection(option);
            return;
        }

        if (option.RequiresCardSelection)
        {
            ShowCardSelection(option);
            return;
        }

        if (option.ActionType == EventOptionActionType.RestSingleHeal)
        {
            ShowRestSingleHealTargetSelection(option);
            return;
        }

        if (
            option.ActionType == EventOptionActionType.StarterBonus
            && option.StarterBonusOption == StarterBonusOption.TransformTwoCards
        )
        {
            _ = RunStarterBonusCardSelectionAsync(option);
            return;
        }

        string actionOutcomeText = ApplyImmediateOptionAction(option);
        _ = PlayOptionResourceAcquireAnimationAsync(option, clickPosition);
        await ResolveOptionOutcomeAsync(option, actionOutcomeText: actionOutcomeText);
    }

    private void ShowTargetSelection(EventOption option)
    {
        _pendingTargetOption = option;
        var players = GameInfo.PlayerCharacters ?? Array.Empty<PlayerInfoStructure>();
        TargetSelectOverlay.ShowSelection(players, "请选择一名角色作为该选项的目标");
    }

    private void ShowRestSingleHealTargetSelection(EventOption option)
    {
        _pendingRestSingleHealOption = option;
        var players = GameInfo.PlayerCharacters ?? Array.Empty<PlayerInfoStructure>();
        TargetSelectOverlay.ShowSelection(
            players,
            I18n.Tr("ui.rest.single_heal_selection_hint", "请选择要回复生命的角色")
        );
    }

    private void HideTargetSelection()
    {
        _pendingTargetOption = null;
        _pendingRestSingleHealOption = null;
        TargetSelectOverlay.HideSelection();
    }

    private EventCardSelectOverlay EnsureCardSelectOverlay()
    {
        if (_cardSelectOverlay != null && GodotObject.IsInstanceValid(_cardSelectOverlay))
            return _cardSelectOverlay;

        _cardSelectOverlay = GetNodeOrNull<EventCardSelectOverlay>("CardSelectOverlay");
        if (_cardSelectOverlay == null)
        {
            _cardSelectOverlay = new EventCardSelectOverlay { Name = "CardSelectOverlay" };
            AddChild(_cardSelectOverlay);
            MoveChild(_cardSelectOverlay, GetChildCount() - 1);
        }

        _cardSelectOverlay.CardSelected -= OnCardSelected;
        _cardSelectOverlay.SelectionCanceled -= OnCardSelectionCanceled;
        _cardSelectOverlay.CardSelected += OnCardSelected;
        _cardSelectOverlay.SelectionCanceled += OnCardSelectionCanceled;
        return _cardSelectOverlay;
    }

    private async Task RunStarterBonusCardSelectionAsync(EventOption option)
    {
        if (option == null || !CanUseOption(option))
            return;

        var overlay = EnsureCardSelectOverlay();
        MoveChild(overlay, GetChildCount() - 1);

        var entries = BuildSelectableCardEntries(EventOptionActionType.TransformCard);
        string hint = I18n.Tr(
            "starter_bonus.transform_two_cards.selection_hint",
            "请选择要变化的卡牌"
        );
        IReadOnlyList<EventCardSelection> selections = await overlay.SelectManyAsync(
            entries,
            hint,
            GameInfo.TransformTwoCardsCount
        );

        if (selections == null || selections.Count == 0)
        {
            UnlockOptionSelection();
            return;
        }

        overlay.DetachSelectionCardsForDeckOperations(this, selections);
        overlay.HideSelection();

        string transformOutcome = await ApplyStarterBonusTransformCardsAsync(selections);
        ApplyStarterBonusOption(option);
        await ResolveOptionOutcomeAsync(option, actionOutcomeText: transformOutcome);
    }

    private async Task<string> ApplyStarterBonusTransformCardsAsync(
        IReadOnlyList<EventCardSelection> selections
    )
    {
        if (selections == null || selections.Count == 0)
            return string.Empty;

        _resourceRandom ??= CreateResourceRandom();
        var requests = selections
            .Select(selection => new TransformDeckCardRequest(
                selection.PlayerIndex,
                selection.SkillId,
                selection.SourceCard,
                selection.Snapshot
            ))
            .ToArray();
        IReadOnlyList<BattleReadyDeckOperationResult> results = await BattleReady.TransformDeckCardsAsync(
            this,
            requests,
            _resourceRandom
        );
        return string.Join(
            "\n",
            results
                .Select(result => result.Message)
                .Where(message => !string.IsNullOrWhiteSpace(message))
        );
    }

    private void ShowCardSelection(EventOption option)
    {
        _pendingCardOption = option;
        var overlay = EnsureCardSelectOverlay();
        MoveChild(overlay, GetChildCount() - 1);
        overlay.ShowSelection(
            BuildSelectableCardEntries(option.ActionType),
            GetCardSelectionHint(option.ActionType)
        );
    }

    private void HideCardSelection()
    {
        _pendingCardOption = null;
        _cardSelectOverlay?.HideSelection();
    }

    private void OnTargetSelectionCanceled()
    {
        _pendingTargetOption = null;
        _pendingRestSingleHealOption = null;
        UnlockOptionSelection();
    }

    private void OnCardSelectionCanceled()
    {
        _pendingCardOption = null;
        UnlockOptionSelection();
    }

    private async void OnTargetCharacterSelected(int index)
    {
        if (_pendingRestSingleHealOption != null)
        {
            if (!IsValidPlayerIndex(index))
                return;

            EventOption restOption = _pendingRestSingleHealOption;
            HideTargetSelection();
            string actionOutcomeText = ApplyRestSingleHeal(index);
            await ResolveOptionOutcomeAsync(restOption, index, actionOutcomeText: actionOutcomeText);
            return;
        }

        if (_pendingTargetOption == null)
            return;
        if (!IsValidPlayerIndex(index))
            return;

        var option = _pendingTargetOption;
        HideTargetSelection();
        ApplyPropertyChangesToPlayer(index, option.PropertyChange);
        RefreshPartyLifeResource();
        ShowPropertyHint(index, option.PropertyChange, false);
        await ResolveOptionOutcomeAsync(option, index, false);
    }

    private async void OnCardSelected(EventCardSelection selection)
    {
        if (_pendingCardOption == null)
            return;

        var option = _pendingCardOption;
        if (option.ActionType == EventOptionActionType.TransformCard)
        {
            var overlay = EnsureCardSelectOverlay();
            overlay.DetachSelectionCardsForDeckOperations(this, new[] { selection });
            HideCardSelection();
        }

        string actionOutcomeText = await ApplyCardOptionActionAsync(option, selection);
        if (option.ActionType != EventOptionActionType.TransformCard)
            HideCardSelection();
        await ResolveOptionOutcomeAsync(option, actionOutcomeText: actionOutcomeText);
    }

    private void RefreshPartyLifeResource()
    {
        GetTree()?.Root.GetNodeOrNull<Map>("/root/Map")?.PlayerResourceState?.RefreshPartyLifeResource();
    }

    private static bool IsValidPlayerIndex(int index)
    {
        var players = GameInfo.PlayerCharacters;
        return players != null && (uint)index < (uint)players.Length;
    }

    private static void ApplyPropertyChangesToPlayer(
        int playerIndex,
        Dictionary<PropertyType, int> changes
    )
    {
        if (!IsValidPlayerIndex(playerIndex))
            return;
        if (changes == null || changes.Count == 0)
            return;

        var info = GameInfo.PlayerCharacters[playerIndex];
        foreach (var kv in changes)
        {
            switch (kv.Key)
            {
                case PropertyType.Power:
                    info.Power += kv.Value;
                    break;
                case PropertyType.Survivability:
                    info.Survivability += kv.Value;
                    break;
                case PropertyType.MaxLife:
                    info.LifeMax += kv.Value;
                    info.LifeMax = Math.Max(1, info.LifeMax);
                    info.Life = Math.Clamp(info.Life, 0, info.LifeMax);
                    info.LifeInitialized = true;
                    break;
            }
        }
        GameInfo.PlayerCharacters[playerIndex] = info;
    }

    private int PickRandomPlayerIndex()
    {
        var players = GameInfo.PlayerCharacters;
        if (players == null || players.Length == 0)
            return -1;
        _resourceRandom ??= CreateResourceRandom();
        return _resourceRandom.Next(players.Length);
    }

    private void RollOptionResourceRewards(EventOption[] options)
    {
        _electricityRolls.Clear();
        _partyHealPercentRolls.Clear();
        _propertyChangeCostRolls.Clear();
        _relicRewardRolls.Clear();
        _relicLifeCostPercent = 0;
        if (options == null)
            return;

        foreach (var option in options)
        {
            if (option?.HasElectricityChange == true)
                _electricityRolls[option] = option.RollElectricityChange(_resourceRandom);
            if (option?.HasPartyHealPercent == true)
                _partyHealPercentRolls[option] = option.RollPartyHealPercent(_resourceRandom);
            if (option?.HasPropertyChangeElectricityCost == true)
                _propertyChangeCostRolls[option] = option.RollPropertyChangeElectricityCost(_resourceRandom);
            if (option?.ActionType == EventOptionActionType.GainRelic) {
                _relicRewardRolls[option] = RollRelicReward(option);
                if (!ThisEvent.IsTreasureChest && !ThisEvent.IsBossRelicChoice && _relicLifeCostPercent == 0)
                    _relicLifeCostPercent = _resourceRandom.Next(MinRelicLifeCostPercent, MaxRelicLifeCostPercent + 1);
            }
        }
    }

    private int GetRolledElectricityChange(EventOption option)
    {
        if (option == null)
            return 0;
        if (_electricityRolls.TryGetValue(option, out int value))
            return value;
        _resourceRandom ??= CreateResourceRandom();
        return option.RollElectricityChange(_resourceRandom);
    }

    private int GetRolledPartyHealPercent(EventOption option)
    {
        if (option == null)
            return 0;
        if (_partyHealPercentRolls.TryGetValue(option, out int value))
            return value;
        _resourceRandom ??= CreateResourceRandom();
        return option.RollPartyHealPercent(_resourceRandom);
    }

    private int GetRolledPropertyChangeCost(EventOption option)
    {
        if (option == null)
            return 0;
        if (_propertyChangeCostRolls.TryGetValue(option, out int value))
            return value;
        _resourceRandom ??= CreateResourceRandom();
        return option.RollPropertyChangeElectricityCost(_resourceRandom);
    }

    private RelicID? GetRolledRelicReward(EventOption option)
    {
        if (option == null || option.ActionType != EventOptionActionType.GainRelic)
            return null;
        if (_relicRewardRolls.TryGetValue(option, out RelicID? relicId))
            return relicId;

        _resourceRandom ??= CreateResourceRandom();
        relicId = RollRelicReward(option);
        _relicRewardRolls[option] = relicId;
        return relicId;
    }

    private RelicID? RollRelicReward(EventOption option)
    {
        if (option?.RelicReward != null)
            return option.RelicReward.Value;

        return GameInfo.GetEventRelicOffer(WhichNode);
    }

    private bool CanUseOption(EventOption option)
    {
        if (option == null)
            return false;

        if (option.ElectricityChange < 0 && GameInfo.ElectricityCoin < -option.ElectricityChange)
            return false;

        if (option.PropertyChange != null && option.PropertyChange.Count > 0)
        {
            int cost = GetRolledPropertyChangeCost(option);
            if (GameInfo.ElectricityCoin < cost)
                return false;
        }
        else if (
            option.ActionType == EventOptionActionType.StarterBonus
            && option.HasPropertyChangeElectricityCost
        )
        {
            int cost = GetRolledPropertyChangeCost(option);
            if (cost > 0 && GameInfo.ElectricityCoin < cost)
                return false;
        }

        return option.ActionType switch
        {
            EventOptionActionType.CopyCard
            or EventOptionActionType.TransformCard
            or EventOptionActionType.RemoveCard => BuildSelectableCardEntries(option.ActionType).Any(),
            EventOptionActionType.GainRelic => GetRolledRelicReward(option).HasValue,
            EventOptionActionType.GainTalentPoint => HasTalentPointCandidate(),
            EventOptionActionType.RestHeal => true,
            EventOptionActionType.RestSingleHeal => true,
            EventOptionActionType.StarterBonus => CanUseStarterBonusOption(option),
            _ => true,
        };
    }

    private static bool CanUseStarterBonusOption(EventOption option)
    {
        return option?.StarterBonusOption switch
        {
            StarterBonusOption.RandomTalentPoints =>
                GameInfo.PreviewStarterBonusTalentPointReward().Granted,
            StarterBonusOption.TransformTwoCards =>
                CountTransformableDeckCards() >= GameInfo.TransformTwoCardsCount,
            _ => true,
        };
    }

    private static int CountTransformableDeckCards()
    {
        var players = GameInfo.PlayerCharacters ?? Array.Empty<PlayerInfoStructure>();
        return GameInfo
            .BuildSelectableDeckCardEntries()
            .Count(entry =>
                entry.PlayerIndex >= 0
                && entry.PlayerIndex < players.Length
                && BattleReady.CanTransformDeckCard(players[entry.PlayerIndex], entry.SkillId)
            );
    }

    private Random CreateResourceRandom()
    {
        return GameInfo.CreateRunRng(WhichNode, EventResourceRandomSalt);
    }

    private List<EventCardSelectionEntry> BuildSelectableCardEntries(
        EventOptionActionType actionType
    )
    {
        if (actionType != EventOptionActionType.TransformCard)
            return GameInfo.BuildSelectableDeckCardEntries();

        var entries = GameInfo.BuildSelectableDeckCardEntries();
        var players = GameInfo.PlayerCharacters ?? Array.Empty<PlayerInfoStructure>();
        return entries
            .Where(entry =>
                entry.PlayerIndex >= 0
                && entry.PlayerIndex < players.Length
                && BattleReady.CanTransformDeckCard(players[entry.PlayerIndex], entry.SkillId)
            )
            .ToList();
    }

    private static string GetCardSelectionHint(EventOptionActionType actionType)
    {
        return actionType switch
        {
            EventOptionActionType.CopyCard => "请选择要复制的卡牌",
            EventOptionActionType.TransformCard => "请选择要变化的卡牌",
            EventOptionActionType.RemoveCard => "请选择要删除的卡牌",
            _ => "请选择一张卡牌",
        };
    }

    private static string DescribePartyTraining(EventOption option) =>
        option.ActionType == EventOptionActionType.PartyPower
            ? $"全队{Skill.GetPropertyLabel(PropertyType.Power)} +1"
            : $"全队生命上限 +{EventOption.PartyVitalityGain}，并恢复等量生命";

    private string ApplyImmediateOptionAction(EventOption option)
    {
        if (option?.ActionType == EventOptionActionType.PartyVitality) {
            GameInfo.AdjustPartyMaxLife(EventOption.PartyVitalityGain, recoverByAppliedIncrease: true);
            RefreshPartyLifeResource();
            return DescribePartyTraining(option);
        }
        if (option?.ActionType == EventOptionActionType.PartyPower) {
            var players = GameInfo.PlayerCharacters;
            for (int i = 0; i < players.Length; i++) players[i].Power++;
            return DescribePartyTraining(option);
        }
        if (option?.CoinRule == EventCoinRule.BlackBox)
            return GetRolledElectricityChange(option) == EventOption.BeaconReward
                ? "坐标尽头只有一枚信标。救援站付了回收费。"
                : "信标亮起，失踪船队的呼号一个接一个地传了回来。";

        return option?.ActionType switch
        {
            EventOptionActionType.GainRelic => GrantRelicReward(option),
            EventOptionActionType.GainTalentPoint => GrantTalentPointReward(option),
            EventOptionActionType.RestHeal => ApplyRestHeal(),
            EventOptionActionType.RestMaxLife => ApplyRestMaxLife(),
            EventOptionActionType.StarterBonus => ApplyStarterBonusOption(option),
            _ => string.Empty,
        };
    }

    private Task PlayOptionResourceAcquireAnimationAsync(EventOption option, Vector2 sourcePosition)
    {
        var resourceState = GetResourceState();
        if (option == null || resourceState == null)
            return Task.CompletedTask;

        RelicID? relicId = option.ActionType == EventOptionActionType.GainRelic
            ? GetRolledRelicReward(option)
            : option.ActionType == EventOptionActionType.StarterBonus
                ? option.StarterBonusOption switch
                {
                    StarterBonusOption.Blessing => RelicID.Blessing,
                    StarterBonusOption.RandomRelic => GameInfo.LastStarterBonusGrantedRelic,
                    _ => null,
                }
                : null;

        return relicId.HasValue
            ? resourceState.PlayRelicAcquireAnimationAsync(relicId.Value, sourcePosition)
            : Task.CompletedTask;
    }

    private string ApplyRestSingleHeal(int playerIndex)
    {
        int percent = (int)Math.Round(LevelProgress.RestSingleHealPercent * 100f);
        string name = GetPlayerDisplayName(playerIndex);
        int healed = GameInfo.HealPlayerByMaxLifePercent(
            playerIndex,
            LevelProgress.RestSingleHealPercent
        );
        GameInfo.AppendActiveLevelNodeNote(
            I18n.Format(
                "ui.rest.history_single_heal",
                "选择：{name} 恢复 {percent}% 生命",
                ("name", name),
                ("percent", percent)
            )
        );
        RefreshPartyLifeResource();
        return I18n.Format(
            "ui.rest.single_heal_description",
            "[b]{name}[/b]\n恢复 [color=#7dffb0]{percent}%[/color] 最大生命（+{healed}）。",
            ("name", name),
            ("percent", percent),
            ("healed", healed)
        );
    }

    private static string DescribeRestMaxLife() => I18n.Format(
        "ui.rest.max_life_description",
        "全队每人生命上限 +{amount}，不恢复生命。",
        ("amount", LevelProgress.RestMaxLifeGain)
    );

    private string ApplyRestMaxLife() {
        GameInfo.AdjustPartyMaxLife(LevelProgress.RestMaxLifeGain, recoverByAppliedIncrease: false);
        RefreshPartyLifeResource();
        string result = DescribeRestMaxLife();
        GameInfo.AppendActiveLevelNodeNote(result);
        return result;
    }

    private string ApplyRestHeal()
    {
        int percent = (int)Math.Round(LevelProgress.RestHealPercent * 100f);
        GameInfo.AppendActiveLevelNodeNote(
            I18n.Format(
                "ui.rest.history_heal",
                "选择：恢复 {percent}% 生命",
                ("percent", percent)
            )
        );
        GameInfo.HealPartyByMaxLifePercent(LevelProgress.RestHealPercent);
        RefreshPartyLifeResource();
        return I18n.Format(
            "ui.rest.heal_description",
            "恢复全队 [color=#7dffb0]{percent}%[/color] 最大生命。",
            ("percent", percent)
        );
    }

    private async Task<string> ApplyCardOptionActionAsync(
        EventOption option,
        EventCardSelection selection
    )
    {
        BattleReadyDeckOperationResult result = option?.ActionType switch
        {
            EventOptionActionType.CopyCard => await BattleReady.CopyDeckCardAsync(
                this,
                selection.PlayerIndex,
                selection.SkillId,
                selection.SourceCard
            ),
            EventOptionActionType.TransformCard => await BattleReady.TransformDeckCardAsync(
                this,
                selection.PlayerIndex,
                selection.SkillId,
                selection.SourceCard,
                _resourceRandom,
                selection.Snapshot
            ),
            EventOptionActionType.RemoveCard => await BattleReady.RemoveDeckCardAsync(
                this,
                selection.PlayerIndex,
                selection.SkillId,
                selection.SourceCard
            ),
            _ => default,
        };

        return result.Message ?? string.Empty;
    }

    private string ApplyStarterBonusOption(EventOption option)
    {
        var choice = option?.StarterBonusOption ?? StarterBonusOption.None;
        if (choice == StarterBonusOption.None)
            return string.Empty;

        var resourceState = GetResourceState();
        if (choice == StarterBonusOption.Blessing && resourceState != null)
        {
            Relic.RelicAdd(resourceState, RelicID.Blessing);
            GameInfo.SelectedStarterBonus = StarterBonusOption.Blessing;
            GameInfo.PendingStarterBonusChoice = false;
        }
        else
        {
            GameInfo.ApplyStarterBonus(choice);
            if (
                choice == StarterBonusOption.RandomRelic
                && resourceState != null
                && GameInfo.LastStarterBonusGrantedRelic.HasValue
            )
            {
                Relic.RelicAdd(resourceState, GameInfo.LastStarterBonusGrantedRelic.Value);
            }

            if (choice == StarterBonusOption.RandomTalentPoints)
                return BuildStarterBonusTalentOutcomeText(GameInfo.LastStarterBonusTalentGrantResult);
        }

        return string.Empty;
    }

    private string BuildStarterBonusTalentOutcomeText(StarterBonusTalentPointResult result)
    {
        if (!result.Granted || result.CharacterNames.Length == 0)
            return "没有可获得天赋点的角色";

        _pendingStarterBonusTalentCharacterNames = result.CharacterNames.ToList();
        var lines = new List<string>(result.CharacterNames.Length);
        foreach (string name in result.CharacterNames)
        {
            lines.Add(
                $"[b]{name}[/b]\n天赋点 +{result.AmountPerCharacter}"
            );
        }

        return string.Join("\n\n", lines);
    }

    private string GrantRelicReward(EventOption option)
    {
        RelicID? relicId = GetRolledRelicReward(option);
        if (!relicId.HasValue)
            return "没有可获得的遗物";

        Relic.RelicAdd(GetResourceState(), relicId.Value);

        if (ThisEvent?.IsBossRelicChoice == true)
        {
            GameInfo.PendingBossRelicChoice = false;
            SaveSystem.SaveRunCheckpoint(background: false);
        }
        else if (_relicLifeCostPercent > 0)
        {
            GameInfo.DamagePartyByMaxLifePercent(_relicLifeCostPercent / 100f);
            RefreshPartyLifeResource();
        }

        string outcome = $"获得遗物：[b]{Relic.Create(relicId.Value).RelicName}[/b]";
        if (_relicLifeCostPercent > 0)
        {
            outcome += $"\n[color=#ff6b6b]全队扣除{_relicLifeCostPercent}%最大生命[/color]";
        }

        return outcome;
    }

    private string GrantTalentPointReward(EventOption option)
    {
        var candidates = GameInfo.GetTalentPointRewardCandidateIndices();
        if (candidates.Count == 0)
            return "没有可获得天赋点的角色";

        var rng = GameInfo.CreateTalentPointRewardRng(WhichNode);
        int characterIndex = candidates[rng.Next(candidates.Count)];
        int amount = Math.Max(1, option?.TalentPointAmount ?? 1);
        var players = GameInfo.PlayerCharacters;
        var info = players[characterIndex];
        TalentTree.AddTalentPoints(ref info, amount);
        players[characterIndex] = info;
        GameInfo.PlayerCharacters = players;

        string name = GetPlayerDisplayName(characterIndex);
        return $"[b]{name}[/b]\n天赋点 +{amount}";
    }

    private static bool HasTalentPointCandidate() => GameInfo.GetTalentPointRewardCandidateIndices().Count > 0;

    private PlayerResourceState GetResourceState()
    {
        return GetTree()?.Root.GetNodeOrNull<PlayerResourceState>("Map/PlayerResourceState")
            ?? GetTree()?.Root.GetNodeOrNull<PlayerResourceState>("/root/Map/PlayerResourceState");
    }

    private static string GetSkillDisplayName(SkillID skillId)
    {
        return Skill.GetSkill(skillId)?.SkillName ?? skillId.ToString();
    }

    private static string ExtractCharacterKeyFromScenePath(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
            return string.Empty;

        string[] parts = path.Split('/');
        return parts.Length >= 2 ? parts[^2] : string.Empty;
    }

    private void ShowPropertyHint(
        int playerIndex,
        Dictionary<PropertyType, int> changes,
        bool random
    )
    {
        if (!IsValidPlayerIndex(playerIndex) || changes == null || changes.Count == 0)
            return;

        var info = GameInfo.PlayerCharacters[playerIndex];
        string name = string.IsNullOrWhiteSpace(info.CharacterName)
            ? $"角色{playerIndex + 1}"
            : info.CharacterName;

        var sb = new StringBuilder();
        sb.Append($"[b]{name}[/b]");
        if (random)
            sb.Append(" [color=#ffd36b](随机)[/color]");
        sb.Append('\n');

        foreach (var kv in changes)
            sb.Append($"{Skill.GetColoredPropertyLabel(kv.Key)} {FormatSigned(kv.Value)}\n");

        BuffHintLabel.Spawn(
            this,
            GlobalFunction.ColorizeNumbers(sb.ToString().TrimEnd()),
            new Vector2(960, 640),
            randomOffset: true
        );
    }

    private async Task ResolveOptionOutcomeAsync(
        EventOption option,
        int targetIndex = -1,
        bool randomTarget = false,
        string actionOutcomeText = null
    )
    {
        var resourceChanges = ApplyResourceChanges(option);
        int propertyCost = 0;
        if (option?.HasPropertyChangeElectricityCost == true)
        {
            bool shouldCharge =
                option.PropertyChange != null && option.PropertyChange.Count > 0
                || option.ActionType == EventOptionActionType.StarterBonus;
            if (shouldCharge)
            {
                propertyCost = GetRolledPropertyChangeCost(option);
                if (propertyCost > 0)
                {
                    GameInfo.ElectricityCoin -= propertyCost;
                    resourceChanges = new AppliedResourceChanges(
                        resourceChanges.PartyHealPercent,
                        resourceChanges.ElectricityChange,
                        propertyCost
                    );
                    var resourceState = GetResourceState();
                    if (resourceState != null)
                        resourceState.ElectricityCoin = GameInfo.ElectricityCoin;
                }
            }
        }
        string outcomeText = BuildOutcomeSummaryText(
            option,
            targetIndex,
            randomTarget,
            resourceChanges,
            actionOutcomeText
        );
        if (!string.IsNullOrWhiteSpace(outcomeText) && !await ShowOutcomeOverlayAsync(outcomeText))
            return;

        if (
            option.ActionType == EventOptionActionType.StarterBonus
            && option.StarterBonusOption == StarterBonusOption.RandomTalentPoints
            && _pendingStarterBonusTalentCharacterNames is { Count: > 0 } starterTalentNames
        )
        {
            foreach (string characterName in starterTalentNames.ToArray())
            {
                var talentTreeClosed = new TaskCompletionSource<bool>();
                Reward.ShowStandaloneTalentTree(
                    this,
                    characterName,
                    onClosed: () => talentTreeClosed.TrySetResult(true)
                );
                await talentTreeClosed.Task;
            }

            _pendingStarterBonusTalentCharacterNames = null;
        }

        if (option.Exit)
            await PlayCloseAnimationAsync(true);
        else
            UnlockOptionSelection();
    }

    private async Task<bool> ShowOutcomeOverlayAsync(string text)
    {
        if (OutcomeOverlay == null || OutcomeText == null || string.IsNullOrWhiteSpace(text))
            return true;

        _outcomeDismissSource = new TaskCompletionSource<bool>();
        var dismissed = _outcomeDismissSource.Task;
        _isShowingOutcomeOverlay = true;
        OutcomeText.Text = text;
        OutcomeOverlay.Visible = true;
        SetControlAlpha(OutcomeOverlay, 0.0f);
        if (OutcomeBanner != null)
        {
            CacheOutcomeBannerBasePosition();
            OutcomeBanner.Scale = new Vector2(0.94f, 0.94f);
            OutcomeBanner.Position = _outcomeBannerBasePosition + new Vector2(0f, 28f);
            OutcomeBanner.Modulate = new Color(1.18f, 1.18f, 1.18f, 1f);
        }

        var tween = CreateTween();
        tween.SetParallel(true);
        tween.SetEase(Tween.EaseType.Out);
        tween.SetTrans(Tween.TransitionType.Cubic);
        tween.TweenProperty(OutcomeOverlay, "modulate:a", 1.0f, OutcomeOverlayFadeDuration);
        if (OutcomeBanner != null)
        {
            tween
                .TweenProperty(OutcomeBanner, "scale", Vector2.One, OutcomeBannerEnterDuration)
                .SetTrans(Tween.TransitionType.Cubic)
                .SetEase(Tween.EaseType.Out);
            tween
                .TweenProperty(OutcomeBanner, "position", _outcomeBannerBasePosition, OutcomeBannerEnterDuration)
                .SetTrans(Tween.TransitionType.Cubic)
                .SetEase(Tween.EaseType.Out);
            tween
                .TweenProperty(OutcomeBanner, "modulate", Colors.White, OutcomeBannerEnterDuration)
                .SetTrans(Tween.TransitionType.Cubic)
                .SetEase(Tween.EaseType.Out);
        }
        await ToSignal(tween, Tween.SignalName.Finished);

        // Exiting the scene completes the task with false; do not open the next reward.
        return await dismissed;
    }

    private async void DismissOutcomeOverlay()
    {
        if (!_isShowingOutcomeOverlay || OutcomeOverlay == null)
            return;

        _isShowingOutcomeOverlay = false;
        var tween = CreateTween();
        tween.SetParallel(true);
        tween.SetEase(Tween.EaseType.In);
        tween.SetTrans(Tween.TransitionType.Cubic);
        tween.TweenProperty(OutcomeOverlay, "modulate:a", 0.0f, OutcomeOverlayDismissDuration);
        if (OutcomeBanner != null)
        {
            CacheOutcomeBannerBasePosition();
            tween.TweenProperty(
                OutcomeBanner,
                "scale",
                new Vector2(0.96f, 0.96f),
                OutcomeOverlayDismissDuration
            );
            tween.TweenProperty(
                OutcomeBanner,
                "position",
                _outcomeBannerBasePosition + new Vector2(0f, 10f),
                OutcomeOverlayDismissDuration
            );
        }
        await ToSignal(tween, Tween.SignalName.Finished);

        OutcomeOverlay.Visible = false;
        if (OutcomeBanner != null)
        {
            OutcomeBanner.Position = _outcomeBannerBasePosition;
            OutcomeBanner.Scale = Vector2.One;
            OutcomeBanner.Modulate = Colors.White;
        }
        _outcomeDismissSource?.TrySetResult(true);
        _outcomeDismissSource = null;
    }

    private async Task PlayOptionPressFeedbackAsync(Button button)
    {
        if (button == null || !GodotObject.IsInstanceValid(button) || !button.IsInsideTree())
            return;

        Vector2 baseScale = button.Scale == Vector2.Zero ? Vector2.One : button.Scale;
        Color baseModulate = button.Modulate;
        button.PivotOffset = button.Size * 0.5f;
        button.Modulate = new Color(1.08f, 1.16f, 1.22f, baseModulate.A);

        Tween tween = CreateTween();
        tween.SetParallel(false);
        tween
            .TweenProperty(button, "scale", baseScale * 0.97f, OptionPressPulseDuration * 0.42f)
            .SetTrans(Tween.TransitionType.Cubic)
            .SetEase(Tween.EaseType.Out);
        tween
            .TweenProperty(button, "scale", baseScale, OptionPressPulseDuration * 0.58f)
            .SetTrans(Tween.TransitionType.Cubic)
            .SetEase(Tween.EaseType.Out);
        tween
            .TweenProperty(button, "modulate", baseModulate, OptionPressPulseDuration)
            .SetTrans(Tween.TransitionType.Cubic)
            .SetEase(Tween.EaseType.Out);

        await ToSignal(tween, Tween.SignalName.Finished);
    }

    private void CacheOutcomeBannerBasePosition()
    {
        if (_outcomeBannerBasePositionCached || OutcomeBanner == null)
            return;

        _outcomeBannerBasePosition = OutcomeBanner.Position;
        _outcomeBannerBasePositionCached = true;
    }

    private void OnOutcomeOverlayGuiInput(InputEvent inputEvent)
    {
        if (!_isShowingOutcomeOverlay)
            return;

        bool shouldDismiss =
            (inputEvent is InputEventMouseButton mouseButton
                && mouseButton.Pressed && mouseButton.ButtonIndex == MouseButton.Left)
            || (inputEvent is InputEventScreenTouch screenTouch && screenTouch.Pressed);

        if (!shouldDismiss)
            return;

        AcceptEvent();
        DismissOutcomeOverlay();
    }

    private AppliedResourceChanges ApplyResourceChanges(EventOption option)
    {
        if (option == null)
            return default;

        int electricityChange = GetRolledElectricityChange(option);
        int partyHealPercent = GetRolledPartyHealPercent(option);
        if (partyHealPercent == 0 && electricityChange == 0)
            return default;

        int previousElectricityCoin = GameInfo.ElectricityCoin;
        if (partyHealPercent > 0)
        {
            GameInfo.HealPartyByMaxLifePercent(partyHealPercent / 100f);
            GameInfo.AppendActiveLevelNodeNote($"全体恢复 {partyHealPercent}% 最大生命");
        }

        var map = GetTree().Root.GetNodeOrNull<Map>("/root/Map");
        if (map != null && map.PlayerResourceState != null)
        {
            if (partyHealPercent > 0)
                map.PlayerResourceState.RefreshPartyLifeResource();
            if (electricityChange != 0)
                map.PlayerResourceState.ElectricityCoin += electricityChange;
            return new AppliedResourceChanges(
                partyHealPercent,
                GameInfo.ElectricityCoin - previousElectricityCoin
            );
        }

        if (electricityChange != 0)
            GameInfo.ElectricityCoin += electricityChange;

        return new AppliedResourceChanges(
            partyHealPercent,
            GameInfo.ElectricityCoin - previousElectricityCoin
        );
    }


    private async Task PlayCloseAnimationAsync(bool callComplete)
    {
        if (_isTransitioning)
            return;

        _isTransitioning = true;
        HideTargetSelection();
        HideCardSelection();
        if (IsChoiceShowcaseEvent) await PlayShowcaseDisassembleAnimationAsync();
        else await HideEncounterAsync();
        if (callComplete)
        {
            WhichNode?.Completed();
            QueueFree();
            return;
        }
        else
        {
            QueueFree();
            ReleaseMapNodeLock();
        }
    }

    private void ReleaseMapNodeLock()
    {
        var levelProgress = WhichNode?.GetParent()?.GetParent<LevelProgress>();
        levelProgress?.AbandonVisit(WhichNode);
        levelProgress?.UnlockAllNodes();
    }


    private void EnsureTipLayer()
    {
        var root = GetTree().Root;
        var existingLayer = root.GetNodeOrNull<CanvasLayer>("TipLayer");

        if (existingLayer == null)
        {
            existingLayer = new CanvasLayer { Layer = 6, Name = "TipLayer" };
            root.CallDeferred(Node.MethodName.AddChild, existingLayer);
        }

        var tipScene = GD.Load<PackedScene>("res://battle/UIScene/Tip.tscn");
        if (tipScene == null)
            return;

        if (!existingLayer.HasNode("EventTip"))
        {
            var tip = tipScene.Instantiate<Tip>();
            tip.Name = "EventTip";
            tip.FollowMouse = true;
            tip.AnchorOffset = new Vector2(20f, 20f);
            existingLayer.AddChild(tip);
        }
    }

    private void ShowOptionTip(int optionIndex)
    {
        if (OptionTooltip == null || _optionTipTexts.Length == 0)
            return;
        if ((uint)optionIndex >= (uint)_optionTipTexts.Length)
            return;

        string text = _optionTipTexts[optionIndex];
        if (string.IsNullOrWhiteSpace(text))
            return;
        OptionTooltip.SetText(text);
    }

    private void HideOptionTip()
    {
        OptionTooltip?.HideTooltip();
    }

    private static string BuildOptionTipText(
        EventOption option,
        int electricityChange,
        int partyHealPercent,
        int propertyChangeCost,
        RelicID? relicReward,
        LevelNode whichNode = null,
        int costPercent = 0
    )
    {
        if (option == null)
            return string.Empty;

        var sb = new StringBuilder(128);
        sb.Append("[b]效果[/b]\n");

        bool hasAny = false;
        if (option.PropertyChange != null && option.PropertyChange.Count > 0)
        {
            sb.Append(option.RandomChange ? "目标：随机一名角色\n" : "目标：选择一名角色\n");
            foreach (var kv in option.PropertyChange)
            {
                sb.Append($"{Skill.GetColoredPropertyLabel(kv.Key)} {FormatSigned(kv.Value)}\n");
            }
            if (propertyChangeCost > 0)
            {
                sb.Append($"[color=#ff6b6b]电力币 {FormatSigned(-propertyChangeCost)}[/color]\n");
            }
            hasAny = true;
        }

        if (option.ActionType != EventOptionActionType.None)
        {
            AppendActionTipText(sb, option, relicReward, whichNode, costPercent);
            hasAny = true;
        }

        if (partyHealPercent > 0)
        {
            sb.Append($"全体恢复 {partyHealPercent}% 最大生命\n");
            hasAny = true;
        }

        if (option.CoinRule == EventCoinRule.BlackBox)
        {
            sb.AppendLine(EventOption.BlackBoxOdds);
            hasAny = true;
        }
        else if (option.HasElectricityChange)
        {
            sb.Append($"电力币 {FormatSigned(electricityChange)}\n");
            hasAny = true;
        }
        if (option.Exit)
        {
            sb.Append("事件结束\n");
            hasAny = true;
        }

        if (!hasAny)
            sb.Append("无额外效果\n");

        string text = sb.ToString().TrimEnd();
        text = GlobalFunction.ColorizeNumbers(text);
        text = GlobalFunction.ColorizeKeywords(text);
        return text;
    }

    private static void AppendActionTipText(
        StringBuilder sb,
        EventOption option,
        RelicID? relicReward,
        LevelNode whichNode = null,
        int costPercent = 0
    )
    {
        switch (option.ActionType)
        {
            case EventOptionActionType.PartyPower:
            case EventOptionActionType.PartyVitality:
                sb.AppendLine(DescribePartyTraining(option));
                break;
            case EventOptionActionType.CopyCard:
                sb.Append("复制：选择一张已拥有卡牌，获得其副本\n");
                break;
            case EventOptionActionType.TransformCard:
                sb.Append("变化：选择一张卡牌，替换为同角色随机卡牌\n");
                break;
            case EventOptionActionType.RemoveCard:
                sb.Append("删除：选择一张卡牌，从牌组移除\n");
                break;
            case EventOptionActionType.GainRelic:
                if (relicReward.HasValue)
                {
                    var relic = Relic.Create(relicReward.Value);
                    sb.Append($"获得遗物：{relic.RelicName}\n");
                    sb.Append(GlobalFunction.ColorizeNumbers(relic.RelicDescription));
                    sb.Append('\n');
                }
                else
                    sb.Append("获得遗物：无可获得遗物\n");
                if (costPercent > 0 && relicReward.HasValue)
                {
                    sb.Append($"[color=#ff6b6b]代价：全队扣除{costPercent}%最大生命[/color]\n");
                }
                break;
            case EventOptionActionType.GainTalentPoint:
                int amount = Math.Max(1, option.TalentPointAmount);
                sb.Append($"随机角色 天赋点 +{amount}\n");
                break;
            case EventOptionActionType.RestMaxLife:
                sb.AppendLine(DescribeRestMaxLife());
                break;
            case EventOptionActionType.RestHeal:
                int healPercent = (int)MathF.Round(LevelProgress.RestHealPercent * 100f);
                sb.Append(
                    I18n.Format(
                        "ui.rest.heal_description",
                        "恢复全队 [color=#7dffb0]{percent}%[/color] 最大生命。",
                        ("percent", healPercent)
                    )
                );
                sb.Append('\n');
                break;
            case EventOptionActionType.RestSingleHeal:
                int singleHealPercent = (int)MathF.Round(LevelProgress.RestSingleHealPercent * 100f);
                sb.Append(
                    I18n.Format(
                        "ui.rest.single_heal_description_tip",
                        "选择一名角色，恢复其 [color=#7dffb0]{percent}%[/color] 最大生命。",
                        ("percent", singleHealPercent)
                    )
                );
                sb.Append('\n');
                break;
            case EventOptionActionType.StarterBonus:
                AppendStarterBonusTipText(sb, option);
                break;
        }
    }

    private static void AppendStarterBonusTipText(StringBuilder sb, EventOption option)
    {
        switch (option?.StarterBonusOption ?? StarterBonusOption.None)
        {
            case StarterBonusOption.Blessing:
                var relic = Relic.Create(RelicID.Blessing);
                sb.Append(GlobalFunction.ColorizeNumbers(relic.RelicDescription));
                sb.Append('\n');
                break;
            case StarterBonusOption.ExtraBattleSkillRewards:
                sb.Append(
                    I18n.Tr(
                        "starter_bonus.extra_rewards.description",
                        "前三场战斗奖励时，额外多看一组卡牌。"
                    )
                );
                sb.Append('\n');
                break;
            case StarterBonusOption.RandomRareSkill:
                sb.Append(
                    I18n.Tr(
                        "starter_bonus.rare_skill.description",
                        "随机获得一张稀有卡牌加入牌组。"
                    )
                );
                sb.Append('\n');
                break;
            case StarterBonusOption.RandomRelic:
                sb.Append(
                    I18n.Tr(
                        "starter_bonus.random_relic.description",
                        "随机获得一件遗物。"
                    )
                );
                sb.Append('\n');
                break;
            case StarterBonusOption.RandomTalentPoints:
            {
                var preview = GameInfo.PreviewStarterBonusTalentPointReward();
                if (preview.Granted)
                {
                    string names = string.Join(
                        "、",
                        preview.CharacterNames.Where(name => !string.IsNullOrWhiteSpace(name))
                    );
                    sb.Append(
                        I18n.Format(
                            "starter_bonus.random_talent.description",
                            "随机2名队员各获得 1 个天赋点。\n预览：[color=#cfd6e6]{names}[/color]",
                            ("names", names)
                        )
                    );
                    sb.Append('\n');
                }
                else
                {
                    sb.Append("没有可获得天赋点的角色\n");
                }

                break;
            }
            case StarterBonusOption.TransformTwoCards:
                sb.Append(
                    I18n.Tr(
                        "starter_bonus.transform_two_cards.description",
                        "选择2张卡牌，各变化为同角色随机卡牌。"
                    )
                );
                sb.Append('\n');
                break;
        }

        int electricityCost = GameInfo.GetStarterBonusElectricityCost(
            option?.StarterBonusOption ?? StarterBonusOption.None
        );
        if (electricityCost > 0)
            sb.Append($"[color=#ff6b6b]电力币 {FormatSigned(-electricityCost)}[/color]\n");
    }

    private static string BuildOutcomeSummaryText(
        EventOption option,
        int targetIndex = -1,
        bool randomTarget = false,
        AppliedResourceChanges resourceChanges = default,
        string actionOutcomeText = null
    )
    {
        if (option == null)
            return string.Empty;

        var sb = new StringBuilder(128);
        bool hasAny = false;

        if (option.PropertyChange != null && option.PropertyChange.Count > 0)
        {
            string targetName = GetPlayerDisplayName(targetIndex);
            if (!string.IsNullOrWhiteSpace(targetName))
            {
                sb.Append($"[b]{targetName}[/b]");
                if (randomTarget)
                    sb.Append(" [color=#ffd36b](随机)[/color]");
                sb.Append('\n');
            }

            foreach (var kv in option.PropertyChange)
                sb.Append($"{Skill.GetColoredPropertyLabel(kv.Key)} {FormatSigned(kv.Value)}\n");

            hasAny = true;
        }

        if (!string.IsNullOrWhiteSpace(actionOutcomeText))
        {
            if (hasAny)
                sb.Append('\n');

            sb.Append(actionOutcomeText.TrimEnd());
            sb.Append('\n');
            hasAny = true;
        }

        if (resourceChanges.HasAny)
        {
            if (hasAny)
                sb.Append('\n');

            if (resourceChanges.PartyHealPercent > 0)
                sb.Append($"全体恢复 {resourceChanges.PartyHealPercent}% 最大生命\n");
            if (resourceChanges.ElectricityChange != 0)
                sb.Append($"电力币 {FormatSigned(resourceChanges.ElectricityChange)}\n");
            if (resourceChanges.PropertyChangeElectricityCost != 0)
                sb.Append($"[color=#ff6b6b]电力币 {FormatSigned(-resourceChanges.PropertyChangeElectricityCost)}[/color]\n");

            hasAny = true;
        }

        if (!hasAny)
            return string.Empty;

        string text = sb.ToString().TrimEnd();
        text = GlobalFunction.ColorizeNumbers(text);
        text = GlobalFunction.ColorizeKeywords(text);
        return text;
    }

    private static string GetPlayerDisplayName(int index)
    {
        if (!IsValidPlayerIndex(index))
            return string.Empty;

        var info = GameInfo.PlayerCharacters[index];
        return string.IsNullOrWhiteSpace(info.CharacterName) ? $"角色{index + 1}" : info.CharacterName;
    }

    private static string FormatSigned(int value)
    {
        return value >= 0 ? $"+{value}" : value.ToString();
    }


    private static void SetControlAlpha(Control control, float alpha)
    {
        if (control == null)
            return;
        control.Modulate = control.Modulate with { A = alpha };
    }
}
