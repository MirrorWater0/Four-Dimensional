using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;

public partial class Reward : CanvasLayer
{
    private static readonly PackedScene RewardScene = GD.Load<PackedScene>(
        "res://battle/UIScene/Reward/Reward.tscn"
    );
    private static readonly PackedScene SkillRewardCardScene = GD.Load<PackedScene>(
        "res://battle/UIScene/Reward/SkillCard.tscn"
    );
    private static readonly PackedScene RewardItemScene = GD.Load<PackedScene>(
        "res://battle/UIScene/Reward/RewardRow.tscn"
    );
    private static readonly PackedScene TipScene = GD.Load<PackedScene>(
        "res://battle/UIScene/Tip.tscn"
    );

    private const int ExpectedSkillSlots = GameInfo.DefaultPlayerPartySize;
    private InventoryGrid InventoryGridNode => field ??= GetNode<InventoryGrid>("Mount/Panel/List/Inventory");
    private HBoxContainer SkillRewardsContainer => field ??= GetNode<HBoxContainer>("Mount/Selection/Cards");
    private Control BG => field ??= GetNode<Control>("BG");
    private Control PanelNode => field ??= GetNode<Control>("Mount/Panel");
    private Control Selection => field ??= GetNode<Control>("Mount/Selection");
    private Button FinishButton => field ??= PanelNode.GetNode<Button>("Finish");
    private Label Message => field ??= PanelNode.GetNode<Label>("Message");
    private Button BackButton => field ??= Selection.GetNode<Button>("Back");
    private Control TalentOverlay =>
        field ??= GetNodeOrNull<Control>("TalentTreeOverlay");
    private TalentConsole TalentPanel => field ??= GetNode<TalentConsole>("TalentTreeOverlay/Mount/TalentPanel");
    private Button TalentCloseButton => field ??= TalentPanel.GetNode<PartyPanelHeader>("Header").Close;
    public Map MapNode => field ??= GetNode<Map>("/root/Map");

    private readonly List<SkillCard> _skillRewardSlots = new();
    private readonly HashSet<SkillCard> _wiredSkillCards = new();
    private readonly Dictionary<RewardRow, RewardEntry> _rewardEntries = new();
    private SkillID?[] _offeredSkillIds = Array.Empty<SkillID?>();
    private int[] _offeredPlayerIndexes = Array.Empty<int>();
    private bool _isSkillRewardOpen;
    private bool _pickedSkill;
    private Control _skillRewardFlyPlaceholder;
    private RewardRow _activeSkillRewardControl;
    private LevelNode _completeNodeOnClose;
    private Tween _introTween;
    private Tween _outroTween;
    private Tween _reflowTween;
    private Tween _talentTreeTween;
    private Task _talentCloseTask;
    private bool _closing;
    private bool _battleTalentPointRewardGranted;
    private bool _standaloneTalentTreeMode;
    private Action _standaloneTalentCloseCallback;
    private int _nextSkillRewardGroupIndex;
    private bool _skillRewardOffersGenerated;
    private bool _isTalentTreeOpen;
    private bool _isTalentTreeClosing;
    private int _activeTalentCharacterIndex = -1;
    private const float RewardReflowDuration = 0.18f;
    public bool AllowRareSkillRewards { get; set; } = true;

    private enum RewardKind
    {
        Skill,
        Relic,
        Item,
        TalentPoint,
    }

    private sealed class RewardEntry
    {
        public RewardKind Kind;
        public RelicID RelicId;
        public ItemID ItemId;
        public int SkillGroupIndex = -1;
        public bool ForceRareSkillReward;
        public bool AllowRareSkillReward = true;
        public SkillID?[] OfferedSkillIds;
        public int[] OfferedPlayerIndexes;
    }

    // Call from anywhere (e.g. Battle) to show the reward UI.
    public static Reward Show(Node caller)
    {
        var tree = caller.GetTree();
        var root = tree.Root;
        var siteUi = root.GetNodeOrNull<CanvasLayer>("Map/SiteUI")
            ?? root.GetNodeOrNull<CanvasLayer>("/root/Map/SiteUI");

        var existing = siteUi?.GetNodeOrNull<Reward>("Reward") ?? root.GetNodeOrNull<Reward>("Reward");
        if (existing != null && existing.IsQueuedForDeletion())
            existing = null;

        if (existing != null)
        {
            if (siteUi != null && existing.GetParent() != siteUi)
            {
                existing.GetParent()?.RemoveChild(existing);
                siteUi.AddChild(existing);
            }
            if (siteUi != null) existing.Layer = siteUi.Layer;

            existing.CallDeferred(nameof(Open));
            return existing;
        }

        if (siteUi == null)
        {
            GD.PushError("Reward: SiteUI layer not found, cannot attach reward UI.");
            return null;
        }

        var reward = RewardScene.Instantiate<Reward>();
        reward.Name = "Reward";
        reward.Layer = siteUi.Layer;
        siteUi.AddChild(reward);
        reward.CallDeferred(nameof(Open));
        return reward;
    }

