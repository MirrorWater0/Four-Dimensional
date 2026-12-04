using System;
using System.Linq;
using Godot;

public partial class CharacterControl {
    internal bool CanFeedReplay(ReplayCommand c) {
        if(c.Kind is "item" or "discard-item") return Enum.TryParse<ItemID>(c.Detail,out var item) && BattleNode.RunItems.Contains(item);
        if (!_uiBuilt || _activePlayer == null) return false;
        bool matchCard() => IsCardIndexValid(c.Slot) && GetHandSkill(c.Slot) is {} s && s.SkillId==c.Card && s.BattleCardInstanceId==c.Instance;
        return c.Kind switch {
            "play" => !_isDiscardSelectionActive && !_isPileCardSelectionActive && !_endTurnQueued && !_handLayoutSyncPending && !_isResolvingEndTurn &&
                (!_isResolvingCard || _isProcessingCardQueue) && matchCard() && !IsCardCommitted(c.Slot) && !IsCardDrawEntryInputBlocked(c.Slot),
            "end" => !_isDiscardSelectionActive && CanQueueEndTurn(),
            "pick-hand" or "unpick-hand" => _isDiscardSelectionActive && !_isDiscardSelectionCompleting && matchCard(),
            "confirm-hand" => _isDiscardSelectionActive && !_isDiscardSelectionCompleting,
            "confirm-pile" => _isPileCardSelectionActive && c.Detail==$"{_pileCardSelectionKind}:{_pileCardSelectionAction}" && c.Picks!=null && c.Picks.All(i=>_pileCardSelectionCards.ContainsKey(i)),
            "target" => _manualTargetCompletion != null && !_manualTargetCompletion.Task.IsCompleted && _manualTargetArrowSkill?.SkillId==c.Card,
            _ => false
        };
    }
    internal void FeedReplay(ReplayCommand c) {
        Character target=BattleNode.ReplayTarget(c.Target);
        if(c.Target.HasValue && target==null) throw new InvalidOperationException("目标已不存在");
        switch(c.Kind) {
            case "play": {
                var skill=GetHandSkill(c.Slot);
                if(target!=null) { skill.SetManualTargetSelection(target); if(!skill.HasManualTargetSelection()) throw new InvalidOperationException("目标不可选"); }
                if (!QueueCardPlay(c.Slot,skill,keepManualTarget:target!=null)) throw new InvalidOperationException("原局接受的出牌在当前状态被拒绝");
                break;
            }
            case "end": _=QueueEndTurnAsync(); break;
            case "pick-hand": AddDiscardSelectionSelectedCard(c.Slot,GetHandSkill(c.Slot)); ArrangeDiscardSelectionSelectedCards(); RequestTurnUiRefresh(); break;
            case "unpick-hand": _=MoveDiscardSelectionCardBackAsync(GetHandSkill(c.Slot),animateBack:true); ArrangeDiscardSelectionSelectedCards(); RequestTurnUiRefresh(); break;
            case "confirm-hand": _=CompleteDiscardSelectionAsync(); break;
            case "confirm-pile": foreach(int i in c.Picks) _=HandlePileCardSelectionPressedAsync(i); _=CompletePileCardSelectionAsync(); break;
            case "target": _manualTargetCompletion.TrySetResult(target); break;
            case "item": _=new ConsumeItem(Enum.Parse<ItemID>(c.Detail)).UseRecordedItem(BattleNode,target); break;
            case "discard-item": BattleNode.RunItems.Remove(Enum.Parse<ItemID>(c.Detail)); break;
        }
    }
}
