using Godot;

public partial class WorldLinePanel : PanelContainer {
    private LevelProgress _progress;
    private int _revision = -1;
    private VBoxContainer Rows => field ??= GetNode<VBoxContainer>("%Rows");
    private Label Budget => field ??= GetNode<Label>("%Budget");

    public override void _Ready() {
        foreach (WorldLineProbabilityRow row in Rows.GetChildren()) {
            row.MouseEntered += () => _progress?.HighlightType(row.EncounterType);
            row.MouseExited += () => _progress?.HighlightType(null);
            row.GuiInput += input => {
                if (input is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left })
                    _progress?.Locate(row.EncounterType);
            };
        }
    }

    public void Bind(LevelProgress progress) {
        _progress = progress;
        _revision = -1;
        Refresh();
    }

    public void Refresh() {
        if (_progress == null || _revision == _progress.MapRevision) return;
        _revision = _progress.MapRevision;
        Budget.Text = $"剩余跳跃次数   {GameInfo.RegionVisitLimit - GameInfo.RegionVisitsUsed} / {GameInfo.RegionVisitLimit}";
        int jumps = GameInfo.RegionVisitLimit - GameInfo.RegionVisitsUsed + (GameInfo.PendingVisitSlot >= 0 ? 1 : 0);
        var (lifeBonus, next) = GameInfo.GetRegionLifeGrowth();
        var bonus = GetNode<Label>("%EnemyLifeBonus");
        bonus.Text = jumps > 0 ? $"敌人生命上限   +{lifeBonus:0.#}%  →  +{lifeBonus + next:0.#}%"
            : $"首领生命上限   +{lifeBonus:0.#}%";
        bonus.MouseFilter = jumps > 0 ? MouseFilterEnum.Pass : MouseFilterEnum.Ignore;
        string Forecast(LevelNode.LevelType type) => $"+{next + GameInfo.LifeGrowthStep(type):0.#}%";
        GetNode<Label>("%GrowthForecast").Text = jumps switch {
            <= 0 => "跳跃已用尽，本区加成已确定。",
            1 => $"最后一跳 +{next:0.#}%   ·   直接挑战首领不增加",
            _ => $"本跳 +{next:0.#}%   ·   再下一跳增幅\n" +
                $"普通 {Forecast(LevelNode.LevelType.Normal)}    其他 {Forecast(LevelNode.LevelType.Event)}    精英 {Forecast(LevelNode.LevelType.Elite)}",
        };
        foreach (WorldLineProbabilityRow row in Rows.GetChildren()) {
            var type = row.EncounterType;
            bool canLocate = _progress.CanLocate(type);
            row.MouseDefaultCursorShape = canLocate ? CursorShape.PointingHand : CursorShape.Arrow;
            int remaining = _progress.RemainingOfType(type);
            int total = _progress.TotalOfType(type);
            string name = LevelProgress.GetNodeTypeDisplayName(type);
            row.TooltipText = canLocate ? $"点击定位已揭开的{name}节点"
                : total == 0 ? $"本区没有{name}节点"
                : remaining == 0 ? $"{name}节点已全部完成" : $"剩余{name}节点尚未揭开";
            row.ShowCounts(remaining, total, _progress.GetNodeTypeRingColor(type));
        }
    }
}
