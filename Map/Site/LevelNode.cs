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
    private StarMapController _starChart;

    public override void _Ready()
    {
        _starChart = GetParent() as StarMapController;
        MouseFilter = MouseFilterEnum.Pass;
        mat = Material.Duplicate() as ShaderMaterial;
        mat.ResourceLocalToScene = true;
        mat.SetShaderParameter("hover", 0f);
        mat.SetShaderParameter("glint_phase", Mathf.PosMod(SelfCoordinate.X * .618034f, 1f));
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
        Button.Pressed += () => {
            if (GetParent() is StarMapController chart && chart.FocusIfBehind(SelfCoordinate.X)) return;
            PressButton();
        };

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

    internal void SetStarLabelOpacity(float opacity) {
        if (EncounterTypeLabel == null) return;
        EncounterTypeLabel.SelfModulate = new Color(Colors.White, opacity);
        EncounterTypeLabel.Visible = opacity > 0f && State == LevelState.Unlocked;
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

        double lifeBonus = GameInfo.RegionEnemyLifeBonusPercent;
        foreach (var enemy in list) enemy?.SetRegionLifeBonus(lifeBonus);
        return list;
    }

    public void Unlock()
    {
        if (State == LevelState.Completed)
            return;
        Visible = true;
        GameInfo.FirstLevelState[SelfCoordinate] = LevelState.Unlocked;
        State = LevelState.Unlocked;
        ApplyTypeVisualStyle();
        UpdateHoverTipIfVisible();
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

    internal void SetCompletionProgress(float progress) => mat.SetShaderParameter("completed", progress);

    public void Completed()
    {
        if (State == LevelState.Completed) return;
        bool isBoss = Type == LevelType.Boss;
        var levelProgress = GetParent()?.GetParent<LevelProgress>();
        var completionTween = isBoss || _starChart == null ? ExplodeAnimation() : null;
        State = LevelState.Completed;
        GameInfo.FirstLevelState[SelfCoordinate] = LevelState.Completed;
        Button.Disabled = true;
        ApplyCompletedVisuals();
        GameInfo.CompleteLevelNodeTracking(this);
        UpdateHoverTipIfVisible();
        if (!isBoss) {
            levelProgress?.OnExplorationNodeCompleted(this);
            levelProgress?.UnlockAllNodes();
        }

        if (isBoss)
        {
            if (GameInfo.HasNextRegion)
            {
                if (levelProgress != null)
                    levelProgress.AdvanceToNextRegion();
                else
                    SaveSystem.SaveRunCheckpoint(background: false);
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
        HideHoverTip(animate: IsVisibleInTree());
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
            // StarMapController owns the check animation when returning from an encounter.
            if (_shownState.HasValue && IsVisibleInTree() && !(_starChart != null && State == LevelState.Completed && Type != LevelType.Boss)) {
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
            bool showName = ConcealEncounterType && !IsEncounterConcealed && State != LevelState.Completed;
            EncounterTypeLabel.Visible = showName && (_starChart == null || EncounterTypeLabel.SelfModulate.A > 0f);
            if (showName)
            {
                EncounterTypeLabel.Text = LevelProgress.GetNodeTypeDisplayName(Type);
                float lift = Type switch { LevelType.Boss => .59f, LevelType.Elite => .42f, _ => .26f };
                EncounterTypeLabel.AddThemeColorOverride("font_color", tint.Lerp(Colors.White, lift));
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
        var entryScenes = await prewarmTask;
        if (!GodotObject.IsInstanceValid(this))
        {
            if (GodotObject.IsInstanceValid(map)) map.FinishBattleEntry();
            if (transitionLayer != null && GodotObject.IsInstanceValid(transitionLayer))
                await transitionLayer.FadeFromBlackAsync(0.24f);
            return;
        }

        var layer = new CanvasLayer { Layer = 4 };
        GetTree().Root.AddChild(layer);

        var levelProgress = GetParent()?.GetParent<LevelProgress>();
        var battle = BattleScene?.Instantiate<Battle>();
        if (battle == null)
        {
            layer.QueueFree();
            levelProgress?.AbandonVisit(this);
            levelProgress?.UnlockAllNodes();
            if (GodotObject.IsInstanceValid(map)) map.FinishBattleEntry();
            if (transitionLayer != null && GodotObject.IsInstanceValid(transitionLayer))
                await transitionLayer.FadeFromBlackAsync(0.24f);
            return;
        }

        battle.CurrentLevelNode = this;
        battle.BattleRandomNum = battleRandomNum;
        layer.AddChild(battle);
        bool presentationReady = await battle.WhenPresentationReadyAsync();
        GC.KeepAlive(entryScenes); // The live instances now own their art, not the map record.
        if (!presentationReady || !GodotObject.IsInstanceValid(battle))
        {
            layer.QueueFree();
            levelProgress?.AbandonVisit(this);
            levelProgress?.UnlockAllNodes();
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

        double lifeBonus = GameInfo.RegionEnemyLifeBonusPercent;
        foreach (var enemy in EnemiesRegeditList)
        {
            if (enemy == null) continue;
            enemy.SetRegionLifeBonus(lifeBonus);
            if (enemy.CurrentLife < 0)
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
        OpenEventInterface(GameEvent.ForVisit(GameInfo.GetNodeContentQueueIndex(this)));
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

        var tween = ExplodeAnimation();
        tween
            .Chain()
            .TweenCallback(
                Callable.From(() =>
                {
                    SpaceStationShop.Show(this, this);
                })
            );
    }

    public void GotoRest()
    {
        GameInfo.BeginLevelNodeTracking(this);
        OpenEventInterface(GameEvent.BuildRestSite(this));
    }

    public void GotoTreasure()
    {
        GameInfo.BeginLevelNodeTracking(this);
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
        EnemyRegedit[] bossCatalog = GameInfo.CurrentLevel switch {
            >= 2 => [new EternityRegedit()],
            1 => [new DeathRegedit()],
            _ => [new WarRegedit(), new HavocRegedit()],
        };
        var rng = GameInfo.CreateRunRng(this);
        EnemyRegedit boss = bossCatalog[rng.Next(bossCatalog.Length)];
        return boss.GetRegedit();
    }

    private static EnemyRegedit[] BuildBossCatalog()
    {
        return [new WarRegedit(), new HavocRegedit(), new DeathRegedit(), new EternityRegedit()];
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

    private void UpdateHoverTipIfVisible() {
        if (GodotObject.IsInstanceValid(_hoverTip) && _hoverTip.Tracks(this))
            _hoverTip.Present(this, BuildHoverTip());
    }

    private NodeHoloTip.Entry BuildHoverTip() {
        Color accent = GetTypeRingColor().Lerp(new Color("e0edf5"), 0.58f);
        if (IsEncounterConcealed)
            return new(I18n.Tr("ui.map.tip.unknown", "未知节点"), I18n.Tr("ui.map.tip.locked", "尚未揭开"),
                I18n.Tr("ui.map.tip.reveal_first", "揭开后才能进入。"), accent);

        string type = I18n.Tr($"ui.map.node_type.{Type.ToString().ToLowerInvariant()}", LevelProgress.GetNodeTypeDisplayName(Type));
        bool boss = Type == LevelType.Boss;
        if (State == LevelState.Completed) {
            string summary = GameInfo.GetLevelNodeCompletionSummary(SelfCoordinate);
            if (string.IsNullOrWhiteSpace(summary)) {
                summary = I18n.Tr("ui.map.tip.empty", "该节点暂无完成记录。");
                string drops = GameInfo.BuildBattleRewardDropPreviewText();
                if (!string.IsNullOrWhiteSpace(drops)) summary += $"\n\n{drops}";
            }
            string title = boss ? BossTitle(type) : I18n.Tr("ui.map.tip.record", "节点记录");
            return new(title, I18n.Tr("ui.map.tip.completed", "已完成"),
                ColorizeHoverTipText(summary), accent);
        }

        string status = IsFixedEncounterType || boss ? I18n.Tr("ui.map.tip.fixed", "固定节点") : I18n.Tr("ui.map.tip.revealed", "已揭开");
        var (total, next) = GameInfo.GetRegionLifeGrowth();
        if (boss) {
            string free = I18n.Tr("ui.map.tip.free", "不消耗跳跃次数");
            string challenge = I18n.Format("ui.map.tip.challenge", "随时可挑战　·　{free}", ("free", $"[color=#b1e3d4]{free}[/color]"));
            string hp = NodeHoloTip.StatRow(I18n.Tr("ui.map.tip.boss_hp", "首领生命上限"), total);
            return new(BossTitle(type), status, $"{challenge}\n[table=4]{hp}[/table]", accent);
        }

        int slot = SelfCoordinate.X;
        bool pending = GameInfo.PendingVisitSlot == slot;
        int jumps = GameInfo.RegionVisitLimit - GameInfo.RegionVisitsUsed + (pending ? 1 : 0);
        string body = pending ? I18n.Tr("ui.map.tip.resume", "继续此节点，不重复消耗跳跃次数。")
            : jumps <= 0 ? I18n.Tr("ui.map.tip.exhausted", "跳跃次数已用尽，请挑战首领。")
            : _starChart?.IsBehind(slot) == true ? I18n.Tr("ui.map.tip.focus", "点击转至正面，不消耗跳跃次数。")
            : BuildVisitHint(slot);
        if (jumps > 0) {
            string stats = NodeHoloTip.StatRow(I18n.Tr("ui.map.tip.hp", "敌人生命上限"), total, total + next);
            if (jumps > 1)
                stats += NodeHoloTip.StatRow(I18n.Tr("ui.map.tip.growth", "每跳增幅"), next, next + GameInfo.LifeGrowthStep(Type));
            body += $"\n[table=4]{stats}[/table]";
        }
        return new(type, status, body, accent);
    }

    // Use the battle's seeded pick without preparing the encounter or allocating a visit.
    private string BossTitle(string type) => $"{type} · {LocalizationHelper.GetEnemyDisplayName(PickBossForThisNode())}";

    private string BuildVisitHint(int slot) {
        int count = GameInfo.PreviewAdjacentReveals(slot).Length;
        string cost = I18n.Format("ui.map.tip.cost", "消耗 {cost} 次跳跃", ("cost", "[color=#ffce91]1[/color]"));
        string result = count > 0 ? I18n.Format("ui.map.tip.reveal", "完成后揭开 {count} 个相邻节点", ("count", $"[color=#b1e3d4]{count}[/color]"))
            : GameInfo.GetNodeRevealCount(Type) > 0 ? I18n.Tr("ui.map.tip.explored", "相邻节点已全部揭开")
            : I18n.Tr("ui.map.tip.no_reveal", "不揭开其他节点");
        return $"{cost}  [color=#8197a6]·[/color]  {result}";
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

        tip.Present(this, BuildHoverTip());
    }

    private bool ShouldShowHoverTip()
    {
        return _isNodeHovered
            && _starChart?.IsDragging != true
            && IsVisibleInTree()
            && (State == LevelState.Completed || ConcealEncounterType || Type == LevelType.Boss);
    }

    internal void HideHoverTip(bool animate = false) {
        if (GodotObject.IsInstanceValid(_hoverTip)) _hoverTip.Dismiss(this, animate);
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
