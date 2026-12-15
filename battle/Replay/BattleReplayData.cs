using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text.Json;
using Godot;

internal sealed class BattleReplayData {
    public int Version { get; set; } = 5;
    public string Rules { get; set; }
    public string Opening { get; set; }
    public int Seed { get; set; }
    public NodeSetup Node { get; set; }
    public EnemySetup[] Enemies { get; set; }
    public RelicCounter[] Relics { get; set; }
    public bool GroupHand { get; set; }
    public List<ReplayAction> Actions { get; set; } = new();
    public Dictionary<int,List<BattleRoll>> Rolls { get; set; } = new();
    public List<CardSettlement> Settlements { get; set; } = new();
    public string Outcome { get; set; }
    public string FinalHash { get; set; }
}
internal sealed record CardSettlement(string Kind, SkillID? Skill, ulong Instance, int? Source, int? Target, int Amount, int Blocked);
internal sealed record BattleRoll(char Kind, int Min, int Max, double Value);
internal sealed record NodeSetup(LevelNode.LevelType Type, int X, int Y, int Random, int Content, int Region, int Normal, int Elite, int Entry);
internal sealed record RelicCounter(RelicID Id, int Num);
internal sealed record ReplayAction(string Kind, int Turn, int CardPhase, int SettledBefore, SkillID? Card, ulong Instance, int? Target, ulong[] Picks, string Detail);
internal sealed record EnemySetup(string Key, int Slot, int Life, int Max, float[] Stats, float[] Lives, bool Frail, bool Vulnerable,
    SkillID[] Pool, EnemyIntentionStep[] Cycle, SkillID[] Inserts, int[] Turns, bool RandomStart, double RegionLifeBonus) {
    internal static EnemySetup From(EnemyRegedit e) => new(e.TuningKey,e.PositionIndex,e.CurrentLife,e.MaxLife,e.ReplayStatMultipliers,e.ReplayLifeMultipliers,
        e.CanApplyFrail,e.HasAttackVulnerableIntention,e.SkillIDs,e.IntentionCycle,e.IntentionCycleInsertions.Select(v=>v.SkillId).ToArray(),
        e.IntentionCycleInsertions.Select(v=>v.Turn).ToArray(),e.RandomizeIntentionCycleStart, e.RegionLifeBonusPercent);
    internal EnemyRegedit Create() {
        var e = EnemyCatalog.Create(Key);
        for(int i=0;i<Stats.Length;i++) e.ApplyStatMultiplier(Stats[i],Lives[i]);
        e.SetRegionLifeBonus(RegionLifeBonus);
        e.PositionIndex=Slot; e.CurrentLife=Life; e.MaxLife=Max; e.CanApplyFrail=Frail; e.HasAttackVulnerableIntention=Vulnerable;
        e.SkillIDs=Pool; e.IntentionCycle=Cycle; e.RandomizeIntentionCycleStart=RandomStart;
        e.IntentionCycleInsertions=Inserts.Select((id,i)=>(id,Turns[i])).ToArray(); return e;
    }
}
internal static class BattleReplayStore {
    // Bump for incompatible simulation, command ordering, RNG or state-digest changes.
    // Presentation and unrelated assembly rebuilds must not invalidate a recording.
    private const int SimulationRevision = 1;
    private static string RulesTag => $"battle-sim/{SimulationRevision}";
    internal static string Rules => $"{RulesTag}:{TuningHash}";
    private static string TuningHash {
        get {
            // Hash effective values, not file timestamps; unsaved tuning overrides count too.
            var rows=SkillTuning.ReplayValues().Concat(EnemyTuning.ReplayValues());
            var bytes=System.Text.Encoding.UTF8.GetBytes(string.Join("\n",rows));
            return Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes));
        }
    }
    private static void CheckRules(string recorded) {
        int separator = recorded?.IndexOf(':') ?? -1;
        if (separator <= 0) throw new InvalidDataException("回放缺少有效的规则标识");
        string tag = recorded[..separator];
        if (tag != RulesTag) throw new InvalidDataException("战斗规则版本不同，无法重演这场战斗");
        if (!string.Equals(recorded[(separator + 1)..], TuningHash, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("技能或敌人数值与录制时不同，无法重演这场战斗");
    }
    private static string Folder => ProjectSettings.GlobalizePath("user://battle_replays");
    internal static string Save(BattleReplayData data) {
        string id=Guid.NewGuid().ToString("N"), path=Path.Combine(Folder,id+".json.gz");
        Directory.CreateDirectory(Folder);
        try {
            using(var file=File.Create(path+".tmp")) using(var zip=new GZipStream(file,CompressionLevel.Fastest)) JsonSerializer.Serialize(zip,data);
            File.Move(path+".tmp",path); return id;
        } finally { if(File.Exists(path+".tmp")) File.Delete(path+".tmp"); }
    }
    internal static BattleReplayData Load(string id) {
        if(!Guid.TryParseExact(id,"N",out var guid)) throw new InvalidDataException("回放编号无效");
        using var file=File.OpenRead(Path.Combine(Folder,guid.ToString("N")+".json.gz"));
        using var zip=new GZipStream(file,CompressionMode.Decompress);
        var data=JsonSerializer.Deserialize<BattleReplayData>(zip);
        if(data?.Version!=5 || data.Opening==null || data.Node==null || data.Enemies==null || data.Relics==null || data.Actions==null || data.Rolls==null || data.Settlements==null || string.IsNullOrEmpty(data.FinalHash)) throw new InvalidDataException("该录像缺少实战重演所需的开局或出牌记录，请选择新录制的战斗");
        CheckRules(data.Rules);
        return data;
    }
}
