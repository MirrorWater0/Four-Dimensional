using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Godot;

public partial class Battle {
    private BattleReplayData _record, _playback;
    private List<Relic> _replayRelics;
    internal List<Relic> BattleRelics => _replayRelics ?? MapNode?.PlayerResourceState?.RelicList;
    internal bool IsHistoryPlayback => _playback != null;
    private bool? ReplayGrouping => _playback?.GroupHand;
    private Random _fallbackRandom;
    private Random GetFallbackBattleRandom() => _fallbackRandom ??= CreateBattleRandom(0x195c5301);
    private int _cursor;
    private bool _stopped;
    internal bool ReplayStopped => _stopped;
    internal bool ReplayVerified { get; private set; }
    internal bool ReplayInputPaused { get; set; }
    private double _wait;
    private double _commandElapsed;
    private bool _firstDecisionReached;
    private string _lastWaitingDigest;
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
    internal void OpenCommandReplay(BattleReplayData data) {
        _replayRun=SaveSystem.ReadReplayOpening(data.Opening,data.Node);
        _playback=data; BattleRandomNum=data.Seed;
        var n=data.Node;
        CurrentLevelNode=new LevelNode { Type=n.Type, SelfCoordinate=new(n.X,n.Y), RandomNum=n.Random, ContentQueueIndex=n.Content,
            RegionBattleQueueIndex=n.Region, NormalBattleVisitIndex=n.Normal, EliteBattleVisitIndex=n.Elite, BattleEntryCount=n.Entry,
            EnemiesRegeditList=data.Enemies.Select(e=>e.Create()).ToList() };
        _replayRelics=data.Relics.Select(entry=> {var r=Relic.Create(entry.Id); r.Num=entry.Num; return r;}).ToList();
    }
    private int ActorKey(Character c) => GetCharacterRandomStreams(c).Seed;
    internal Character ReplayTarget(int? id) => !id.HasValue ? null : GetTeamCharacters(true).Concat(GetTeamCharacters(false)).FirstOrDefault(c=>ActorKey(c)==id.Value);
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
    // "play" is accepted after payment. The pre-payment decision hash is supplied by QueueCardPlay.
    internal string BeforePlay() {
        if (_record==null) return null;
        try { return StateDigest(); } catch(Exception ex) { DisableRecording(ex); return null; }
    }
    private void DisableRecording(Exception ex) {
        _record=null;
        GD.PushWarning("战斗正常继续，本场回放未保存："+ex.Message);
    }
    internal void RecordDecision(string kind,int slot=-1,Skill skill=null,Character target=null,int[] indexes=null,string detail=null,string before=null) {
        if(_record==null) return;
        try { _record.Commands.Add(new(kind,_elapsedTurnCount,slot,skill?.SkillId,skill?.BattleCardInstanceId??0,target==null?null:ActorKey(target),indexes,detail,before??StateDigest())); } catch(Exception ex) { DisableRecording(ex); }
    }
    internal void FinishReplayRecording(string outcome) {
        if (IsHistoryPlayback) {
            ReplayVerified = _cursor == _playback.Commands.Count && outcome == _playback.Outcome && StateDigest() == _playback.FinalHash;
            StopReplay(ReplayVerified ? "回放结束 · 结算一致" : "回放中止：最终状态与原局不一致");
            return;
        }
        var data=_record; _record=null; if(data==null) return;
        try { data.Outcome=outcome; data.FinalHash=StateDigest(); GameInfo.AttachLevelNodeReplay(CurrentLevelNode,BattleReplayStore.Save(data)); }
        catch(Exception ex) { GD.PushWarning($"回放未保存：{ex.Message}"); }
    }
    internal void CloseHistoryPlayback() {
        _stopped=true; _retreating=true; TryCancelLifetime(); TryEmitNextToUnblock(); ReplayNotice=null;
    }
    internal void StopReplay(string message) {
        if (_stopped) return;
        _stopped=true; TryCancelLifetime(); ReplayNotice?.Invoke(message); ProcessMode=ProcessModeEnum.Disabled;
    }
    private void DriveReplay(double delta) {
        if(_stopped || InspectingReplayPile || ReplayInputPaused || _presentationReadyTcs?.Task.IsCompleted != true) return;
        double elapsed=delta;
        try {
            if(_cursor<_playback.Commands.Count) {
                var c=_playback.Commands[_cursor];
                // The initial hold starts at the first decision, not during the entrance animation.
                // Later intervals are measured from the preceding dispatch, including its animation.
                if (_cursor != 0 || _firstDecisionReached) _commandElapsed += elapsed;
                double delay = _cursor == 0 ? UserSettings.ReplayFirstCommandDelay : UserSettings.ReplayCommandInterval;
                if ((_cursor != 0 || _firstDecisionReached) && _commandElapsed < delay) return;
                if(c.Turn==_elapsedTurnCount && CharacterControl.CanFeedReplay(c) && StateDigest()==c.Before) {
                    if (_cursor == 0 && !_firstDecisionReached) {
                        _firstDecisionReached = true;
                        if (delay > 0) return;
                    }
                    _cursor++; _wait=0; _commandElapsed=0; CharacterControl.FeedReplay(c);
                    if (_stopped) return;
                    ReplayNotice?.Invoke($"指令 {_cursor} / {_playback.Commands.Count} · 第 {_elapsedTurnCount} 回合"); return;
                }
            } else if(_playback.Outcome=="abandoned" && StateDigest()==_playback.FinalHash) { FinishReplayRecording("abandoned"); return; }
            // Long automatic chains are progress, not a stalled decision.
            if (((int)_wait != (int)(_wait+elapsed))) {
                string digest=StateDigest();
                if(_lastWaitingDigest!=digest) { _lastWaitingDigest=digest; _wait=0; }
            }
            if((_wait+=elapsed)>60) StopReplay($"回放中止：未能匹配指令 {_cursor+1} 的决策状态");
        } catch(Exception ex) { StopReplay("回放中止："+ex.Message); }
    }
}
