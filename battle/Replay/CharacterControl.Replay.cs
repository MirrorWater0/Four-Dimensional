using System;
using System.Linq;
using System.Threading.Tasks;
using Godot;

public partial class CharacterControl {
    // A hand index is never recorded. Compaction, grouping and duplicate blades
    // can all change slots between the accepted play and the next decision.
    private int FindReplayCard(ulong instance) => instance == 0 ? -1 :
        Array.FindIndex(GetActiveHandSkills() ?? [], s => s?.BattleCardInstanceId == instance);

    private bool IsReplayPileSelectionReady =>
        _pileOverlayReadyBuildVersion == _pileOverlayBuildVersion
        && IsPileOverlayVisible() && !_pileOverlayContentTemporarilyHidden
        && (!IsInstanceValid(_pileOverlayFadeTween) || !_pileOverlayFadeTween.IsRunning());

    internal bool CanApplyReplayAction(ReplayAction action) {
        if (action.Kind is "item" or "discard-item")
            return Enum.TryParse<ItemID>(action.Detail, out var id) && BattleNode.RunItems.Contains(id);
        if (action.Kind is "abandoned" or "retreat") return true;
        if (!_uiBuilt || !IsInstanceValid(_activePlayer)) return false;
        switch (action.Kind) {
            case "play":
                int slot = FindReplayCard(action.Instance);
                return !_isDiscardSelectionActive && !_isPileCardSelectionActive && !_isResolvingEndTurn && !_endTurnQueued
                    && (!_isResolvingCard || _isProcessingCardQueue) && _targetRequest == null && !IsManualTargetSelectionPending()
                    && slot >= 0 && GetHandSkill(slot) is {} card && card.SkillId == action.Card && !IsCardCommitted(slot)
                    && (HasActiveStun(card.OwnerCharater ?? _activePlayer) || card.CanUseCurrentEnergy(_activePlayer));
            case "end": return _targetRequest == null && !_isDiscardSelectionActive && CanQueueEndTurn();
            case "hand-choice": return _isDiscardSelectionActive && !_isDiscardSelectionCompleting;
            case "pile-choice": return _isPileCardSelectionActive && IsReplayPileSelectionReady
                && action.Detail == $"{_pileCardSelectionKind}:{_pileCardSelectionAction}";
            case "target": return _targetRequest != null && !_targetRequest.Task.IsCompleted &&
                _targetPlay?.Skill?.SkillId == action.Card && _targetPlay.Skill.BattleCardInstanceId == action.Instance;
            default: throw new InvalidOperationException("未知战斗动作：" + action.Kind);
        }
    }

    private int PrepareReplayCard(ReplayAction action) {
        int slot = FindReplayCard(action.Instance);
        if (slot < 0 || GetHandSkill(slot)?.SkillId != action.Card) throw new InvalidOperationException($"手牌中没有记录的牌 #{action.Instance}");
        var skill = GetHandSkill(slot);
        if (_handLayoutSyncPending || !ReferenceEquals(_cards[slot]?.CurrentSkill, skill)) RefreshTurnUi();
        if (IsCardDrawEntryBusy(slot) || IsCardDrawEntryInputBlocked(slot)) {
            DetachDrawEntryForInteraction(slot, _cards[slot]);
            CancelDrawEntryPreview(slot);
            ClearDrawEntryState(slot, revealCard: true);
        }
        return slot;
    }

    internal void PreviewReplayAction(ReplayAction action, float elapsed, float delta) {
        if (!UserSettings.ShowReplayOperations) return;
        if (action.Kind == "target" && _targetPlay != null && BattleNode.ReplayTarget(action.Target) is {} target) {
            EnsureManualTargetArrowUi();
            _manualTargetArrowMask.Hide(); _manualTargetArrowHintLabel.Hide();
            _manualTargetArrowRoot.Show(); _manualTargetArrowLayer.Show();
            var start = GetManualTargetArrowStartPosition(_targetPlay.Actor, _targetPlay.Card);
            float aim = Mathf.SmoothStep(0, 1, Mathf.Min(elapsed / SpectatorAimDuration, 1));
            DrawAimTo(_targetPlay.Actor, _targetPlay.Card, start.Lerp(GetManualTargetCandidateScreenCenter(target), aim));
            return;
        }
        if (action.Kind != "play") return;
        if (_spectatorHeldSlot < 0)
            BeginReplayLift(PrepareReplayCard(action), BattleNode.ReplayTarget(action.Target));
        AdvanceSpectatorLift(elapsed, delta);
    }

    private TaskCompletionSource<Character> _targetRequest;
    private QueuedCardPlay _targetPlay;
    private async Task<Character> AwaitRecordedTargetAsync(QueuedCardPlay play) {
        _targetPlay = play;
        _targetRequest = new(TaskCreationOptions.RunContinuationsAsynchronously);
        try { return await _targetRequest.Task; }
        finally {
            _targetRequest = null; _targetPlay = null;
            if (IsInstanceValid(_manualTargetArrowRoot)) _manualTargetArrowRoot.Hide();
        }
    }
    internal void CancelReplayTarget() => _targetRequest?.TrySetResult(null);

    internal void ApplyReplayAction(ReplayAction action) {
        Character target = BattleNode.ReplayTarget(action.Target);
        if (action.Target.HasValue && !IsInstanceValid(target)) throw new InvalidOperationException("记录的目标已不存在");
        switch (action.Kind) {
            case "play": {
                int slot = PrepareReplayCard(action);
                var skill = GetHandSkill(slot);
                if (target != null) {
                    skill.SetManualTargetSelection(target);
                    if (!skill.HasManualTargetSelection()) throw new InvalidOperationException("该牌无法选择记录的目标");
                }
                if (!QueueCardPlay(slot, skill, keepManualTarget: target != null, confirmedReplay: true))
                    throw new InvalidOperationException($"实战队列拒绝了 {skill.SkillName} #{action.Instance}");
                break;
            }
            case "end": _ = QueueEndTurnAsync(); break;
            case "hand-choice": {
                var slots = action.Picks.Select(FindReplayCard).ToArray();
                if (slots.Any(i => i < 0)) throw new InvalidOperationException("选择的手牌已不在手中");
                foreach (int slot in slots) AddDiscardSelectionSelectedCard(slot, GetHandSkill(slot));
                ArrangeDiscardSelectionSelectedCards(); _ = CompleteDiscardSelectionAsync(); break;
            }
            case "pile-choice": {
                var pile = _pileCardSelectionOverlayPile;
                var picks = action.Picks.Select(id => Array.FindIndex(pile, c => c.InstanceId == id)).ToArray();
                if (picks.Any(i => i < 0)) throw new InvalidOperationException("选择的牌已不在牌堆中");
                _pileCardSelectionIndexes.Clear(); _pileCardSelectionIndexes.AddRange(picks);
                _ = CompletePileCardSelectionAsync(); break;
            }
            case "target": _targetRequest.TrySetResult(target); break;
            case "item": _ = new ConsumeItem(Enum.Parse<ItemID>(action.Detail)).UseRecordedItem(BattleNode, target); break;
            case "discard-item": BattleNode.RunItems.Remove(Enum.Parse<ItemID>(action.Detail)); break;
            case "retreat": BattleNode.Retreat(); break;
            case "abandoned": BattleNode.FinishReplayRecording("abandoned"); break;
        }
    }
}
