using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;

public partial class LevelNode : ColorRect
{
    private const float RegionTwoEliteStatMultiplier = 1f;
    private const float RegionTwoEliteMaxLifeMultiplier = 1f;
    internal const float RegionTwoBossStatMultiplier = 1f;
    private NodeHoloTip _hoverTip;

    [Export]
    bool BarVisible = true;

    public enum LevelState
    {
        Locked,
        Unlocked,
        Completed,
    }

    public enum LevelType
    {
        Normal,
        Event,
        Shop,
        Elite,
        Boss,
        Rest,
        Treasure,
    }

    // public List<EnemyRegedit> EnemiesRegeditList;
    public LevelState State { get; set; }
    public LevelType Type { get; set; } = LevelType.Normal;
    public List<EnemyRegedit> EnemiesRegeditList;
    public List<string> PlayerDamageSummaryLines = new();
    public int PlayerTotalTurnCount;
    public int EnemyTotalTurnCount;
    public Button Button => field ??= GetNode("Button") as Button;

    // public ProgressBar ProgressBar => field ??= GetNode("ProgressBar") as ProgressBar;
    public ShaderMaterial mat;
    private ShaderMaterial _ghostMat;
    public List<LevelNode> NextNodes = new List<LevelNode>();
    public List<LevelNode> ParentNodes = new List<LevelNode>();
    public static PackedScene BattleScene = GD.Load<PackedScene>("res://battle/Battle.tscn");
    public static PackedScene EventScene = GD.Load<PackedScene>("res://Event/EventInterface.tscn");
    public Vector2I SelfCoordinate;
    public ColorRect Ghost => field ??= GetNode<ColorRect>("ghost");
    public AnimationPlayer AnimationPlayer =>
        field ??= GetNode("AnimationPlayer") as AnimationPlayer;
    public int RandomNum;
    public int ContentQueueIndex = -1;
    public int RegionBattleQueueIndex = -1;
    public int NormalBattleVisitIndex = -1;
    public int EliteBattleVisitIndex = -1;
    public int RelicQueueStart = -1;
    public int RelicQueueSlot = -1;
    public int BattleEntryCount;
    private bool _isNodeHovered;
    private bool _isButtonHovered;
    private bool _isTypeLegendHighlighted;
    private string _lastHoverTipText;
    private Tween _focusTween, _stateTween, _symbolTween;
    private int _shownSymbol = -1;
    private int _previousSymbol = UnknownSymbol;
    private LevelState? _shownState;
    private bool _focusTarget;
    private const int UnknownSymbol = 7;
    public bool ConcealEncounterType { get; set; }
    public bool IsFixedEncounterType { get; set; }
    private bool IsEncounterConcealed => ConcealEncounterType && !IsFixedEncounterType
        && State == LevelState.Locked;
    private Label EncounterTypeLabel => field ??= GetNodeOrNull<Label>("EncounterType");

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Pass;
        mat = Material.Duplicate() as ShaderMaterial;
        mat.ResourceLocalToScene = true;
        Material = mat;
        if (Ghost.Material is ShaderMaterial ghostMaterial)
        {
            _ghostMat = ghostMaterial.Duplicate() as ShaderMaterial;
            _ghostMat.ResourceLocalToScene = true;
            Ghost.Material = _ghostMat;
        }

        ApplyLoadedState();
        StartAnimation();
        Button.MouseEntered += () => { _isButtonHovered = true; RefreshGlyphFocus(); };
        Button.MouseExited += () => { _isButtonHovered = false; RefreshGlyphFocus(); };
        Button.Pressed += PressButton;