    public static Reward ShowStandaloneTalentTree(
        Node caller,
        string characterName,
        Action onClosed = null
    )
    {
        var tree = caller?.GetTree();
        var root = tree?.Root;
        if (root == null || string.IsNullOrWhiteSpace(characterName))
            return null;

        var siteUi =
            root.GetNodeOrNull<CanvasLayer>("Map/SiteUI")
            ?? root.GetNodeOrNull<CanvasLayer>("/root/Map/SiteUI");
        if (siteUi == null)
        {
            GD.PushError("Reward: SiteUI layer not found, cannot attach talent tree.");
            return null;
        }

        var reward = RewardScene.Instantiate<Reward>();
        reward.Name = "RestTalentTree";
        // An event's own talent tree stays below the party backdrop when browsing another hero.
        reward.Layer = caller is PlayerResourceState
            ? root.GetNode<CanvasLayer>("Map/BattleReadyLayer").Layer
            : siteUi.Layer;
        reward._standaloneTalentTreeMode = true;
        reward._standaloneTalentCloseCallback = onClosed;
        siteUi.AddChild(reward);
        if (caller is PlayerResourceState) {
            // Map browsing keeps one persistent paper layer underneath either panel.
            reward.TalentOverlay.GetNode<Control>("Scrim").Hide();
            reward.OpenStandaloneTalentTree(characterName);
        } else
            reward.CallDeferred(nameof(OpenStandaloneTalentTree), characterName);
        return reward;
    }

    public void OpenStandaloneTalentTree(string characterName) {
        _battleTalentPointRewardGranted = true;
        BG.Hide();
        PanelNode.Hide();
        Selection.Hide();
        Visible = true;
        OpenTalentRewardTree(characterName);
    }

    public override void _Ready() {
        Visible = false;
        Selection.Hide();
        BG.Resized += FitRewards;
        FinishButton.Pressed += SkipRewards;
        BackButton.Pressed += ReturnToRewards;
        TalentOverlay.Hide();
        TalentOverlay.Resized += FitTalentPanel;
        TalentCloseButton.Pressed += CloseTalentRewardTree;
    }

    private void FitRewards() => PartyPanelHeader.Fit(BG, PanelNode);

    public void SetCompleteNodeOnClose(LevelNode node) {
        _completeNodeOnClose = node;
        _battleTalentPointRewardGranted = false;
    }

    public void Open() {
        if (_closing) return;
        if (_rewardEntries.Count == 0) AddSkillRewardEntry();
        Selection.Hide();
        PanelNode.Show();
        BG.Show();
        FitRewards();
        LayoutRows();
        PositionSummary();
        RefreshCoins();
        Visible = true;
        PlayIntroAnimation();
    }

    public void ClearRewardItems() {
        foreach (var row in _rewardEntries.Keys) {
            row.Hide();
            row.QueueFree();
        }
        _rewardEntries.Clear();
        _nextSkillRewardGroupIndex = 0;
        _skillRewardOffersGenerated = false;
    }

    public CardSlot AddSkillRewardEntry(string title = null, bool forceRare = false) {
        var entry = new RewardEntry {
            Kind = RewardKind.Skill,
            SkillGroupIndex = _nextSkillRewardGroupIndex++,
            ForceRareSkillReward = forceRare,
            AllowRareSkillReward = AllowRareSkillRewards,
        };
        _skillRewardOffersGenerated = false;
        title ??= forceRare ? I18n.Tr("ui.reward.rare_skill", "稀有技能奖励") : I18n.Tr("ui.reward.skill_reward", "技能奖励");
        if (entry.SkillGroupIndex == 1) {
            var first = _rewardEntries.FirstOrDefault(pair => pair.Value.SkillGroupIndex == 0);
            first.Key?.NumberGroup(1);
        }
        var row = CreateRow(entry, title, null,
            I18n.Tr("ui.reward.choose", "选牌"));
        if (entry.SkillGroupIndex > 0) row.NumberGroup(entry.SkillGroupIndex + 1);
        row.ConfigureSkillRewardStyle();
        return row;
    }

    public CardSlot AddRelicRewardEntry(RelicID relicId, string displayName = null) {
        var relic = Relic.Create(relicId);
        var entry = new RewardEntry { Kind = RewardKind.Relic, RelicId = relicId };
        string title = displayName ?? I18n.Format("ui.reward.relic_title", "遗物 · {name}", ("name", relic.RelicName));
        var row = CreateRow(entry, title, GlobalFunction.ColorizeNumbers(relic.RelicDescription), I18n.Tr("ui.reward.claim", "领取"));
        row.ConfigureRelicRewardStyle(relicId);
        return row;
    }

    public CardSlot AddItemRewardEntry(ItemID itemId, string displayName = null) {
        var entry = new RewardEntry { Kind = RewardKind.Item, ItemId = itemId };
        string title = displayName ?? GetItemName(itemId);
        var row = CreateRow(entry, title, GlobalFunction.ColorizeNumbers(GetItemDescription(itemId)), I18n.Tr("ui.reward.claim", "领取"));
        row.ConfigureItemRewardStyle(itemId);
        return row;
    }

    public CardSlot AddTalentPointRewardEntry(TalentPointRewardResult talentReward) {
        if (!talentReward.Granted) return null;
        string name = talentReward.CharacterName;
        if (GameInfo.PlayerCharacters is { } party && (uint)talentReward.CharacterIndex < (uint)party.Length) {
            string key = TalentTree.ResolveCharacterKey(party[talentReward.CharacterIndex]);
            name = I18n.Tr($"character.{key.ToLowerInvariant()}.name", name);
        }
        string title = $"{name}  ·  {I18n.Tr("ui.reward.talent_points", "天赋点")} +{talentReward.Amount}";
        var row = CreateRow(new RewardEntry { Kind = RewardKind.TalentPoint }, title, null, I18n.Tr("ui.reward.allocate", "分配"));
        row.ConfigureTalentPointRewardStyle();
        return row;
    }

