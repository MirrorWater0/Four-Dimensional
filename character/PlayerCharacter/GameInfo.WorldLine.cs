using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

public static partial class GameInfo
{
    public const int WorldLineCount = 5;
    public const int WorldLineSwitchLimit = 3;
    public const int FirstEliteRoadStage = 3; // Zero-based: elites start at the fourth node.
    private const int CurrentWorldLineMapVersion = 3;
    public const int RegionNodeCount = 24;
    private const int MinRegionElites = 3;
    private const int MaxRegionElites = 5;
    private const int MaxRegionShops = 2;
    private const int MinRandomRestNodes = 1; // FixedRestSlot supplies the other guaranteed rest.
    private const int MaxRandomRestNodes = 2;
    public const int RegionVisitLimit = 10;
    public static double LifeGrowthStep(LevelNode.LevelType type) => type switch {
        LevelNode.LevelType.Normal => 0.5,
        LevelNode.LevelType.Elite => 1.5,
        LevelNode.LevelType.Boss => 0,
        _ => 1,
    };

    public static double RegionEnemyLifeBonusPercent => GetRegionLifeGrowth().Total;
    public static double NextNodeEnemyLifeBonusPercent => GetRegionLifeGrowth().Next;

    public static (double Total, double Next) GetRegionLifeGrowth() {
        double total = 0;
        double next = IsDifficultyPenaltyActive(GameDifficultyPenalty.FasterEnemyGrowth) ? 3.5 : 3;
        // Older saves may lack history for the earliest visits. Resolve those first in slot order.
        var completed = FirstLevelState.Where(p => p.Value == LevelNode.LevelState.Completed && p.Key.X != BossSlot)
            .Select(p => CompletedLevelNodeRecords?.GetValueOrDefault(GetLevelNodeRecordKey(CurrentLevel, p.Key))
                ?? new LevelNodeCompletionRecord { Coordinate = p.Key, NodeType = WorldLineNodeTypes.GetValueOrDefault(p.Key) })
            .OrderBy(record => record.CompletionOrder).ThenBy(record => record.Coordinate.X);
        foreach (var record in completed) {
            if (record.NodeType == LevelNode.LevelType.Boss) continue;
            total += next;
            next += LifeGrowthStep(record.NodeType);
        }
        return (total, next);
    }
    // Keep fixed encounter IDs stable when appending slots to an existing region.
    public const int FixedRestSlot = 18;
    public const int BossSlot = 19;
    public static bool IsFixedRegionSlot(int slot) => slot is FixedRestSlot or BossSlot;
    public static int RegionVisitsUsed;
    // Reopening the pending encounter resumes the same paid visit in the current session.
    public static int PendingVisitSlot = -1;

    public static int CurrentWorldLine;
    public static int WorldLineSwitchesRemaining = WorldLineSwitchLimit;
    public static int WorldLineMapVersion;
    public static int WorldLineMapRegion = -1;
    public static Dictionary<Vector2I, LevelNode.LevelType> WorldLineNodeTypes = new();

    private readonly struct WorldLineProfile
    {
        public readonly string Name;
        public readonly int Normal;
        public readonly int Event;
        public readonly int Shop;
        public readonly int Rest;
        public readonly int Elite;
        public readonly int Treasure;

        public WorldLineProfile(
            string name,
            int normal,
            int @event,
            int shop,
            int rest,
            int elite,
            int treasure
        )
        {
            Name = name;
            Normal = normal;
            Event = @event;
            Shop = shop;
            Rest = rest;
            Elite = elite;
            Treasure = treasure;
        }

        public int Total => Normal + Event + Shop + Rest + Elite + Treasure;
    }

    private static readonly WorldLineProfile[] WorldLineProfiles =
    {
        new("稳定线", 48, 16, 12, 10, 8, 6),
        new("回响线", 28, 30, 10, 8, 14, 10),
        new("商贸线", 30, 12, 30, 10, 8, 10),
        new("猎杀线", 24, 12, 8, 8, 36, 12),
        new("秘藏线", 28, 16, 8, 10, 12, 26),
    };