        MouseEntered += OnNodeMouseEntered;
        MouseExited += OnNodeMouseExited;
        VisibilityChanged += () => {
            if (!IsVisibleInTree()) { _isButtonHovered = false; OnNodeMouseExited(); }
        };
    }

    public override void _Process(double delta)
    {
        if (!_isNodeHovered)
            return;

        if (!ShouldShowHoverTip() || HasVisibleBlockingSiteUi())
        {
            HideHoverTip();
            return;
        }

        if (_hoverTip == null || !GodotObject.IsInstanceValid(_hoverTip) || !_hoverTip.Tracks(this))
            TryShowHoverTip();
    }

    public override void _ExitTree()
    {
        _isNodeHovered = false;
        HideHoverTip();
        _hoverTip = null;
    }

    public void RefreshRoadPresentation()
    {
        if (State == LevelState.Completed)
            ApplyCompletedVisuals();
        else
            ColorChose();
        UpdateHoverTipIfVisible();
    }

    public void SetTypeLegendHighlighted(bool highlighted)
    {
        _isTypeLegendHighlighted = highlighted;
        RefreshGlyphFocus();
    }

    private void RefreshGlyphFocus() {
        bool focus = IsVisibleInTree() && (_isNodeHovered || _isButtonHovered || _isTypeLegendHighlighted);
        if (mat == null || focus == _focusTarget) return;
        _focusTarget = focus;
        _focusTween?.Kill();
        _focusTween = CreateTween().SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
        _focusTween.TweenProperty(mat, "shader_parameter/hover", focus ? 1f : 0f, focus ? 0.15f : 0.12f);
    }

    public List<EnemyRegedit> ProduceEnemies(bool allocateVisitIndex = true)
    {
        List<EnemyRegedit> list = Type switch
        {
            LevelType.Normal => GetNormalEnemies(allocateVisitIndex),
            LevelType.Elite => GetEliteEnemies(allocateVisitIndex),
            LevelType.Boss => GetBossEnemies(),
            _ => GetEliteEnemies(allocateVisitIndex),
        };

        return list;
    }

    public void Unlock()
    {
        if (State == LevelState.Completed)
            return;
        GameInfo.FirstLevelState[SelfCoordinate] = LevelState.Unlocked;
        State = LevelState.Unlocked;
        ApplyTypeVisualStyle();
        Button.Disabled = false;
    }

    public void ApplyLoadedState()
    {
        switch (State)
        {
            case LevelState.Locked:
                ApplyLockedVisuals();
                break;

            case LevelState.Unlocked:
                Button.Disabled = false;
                ApplyTypeVisualStyle();
                break;

            case LevelState.Completed:
                Button.Disabled = true;
                ApplyCompletedVisuals();
                break;
        }
    }

    public void ApplyLockedVisuals()
    {
        ApplyTypeVisualStyle();
        Button.Disabled = true;
    }

    public void ApplyCompletedVisuals()
    {
        // Only the visual effects, no state changes
        ApplyTypeVisualStyle();
    }

    public void Completed()
    {
        bool isBoss = Type == LevelType.Boss;
        var levelProgress = GetParent().GetParent<LevelProgress>();

        if (!isBoss)
        {
            foreach (var node in NextNodes)
            {
                if (node.State == LevelState.Locked)
                    node.Unlock();
            }
        }
        var completionTween = ExplodeAnimation();
        levelProgress?.OnNodeSelected(this);
        State = LevelState.Completed;
        GameInfo.FirstLevelState[SelfCoordinate] = LevelState.Completed;
        Button.Disabled = true;
        ApplyCompletedVisuals();
        GameInfo.CompleteLevelNodeTracking(this);
        UpdateHoverTipIfVisible();
        levelProgress?.UnlockAllNodes();

        if (isBoss)
        {
            if (GameInfo.CurrentLevel <= 0 && levelProgress != null)
            {
                levelProgress.AdvanceToNextRegion();
                return;
            }

            CompleteRunAfterFinalBoss(completionTween);
            return;
        }

        SaveSystem.SaveRunCheckpoint();
    }

    private void CompleteRunAfterFinalBoss(Tween completionTween)
    {
        GameInfo.RecordCurrentRunHistory(victory: true, includeCurrentNode: false);
        SaveSystem.SaveRunCheckpoint(background: false);
        GameOverSummary.Show(this);
    }

    private void OnNodeMouseEntered()
    {
        _isNodeHovered = true;
        RefreshGlyphFocus();
        TryShowHoverTip();
    }

    private void OnNodeMouseExited()
    {
        _isNodeHovered = false;
        RefreshGlyphFocus();
        HideHoverTip();
    }

    public void StartAnimation()
    {
        // ProgressBar.Scale = new Vector2(0, 1);
        // Tween tween = CreateTween();
        // tween.TweenProperty(ProgressBar, "scale", new Vector2(1, 1), 0.5f);
    }

    public void ApplyEntranceMove(Vector2 offset, float duration, float delay)
    {
        Vector2 targetPos = Position;
        Position += offset;

        Tween tween = CreateTween();
        tween.SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);

        if (delay > 0)
            tween.TweenInterval(delay);

        tween.TweenProperty(this, "position", targetPos, duration);
    }

    public void ColorChose()
    {
        ApplyTypeVisualStyle();
    }

    private void ApplyTypeVisualStyle()
    {
        if (mat == null) return;
        int symbol = IsEncounterConcealed ? UnknownSymbol : (int)Type;
        Color tint = GetTypeRingColor();
        if (symbol != _shownSymbol) {
            _symbolTween?.Kill();
            // Unlock and world-line resolution can run in the same frame. Never flash the
            // temporary Normal glyph, or show the old type when concealing an encounter.
            int previous = _shownSymbol < 0 || IsEncounterConcealed ? symbol : _shownSymbol;
            if (_shownSymbol >= 0 && !IsEncounterConcealed && mat.GetShaderParameter("change").AsSingle() < 0.5f)
                previous = _previousSymbol;
            _previousSymbol = previous;
            bool wipe = previous != symbol && IsVisibleInTree();
            mat.SetShaderParameter("previous_symbol", previous);
            mat.SetShaderParameter("symbol", symbol);
            mat.SetShaderParameter("change", wipe ? 0f : 1f);
            _ghostMat?.SetShaderParameter("symbol", symbol);
            if (wipe) {
                _symbolTween = CreateTween().SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.InOut);
                _symbolTween.TweenProperty(mat, "shader_parameter/change", 1f, 0.22f);
            }
            _shownSymbol = symbol;
        }
        mat.SetShaderParameter("ring_color", tint);
        _ghostMat?.SetShaderParameter("ring_color", tint);
        if (_shownState != State) {
            _stateTween?.Kill();
            float available = State == LevelState.Unlocked ? 1f : 0f;
            float done = State == LevelState.Completed ? 1f : 0f;
            if (_shownState.HasValue && IsVisibleInTree()) {
                _stateTween = CreateTween().SetParallel().SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.InOut);
                _stateTween.TweenProperty(mat, "shader_parameter/available", available, 0.18f);
                _stateTween.TweenProperty(mat, "shader_parameter/completed", done, 0.27f);
            } else {
                mat.SetShaderParameter("available", available);
                mat.SetShaderParameter("completed", done);
            }
            _shownState = State;
        }
        if (EncounterTypeLabel != null)
        {
            EncounterTypeLabel.Visible = ConcealEncounterType && !IsEncounterConcealed
                && State != LevelState.Completed;
            if (EncounterTypeLabel.Visible)
            {
                EncounterTypeLabel.Text = LevelProgress.GetNodeTypeDisplayName(Type);
                EncounterTypeLabel.AddThemeColorOverride("font_color", GetTypeRingColor());
            }
        }
    }

    private Color GetTypeRingColor()
    {
        if (IsEncounterConcealed)
            return new Color("#B3CBD7");

        var levelProgress = GetParent()?.GetParent<LevelProgress>();
        if (levelProgress != null)
            return levelProgress.GetNodeTypeRingColor(Type);

        return Type switch
        {
            LevelType.Boss => new Color("#9900E6"),
            LevelType.Elite => new Color("#FF1A1A"),
            LevelType.Event => new Color("#0099FF"),
            LevelType.Shop => new Color("#FFD62E"),
            LevelType.Rest => new Color("#1AE675"),
            LevelType.Treasure => new Color("#FFB020"),
            _ => new Color("#FFFFFF"),
        };
    }

    public void PressButton()
    {
        if (State != LevelState.Unlocked)
            return;

        var levelProgress = GetParent()?.GetParent<LevelProgress>();
        if (ConcealEncounterType && levelProgress != null)
        {
            if (!levelProgress.TryPrepareNodeEntry(this))
                return;
        }
        else
        {
            levelProgress?.LockAllNodes();
        }
        switch (Type)
        {
            case LevelType.Normal:
                GotoBattle();
                break;
            case LevelType.Boss:
                GotoBattle();
                break;
            case LevelType.Elite:
                GotoBattle();
                break;
            case LevelType.Event:
                GotoEvent();
                break;
            case LevelType.Shop:
                GotoShop();
                break;
            case LevelType.Rest:
                GotoRest();
                break;
            case LevelType.Treasure:
                GotoTreasure();
                break;
        }
    }

    public async void GotoBattle()
    {
        var map = GetTree().Root.GetNodeOrNull<Map>("Map");
        map?.HideHudForBattleEntry();
        try {
            await OpenBattleFromMapAsync(map);
        } finally {
            if (GodotObject.IsInstanceValid(map)) map.FinishBattleEntry();
        }
    }

    private async Task OpenBattleFromMapAsync(Map map) {
        GameInfo.BeginLevelNodeTracking(this);
        var tween = ExplodeAnimation();
        EnsureBattleEncounter();
        int battleRandomNum = NextBattleRandomNum();
        GameInfo.NormalizePlayerCharacters();
        var prewarmTask = BattleStartResourcePreloader.PrewarmBattleNodeAsync(
            this,
            this,
            allocateEncounter: false
        );
        SceneTransitionLayer transitionLayer = SceneTransitionLayer.Ensure(this);
        if (transitionLayer != null)
            await transitionLayer.FadeToBlackAsync(0.4f);
        if (tween != null && GodotObject.IsInstanceValid(tween) && tween.IsRunning())
            await ToSignal(tween, Tween.SignalName.Finished);
        await prewarmTask;
        if (!GodotObject.IsInstanceValid(this))
        {
            if (GodotObject.IsInstanceValid(map)) map.FinishBattleEntry();
            if (transitionLayer != null && GodotObject.IsInstanceValid(transitionLayer))
                await transitionLayer.FadeFromBlackAsync(0.24f);
            return;
        }

        var layer = new CanvasLayer { Layer = 4 };
        GetTree().Root.AddChild(layer);

        var battle = BattleScene?.Instantiate<Battle>();
        if (battle == null)
        {
            layer.QueueFree();
            GetParent()?.GetParent<LevelProgress>()?.UnlockAllNodes();
            if (GodotObject.IsInstanceValid(map)) map.FinishBattleEntry();
            if (transitionLayer != null && GodotObject.IsInstanceValid(transitionLayer))
                await transitionLayer.FadeFromBlackAsync(0.24f);
            return;
        }

        battle.CurrentLevelNode = this;
        battle.BattleRandomNum = battleRandomNum;
        layer.AddChild(battle);
        await battle.WhenPresentationReadyAsync();
        if (!GodotObject.IsInstanceValid(battle))
        {
            layer.QueueFree();
            GetParent()?.GetParent<LevelProgress>()?.UnlockAllNodes();
            if (GodotObject.IsInstanceValid(map)) map.FinishBattleEntry();
            if (transitionLayer != null && GodotObject.IsInstanceValid(transitionLayer))
                await transitionLayer.FadeFromBlackAsync(0.24f);
            return;
        }

        if (transitionLayer != null && GodotObject.IsInstanceValid(transitionLayer))
            await transitionLayer.FadeFromBlackAsync(0.24f);
    }

    private void EnsureBattleEncounter()
    {
        if (EnemiesRegeditList == null || EnemiesRegeditList.Count == 0)
            EnemiesRegeditList = ProduceEnemies();

        foreach (var enemy in EnemiesRegeditList)
        {
            if (enemy != null && enemy.CurrentLife < 0)
                enemy.CurrentLife = Math.Max(1, enemy.MaxLife);
        }
    }

    private int NextBattleRandomNum()
    {
        BattleEntryCount++;
        return GameInfo.CreateRunRngSeed(
            GameInfo.GetStreamForNodeType(Type),
            GameInfo.GetBattleRngQueueIndex(this),
            BattleEntryCount ^ GameInfo.BattleFormationSalt
        );
    }

    public void GotoEvent()
    {
        GameInfo.BeginLevelNodeTracking(this);
        var rng = GameInfo.CreateRunRng(this, GameInfo.EventContentSalt);
        OpenEventInterface(GameEvent.Catalog[rng.Next(0, GameEvent.Catalog.Length)]);
    }

    private void OpenEventInterface(GameEvent gameEvent)
    {
        var gameEventInterface = EventScene.Instantiate() as EventInterface;
        if (gameEventInterface == null)
        {
            Completed();
            return;
        }

        gameEventInterface.WhichNode = this;
        gameEventInterface.ThisEvent = gameEvent;
        var tween = ExplodeAnimation();
        tween
            .Chain()
            .TweenCallback(
                Callable.From(() =>
                {
                    GetTree().Root.GetNode("Map/SiteUI").AddChild(gameEventInterface);
                })
            );
    }

    public void GotoShop()
    {
        GameInfo.BeginLevelNodeTracking(this);
        GetParent()?.GetParent<LevelProgress>()?.OnNodeSelected(this);

        var tween = ExplodeAnimation();
        tween
            .Chain()
            .TweenCallback(
                Callable.From(() =>
                {
                    var shop = SpaceStationShop.Show(this);
                    shop.WhichNode = this;
                })
            );
    }

    public void GotoRest()
    {
        GameInfo.BeginLevelNodeTracking(this);
        GetParent()?.GetParent<LevelProgress>()?.OnNodeSelected(this);
        OpenEventInterface(GameEvent.BuildRestSite(this));
    }

    public void GotoTreasure()
    {
        GameInfo.BeginLevelNodeTracking(this);
        GetParent()?.GetParent<LevelProgress>()?.OnNodeSelected(this);
        OpenEventInterface(GameEvent.BuildTreasureChest(this));
    }

    public Tween ExplodeAnimation()
    {
        Ghost.Modulate = new Color(1, 1, 1, 1);
        Ghost.Scale = Vector2.One;
        Tween tween = CreateTween();
        tween.TweenProperty(Ghost, "scale", Vector2.One * 1.48f, 0.3f);
        tween
            .Parallel()
            .TweenProperty(Ghost, "modulate", new Color(1, 1, 1, 0f), 0.3f)
            .SetEase(Tween.EaseType.Out);
        tween.TweenCallback(
            Callable.From(() =>
            {
                Ghost.Scale = Vector2.One;
                Ghost.Modulate = new Color(1, 1, 1, 0);
            })
        );
        return tween;
    }

    public static void RandomPosition<T>(List<T> list, int RandomNum)
        where T : EnemyRegedit
    {
        var positions = Enumerable.Range(1, Battle.MaxEnemyFormationSlots).ToList();

        foreach (var enemy in list)
        {
            if (enemy == null || enemy.PositionIndex <= 0)
                continue;

            positions.Remove(enemy.PositionIndex);
        }

        foreach (var enemy in list)
        {
            if (enemy == null)
                continue;
            if (enemy.PositionIndex > 0)
                continue;
            if (positions.Count == 0)
                break;

            int posIndex = 0;
            enemy.PositionIndex = positions[posIndex];
            positions.RemoveAt(posIndex);
        }
    }

    public List<EnemyRegedit> GetNormalEnemies(bool allocateVisitIndex = true)
    {
        int visitIndex = allocateVisitIndex
            ? GameInfo.ResolveNormalBattleVisitIndex(this)
            : GameInfo.PeekNormalBattleVisitIndex(this);
        int formationIndex = GameInfo.GetNormalEncounterFormationIndex(visitIndex);
        return NormalBattleEncounter.BuildFormation(GameInfo.CurrentLevel, formationIndex);
    }

    public List<EnemyRegedit> GetEliteEnemies(bool allocateVisitIndex = true)
    {
        int visitIndex = allocateVisitIndex
            ? GameInfo.ResolveEliteBattleVisitIndex(this)
            : GameInfo.PeekEliteBattleVisitIndex(this);
        int catalogIndex = GameInfo.GetEliteEncounterCatalogIndex(visitIndex);
        EnemyRegedit elite = EliteBattleEncounter.BuildElite(GameInfo.CurrentLevel, catalogIndex);
        List<EnemyRegedit> list = new() { elite };
        list[0].PositionIndex = Battle.EnemyCenterFormationSlot;
        if (GameInfo.CurrentLevel > 0)
            ApplyEliteRegionTwoMultiplier(list[0]);
        return list;
    }

    public List<EnemyRegedit> GetBossEnemies()
    {
        EnemyRegedit boss = PickBossForThisNode();
        boss.PositionIndex =
            boss is WarRegedit ? Battle.MaxEnemyFormationSlots : Battle.EnemyCenterFormationSlot;
        if (GameInfo.CurrentLevel > 0)
            ApplyStatMultiplier(boss, RegionTwoBossStatMultiplier);
        List<EnemyRegedit> list = new() { boss };
        return list;
    }

    private EnemyRegedit PickBossForThisNode()
    {
        EnemyRegedit[] bossCatalog =
            GameInfo.CurrentLevel > 0
                ? [new DeathRegedit()]
                : [new WarRegedit(), new HavocRegedit()];
        var rng = GameInfo.CreateRunRng(this);
        EnemyRegedit boss = bossCatalog[rng.Next(bossCatalog.Length)];
        return boss.GetRegedit();
    }

    private static EnemyRegedit[] BuildBossCatalog()
    {
        return [new WarRegedit(), new HavocRegedit(), new DeathRegedit()];
    }

    private static HashSet<string> GetDefeatedBossNames()
    {
        return GameInfo
                .CompletedLevelNodeRecords?.Values.Where(record =>
                    record != null && record.NodeType == LevelType.Boss
                )
                .SelectMany(record => record.EnemyNames ?? new List<string>())
                .Where(name => !string.IsNullOrWhiteSpace(name))
                .Select(GetEnemyIdentity)
                .ToHashSet(StringComparer.Ordinal) ?? new HashSet<string>(StringComparer.Ordinal);
    }

    private static string GetBossIdentity(EnemyRegedit boss) => GetEnemyIdentity(boss);

    private static string GetEnemyIdentity(EnemyRegedit enemy) =>
        GetEnemyIdentity(enemy?.CharacterName);

    private static string GetEnemyIdentity(string name) =>
        string.IsNullOrWhiteSpace(name) ? string.Empty : name.Trim();

    private static void ApplyStatMultiplier(EnemyRegedit enemy, float multiplier)
    {
        if (enemy == null)
            return;

        enemy.ApplyStatMultiplier(multiplier, multiplier);
    }

    private static void ApplyEliteRegionTwoMultiplier(EnemyRegedit enemy)
    {
        if (enemy == null)
            return;

        enemy.ApplyStatMultiplier(RegionTwoEliteStatMultiplier, RegionTwoEliteMaxLifeMultiplier);
    }

    private void UpdateHoverTipIfVisible()
    {
        if (_hoverTip == null || !GodotObject.IsInstanceValid(_hoverTip) || !_hoverTip.Tracks(this))
            return;

        string text = BuildHoverTipText();
        if (string.IsNullOrWhiteSpace(text))
        {
            HideHoverTip();
            return;
        }

        if (_lastHoverTipText == text) return;
        _hoverTip.Present(this, text);
        _lastHoverTipText = text;
    }

    private string BuildHoverTipText()
    {
        if (ConcealEncounterType && State != LevelState.Completed)
        {
            var levelProgress = GetParent()?.GetParent<LevelProgress>();
            if (levelProgress != null && SelfCoordinate.X == levelProgress.RoadStageCount - 1)
                return "[b]终点 · 首领[/b]\n所有世界线的最后一个节点固定为首领。";
            if (!IsEncounterConcealed)
            {
                string title = IsFixedEncounterType ? "固定节点" : "下一节点";
                return ColorizeHoverTipText($"[b]{title} · {LevelProgress.GetNodeTypeDisplayName(Type)}[/b]");
            }
            string probabilities = levelProgress?.GetNodeProbabilityText(SelfCoordinate.X) ?? string.Empty;
            return $"[b]未知节点[/b]\n\n{probabilities}";
        }

        string bossPreview = BuildBossPreviewText();
        string summary = GameInfo.GetLevelNodeCompletionSummary(SelfCoordinate);
        string dropPreview = GameInfo.BuildBattleRewardDropPreviewText();
        if (string.IsNullOrWhiteSpace(summary))
        {
            if (!string.IsNullOrWhiteSpace(bossPreview))
                return ColorizeHoverTipText(bossPreview);

            string emptyRecordText = I18n.Tr(
                "ui.map.node_record_empty",
                "[b]节点记录[/b]\n该节点暂无完成记录。"
            );
            if (!string.IsNullOrWhiteSpace(dropPreview))
                emptyRecordText += $"\n\n{dropPreview}";
            return ColorizeHoverTipText(emptyRecordText);
        }

        string text = string.IsNullOrWhiteSpace(bossPreview)
            ? I18n.Format(
                "ui.map.node_record_summary",
                "[b]节点记录[/b]\n{summary}",
                ("summary", summary)
            )
            : I18n.Format(
                "ui.map.node_record_with_boss",
                "{boss}\n\n[b]节点记录[/b]\n{summary}",
                ("boss", bossPreview),
                ("summary", summary)
            );

        return ColorizeHoverTipText(text);
    }

    private string BuildBossPreviewText()
    {
        if (Type != LevelType.Boss)
            return string.Empty;

        EnemyRegedit boss = GetBossEnemies().FirstOrDefault();
        string bossName = string.IsNullOrWhiteSpace(boss?.CharacterName)
            ? I18n.Tr("ui.common.unknown", "未知")
            : boss.CharacterName;
        return I18n.Format(
            "ui.map.boss_preview",
            "[b]Boss[/b]\n即将遭遇：[color=#ff6b8b]{name}[/color]",
            ("name", bossName)
        );
    }

    private static string ColorizeHoverTipText(string text)
    {
        text = GlobalFunction.ColorizeNumbers(text);
        return GlobalFunction.ColorizeKeywords(text);
    }

    private NodeHoloTip EnsureHoverTip() => GodotObject.IsInstanceValid(_hoverTip) ? _hoverTip
        : _hoverTip = GetTree()?.Root.GetNodeOrNull<NodeHoloTip>("Map/NodeProjection/NodeHoloTip");

    private void TryShowHoverTip()
    {
        if (!ShouldShowHoverTip())
        {
            HideHoverTip();
            return;
        }

        if (HasVisibleBlockingSiteUi())
        {
            HideHoverTip();
            return;
        }

        var tip = EnsureHoverTip();
        if (tip == null)
            return;

        if (tip.Tracks(this))
            return;

        string text = BuildHoverTipText();
        if (string.IsNullOrWhiteSpace(text))
        {
            HideHoverTip();
            return;
        }

        tip.Present(this, text);
        _lastHoverTipText = text;
    }

    private bool ShouldShowHoverTip()
    {
        return _isNodeHovered
            && IsVisibleInTree()
            && (State == LevelState.Completed || ConcealEncounterType || Type == LevelType.Boss);
    }

    private void HideHoverTip()
    {
        if (_hoverTip != null && GodotObject.IsInstanceValid(_hoverTip))
            _hoverTip.Dismiss(this);

        _lastHoverTipText = null;
    }

    private bool HasVisibleBlockingSiteUi()
    {
        var root = GetTree()?.Root;
        if (root == null)
            return false;

        var map = root.GetNodeOrNull<Map>("Map") ?? root.GetNodeOrNull<Map>("/root/Map");
        if (map?.IsMapInteractionBlocked() == true && !map.IsMapPeekModeActive)
            return true;

        var siteUiLayer =
            root.GetNodeOrNull<CanvasLayer>("Map/SiteUI")
            ?? root.GetNodeOrNull<CanvasLayer>("/root/Map/SiteUI");
        var frontUiLayer =
            root.GetNodeOrNull<CanvasLayer>("Map/BattleReadyLayer")
            ?? root.GetNodeOrNull<CanvasLayer>("/root/Map/BattleReadyLayer");

        return LayerHasVisibleChildren(siteUiLayer) || LayerHasVisibleChildren(frontUiLayer);
    }

    private static bool LayerHasVisibleChildren(CanvasLayer layer)
    {
        if (layer == null)
            return false;

        foreach (Node child in layer.GetChildren())
        {
            if (child == null || child.IsQueuedForDeletion())
                continue;

            if (child is CanvasLayer canvasLayer)
            {
                if (canvasLayer.Visible)
                    return true;
                continue;
            }

            if (child is CanvasItem canvasItem)
            {
                if (canvasItem.IsVisibleInTree())
                    return true;
                continue;
            }
        }

        return false;
    }
}