    private RewardRow CreateRow(RewardEntry entry, string title, string detail, string action) {
        var row = RewardItemScene.Instantiate<RewardRow>();
        InventoryGridNode.AddChild(row);
        _rewardEntries.Add(row, entry);
        row.Bind(title, detail, action, EnsureGlobalTooltip(), entry.ForceRareSkillReward);
        row.Clicked += () => OnRewardControlClicked(row);
        return row;
    }

    private void OnRewardControlClicked(RewardRow control) {
        if (_closing || _isTalentTreeOpen || _isSkillRewardOpen || !_rewardEntries.TryGetValue(control, out var entry)) return;
        Message.Text = string.Empty;
        Vector2 clickPosition = GetViewport()?.GetMousePosition()
            ?? control.GetGlobalRect().GetCenter();
        control.Unselect();

        switch (entry.Kind)
        {
            case RewardKind.Skill:
                OpenSkillRewards(control);
                break;
            case RewardKind.Relic:
                control.SetInteractable(false);
                GrantRelicReward(entry.RelicId);
                var relicResourceState = MapNode?.PlayerResourceState;
                if (relicResourceState != null)
                    _ = relicResourceState.PlayRelicAcquireAnimationAsync(
                        entry.RelicId,
                        clickPosition
                    );
                RemoveRewardControlWithReflow(control);
                TryCloseIfDone();
                break;
            case RewardKind.Item:
                if (GrantItemReward(entry.ItemId))
                {
                    control.SetInteractable(false);
                    var itemResourceState = MapNode?.PlayerResourceState;
                    if (itemResourceState != null)
                        _ = itemResourceState.PlayItemAcquireAnimationAsync(
                            entry.ItemId,
                            control.RewardIconCenter
                        );
                    RemoveRewardControlWithReflow(control);
                    TryCloseIfDone();
                }
                else
                {
                    control.PlayRejectAnimation();
                    Message.Text = I18n.Tr("ui.reward.item_full", "道具栏已满");
                }
                break;
            case RewardKind.TalentPoint:
                if (GrantTalentPointReward())
                {
                    RemoveRewardControlWithReflow(control);
                    TryCloseIfDone();
                }
                else
                {
                    control.PlayRejectAnimation();
                }
                break;
        }
    }

    private void OpenSkillRewards(RewardRow sourceControl) {
        BG.Modulate = Colors.White;
        _activeSkillRewardControl = sourceControl;
        _pickedSkill = false;
        _isSkillRewardOpen = true;
        InventoryGridNode.SetInputBlocked(true);
        PanelNode.Hide();
        Selection.GetNode<Label>("Title").Text = I18n.Tr("ui.reward.pick_one", "选择一张技能卡");
        BackButton.Text = I18n.Tr("ui.reward.back", "返回奖励");
        BackButton.Show();
        RevealPage(Selection);
        EnsureSkillRewardSlots();
        BuildSkillRewards();
        for (int i = 0; i < _skillRewardSlots.Count; i++) {
            var slot = _skillRewardSlots[i];
            slot.ResetState();
            if (slot.Visible) slot.StartAnimation(.05f + .045f * i);
        }
    }

    private void ReturnToRewards() {
        if (_isSkillRewardOpen && !_pickedSkill) CloseSkillRewardPanel();
    }

    private void EnsureSkillRewardSlots()
    {
        _skillRewardSlots.Clear();
        if (SkillRewardsContainer == null)
            return;

        PruneInvalidWiredSkillCards();

        foreach (Node child in SkillRewardsContainer.GetChildren().ToArray())
        {
            if (child is SkillCard skillCard && GodotObject.IsInstanceValid(skillCard))
            {
                _skillRewardSlots.Add(skillCard);
                continue;
            }

            child.QueueFree();
        }

        for (int i = _skillRewardSlots.Count; i < ExpectedSkillSlots; i++)
        {
            var slot = SkillRewardCardScene.Instantiate<SkillCard>();
            slot.Name = $"RewardCard{i + 1}";
            SkillRewardsContainer.AddChild(slot);
            _skillRewardSlots.Add(slot);
        }

        WireSkillCardButtons();
    }

    private void PruneInvalidWiredSkillCards()
    {
        _wiredSkillCards.RemoveWhere(card => !GodotObject.IsInstanceValid(card));
    }

    private void WireSkillCardButtons()
    {
        for (int i = 0; i < _skillRewardSlots.Count; i++)
        {
            var slot = _skillRewardSlots[i];
            if (slot == null || !GodotObject.IsInstanceValid(slot) || _wiredSkillCards.Contains(slot))
                continue;

            SkillCard boundSlot = slot;
            slot.Button.Pressed += () => OnSkillRewardSlotPressed(boundSlot);
            _wiredSkillCards.Add(slot);
        }
    }

    private void OnSkillRewardSlotPressed(SkillCard slot)
    {
        if (slot == null || !GodotObject.IsInstanceValid(slot))
            return;

        int slotIndex = _skillRewardSlots.IndexOf(slot);
        if (slotIndex < 0)
            return;

        _ = PickSkillRewardAsync(slotIndex);
    }

