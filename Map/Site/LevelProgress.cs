using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;

public partial class LevelProgress : Control
{
    public const float RestHealPercent = 0.4f;
    public const float RestSingleHealPercent = 0.7f;

    [ExportGroup("Node Colors")]
    [Export]
    public Color NormalNodeColor = new("#FFFFFF");

    [Export]
    public Color EventNodeColor = new("#0099FF");

    [Export]
    public Color ShopNodeColor = new("#FFD62E");

    [Export]
    public Color RestNodeColor = new("#1AE675");

    [Export]
    public Color EliteNodeColor = new("#FF1A1A");

    [Export]
    public Color BossNodeColor = new("#9900E6");

    [Export]
    public Color TreasureNodeColor = new("#FFB020");

    public Color GetNodeTypeRingColor(LevelNode.LevelType type)
    {
        return type switch
        {
            LevelNode.LevelType.Boss => BossNodeColor,
            LevelNode.LevelType.Elite => EliteNodeColor,
            LevelNode.LevelType.Event => EventNodeColor,
            LevelNode.LevelType.Shop => ShopNodeColor,
            LevelNode.LevelType.Rest => RestNodeColor,
            LevelNode.LevelType.Treasure => TreasureNodeColor,
            _ => NormalNodeColor,
        };
    }
    private readonly List<LevelNode> _mapNodes = new();
    private StarMapController _nodeContainer;
    private CanvasLayer _siteUiLayer;
    private Map _map;
    private bool _manualLock;
    private bool _manualLockSawBlockingUi;
    private bool _interactionBlocked;
    private bool _advancingRegion;

    public int MapRevision { get; private set; }
    public LevelNode BossNode => _mapNodes.Count == GameInfo.RegionNodeCount ? _mapNodes[GameInfo.BossSlot] : null;
    public int TotalOfType(LevelNode.LevelType type) => _mapNodes.Count(node => node.Type == type);
    public int RemainingOfType(LevelNode.LevelType type) => _mapNodes.Count(node => node.Type == type && node.State != LevelNode.LevelState.Completed);

    public override void _Ready()
    {
        _map = GetParent() as Map;
        if (_map?.WarmupMode == true)
        {
            SetProcess(false);
            return;
        }

        MouseFilter = MouseFilterEnum.Ignore;
        _nodeContainer = new StarMapController { Name = "RoadNodes", Size = new Vector2(1920, 1080) };
        AddChild(_nodeContainer);

        _siteUiLayer = GetTree().Root.GetNodeOrNull<CanvasLayer>("Map/SiteUI");
        EnsureRegionAdvancedFromCompletedBoss();
        GenerateMap();
        RefreshNodeInteractivity();
    }

    public override void _Process(double delta)
    {
        bool interactionBlocked = IsInteractionBlockedByUi();
        if (_manualLock && interactionBlocked)
            _manualLockSawBlockingUi = true;

        bool releasedManualLock = false;
        if (_manualLock && _manualLockSawBlockingUi && !interactionBlocked)
        {
            _manualLock = false;
            _manualLockSawBlockingUi = false;
            releasedManualLock = true;
        }

        _nodeContainer.IsPreview = _map?.IsMapPeekModeActive == true;
        _nodeContainer.InputEnabled = !GameInfo.RunFinished && !_advancingRegion &&
            (_nodeContainer.IsPreview || (!_manualLock && !interactionBlocked));
        bool needsRefresh = HasStaleNodeInteractivity(interactionBlocked);
        if (interactionBlocked == _interactionBlocked && !releasedManualLock && !needsRefresh)
            return;

        _interactionBlocked = interactionBlocked;
        RefreshNodeInteractivity();
    }

    public void LockAllNodes()
    {
        _manualLock = true;
        _manualLockSawBlockingUi = false;
        RefreshNodeInteractivity();
    }

    public void UnlockAllNodes()
    {
        _manualLock = false;
        _manualLockSawBlockingUi = false;
        RefreshNodeInteractivity();
        CallDeferred(nameof(RefreshNodeInteractivity));
    }

    /// <summary>
    /// Passive diagnostic for map-node pointer routing. It injects only synthetic mouse-motion
    /// events through the current viewport and never presses a node button.
    /// </summary>
    public Task<IReadOnlyList<MapNodePointerProbe.Result>> RunPointerInputProbeAsync()
    {
        IEnumerable<LevelNode> nodes = _mapNodes
            .Where(node => node != null)
            .ToArray();
        return MapNodePointerProbe.RunAsync(this, nodes);
    }

