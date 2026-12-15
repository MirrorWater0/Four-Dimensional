using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Godot;
using System.Threading.Tasks;

public partial class Battle {
    private BattleReplayData _record, _playback;
    private List<Relic> _replayRelics;
    internal List<Relic> BattleRelics => _replayRelics ?? MapNode?.PlayerResourceState?.RelicList;
    internal int RecordedSettlementCount => _record?.Settlements.Count ?? 0;
    internal bool IsRecordingActions => _record != null;
    internal bool IsHistoryPlayback => _playback != null;
    private bool? ReplayGrouping => _playback?.GroupHand;
    private int _cursor;
    private bool _stopped;
    internal bool ReplayStopped => _stopped;
    internal bool ReplayVerified { get; private set; }
    internal bool ReplayInputPaused { get; set; }
    private double _wait;
    private double _commandElapsed;
    private double _pileSelectionElapsed;
    internal Action<string> ReplayNotice;
    private void StartReplayRecording() {
        if (IsHistoryPlayback || WarmupMode || _standaloneTestBattleContext) return;
        try {
            var n=CurrentLevelNode;
            _record=new BattleReplayData { Rules=BattleReplayStore.Rules, Opening=SaveSystem.CaptureReplayOpening(), Seed=GetBattleBaseSeed(),
                Node=new(n.Type,n.SelfCoordinate.X,n.SelfCoordinate.Y,n.RandomNum,GameInfo.GetNodeContentQueueIndex(n),n.RegionBattleQueueIndex,n.NormalBattleVisitIndex,n.EliteBattleVisitIndex,n.BattleEntryCount),
                Enemies=n.EnemiesRegeditList.Select(EnemySetup.From).ToArray(), GroupHand=UserSettings.GroupHandCardsByCharacter,
                Relics=BattleRelics?.Select(r=>new RelicCounter(r.ID,r.Num)).ToArray() ?? [] };
        } catch(Exception ex) { _record=null; GD.PushWarning($"无法记录本场开局：{ex.Message}"); }
    }
    internal void OpenBattleReplay(BattleReplayData data) {
        _replayRun=SaveSystem.ReadReplayOpening(data.Opening,data.Node);
        _playback=data; BattleRandomNum=data.Seed;
        var n=data.Node;
        CurrentLevelNode=new LevelNode { Type=n.Type, SelfCoordinate=new(n.X,n.Y), RandomNum=n.Random, ContentQueueIndex=n.Content,
            RegionBattleQueueIndex=n.Region, NormalBattleVisitIndex=n.Normal, EliteBattleVisitIndex=n.Elite, BattleEntryCount=n.Entry,
            EnemiesRegeditList=data.Enemies.Select(e=>e.Create()).ToList() };
        _replayRelics=data.Relics.Select(entry=> {var r=Relic.Create(entry.Id); r.Num=entry.Num; return r;}).ToList();
    }
    private int ActorKey(Character c) => GetCharacterRandomStreams(c).Seed;
    internal Character ReplayTarget(int? id) => !id.HasValue ? null : GetTeamCharacters(true).Concat(GetTeamCharacters(false)).FirstOrDefault(c=>IsInstanceValid(c) && ActorKey(c)==id.Value);
    internal string StateDigest() {
        var s=new StringBuilder().Append(_elapsedTurnCount).Append(':').Append(_playerEnergy);
        foreach(var c in GetTeamCharacters(true).Concat(GetTeamCharacters(false)).Where(c=>c!=null && GodotObject.IsInstanceValid(c))) {
            s.Append('|').Append(ActorKey(c)).Append(':').Append(c.PositionIndex).Append(':').Append(c.State).Append(':').Append(c.Life).Append(':').Append(c.Block)
                .Append(':').Append(c.BattlePower).Append(':').Append(c.BattleSurvivability).Append(':').Append(c.BattleMaxLife);
            foreach(var b in CollectCharacterBuffs(c).Where(b=>b!=null && b.Stack>0)) s.Append(';').Append(b.ThisBuffName).Append(':').Append(b.Stack);
            if(c is IIntentionPreviewSource i) s.Append(':').Append(i.CurrentIntentionSkill?.SkillId);
            if(c is PlayerCharacter p) foreach(var a in GetInstalledActionCards(p)) s.Append('@').Append(a.Skill.BattleCardInstanceId);
        }
        foreach(var card in _playerTeamBattleHand ?? []) s.Append('/').Append(card?.SkillId).Append(':').Append(card?.BattleCardInstanceId);
        if(_playerTeamBattleCardPiles is {} piles) foreach(var pile in new[]{piles.DrawPile,piles.DiscardPile,piles.Exhausted}) {
            s.Append('#'); foreach(var c in pile) s.Append(c.SkillId).Append(':').Append(c.InstanceId).Append(',');
        }
        foreach(var r in BattleRelics ?? []) s.Append('~').Append(r.ID).Append(':').Append(r.Num);
        foreach(var item in RunItems ?? []) s.Append('!').Append(item);
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(s.ToString())));
    }
    private int _settlementIndex;
    // Evidence from the model, never presentation instructions. Only Skill.Effect and
    // the normal pile operations change HP, install a card or consume it during replay.
    internal void NoteCardSettlement(string kind, Skill skill, Character source = null, Character target = null, int amount = 0, int blocked = 0) {
        if (_record == null && (_playback == null || _stopped)) return;
        var receipt = new CardSettlement(kind, skill?.SkillId, skill?.BattleCardInstanceId ?? 0,
            source == null ? null : ActorKey(source), target == null ? null : ActorKey(target), amount, blocked);
        if (_record != null) { _record.Settlements.Add(receipt); return; }
        if (_settlementIndex >= _playback.Settlements.Count || _playback.Settlements[_settlementIndex] != receipt) {
            StopReplay($"回放中止：第 {_settlementIndex + 1} 次结算与原局不同（{kind}，牌 #{receipt.Instance}）");
            return;
        }
        _settlementIndex++; _wait = 0;
    }
    internal void RecordDecision(string kind, Skill skill = null, Character target = null, ulong[] picks = null, string detail = null, int? settledBefore = null) {
        if (_record == null) return;
        try { _record.Actions.Add(new(kind, _elapsedTurnCount, _cardPhase, settledBefore ?? RecordedSettlementCount, skill?.SkillId, skill?.BattleCardInstanceId ?? 0,
            target == null ? null : ActorKey(target), picks, detail)); }
        catch (Exception ex) { _record = null; GD.PushWarning("本场回放未保存：" + ex.Message); }
    }
    internal void FinishReplayRecording(string outcome) {
        if (IsHistoryPlayback) {
            if (_stopped) return;
            ReplayVerified = _cursor == _playback.Actions.Count && outcome == _playback.Outcome && _settlementIndex == _playback.Settlements.Count && AllRecordedRollsConsumed() && StateDigest() == _playback.FinalHash;
            StopReplay(ReplayVerified ? "回放结束 · 结算一致" : "回放中止：最终状态与原局不一致");
            return;
        }
        if (outcome is "retreat" or "abandoned") RecordDecision(outcome);
        var data=_record; _record=null; if(data==null) return;
        try { data.Outcome=outcome; data.FinalHash=StateDigest(); GameInfo.AttachLevelNodeReplay(CurrentLevelNode,BattleReplayStore.Save(data)); }
        catch(Exception ex) { GD.PushWarning($"回放未保存：{ex.Message}"); }
    }
    internal void CloseHistoryPlayback() {
        _phaseRelease?.TrySetCanceled(); _stopped=true; _retreating=true; CharacterControl?.CancelReplayTarget(); TryCancelLifetime(); TryEmitNextToUnblock(); ReplayNotice=null;
    }
    internal void StopReplay(string message) {
        if (_stopped) return;
        _stopped=true; _phaseRelease?.TrySetCanceled(); CharacterControl?.CancelReplayTarget(); TryCancelLifetime(); ReplayNotice?.Invoke(message); ProcessMode=ProcessModeEnum.Disabled;
    }
    private bool CanResolveRecordedSearch() {
        if (!IsHistoryPlayback) return true;
        if (_stopped || _cursor >= _playback.Actions.Count) return false;
        var action = _playback.Actions[_cursor];
        // Searches that found a full hand produce no choice or settlement. Replaying their
        // animation timer can instead find a free slot after a card has left the hand.
        // Only open a search when the recording actually requests its draw-pile choice.
        return action.Kind == "pile-choice" && action.Detail == "Draw:MoveToHand"
            && action.Turn == _elapsedTurnCount && action.CardPhase == _cardPhase
            && action.SettledBefore == _settlementIndex;
    }
    private void DriveReplay(double delta) {
        if (_stopped || InspectingReplayPile || ReplayInputPaused || _presentationReadyTcs?.Task.IsCompleted != true) return;
        try {
            if (!_presentationReadyTcs.Task.Result) { StopReplay("回放中止：战斗未能就绪"); return; }
            if (_cursor == _playback.Actions.Count) {
                if ((_wait += delta) > 60) StopReplay("回放中止：已没有待提交的动作，但战斗尚未结束");
                return;
            }
            // A deferred search can become due between cards, after its original callback
            // has already returned. Resume it without taking over another queued effect.
            if (!IsExecutingBattleEffects && _pendingSearchShuffleCount > 0
                && !_resolvingSearchAfterShuffle && CanResolveRecordedSearch())
                _ = ResolvePendingSearchAfterShuffleAsync();
            var action = _playback.Actions[_cursor];
            if (action.Turn < _elapsedTurnCount || action.CardPhase < _cardPhase)
                throw new InvalidOperationException($"已错过第 {_cursor + 1} 个动作：{action.Kind}（牌 #{action.Instance}）");
            if (action.Turn == _elapsedTurnCount && action.CardPhase == _cardPhase && _settlementIndex >= action.SettledBefore
                && CharacterControl.CanApplyReplayAction(action)) {
                double delay = _cursor == 0 ? UserSettings.ReplayFirstCommandDelay : UserSettings.ReplayCommandInterval;
                // This preparation interval is identical with the gesture on or off.
                if (action.Kind is "play" or "target") delay += action.Target.HasValue ? CharacterControl.SpectatorAimDuration : CharacterControl.SpectatorPickupDuration;
                _commandElapsed += delta * ReplayPace;
                // Reading time uses real playback seconds, independent of the command pace.
                if (action.Kind == "pile-choice") _pileSelectionElapsed += delta;
                CharacterControl.PreviewReplayAction(action, (float)_commandElapsed, (float)delta);
                if (_commandElapsed < delay || (action.Kind == "pile-choice"
                    && _pileSelectionElapsed < UserSettings.ReplayPileSelectionDelay)) return;
                CharacterControl.EndReplayPreview(submitting: action.Kind == "play");
                _cursor++; _wait = 0; _commandElapsed = 0; _pileSelectionElapsed = 0;
                CharacterControl.ApplyReplayAction(action);
                _phaseRelease?.TrySetResult(true);
                if (!_stopped) ReplayNotice?.Invoke($"第 {_elapsedTurnCount} 回合 · {_cursor} / {_playback.Actions.Count}");
            } else {
                _pileSelectionElapsed = 0;
                if ((_wait += delta) > 60)
                    throw new InvalidOperationException($"战斗未接受 {action.Kind}（牌 #{action.Instance}）");
            }
        } catch (Exception ex) { StopReplay("回放中止：" + ex.Message); }
    }
    private int _cardPhase;
    private TaskCompletionSource<bool> _phaseRelease;
    // An input queued during a flight must precede its effect; one accepted after
    // resolution must follow it. No slot, animation duration or table hash encodes that order.
    internal async Task AdvanceReplayCardPhaseAsync() {
        await WaitForReplayInputsAsync(beforeEffect: false);
        _cardPhase++;
    }

    internal async Task WaitForReplayInputsAsync(bool beforeEffect) {
        while (IsHistoryPlayback && !_stopped && _cursor < _playback.Actions.Count) {
            var action = _playback.Actions[_cursor];
            if (action.Turn != _elapsedTurnCount || action.CardPhase != _cardPhase) return;
            // Activation animations share a phase with the effect. A queued payment recorded
            // outside a skill must happen before Skill.Effect pushes its source context.
            // Later choices and payments inside the skill need the effect to start first.
            if (beforeEffect && (action.Kind != "play" || action.SettledBefore != _settlementIndex
                || _playback.Settlements.ElementAtOrDefault(_settlementIndex) is not
                    { Kind: "energy", Amount: < 0, Target: null, Skill: null, Instance: 0 })) return;

            _phaseRelease = new(TaskCreationOptions.RunContinuationsAsynchronously);
            await _phaseRelease.Task;
            _phaseRelease = null;
        }
    }
    internal double ReplayPace { get; set; } = 1;
}