    /// <summary>Populate each visible slot with its offered skill (one offer per player).</summary>
    private void BuildSkillRewards()
    {
        RewardEntry activeEntry = null;
        if (_activeSkillRewardControl != null)
            _rewardEntries.TryGetValue(_activeSkillRewardControl, out activeEntry);

        GameInfo.NormalizePlayerCharacters();
        var players =
            GameInfo.PlayerCharacters
            ?? throw new InvalidOperationException("GameInfo.PlayerCharacters is null.");

        int count = Math.Min(players.Length, _skillRewardSlots.Count);
        EnsureSkillRewardOffersGenerated(players, count);
        if (
            activeEntry != null
            && (activeEntry.OfferedSkillIds == null || activeEntry.OfferedPlayerIndexes == null)
        )
        {
            GenerateSkillRewardOffers(
                activeEntry,
                players,
                count,
                previouslyGeneratedEntries: Array.Empty<RewardEntry>()
            );
        }

        _offeredSkillIds = activeEntry?.OfferedSkillIds?.ToArray() ?? new SkillID?[count];
        _offeredPlayerIndexes =
            activeEntry?.OfferedPlayerIndexes?.ToArray() ?? Enumerable.Range(0, count).ToArray();

        for (int i = 0; i < _skillRewardSlots.Count; i++)
        {
            _skillRewardSlots[i].Visible = i < count;
            _skillRewardSlots[i].Button.Disabled = i >= count;
        }

        for (int i = 0; i < count; i++)
        {
            int playerIndex = _offeredPlayerIndexes[i];
            var slot = _skillRewardSlots[i];
            SkillID? pickedId = i < _offeredSkillIds.Length ? _offeredSkillIds[i] : null;
            if (pickedId == null)
            {
                slot.PreviewCharacterName = string.Empty;
                slot.SetSkill(null);
                slot.Button.Disabled = true;
                continue;
            }

            var skill = Skill.GetSkill(pickedId.Value);
            if (skill == null)
            {
                slot.PreviewCharacterName = string.Empty;
                slot.SetSkill(null);
                slot.Button.Disabled = true;
                continue;
            }

            var info = players[playerIndex];
            slot.PreviewCharacterName = GameInfo.PlayerCharacters[playerIndex].CharacterName;
            slot.PreviewCharacterKey = ExtractCharacterKeyFromScenePath(GameInfo.PlayerCharacters[playerIndex].CharacterScenePath);
            skill.SetPreviewStats(
                TalentTree.GetEffectivePower(info),
                TalentTree.GetEffectiveSurvivability(info),
                1
            );
            slot.SetSkill(skill);
        }
    }

    private void EnsureSkillRewardOffersGenerated(PlayerInfoStructure[] players, int count)
    {
        if (_skillRewardOffersGenerated)
            return;

        RewardEntry[] skillEntries = _rewardEntries
            .Values.Where(entry => entry.Kind == RewardKind.Skill && entry.SkillGroupIndex >= 0)
            .OrderBy(entry => entry.SkillGroupIndex)
            .ToArray();

        List<RewardEntry> generatedEntries = new();
        for (int i = 0; i < skillEntries.Length; i++)
        {
            RewardEntry entry = skillEntries[i];
            if (entry.OfferedSkillIds == null || entry.OfferedPlayerIndexes == null)
                GenerateSkillRewardOffers(entry, players, count, generatedEntries);

            generatedEntries.Add(entry);
        }

        _skillRewardOffersGenerated = true;
    }

    private void GenerateSkillRewardOffers(
        RewardEntry entry,
        PlayerInfoStructure[] players,
        int count,
        IEnumerable<RewardEntry> previouslyGeneratedEntries
    )
    {
        if (entry == null)
            return;

        entry.OfferedSkillIds = new SkillID?[count];
        entry.OfferedPlayerIndexes = new int[count];

        int skillSeed =
            _completeNodeOnClose != null
                ? GameInfo.CreateRunRngSeed(
                    GameInfo.GetBattleRewardStream(_completeNodeOnClose),
                    GameInfo.GetNodeContentQueueIndex(_completeNodeOnClose)
                )
                : GameInfo.Seed;
        int groupSeed =
            entry.SkillGroupIndex >= 0
                ? unchecked(skillSeed * 397 ^ (entry.SkillGroupIndex + 1) * 7919)
                : skillSeed;
        var rng = new Random(groupSeed);
        RewardEntry[] priorEntries = previouslyGeneratedEntries?.ToArray() ?? Array.Empty<RewardEntry>();

        for (int i = 0; i < count; i++)
        {
            entry.OfferedPlayerIndexes[i] = i;

            HashSet<SkillID> avoidSkillIds = new();
            for (int j = 0; j < priorEntries.Length; j++)
            {
                RewardEntry priorEntry = priorEntries[j];
                if (priorEntry?.OfferedSkillIds == null || i >= priorEntry.OfferedSkillIds.Length)
                    continue;

                SkillID? priorSkillId = priorEntry.OfferedSkillIds[i];
                if (priorSkillId.HasValue)
                    avoidSkillIds.Add(priorSkillId.Value);
            }

            entry.OfferedSkillIds[i] = PickSkillId(
                players[i],
                rng,
                avoidSkillIds,
                entry.ForceRareSkillReward ? Skill.SkillRarity.Rare : null,
                entry.AllowRareSkillReward
            );
        }
    }