    private static readonly WorldLineProfile[] OpeningWorldLineProfiles =
        WorldLineProfiles.Select(BuildOpeningWorldLineProfile).ToArray();

    private static WorldLineProfile BuildOpeningWorldLineProfile(WorldLineProfile profile)
    {
        int[] weights = [profile.Normal, profile.Event, profile.Shop, profile.Rest, 0, profile.Treasure];
        int total = weights.Sum();
        int[] percentages = weights.Select(weight => weight * 100 / total).ToArray();
        // Distribute rounding remainders once, so displayed percentages and actual
        // integer draw weights are identical and always sum to 100.
        int remaining = 100 - percentages.Sum();
        foreach (int index in Enumerable.Range(0, weights.Length)
            .OrderByDescending(index => weights[index] * 100 % total).Take(remaining))
            percentages[index]++;

        return new WorldLineProfile(profile.Name, percentages[0], percentages[1],
            percentages[2], percentages[3], percentages[4], percentages[5]);
    }

    private static WorldLineProfile GetWorldLineProfile(int worldLine, int stageIndex)
    {
        int index = NormalizeWorldLine(worldLine);
        return stageIndex < FirstEliteRoadStage
            ? OpeningWorldLineProfiles[index] : WorldLineProfiles[index];
    }

    public static void ResetWorldLineState()
    {
        CurrentWorldLine = 0;
        WorldLineSwitchesRemaining = WorldLineSwitchLimit;
        WorldLineMapVersion = 0;
        RegionVisitsUsed = 0;
        PendingVisitSlot = -1;
        WorldLineMapRegion = -1;
        WorldLineNodeTypes = new();
    }

    public static int GetNodeRevealCount(LevelNode.LevelType type) => type switch {
        LevelNode.LevelType.Normal or LevelNode.LevelType.Elite => StarMapGeometry.PlayableDegree,
        LevelNode.LevelType.Event => 2,
        LevelNode.LevelType.Boss => 0,
        _ => 1,
    };