    private void RefreshNodeInteractivity()
    {
        bool hasChildren = HasVisibleSiteUi();
        bool interactionBlocked = IsInteractionBlockedByUi();
        if (_manualLock && interactionBlocked)
            _manualLockSawBlockingUi = true;

        if (hasChildren)
        {
            _manualLock = false;
        }
        if (!_manualLock)
            _manualLockSawBlockingUi = false;

        _interactionBlocked = interactionBlocked;

        bool blocked = _manualLock || _advancingRegion || interactionBlocked || GameInfo.RunFinished;
        foreach (var node in _mapNodes) {
            bool available = IsAvailable(node);
            node.Button.Disabled = blocked || !available;
            // Still show what was discovered after the last visit, without suggesting it is selectable.
            node.SelfModulate = node.State == LevelNode.LevelState.Unlocked && !available ? Colors.DarkGray : Colors.White;
        }
    }

    private bool HasStaleNodeInteractivity(bool interactionBlocked) {
        bool blocked = _manualLock || _advancingRegion || interactionBlocked || GameInfo.RunFinished;
        foreach (var node in _mapNodes)
            if (node.Button.Disabled != (blocked || !IsAvailable(node))) return true;
        return false;
    }

    private static bool IsAvailable(LevelNode node) => node?.State == LevelNode.LevelState.Unlocked
        && (node.Type == LevelNode.LevelType.Boss || GameInfo.RegionVisitsUsed < GameInfo.RegionVisitLimit
            || GameInfo.PendingVisitSlot == node.SelfCoordinate.X);

    private bool IsInteractionBlockedByUi()
    {
        _map ??= GetParent() as Map;
        return _map?.IsMapInteractionBlocked() == true || HasVisibleSiteUi();
    }

    private bool HasVisibleSiteUi()
    {
        if (_siteUiLayer == null)
            return false;

        foreach (Node child in _siteUiLayer.GetChildren())
        {
            if (IsVisibleBlockingUiNode(child))
                return true;
        }

        return false;
    }

    private static bool IsVisibleBlockingUiNode(Node node)
    {
        if (node == null || node.IsQueuedForDeletion())
            return false;

        if (node is CanvasLayer canvasLayer)
            return canvasLayer.Visible;

        if (node is CanvasItem canvasItem)
            return canvasItem.IsVisibleInTree();

        foreach (Node child in node.GetChildren())
        {
            if (IsVisibleBlockingUiNode(child))
                return true;
        }

        return false;
    }

    private void GenerateMap() {
        GameInfo.PrepareRegionNodes();
        _mapNodes.Clear();
        foreach (Node child in _nodeContainer.GetChildren()) {
            _nodeContainer.RemoveChild(child);
            child.QueueFree();
        }
        var scene = GD.Load<PackedScene>("res://Map/Site/LevelNode.tscn");
        for (int i = 0; i < GameInfo.RegionNodeCount; i++) {
            var key = new Vector2I(i, 0);
            var node = scene.Instantiate<LevelNode>();
            node.SelfCoordinate = key;
            node.ConcealEncounterType = true;
            node.IsFixedEncounterType = GameInfo.IsFixedRegionSlot(i);
            node.Type = GameInfo.WorldLineNodeTypes[key];
            node.State = GameInfo.FirstLevelState[key];
            node.RandomNum = GameInfo.CreateWorldLineRng(i, 0).Next();
            _nodeContainer.AddChild(node);
            _mapNodes.Add(node);
        }
        _nodeContainer.Bind(_mapNodes, StarArea);
        GameInfo.RefreshBattleItemDropChancePreview();
        MapRevision++;
    }

    public bool CanEnterBoss() => IsAvailable(BossNode) && !_advancingRegion && !_manualLock && !GameInfo.RunFinished && !IsInteractionBlockedByUi();

    public bool TryPrepareNodeEntry(LevelNode node) {
        if (!_mapNodes.Contains(node) || !IsAvailable(node) || _manualLock || _advancingRegion || GameInfo.RunFinished || IsInteractionBlockedByUi())
            return false;
        LockAllNodes();
        if (node.Type != LevelNode.LevelType.Boss && GameInfo.PendingVisitSlot != node.SelfCoordinate.X) {
            GameInfo.RegionVisitsUsed++;
            GameInfo.PendingVisitSlot = node.SelfCoordinate.X;
        }
        // Reserve content/reward rolls in visit order, not scattered position order.
        if (!GameInfo.NodeContentQueueIndices.ContainsKey(node.SelfCoordinate)) {
            int index = GameInfo.NodeContentQueueIndices.Keys.Count(key => GameInfo.WorldLineNodeTypes.GetValueOrDefault(key) == node.Type);
            GameInfo.RegisterNodeContentQueueIndex(node.SelfCoordinate, index);
        }
        if (GameInfo.IsBattleNodeType(node.Type) && !GameInfo.NodeRegionBattleQueueIndices.ContainsKey(node.SelfCoordinate))
            GameInfo.RegisterNodeRegionBattleQueueIndex(node.SelfCoordinate, GameInfo.NodeRegionBattleQueueIndices.Count);
        node.ContentQueueIndex = GameInfo.GetNodeContentQueueIndex(node);
        if (GameInfo.IsBattleNodeType(node.Type)) node.RegionBattleQueueIndex = GameInfo.GetNodeRegionBattleQueueIndex(node);
        MapRevision++;
        // Entry is provisional. Persist the visit cost together with node completion,
        // so quitting an unfinished encounter restores the previous checkpoint.
        return true;
    }