    private static SkillID? PickSkillId(
        PlayerInfoStructure info,
        Random rng,
        ISet<SkillID> avoidSkillIds = null,
        Skill.SkillRarity? forcedRarity = null,
        bool allowRare = true
    )
    {
        SkillID[] pool = (info.AllSkills ?? Array.Empty<SkillID>())
            .Where(skillId => !GameInfo.IsBasicSkill(skillId))
            .ToArray();
        if (pool.Length == 0)
            return null;

        Skill.SkillRarity rolledRarity = forcedRarity ?? Skill.RollRewardRarity(rng, allowRare);
        if (!allowRare && rolledRarity == Skill.SkillRarity.Rare)
            rolledRarity = Skill.SkillRarity.Uncommon;

        SkillID[] filteredPool = GetRewardSkillPoolForRarity(pool, rolledRarity, allowRare);
        if (filteredPool.Length == 0)
            filteredPool = allowRare
                ? pool
                : pool.Where(skillId => Skill.GetRarity(skillId) != Skill.SkillRarity.Rare).ToArray();
        SkillID[] pickPool = filteredPool;
        if (avoidSkillIds != null && avoidSkillIds.Count > 0)
        {
            SkillID[] filteredNonDuplicate = filteredPool
                .Where(skillId => !avoidSkillIds.Contains(skillId))
                .ToArray();
            if (filteredNonDuplicate.Length > 0)
            {
                pickPool = filteredNonDuplicate;
            }
            else
            {
                SkillID[] fullPoolNonDuplicate = pool
                    .Where(skillId =>
                        !avoidSkillIds.Contains(skillId)
                        && (allowRare || Skill.GetRarity(skillId) != Skill.SkillRarity.Rare)
                    )
                    .ToArray();
                if (fullPoolNonDuplicate.Length > 0)
                    pickPool = fullPoolNonDuplicate;
            }
        }

        return pickPool[rng.Next(0, pickPool.Length)];
    }

    private static SkillID[] GetRewardSkillPoolForRarity(
        IEnumerable<SkillID> pool,
        Skill.SkillRarity rolledRarity,
        bool allowRare = true
    )
    {
        SkillID[] sourcePool = (pool ?? Array.Empty<SkillID>()).ToArray();
        if (sourcePool.Length == 0)
            return Array.Empty<SkillID>();

        foreach (Skill.SkillRarity rarity in Skill.GetRewardRarityFallbackOrder(rolledRarity, allowRare))
        {
            SkillID[] filtered = Skill.FilterSkillPoolByRarity(sourcePool, rarity);
            if (filtered.Length > 0)
                return filtered;
        }

        return sourcePool;
    }

    /// <summary>Pick the skill reward from a slot and hide the skill cards.</summary>
    private async Task PickSkillRewardAsync(int slotIndex)
    {
        if (!_isSkillRewardOpen || _pickedSkill || _closing)
            return;
        if (
            slotIndex < 0
            || slotIndex >= _offeredSkillIds.Length
            || slotIndex >= _offeredPlayerIndexes.Length
            || slotIndex >= _skillRewardSlots.Count
            || _offeredSkillIds[slotIndex] == null
        )
        {
            return;
        }

        _pickedSkill = true;
        BackButton.Hide();

        var skillId = _offeredSkillIds[slotIndex]!.Value;
        int playerIndex = _offeredPlayerIndexes[slotIndex];

        for (int i = 0; i < _skillRewardSlots.Count; i++)
            _skillRewardSlots[i].Button.Disabled = true;

        for (int i = 0; i < _skillRewardSlots.Count; i++)
        {
            var slot = _skillRewardSlots[i];
            if (i == slotIndex || !slot.Visible)
                continue;
            slot.Vanish();
        }

        SkillCard pickedCard = PreparePickedSkillRewardCardForFly(slotIndex);
        var result = await BattleReady.AcquireDeckCardAsync(this, playerIndex, skillId, pickedCard);
        if (!result.Changed && pickedCard != null && GodotObject.IsInstanceValid(pickedCard))
            pickedCard.QueueFree();

        CloseSkillRewardPanel();
    }

    private SkillCard PreparePickedSkillRewardCardForFly(int slotIndex)
    {
        SkillCard card =
            slotIndex >= 0 && slotIndex < _skillRewardSlots.Count ? _skillRewardSlots[slotIndex] : null;
        if (card == null || !GodotObject.IsInstanceValid(card) || !card.Visible)
            return null;

        // Stop the hover transform before detaching the card. Otherwise its hover tween can
        // continue while the card is reparented and create a visible nudge before takeoff.
        card.SetCenteredPointerHoverState(false, instant: true);
        card.SetHoverUiEnabled(false);
        Vector2 globalPosition = card.GlobalPosition;
        Vector2 scale = card.Scale * SkillRewardsContainer.GetGlobalTransform().Scale;
        float rotation = card.Rotation;
        Vector2 pivotOffset = card.PivotOffset;

        Node parent = card.GetParent();
        AddSkillRewardFlyPlaceholder(card, parent);

        // Move directly to the deck-operation animation layer. Previously this card moved
        // from the reward container to Reward, then again to the map UI layer before flying;
        // the two cross-layer handoffs could create a visible nudge at takeoff.
        bool movedToAnimationLayer = BattleReady.TryDetachDeckOperationCard(this, card)
            && !ReferenceEquals(card.GetParent(), parent);
        if (!movedToAnimationLayer)
        {
            parent?.RemoveChild(card);
            AddChild(card);
        }

        card.GlobalPosition = globalPosition;
        card.Scale = scale;
        card.Rotation = rotation;
        card.PivotOffset = pivotOffset;
        card.MouseFilter = Control.MouseFilterEnum.Ignore;
        card.Button.Disabled = true;
        card.Button.MouseFilter = Control.MouseFilterEnum.Ignore;
        card.HoverHint.Visible = false;
        card.ZIndex = 1000;
        card.MoveToFront();
        card.HideMoveTrail();
        return card;
    }