    public static void PrepareRegionNodes() {
        if (WorldLineMapRegion == CurrentLevel && WorldLineMapVersion == CurrentWorldLineMapVersion)
            return;

        // Keep completed encounters (and their reward/history keys) from older routes.
        bool changingRegion = WorldLineMapRegion >= 0 && WorldLineMapRegion != CurrentLevel;
        if (changingRegion) {
            FirstLevelState.Clear();
            WorldLineNodeTypes.Clear();
            ResetRunRngState();
            CurrentWorldLine = 0;
        } else if (WorldLineMapVersion == 0 && FirstLevelState.Count > 0) {
            MigrateLegacyWorldLineMap(CurrentLevel > 0 ? 12 : 13);
        }

        if (!changingRegion && WorldLineMapVersion == 2 && FirstLevelState.Count > 0) {
            // Append without rerolling the old frontier, encounter history or paid visit.
            for (int i = BossSlot + 1; i < RegionNodeCount; i++) {
                var key = new Vector2I(i, 0);
                int elites = WorldLineNodeTypes.Values.Count(t => t == LevelNode.LevelType.Elite);
                int rests = WorldLineNodeTypes.Count(p => !IsFixedRegionSlot(p.Key.X) && p.Value == LevelNode.LevelType.Rest);
                WorldLineNodeTypes[key] = RollWorldLineNodeType(CurrentWorldLine, CreateWorldLineRng(i),
                    elites < MaxRegionElites ? FirstEliteRoadStage : 0, allowRest: rests < MaxRandomRestNodes);
                FirstLevelState[key] = LevelNode.LevelState.Locked;
            }
            EnforceRegionShopAndEventLimits(CreateWorldLineRng(-1), BossSlot + 1);
            WorldLineMapVersion = CurrentWorldLineMapVersion;
            WorldLineMapRegion = CurrentLevel;
            return;
        }

        var rng = CreateWorldLineRng(-1);
        for (int i = 0; i < RegionNodeCount; i++) {
            var key = new Vector2I(i, 0);
            var rolled = RollWorldLineNodeType(CurrentWorldLine, rng, FirstEliteRoadStage);
            if (IsFixedRegionSlot(i))
                WorldLineNodeTypes[key] = i == BossSlot ? LevelNode.LevelType.Boss : LevelNode.LevelType.Rest;
            else if (!WorldLineNodeTypes.ContainsKey(key) || WorldLineNodeTypes[key] == LevelNode.LevelType.Boss)
                WorldLineNodeTypes[key] = rolled;
            if (!FirstLevelState.TryGetValue(key, out var state) || state != LevelNode.LevelState.Completed)
                FirstLevelState[key] = IsFixedRegionSlot(i) ? LevelNode.LevelState.Unlocked : LevelNode.LevelState.Locked;
        }

        RegionVisitsUsed = Math.Min(RegionVisitLimit, FirstLevelState.Values.Count(s => s == LevelNode.LevelState.Completed));
        PendingVisitSlot = -1;
        var hidden = HiddenRegionNodes();
        if (hidden.Count == RegionNodeCount - 2) {
            // Keep all three neighbors of the opening battle concealed.
            var candidates = hidden.Where(key => !StarMapGeometry.PlayableNeighbors(key.X).Any(IsFixedRegionSlot)).ToArray();
            var opening = candidates[rng.Next(candidates.Length)];
            var normals = hidden.Where(key => WorldLineNodeTypes[key] == LevelNode.LevelType.Normal).ToList();
            if (normals.Count > 0) WorldLineNodeTypes[normals[rng.Next(normals.Count)]] = WorldLineNodeTypes[opening];
            WorldLineNodeTypes[opening] = LevelNode.LevelType.Normal;
            FirstLevelState[opening] = LevelNode.LevelState.Unlocked;
            EnforceRegionNodeCounts(rng);
            var neighbors = StarMapGeometry.PlayableNeighbors(opening.X);
            var extras = hidden.Where(key => key != opening && !neighbors.Contains(key.X)).ToArray();
            rng.Shuffle(extras);
            FirstLevelState[extras[0]] = LevelNode.LevelState.Unlocked;
            FirstLevelState[extras[1]] = LevelNode.LevelState.Unlocked;
        } else if (hidden.Count > 0) {
            var normals = hidden.Where(key => WorldLineNodeTypes[key] == LevelNode.LevelType.Normal).ToList();
            var normal = normals.Count > 0 ? normals[rng.Next(normals.Count)] : hidden[rng.Next(hidden.Count)];
            WorldLineNodeTypes[normal] = LevelNode.LevelType.Normal;
            FirstLevelState[normal] = LevelNode.LevelState.Unlocked;
            EnforceRegionNodeCounts(rng);
            // Legacy completed slots are already visible; credit the reveals earned by their types.
            int completed = FirstLevelState.Count(pair => pair.Value == LevelNode.LevelState.Completed && !IsFixedRegionSlot(pair.Key.X));
            int earnedReveals = FirstLevelState.Where(pair => pair.Value == LevelNode.LevelState.Completed)
                .Sum(pair => GetNodeRevealCount(WorldLineNodeTypes[pair.Key]));
            RestoreLegacyReveals(Math.Max(0, 2 + earnedReveals - completed), rng);
        }
        WorldLineMapVersion = CurrentWorldLineMapVersion;
        WorldLineMapRegion = CurrentLevel;
    }

    private static void EnforceRegionNodeCounts(Random rng) {
        EnforceRegionEliteCount(rng);
        EnforceRandomRestCount(rng);
        EnforceRegionShopAndEventLimits(rng);
    }

