using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

// Owned by one replay Battle, including after its viewer closes. Never installed in GameInfo.
internal sealed record ReplayRunState(PlayerInfoStructure[] Players, List<RelicStack> Relics,
    List<ItemID> Items, int Seed, int Level, int Difficulty, int ContentIndex);

public static partial class SaveSystem {
    internal static string CaptureReplayOpening() {
        using var config = new ConfigFile();
        foreach (var key in new[]{ nameof(GameInfo.PlayerCharacters), nameof(GameInfo.Relics), nameof(GameInfo.Items),
            nameof(GameInfo.Seed), nameof(GameInfo.CurrentLevel), nameof(GameInfo.Difficulty) }) {
            var value = typeof(GameInfo).GetField(key).GetValue(null);
            if (value != null) config.SetValue("Battle", key, MapObjectToVariant(value));
        }
        return config.EncodeToText();
    }
    internal static ReplayRunState ReadReplayOpening(string text, NodeSetup node) {
        using var config = new ConfigFile();
        if (config.Parse(text) != Error.Ok) throw new FormatException("无法读取战斗开局");
        T Read<T>(string key, T fallback) => config.HasSectionKey("Battle",key)
            ? (T)MapVariantToObject(config.GetValue("Battle",key),typeof(T)) : fallback;
        var players = Read<PlayerInfoStructure[]>(nameof(GameInfo.PlayerCharacters), null);
        if (players == null || players.Length == 0) throw new FormatException("回放缺少开场队伍");
        int content = node.Content;
        if (content < 0) content = Read(nameof(GameInfo.NodeContentQueueIndices), new Dictionary<Vector2I,int>())
            .GetValueOrDefault(new Vector2I(node.X,node.Y));
        return new(players, Read(nameof(GameInfo.Relics), new List<RelicStack>()), Read(nameof(GameInfo.Items), new List<ItemID>()),
            Read(nameof(GameInfo.Seed),0), Read(nameof(GameInfo.CurrentLevel),0), Read(nameof(GameInfo.Difficulty),0), content);
    }
}

public partial class Battle {
    private ReplayRunState _replayRun;
    internal PlayerInfoStructure[] RunPlayers => _replayRun == null ? GameInfo.PlayerCharacters : _replayRun.Players;
    internal List<ItemID> RunItems => _replayRun == null ? GameInfo.Items : _replayRun.Items;
    internal int RunLevel => _replayRun?.Level ?? GameInfo.CurrentLevel;
    internal int RunSeed => _replayRun?.Seed ?? GameInfo.Seed;
    internal int RunDifficulty => _replayRun?.Difficulty ?? GameInfo.Difficulty;
    internal int RunContentIndex => _replayRun?.ContentIndex ?? GameInfo.GetNodeContentQueueIndex(CurrentLevelNode);
    internal bool HasRunRelic(RelicID id) {
        // Slot HUDs query ownership each frame; reading it doesn't require normalizing the live list.
        var relics = _replayRun == null ? GameInfo.Relics : _replayRun.Relics;
        if (relics == null) return false;
        foreach (var relic in relics)
            if (relic.ID == id) return true;
        return false;
    }
    internal void SetRunRelicCount(RelicID id,int count) {
        if (_replayRun == null) { GameInfo.SetRelicCount(id,count); return; }
        int index = _replayRun.Relics.FindIndex(r=>r.ID==id);
        if (index < 0) { _replayRun.Relics.Add(new(id,count)); return; }
        var stack = _replayRun.Relics[index]; stack.Count = count; _replayRun.Relics[index] = stack;
    }
    internal int ToolboxCount(int index, SkillID id) => _replayRun == null ? GameInfo.GetToolboxRetainCount(index,id)
        : _replayRun.Relics.FirstOrDefault(r=>r.ID==RelicID.Toolbox).SkillFeatureRecords?
            .Where(r=>r.PlayerIndex==index && r.SkillId==id).Sum(r=>Math.Max(0,r.RetainCount)) ?? 0;
}
