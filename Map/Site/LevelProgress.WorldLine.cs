using System.Linq;
using Godot;

public partial class LevelProgress {
    [Export] public Rect2 StarArea { get; set; } = new(512, 120, 926, 780);
    private int _lastLocated = -1;

    internal bool CanLocate(LevelNode.LevelType type) =>
        _mapNodes.Any(node => node.State == LevelNode.LevelState.Unlocked && node.Type == type);

    internal void HighlightType(LevelNode.LevelType? type) => _nodeContainer?.HighlightType(type);

    internal void Locate(LevelNode.LevelType type) {
        if (!_nodeContainer.InputEnabled) return;
        for (int step = 1; step <= _mapNodes.Count; step++) {
            int slot = (_lastLocated + step) % _mapNodes.Count;
            var node = _mapNodes[slot];
            if (node.State != LevelNode.LevelState.Unlocked || node.Type != type) continue;
            _lastLocated = slot;
            _nodeContainer.FocusSlot(slot);
            break;
        }
    }
}