    private static void EnforceRegionShopAndEventLimits(Random rng, int firstMutableSlot = 0) {
        var types = WorldLineNodeTypes.Values;
        int shops = types.Count(type => type == LevelNode.LevelType.Shop);
        int events = types.Count(type => type == LevelNode.LevelType.Event);
        int normals = types.Count(type => type == LevelNode.LevelType.Normal);
        if (shops <= MaxRegionShops && events <= normals) return;

        var hidden = HiddenRegionNodes();
        void ConvertToNormal(LevelNode.LevelType type, int count) {
            if (count <= 0) return;
            var candidates = hidden.Where(key => key.X >= firstMutableSlot && WorldLineNodeTypes[key] == type).ToList();
            for (int i = 0; i < count && candidates.Count > 0; i++) {
                int index = rng.Next(candidates.Count);
                WorldLineNodeTypes[candidates[index]] = LevelNode.LevelType.Normal;
                candidates.RemoveAt(index);
                normals++;
            }
        }

        ConvertToNormal(LevelNode.LevelType.Shop, shops - MaxRegionShops);
        // Each converted event closes the gap by two: one fewer event and one more battle.
        ConvertToNormal(LevelNode.LevelType.Event, (events - normals + 1) / 2);
    }

    private static void EnforceRegionEliteCount(Random rng) {
        int elites = WorldLineNodeTypes.Values.Count(type => type == LevelNode.LevelType.Elite);
        int adjustment = Math.Clamp(elites, MinRegionElites, MaxRegionElites) - elites;
        if (adjustment == 0) return;

        // Only change the minimum number of rolls; the opening normal, fixed sites and history are protected.
        bool promote = adjustment > 0;
        var candidates = HiddenRegionNodes().Where(key => !IsFixedRegionSlot(key.X) &&
            (WorldLineNodeTypes[key] == LevelNode.LevelType.Elite) != promote).ToList();
        for (int i = 0; i < Math.Abs(adjustment) && candidates.Count > 0; i++) {
            int index = rng.Next(candidates.Count);
            // The opening profile uses the world's other weights with elites excluded.
            WorldLineNodeTypes[candidates[index]] = promote ? LevelNode.LevelType.Elite
                : RollWorldLineNodeType(CurrentWorldLine, rng, 0);
            candidates.RemoveAt(index);
        }
    }

    private static void EnforceRandomRestCount(Random rng) {
        var rests = WorldLineNodeTypes.Where(pair => !IsFixedRegionSlot(pair.Key.X) && pair.Value == LevelNode.LevelType.Rest)
            .Select(pair => pair.Key).OrderBy(key => key.X).ToList();
        if (rests.Count < MinRandomRestNodes) {
            var candidates = HiddenRegionNodes().Where(key => !IsFixedRegionSlot(key.X) &&
                WorldLineNodeTypes[key] is not (LevelNode.LevelType.Elite or LevelNode.LevelType.Rest)).ToList();
            for (int i = rests.Count; i < MinRandomRestNodes && candidates.Count > 0; i++) {
                int index = rng.Next(candidates.Count);
                WorldLineNodeTypes[candidates[index]] = LevelNode.LevelType.Rest;
                candidates.RemoveAt(index);
            }
            return;
        }
        int excess = rests.Count - MaxRandomRestNodes;
        if (excess <= 0) return;
        // Preserve completed encounters on legacy maps and never alter the elite quota.
        rests.RemoveAll(key => FirstLevelState[key] != LevelNode.LevelState.Locked);
        for (int i = 0; i < excess && rests.Count > 0; i++) {
            int index = rng.Next(rests.Count);
            WorldLineNodeTypes[rests[index]] = RollWorldLineNodeType(CurrentWorldLine, rng, 0, allowRest: false);
            rests.RemoveAt(index);
        }
    }

    private static List<Vector2I> HiddenRegionNodes() => FirstLevelState
        .Where(pair => pair.Value == LevelNode.LevelState.Locked)
        .Select(pair => pair.Key).OrderBy(key => key.X).ToList();