    private void AddSkillRewardFlyPlaceholder(SkillCard card, Node parent)
    {
        if (card == null || parent == null)
            return;

        ClearSkillRewardFlyPlaceholder();

        var placeholder = new Control
        {
            Name = "SkillRewardFlyPlaceholder",
            CustomMinimumSize = card.CustomMinimumSize,
            Size = card.Size,
            MouseFilter = Control.MouseFilterEnum.Ignore,
            SizeFlagsHorizontal = card.SizeFlagsHorizontal,
            SizeFlagsVertical = card.SizeFlagsVertical,
            Visible = card.Visible,
        };

        int index = card.GetIndex();
        parent.AddChild(placeholder);
        parent.MoveChild(placeholder, index);
        _skillRewardFlyPlaceholder = placeholder;
    }

    private void ClearSkillRewardFlyPlaceholder()
    {
        if (_skillRewardFlyPlaceholder == null)
            return;

        if (GodotObject.IsInstanceValid(_skillRewardFlyPlaceholder))
            _skillRewardFlyPlaceholder.QueueFree();
        _skillRewardFlyPlaceholder = null;
    }

    private void CloseSkillRewardPanel() {
        bool claimed = _pickedSkill;
        _isSkillRewardOpen = false;
        _pickedSkill = false;
        ClearSkillRewardFlyPlaceholder();
        Selection.Hide();
        InventoryGridNode.SetInputBlocked(false);
        if (claimed && _activeSkillRewardControl != null)
            RemoveRewardControlWithReflow(_activeSkillRewardControl);
        _activeSkillRewardControl = null;
        if (_rewardEntries.Count > 0) RevealPage(PanelNode);
        TryCloseIfDone();
    }

    private void GrantRelicReward(RelicID relicId)
    {
        var resourceState = MapNode?.PlayerResourceState;
        if (resourceState == null)
            return;

        var existing = resourceState.RelicList?.FirstOrDefault(relic => relic.ID == relicId);
        if (existing == null)
        {
            Relic.RelicAdd(resourceState, relicId);
            return;
        }

        int addNum = Relic.GetAcquireAmount(relicId);
        existing.Num += addNum;
        GameInfo.SetRelicCount(relicId, existing.Num);
        existing.UpdateIconLabel();
    }

    private bool GrantItemReward(ItemID itemId)
    {
        var resourceState = MapNode?.PlayerResourceState;
        if (resourceState == null)
            return false;

        return ConsumeItem.TryAddItem(resourceState, itemId, syncGameInfo: true);
    }

    private bool GrantTalentPointReward()
    {
        if (_battleTalentPointRewardGranted)
            return true;

        var talentReward = GameInfo.TryGrantBattleTalentPointReward(_completeNodeOnClose);
        if (!talentReward.Granted)
            return false;

        _battleTalentPointRewardGranted = true;
        PrintTalentPointReward(talentReward);
        OpenTalentRewardTree(talentReward.CharacterName);
        return true;
    }

    private void FitTalentPanel() => PartyPanelHeader.Fit(TalentOverlay, TalentPanel);

    private void OpenTalentRewardTree(string characterName)
    {
        int characterIndex = FindPlayerIndexByCharacterName(characterName);
        if (characterIndex < 0 || TalentOverlay == null)
            return;

        _activeTalentCharacterIndex = characterIndex;
        _talentCloseTask = null;
        _isTalentTreeOpen = true;
        InventoryGridNode?.SetInputBlocked(true);
        FitTalentPanel();
        if (!_standaloneTalentTreeMode) {
            BG.Modulate = Colors.White;
            PanelNode.Hide();
            TalentOverlay.GetNode<Control>("Scrim").Hide();
        }

        TalentOverlay.Visible = true;
        _talentTreeTween?.Kill();
        _talentTreeTween = PartyPanelHeader.Enter(TalentOverlay, TalentPanel);

        RefreshTalentRewardTree(characterIndex);
    }

    private void CloseTalentRewardTree()
    {
        _ = CloseTalentRewardTreeAsync();
    }

    public override void _UnhandledInput(InputEvent inputEvent) {
        if (!Visible || _closing || !MobilePlatform.IsCancelPress(inputEvent)) return;
        if (_isTalentTreeOpen) CloseTalentRewardTree();
        else if (_isSkillRewardOpen) ReturnToRewards();
        else return;
        GetViewport().SetInputAsHandled();
    }

    internal event Action TalentPanelClosing;
    internal bool IsTalentPanelClosing => _isTalentTreeClosing;
    internal Task CloseTalentRewardTreeAsync() => _talentCloseTask ??= PlayTalentExitAsync();

    private async Task PlayTalentExitAsync()
    {
        if (!_isTalentTreeOpen || _isTalentTreeClosing)
            return;

        _isTalentTreeClosing = true;
        TalentPanelClosing?.Invoke();
        if (TalentCloseButton != null)
            TalentCloseButton.Disabled = true;

        _talentTreeTween?.Kill();
        _talentTreeTween = null;

        HideTalentTooltip();

        if (TalentOverlay != null && TalentOverlay.Visible)
        {
            _talentTreeTween = PartyPanelHeader.Exit(TalentOverlay, TalentPanel);
            TalentPanel.AppendExit(_talentTreeTween);

            await ToSignal(_talentTreeTween, Tween.SignalName.Finished);
        }

        _isTalentTreeOpen = false;
        _isTalentTreeClosing = false;
        _activeTalentCharacterIndex = -1;
        InventoryGridNode?.SetInputBlocked(false);

        if (TalentOverlay != null)
            TalentOverlay.Visible = false;
        if (TalentPanel != null)
            TalentPanel.Position = -TalentPanel.Size * 0.5f;
        if (TalentCloseButton != null)
            TalentCloseButton.Disabled = false;

        if (_standaloneTalentTreeMode)
        {
            _standaloneTalentCloseCallback?.Invoke();
            QueueFree();
            return;
        }

        if (_rewardEntries.Count > 0) RevealPage(PanelNode);
        TryCloseIfDone();
    }