    // A deliberate exit is not a checkpoint resume: re-entering costs another visit.
    public void AbandonVisit(LevelNode node) {
        if (node == null || !_mapNodes.Contains(node) || node.SelfCoordinate.X != GameInfo.PendingVisitSlot) return;
        GameInfo.PendingVisitSlot = -1;
        _nodeContainer.QueueReturnFocus();
        MapRevision++;
        RefreshNodeInteractivity();
        SaveSystem.SaveRunCheckpoint(background: false);
    }

    public void OnExplorationNodeCompleted(LevelNode completed) {
        GameInfo.PendingVisitSlot = -1;
        int source = completed.SelfCoordinate.X;
        int[] targets = GameInfo.PreviewAdjacentReveals(source);
        foreach (int target in targets) _mapNodes[target].Unlock();
        var scan = GameInfo.ScanStrandedFrontier();
        if (scan.HasValue) _mapNodes[scan.Value.Target].Unlock();
        _nodeContainer.Reveal(source, targets, scan);
        MapRevision++;
    }

    internal static string GetNodeTypeDisplayName(LevelNode.LevelType type) => type switch
    {
        LevelNode.LevelType.Event => "事件",
        LevelNode.LevelType.Shop => "商店",
        LevelNode.LevelType.Rest => "休息",
        LevelNode.LevelType.Elite => "精英",
        LevelNode.LevelType.Treasure => "宝箱",
        LevelNode.LevelType.Boss => "首领",
        _ => "普通战斗",
    };

    public async void AdvanceToNextRegion()
    {
        if (_advancingRegion) return;
        _advancingRegion = true;
        RefreshNodeInteractivity();
        var transition = SceneTransitionLayer.Ensure(this);
        if (transition != null)
            await transition.FadeToBlackAsync(0.36f);

        bool showBossRelicChoice = CommitRegionAdvance();
        _advancingRegion = false;

        GenerateMap();
        RefreshNodeInteractivity();

        _map ??= GetParent() as Map;
        if (_map?.PlayerResourceState != null)
            _map.PlayerResourceState.RefreshPartyLifeResource();
        _map?.ForceUpdateRegionLabel();
        _map?.ResetCameraToStart();

        if (GetTree() != null)
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);

        // 切换区域时同步存档，确保新地图与区域进度可被继续游戏读取。
        SaveSystem.SaveRunCheckpoint(background: false);

        if (transition != null)
            await transition.FadeFromBlackAsync(0.36f);

        if (showBossRelicChoice)
            BossRelicChoice.Show(this);
    }

    private void EnsureRegionAdvancedFromCompletedBoss()
    {
        if (!GameInfo.NeedsRegionTransitionRecovery())
            return;

        bool showBossRelicChoice = PrepareRegionMapState(
            targetLevel: 1,
            offerBossRelicChoice: BossRelicChoice.ShouldShowPendingChoice()
        );
        SaveSystem.SaveRunCheckpoint(background: false);

        _map ??= GetParent() as Map;
        _map?.PlayerResourceState?.RefreshPartyLifeResource();
        _map?.ForceUpdateRegionLabel();

        if (showBossRelicChoice)
            CallDeferred(nameof(ShowPendingBossRelicChoiceIfNeeded));
    }

    private bool CommitRegionAdvance()
    {
        int nextLevel = Math.Max(0, GameInfo.CurrentLevel) + 1;
        return PrepareRegionMapState(nextLevel, offerBossRelicChoice: nextLevel == 1);
    }

    private bool PrepareRegionMapState(int targetLevel, bool offerBossRelicChoice)
    {
        GameInfo.CurrentLevel = Math.Max(0, targetLevel);
        GameInfo.ApplyDifficultyRegionEntryLife(targetLevel);
        GameInfo.ResetNormalBattleVisitState();
        GameInfo.ResetEliteBattleVisitState();
        if (offerBossRelicChoice)
            GameInfo.PendingBossRelicChoice = true;
        GameInfo.FirstLevelState.Clear();
        GameInfo.NodeRelicQueueStarts.Clear();
        GameInfo.NodeRelicQueueSlots.Clear();
        ResetMapInteractionLocks();
        return offerBossRelicChoice;
    }

    private void ResetMapInteractionLocks()
    {
        _manualLock = false;
        _manualLockSawBlockingUi = false;
        _interactionBlocked = false;
    }

    private void ShowPendingBossRelicChoiceIfNeeded()
    {
        if (!BossRelicChoice.ShouldShowPendingChoice())
            return;

        BossRelicChoice.Show(this);
    }
}