    public static int[] PreviewAdjacentReveals(int slot) {
        if (!StarMapGeometry.IsPlayable(slot)) return [];
        int count = GetNodeRevealCount(WorldLineNodeTypes[new Vector2I(slot, 0)]);
        if (count == 0) return [];
        var rng = CreateWorldLineRng(100 + slot);
        return StarMapGeometry.PlayableNeighbors(slot).Where(i => FirstLevelState[new Vector2I(i, 0)] == LevelNode.LevelState.Locked)
            .OrderBy(_ => rng.Next()).Take(count).ToArray();
    }

    // The scan is separate from an encounter reward. It must also start on a visible edge.
    public static (int Source, int Target)? ScanStrandedFrontier() {
        if (RegionVisitsUsed >= RegionVisitLimit || PendingVisitSlot >= 0) return null;
        var frontier = new List<(int Source, int Target)>();
        for (int slot = 0; slot < RegionNodeCount; slot++) {
            var key = new Vector2I(slot, 0);
            var state = FirstLevelState[key];
            if (state == LevelNode.LevelState.Locked) continue;
            foreach (int next in StarMapGeometry.PlayableNeighbors(slot)) {
                if (FirstLevelState[new Vector2I(next, 0)] != LevelNode.LevelState.Locked) continue;
                if (state == LevelNode.LevelState.Unlocked && GetNodeRevealCount(WorldLineNodeTypes[key]) > 0)
                    return null;
                frontier.Add((slot, next));
            }
        }
        if (frontier.Count == 0) return null;
        // Prefer a battle that can continue opening the map, then an event, then any frontier site.
        var scan = frontier.OrderByDescending(edge => PreviewAdjacentReveals(edge.Target).Length)
            .ThenByDescending(edge => GetNodeRevealCount(WorldLineNodeTypes[new Vector2I(edge.Target, 0)])).First();
        FirstLevelState[new Vector2I(scan.Target, 0)] = LevelNode.LevelState.Unlocked;
        return scan;
    }

    private static void RestoreLegacyReveals(int count, Random rng) {
        var hidden = HiddenRegionNodes();
        for (int i = 0; i < count && hidden.Count > 0; i++) {
            int index = rng.Next(hidden.Count);
            FirstLevelState[hidden[index]] = LevelNode.LevelState.Unlocked;
            hidden.RemoveAt(index);
        }
    }

    private static void MigrateLegacyWorldLineMap(int stageCount)
    {
        // Collapse the route already taken in a branching save onto slot zero.
        // Keep completion records and encounter visit indices attached to it.
        var oldStates = FirstLevelState.ToArray();
        var currentRecords = CompletedLevelNodeRecords.Values
            .Where(record => record != null && record.MapLevel == CurrentLevel)
            .ToArray();
        var visitedCoordinates = oldStates
            .Where(pair => pair.Value == LevelNode.LevelState.Completed)
            .Select(pair => pair.Key)
            .ToHashSet();
        foreach (var record in currentRecords)
            visitedCoordinates.Add(record.Coordinate);

        int lastCompleted = visitedCoordinates.Count == 0
            ? -1
            : Math.Clamp(visitedCoordinates.Max(coordinate => coordinate.X), -1, stageCount - 1);

        foreach (var record in currentRecords)
        {
            CompletedLevelNodeRecords.Remove(GetLevelNodeRecordKey(CurrentLevel, record.Coordinate));
            record.Coordinate = new Vector2I(record.Coordinate.X, 0);
            CompletedLevelNodeRecords[GetLevelNodeRecordKey(CurrentLevel, record.Coordinate)] = record;
        }

        RemapLegacyRoadIndices(NodeNormalBattleVisitIndices, visitedCoordinates);
        RemapLegacyRoadIndices(NodeEliteBattleVisitIndices, visitedCoordinates);
        RemapLegacyRoadIndices(NodeRelicQueueStarts, visitedCoordinates);
        RemapLegacyRoadIndices(NodeRelicQueueSlots, visitedCoordinates);

        WorldLineNodeTypes.Clear();
        FirstLevelState.Clear();
        for (int stage = 0; stage < stageCount; stage++)
        {
            var coordinate = new Vector2I(stage, 0);
            FirstLevelState[coordinate] = stage <= lastCompleted
                ? LevelNode.LevelState.Completed
                : stage == lastCompleted + 1
                    ? LevelNode.LevelState.Unlocked
                    : LevelNode.LevelState.Locked;
            if (stage <= lastCompleted)
            {
                var record = currentRecords.FirstOrDefault(item => item.Coordinate.X == stage);
                WorldLineNodeTypes[coordinate] = record?.NodeType
                    ?? (stage == stageCount - 1 ? LevelNode.LevelType.Boss : LevelNode.LevelType.Normal);
            }
        }

        CurrentWorldLine = 0;
        WorldLineSwitchesRemaining = WorldLineSwitchLimit;
    }