    private int FindPlayerIndexByCharacterName(string characterName)
    {
        var players = GameInfo.PlayerCharacters;
        if (players == null || string.IsNullOrWhiteSpace(characterName))
            return -1;

        for (int i = 0; i < players.Length; i++)
        {
            if (string.Equals(players[i].CharacterName, characterName, StringComparison.OrdinalIgnoreCase))
                return i;
        }

        return -1;
    }

    private void RefreshTalentRewardTree(int characterIndex) {
        var players = GameInfo.PlayerCharacters;
        if (players == null || characterIndex < 0 || characterIndex >= players.Length)
            return;
        var info = players[characterIndex];
        TalentTree.Normalize(ref info);
        players[characterIndex] = info;
        TalentPanel.Bind(info, id => OnTalentRewardNodePressed(characterIndex, id));
    }

    public void RefreshOpenTalentChoices() {
        if (_isTalentTreeOpen && !_isTalentTreeClosing && _activeTalentCharacterIndex >= 0)
            RefreshTalentRewardTree(_activeTalentCharacterIndex);
    }

    private void HideTalentTooltip() => EnsureGlobalTooltip()?.HideTooltip();

    private void OnTalentRewardNodePressed(int characterIndex, string talentId) {
        if (!_isTalentTreeOpen || _isTalentTreeClosing || characterIndex != _activeTalentCharacterIndex) return;
        var players = GameInfo.PlayerCharacters;
        if (players == null || characterIndex < 0 || characterIndex >= players.Length)
            return;
        var info = players[characterIndex];
        if (TalentTree.TryPurchase(ref info, talentId, out string message)) {
            players[characterIndex] = info;
            MapNode?.PlayerResourceState?.RefreshPartyLifeResource();
        }
        GD.Print(message);
        RefreshTalentRewardTree(characterIndex);
    }

    private CanvasLayer EnsureTipLayer()
    {
        var root = GetTree()?.Root;
        if (root == null)
            return null;

        var layer = root.GetNodeOrNull<CanvasLayer>("TipLayer");
        if (layer != null)
            return layer;

        layer = new CanvasLayer { Layer = Tip.TipLayerOrder, Name = Tip.TipLayerName };
        root.AddChild(layer);
        return layer;
    }

    private Tip EnsureGlobalTooltip()
    {
        var layer = EnsureTipLayer();
        if (layer == null)
            return null;

        var tip = layer.GetNodeOrNull<Tip>("Tip");
        if (tip != null)
            return tip;

        if (TipScene == null)
            return null;

        tip = TipScene.Instantiate<Tip>();
        tip.Name = "Tip";
        tip.FollowMouse = true;
        tip.AnchorOffset = new Vector2(24f, 20f);
        layer.AddChild(tip);
        return tip;
    }

    private void LayoutRows() {
        var grid = InventoryGridNode;
        float height = _rewardEntries.Count * (grid.CardHeight + grid.CardSpacing) - grid.CardSpacing;
        grid.TopPadding = Mathf.Max(0f, Mathf.Round((grid.GetParent<Control>().Size.Y - height) * .5f));
        grid.LayoutCards(force: true);
    }

    private void RemoveRewardControlWithReflow(RewardRow control) {
        _reflowTween?.Kill();
        _rewardEntries.Remove(control);
        control.Hide();
        control.QueueFree();
        RefreshCoins();
        if (_rewardEntries.Count == 0) return;

        var before = _rewardEntries.Keys.ToDictionary(row => row, row => row.Position.Y + InventoryGridNode.Position.Y);
        LayoutRows();
        if (!PanelNode.Visible) return;
        _reflowTween = CreateTween().SetParallel().SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
        foreach (var (row, y) in before) {
            float target = row.Position.Y;
            row.Position = new Vector2(row.Position.X, y - InventoryGridNode.Position.Y);
            _reflowTween.TweenProperty(row, "position:y", target, RewardReflowDuration);
        }
    }

    private void PositionSummary() {
        // Keep Skip outside the original set of rows, even as claimed rewards collapse.
        var list = InventoryGridNode.GetParent<Control>();
        float margin = Mathf.Min(InventoryGridNode.TopPadding, 166f);
        var header = PanelNode.GetNode<Control>("Header");
        header.Position = new Vector2(header.Position.X, list.Position.Y + margin - 178f);
        float bottom = list.Position.Y + list.Size.Y - margin;
        FinishButton.Position = new Vector2(FinishButton.Position.X, bottom + 46f);
        Message.Position = new Vector2(Message.Position.X, bottom + 6f);
        Message.Text = string.Empty;
        header.GetNode<Label>("Victory").Text = I18n.Tr("ui.reward.victory", "战斗胜利");
        FinishButton.Text = I18n.Tr("ui.reward.skip", "跳过奖励");
    }

    private void RefreshCoins() {
        var node = _completeNodeOnClose;
        var coins = PanelNode.GetNode<Control>("Header/Coins");
        coins.Visible = IsInstanceValid(node) && node.IsInsideTree() && node.State != LevelNode.LevelState.Completed;
        if (!coins.Visible) return;
        string amount = $"+{GetElectricityCoinReward(node)}";
        coins.GetNode<Label>("Amount").Text = amount;
        coins.AccessibilityName = $"{I18n.Tr("ui.statistics.coins", "电力币")} {amount}";
    }

    private void SkipRewards() {
        if (_closing || _isSkillRewardOpen || _isTalentTreeOpen) return;
        CloseReward();
    }

    private void TryCloseIfDone() {
        if (!_isSkillRewardOpen && !_isTalentTreeOpen && _rewardEntries.Count == 0) CloseReward();
    }

    private void CloseReward() {
        if (_closing) return;
        _closing = true;
        FinishButton.Disabled = true;
        InventoryGridNode.SetInputBlocked(true);
        HideTalentTooltip();
        _introTween?.Kill();
        _outroTween = CreateTween().SetParallel().SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.In);
        _outroTween.TweenProperty(PanelNode, "position:y", PanelNode.Position.Y + 12f, .14f);
        _outroTween.TweenProperty(PanelNode, "modulate:a", 0f, .13f);
        _outroTween.TweenProperty(BG, "modulate:a", 0f, .18f);
        _outroTween.Finished += () => {
            Visible = false;
            TryCompleteNodeOnClose();
            QueueFree();
        };
    }

    private void PlayIntroAnimation() {
        RevealPage(PanelNode);
        _introTween.TweenProperty(BG, "modulate:a", 1f, .19f).From(0f);
        var header = PanelNode.GetNode<Control>("Header");
        foreach (string side in new[] { "Left", "Right" })
            _introTween.TweenProperty(header.GetNode<Line2D>(side), "scale:x", 1f, .38f).From(.04f);
        int index = 0;
        foreach (var row in _rewardEntries.Keys) row.Enter(.055f + index++ * .042f);
    }

    private void RevealPage(Control page) {
        _introTween?.Kill();
        page.Show();
        var target = -page.Size * .5f;
        _introTween = CreateTween().SetParallel().SetTrans(Tween.TransitionType.Quart).SetEase(Tween.EaseType.Out);
        _introTween.TweenProperty(page, "modulate:a", 1f, .17f).From(0f);
        _introTween.TweenProperty(page, "position", target, .26f).From(target + new Vector2(0, 16));
    }

    private void TryCompleteNodeOnClose()
    {
        var node = _completeNodeOnClose;
        _completeNodeOnClose = null;

        if (node == null || !GodotObject.IsInstanceValid(node))
            return;
        if (!node.IsInsideTree())
            return;
        if (node.State == LevelNode.LevelState.Completed)
            return;

        int rewardCoin = GetElectricityCoinReward(node);
        var talentReward = _battleTalentPointRewardGranted
            ? default
            : GameInfo.TryGrantBattleTalentPointReward(node);
        if (talentReward.Granted)
        {
            _battleTalentPointRewardGranted = true;
            PrintTalentPointReward(talentReward);
        }

        if (MapNode?.PlayerResourceState != null)
        {
            MapNode.PlayerResourceState.ElectricityCoin += rewardCoin;
        }

        node.Completed();
    }

    private static void PrintTalentPointReward(TalentPointRewardResult talentReward)
    {
        if (!talentReward.Granted)
            return;

        GD.Print(
            I18n.Format(
                "ui.reward.battle_talent_reward_log",
                "战斗奖励：{name} 获得 {amount} 个天赋点。",
                ("name", talentReward.CharacterName),
                ("amount", talentReward.Amount)
            )
        );
    }

    private static int GetElectricityCoinReward(LevelNode node)
    {
        int baseReward = node.Type switch
        {
            LevelNode.LevelType.Boss => 120,
            _ => 30,
        };
        int offset = GameInfo
            .CreateBattleRewardRng(node, GameInfo.BattleCoinRewardSalt)
            .Next(-10, 11);
        return Relic.ApplyElectricityCoinBonus(Math.Max(0, baseReward + offset));
    }

    private static string BuildEquipmentBonusInline(Equipment equip)
    {
        if (equip == null)
            return string.Empty;

        var segments = new List<string>();

        AddStat(segments, equip.Power, I18n.Tr("property.power", "力量"));
        AddStat(segments, equip.Survivability, I18n.Tr("property.survivability", "生存"));
        AddStat(segments, equip.MaxLife, I18n.Tr("ui.common.life", "生命"));

        return string.Join("  ", segments);
    }

    private static void AddStat(List<string> segments, int value, string label)
    {
        if (value == 0)
            return;
        segments.Add($"{FormatSignedStat(value)} {label}");
    }

    private static string FormatSignedStat(int value)
    {
        return value.ToString("+0;-0;0");
    }

    private static string GetItemName(ItemID itemId)
    {
        return ConsumeItem.GetItemName(itemId);
    }

    private static string GetItemDescription(ItemID itemId)
    {
        return ConsumeItem.GetItemDescription(itemId, I18n.Tr("ui.reward.item_use_select_character", "使用时选择角色"));
    }

    private static string ExtractCharacterKeyFromScenePath(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
            return null;

        var parts = path.Split('/');
        return parts.Length >= 2 ? parts[^2] : null;
    }
}