    private static void RemapLegacyRoadIndices(
        Dictionary<Vector2I, int> indices,
        HashSet<Vector2I> visitedCoordinates
    )
    {
        var visited = indices.Where(pair => visitedCoordinates.Contains(pair.Key)).ToArray();
        indices.Clear();
        foreach (var pair in visited)
            indices[new Vector2I(pair.Key.X, 0)] = pair.Value;
    }

    public static string GetWorldLineName(int worldLine = -1)
    {
        int index = NormalizeWorldLine(worldLine < 0 ? CurrentWorldLine : worldLine);
        return WorldLineProfiles[index].Name;
    }

    public static int NormalizeWorldLine(int worldLine)
    {
        return Math.Clamp(worldLine, 0, WorldLineCount - 1);
    }

    public static bool TrySwitchWorldLine(int worldLine)
    {
        if (worldLine < 0 || worldLine >= WorldLineCount)
            return false;

        int nextWorldLine = worldLine;
        if (nextWorldLine == CurrentWorldLine || WorldLineSwitchesRemaining <= 0)
            return false;

        CurrentWorldLine = nextWorldLine;
        WorldLineSwitchesRemaining--;
        return true;
    }

    public static int GetWorldLineProbability(int worldLine, LevelNode.LevelType type, int stageIndex)
    {
        WorldLineProfile profile = GetWorldLineProfile(worldLine, stageIndex);
        return type switch
        {
            LevelNode.LevelType.Event => profile.Event,
            LevelNode.LevelType.Shop => profile.Shop,
            LevelNode.LevelType.Rest => profile.Rest,
            LevelNode.LevelType.Elite => profile.Elite,
            LevelNode.LevelType.Treasure => profile.Treasure,
            LevelNode.LevelType.Normal => profile.Normal,
            _ => 0,
        };
    }

    public static LevelNode.LevelType RollWorldLineNodeType(int worldLine, Random rng, int stageIndex, bool allowRest = true)
    {
        WorldLineProfile profile = GetWorldLineProfile(worldLine, stageIndex);
        int restWeight = allowRest ? profile.Rest : 0;
        int roll = rng.Next(profile.Total - profile.Rest + restWeight);
        if ((roll -= profile.Normal) < 0)
            return LevelNode.LevelType.Normal;
        if ((roll -= profile.Event) < 0)
            return LevelNode.LevelType.Event;
        if ((roll -= profile.Shop) < 0)
            return LevelNode.LevelType.Shop;
        if ((roll -= restWeight) < 0)
            return LevelNode.LevelType.Rest;
        if ((roll -= profile.Elite) < 0)
            return LevelNode.LevelType.Elite;
        return LevelNode.LevelType.Treasure;
    }

    public static Random CreateWorldLineRng(int stageIndex, int worldLine = -1)
    {
        unchecked
        {
            int line = NormalizeWorldLine(worldLine < 0 ? CurrentWorldLine : worldLine);
            int seed = Seed;
            seed = (seed * 397) ^ (CurrentLevel * 7919);
            seed = (seed * 397) ^ (line * 104729);
            seed = (seed * 397) ^ (stageIndex * 15485863);
            return new Random(seed);
        }
    }
}
