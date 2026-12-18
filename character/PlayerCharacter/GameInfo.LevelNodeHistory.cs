using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Godot;

public sealed class LevelNodeCompletionRecord
{
    public List<string> BattleReplayIds = new();
    public int CompletionOrder;
    public long CompletedAtUtcTicks;
    public int MapLevel;
    public Vector2I Coordinate;
    public LevelNode.LevelType NodeType;
    public int RandomNum;
    public List<string> EnemyNames = new();
    public int EnemyDefeatCount;
    public int PlayerTotalTurnCount;
    public int EnemyTotalTurnCount;
    public List<string> PlayerDamageSummaryLines = new();
    public int ElectricityCoinChange;
    public int ElectricityCoinGained;
    public int TransitionEnergyChange;
    public List<LevelNodeLifeChangeRecord> PlayerLifeChanges = new();
    public List<string> SkillChanges = new();
    public List<string> GainedItems = new();
    public List<string> ConsumedItems = new();
    public List<string> EquipmentChanges = new();
    public int EquipmentGainedCount;
    public List<string> RelicChanges = new();
    public int RelicGainedCount;
    public List<LevelNodePropertyChangeRecord> PermanentPropertyChanges = new();
    public int NextBattleItemDropChance;
    public int NextBattleEquipmentDropChance;
    public List<string> Notes = new();
    public string Summary;
}

public sealed class LevelNodeLifeChangeRecord
{
    public string CharacterName;
    public int Amount;
}

public sealed class LevelNodePropertyChangeRecord
{
    public string CharacterName;
    public int PowerChange;
    public int SurvivabilityChange;
    public int MaxLifeChange;
}

public sealed class RunHistoryRecord
{
    public int RunIndex;
    public bool Victory;
    public int Seed;
    public int Difficulty;
    public long StartedAtUtcTicks;
    public long EndedAtUtcTicks;
    public long SessionPlaySeconds;
    public int MapLevel;
    public int NodesVisited;
    public int EnemiesDefeated;
    public int EliteDefeated;
    public int BossDefeated;
    public int ElectricityCoinGained;
    public int EquipmentGained;
    public int RelicGained;
    public List<LevelNodeCompletionRecord> NodeRecords = new();
    public List<RunHistoryRelicRecord> RelicRecords = new();
    public List<RunHistoryEquipmentRecord> EquipmentRecords = new();
    public List<RunHistoryCharacterSkillRecord> CharacterSkillRecords = new();
}

public sealed class RunHistoryRelicRecord
{
    public RelicID RelicID;
    public string RelicName;
    public int Count;
}

public sealed class RunHistoryEquipmentRecord
{
    public Equipment.EquipmentName EquipmentName;
    public string DisplayName;
    public string TypeLabel;
    public int Power;
    public int Survivability;
    public int MaxLife;
    public string Description;
    public int Count;
}

public sealed class RunHistorySkillTypeRecord
{
    public Skill.SkillTypes SkillType;
    public List<string> SkillNames = new();
    public List<SkillID> SkillIds = new();
}

public sealed class RunHistoryCharacterSkillRecord
{
    public string CharacterName;
    public int MaxLife;
    public int Power;
    public int Survivability;
    public int TalentPoints;
    public List<string> UnlockedTalentIds = new();
    public List<string> UnlockedTalentNames = new();
    public List<string> UnlockedTalentEffects = new();
    public List<RunHistorySkillTypeRecord> SkillTypeRecords = new();
}

public static partial class GameInfo
{
    public static Dictionary<string, LevelNodeCompletionRecord> CompletedLevelNodeRecords =
        new();
    public static int CompletedLevelNodeRecordOrder;

    private sealed class ActiveLevelNodeSnapshot
    {
        public List<string> BattleReplayIds = new();
        public Vector2I Coordinate;
        public LevelNode.LevelType NodeType;
        public int RandomNum;
        public List<string> EnemyNames = new();
        public List<string> Notes = new();
        public int PlayerTotalTurnCount;
        public int EnemyTotalTurnCount;
        public List<string> PlayerDamageSummaryLines = new();
        public int ElectricityCoin;
        public int TransitionEnergy;
        public Dictionary<RelicID, int> Relics = new();
        public List<ItemID> Items = new();
        public List<Dictionary<SkillID, int>> PlayerGainedSkills = new();
        public PlayerPropertySnapshot[] PlayerProperties = Array.Empty<PlayerPropertySnapshot>();

        public static ActiveLevelNodeSnapshot Capture(LevelNode node)
        {
            return new ActiveLevelNodeSnapshot
            {
                Coordinate = node?.SelfCoordinate ?? Vector2I.Zero,
                NodeType = node?.Type ?? LevelNode.LevelType.Normal,
                RandomNum = node?.RandomNum ?? 0,
                EnemyNames = CaptureEnemyNames(node),
                PlayerTotalTurnCount = node?.PlayerTotalTurnCount ?? 0,
                EnemyTotalTurnCount = node?.EnemyTotalTurnCount ?? 0,
                PlayerDamageSummaryLines = CopyStringList(node?.PlayerDamageSummaryLines),
                ElectricityCoin = GameInfo.ElectricityCoin,
                TransitionEnergy = GameInfo.GetPartyLife(),
                Relics = CloneRelicMap(GameInfo.Relics),
                Items = CloneItemList(GameInfo.Items),
                PlayerGainedSkills = CapturePlayerGainedSkills(GameInfo.PlayerCharacters),
                PlayerProperties = CapturePlayerProperties(GameInfo.PlayerCharacters),
            };
        }

        public LevelNodeCompletionRecord BuildRecord(LevelNode node)
        {
            var record = new LevelNodeCompletionRecord
            {
                BattleReplayIds = CopyStringList(BattleReplayIds),
                Coordinate = node?.SelfCoordinate ?? Coordinate,
                NodeType = node?.Type ?? NodeType,
                RandomNum = node?.RandomNum ?? RandomNum,
                EnemyNames = CaptureEnemyNames(node),
                PlayerTotalTurnCount = node?.PlayerTotalTurnCount ?? PlayerTotalTurnCount,
                EnemyTotalTurnCount = node?.EnemyTotalTurnCount ?? EnemyTotalTurnCount,
                PlayerDamageSummaryLines = node != null
                    ? CopyStringList(node.PlayerDamageSummaryLines)
                    : CopyStringList(PlayerDamageSummaryLines),
                ElectricityCoinChange = GameInfo.ElectricityCoin - ElectricityCoin,
                TransitionEnergyChange = GameInfo.GetPartyLife() - TransitionEnergy,
                PlayerLifeChanges = BuildPlayerLifeChanges(
                    PlayerProperties,
                    GameInfo.PlayerCharacters
                ),
                SkillChanges = BuildSkillChanges(PlayerGainedSkills, GameInfo.PlayerCharacters),
                GainedItems = BuildPositiveItemChanges(Items, GameInfo.Items),
                ConsumedItems = BuildNegativeItemChanges(Items, GameInfo.Items),
                RelicChanges = BuildRelicChanges(Relics, GameInfo.ToRelicDictionary()),
                PermanentPropertyChanges = BuildPropertyChanges(
                    PlayerProperties,
                    GameInfo.PlayerCharacters
                ),
                RelicGainedCount = CountRelicsGained(Relics, GameInfo.ToRelicDictionary()),
                NextBattleItemDropChance = GameInfo.GetBattleItemDropChanceForNextBattleAfter(node),
            };

            if (record.EnemyNames.Count == 0 && EnemyNames.Count > 0)
                record.EnemyNames = new List<string>(EnemyNames);

            record.EnemyDefeatCount = IsBattleNode(record.NodeType)
                ? record.EnemyNames?.Count ?? 0
                : 0;
            record.ElectricityCoinGained = Math.Max(0, record.ElectricityCoinChange);
            record.Notes = CopyStringList(Notes);

            return record;
        }
    }

    private sealed class PlayerPropertySnapshot
    {
        public string CharacterName;
        public int Power;
        public int Survivability;
        public int Life;
        public int MaxLife;
    }

    private static ActiveLevelNodeSnapshot _activeLevelNodeSnapshot;

    public static void ResetLevelNodeCompletionRecords()
    {
        CompletedLevelNodeRecords ??= new Dictionary<string, LevelNodeCompletionRecord>();
        CompletedLevelNodeRecords.Clear();
        CompletedLevelNodeRecordOrder = 0;
        _activeLevelNodeSnapshot = null;
    }

    public static RunHistoryRecord RecordCurrentRunHistory(bool victory, bool includeCurrentNode = true)
    {
        RunHistoryRecords ??= new List<RunHistoryRecord>();
        if (RunFinished && RunHistoryRecords.Count > 0)
            return RunHistoryRecords[^1];

        var record = BuildCurrentRunHistoryRecord(victory, includeCurrentNode);
        record.RunIndex = RunHistoryRecords.Count + 1;
        RunHistoryRecords.Add(record);
        RunFinished = true;
        return record;
    }

    public static RunHistoryRecord GetLatestRunHistoryRecord()
    {
        RunHistoryRecords ??= new List<RunHistoryRecord>();
        return RunHistoryRecords.Count > 0 ? RunHistoryRecords[^1] : null;
    }

    public static string BuildRunHistoryRecordText(RunHistoryRecord record)
    {
        if (record == null)
            return "暂无本局结算记录。";

        var sb = new StringBuilder(4096);
        AppendRunNodeSection(sb, record);
        AppendRunRelicSection(sb, record);
        AppendRunSkillSection(sb, record);
        AppendRunCharacterSnapshotSection(sb, record);
        return sb.ToString();
    }

    public static string BuildRunHistoryStatisticsText(int recentLimit = 8)
    {
        RunHistoryRecords ??= new List<RunHistoryRecord>();
        var records = RunHistoryRecords.Where(record => record != null).ToArray();
        if (records.Length == 0)
            return "暂无历史游戏记录。\n本局结束后会在这里留下结算。";

        var sb = new StringBuilder(8192);
        sb.Append(BuildRunHistoryRecordText(records[^1]));

        sb.Append("\n\n[b]历史汇总[/b]");
        sb.Append($"\n历史局数：{records.Length}");
        sb.Append($"\n战败次数：{records.Count(record => !record.Victory)}");
        sb.Append($"\n累计经历节点：{records.Sum(record => record.NodesVisited)}");
        sb.Append($"\n累计击败敌人：{records.Sum(record => record.EnemiesDefeated)}");
        sb.Append($"\n累计击败精英：{records.Sum(record => record.EliteDefeated)}");
        sb.Append($"\n累计击败Boss：{records.Sum(record => record.BossDefeated)}");
        sb.Append($"\n累计获得电力币：{records.Sum(record => record.ElectricityCoinGained)}");
        sb.Append($"\n累计获得遗物：{records.Sum(record => record.RelicGained)}");
        AppendHistoryNodeTotals(sb, records);
        AppendHistorySkillTotals(sb, records);

        if (records.Length > 1)
        {
            sb.Append("\n\n[b]历史记录[/b]");
            foreach (var record in Enumerable.Reverse(records).Skip(1).Take(Math.Max(0, recentLimit - 1)))
            {
                sb.Append("\n");
                sb.Append(BuildRunHistoryRecordBriefText(record));
            }
        }

        return sb.ToString();
    }

    private static RunHistoryRecord BuildCurrentRunHistoryRecord(
        bool victory,
        bool includeCurrentNode
    )
    {
        long now = DateTime.UtcNow.Ticks;
        var records =
            CompletedLevelNodeRecords?.Values
                .Where(record => record != null)
                .OrderBy(record => record.CompletionOrder)
                .ToArray()
            ?? Array.Empty<LevelNodeCompletionRecord>();
        var nodeRecords = BuildRunNodeRecords(records, includeCurrentNode);

        return new RunHistoryRecord
        {
            Victory = victory,
            Seed = Seed,
            Difficulty = GameInfo.Difficulty,
            StartedAtUtcTicks = RunStartedAtUtcTicks == 0 ? now : RunStartedAtUtcTicks,
            EndedAtUtcTicks = now,
            SessionPlaySeconds = Math.Max(0, SessionPlaySeconds),
            MapLevel = CurrentLevel,
            NodesVisited = nodeRecords.Count,
            EnemiesDefeated = records.Sum(record => record.EnemyDefeatCount),
            EliteDefeated = records.Count(record => record.NodeType == LevelNode.LevelType.Elite),
            BossDefeated = records.Count(record => record.NodeType == LevelNode.LevelType.Boss),
            ElectricityCoinGained = records.Sum(record => record.ElectricityCoinGained),
            RelicGained = records.Sum(record => record.RelicGainedCount),
            NodeRecords = nodeRecords,
            RelicRecords = BuildRunRelicRecords(GameInfo.Relics),
            CharacterSkillRecords = BuildRunCharacterSkillRecords(GameInfo.PlayerCharacters),
        };
    }

    private static List<LevelNodeCompletionRecord> BuildRunNodeRecords(
        LevelNodeCompletionRecord[] completedRecords,
        bool includeCurrentNode
    )
    {
        var result = new List<LevelNodeCompletionRecord>();
        if (completedRecords != null)
        {
            foreach (var record in completedRecords)
            {
                var clone = CloneLevelNodeCompletionRecord(record);
                if (clone != null)
                    result.Add(clone);
            }
        }

        if (includeCurrentNode && _activeLevelNodeSnapshot != null)
        {
            var activeRecord = _activeLevelNodeSnapshot.BuildRecord(null);
            activeRecord.CompletionOrder = result.Count + 1;
            activeRecord.CompletedAtUtcTicks = DateTime.UtcNow.Ticks;
            activeRecord.MapLevel = CurrentLevel;
            activeRecord.Notes ??= new List<string>();
            if (!activeRecord.Notes.Contains("本节点未完成。"))
                activeRecord.Notes.Add("本节点未完成。");
            RecordEnemyLifeGrowth(activeRecord, completed: false);
            activeRecord.Summary = BuildLevelNodeSummary(activeRecord);
            result.Add(activeRecord);
        }

        return result;
    }

    private static LevelNodeCompletionRecord CloneLevelNodeCompletionRecord(
        LevelNodeCompletionRecord source
    )
    {
        if (source == null)
            return null;

        return new LevelNodeCompletionRecord
        {
            BattleReplayIds = CopyStringList(source.BattleReplayIds),
            CompletionOrder = source.CompletionOrder,
            CompletedAtUtcTicks = source.CompletedAtUtcTicks,
            MapLevel = source.MapLevel,
            Coordinate = source.Coordinate,
            NodeType = source.NodeType,
            RandomNum = source.RandomNum,
            EnemyNames = CopyStringList(source.EnemyNames),
            EnemyDefeatCount = source.EnemyDefeatCount,
            PlayerTotalTurnCount = source.PlayerTotalTurnCount,
            EnemyTotalTurnCount = source.EnemyTotalTurnCount,
            PlayerDamageSummaryLines = CopyStringList(source.PlayerDamageSummaryLines),
            ElectricityCoinChange = source.ElectricityCoinChange,
            ElectricityCoinGained = source.ElectricityCoinGained,
            TransitionEnergyChange = source.TransitionEnergyChange,
            PlayerLifeChanges = CloneLifeChangeRecords(source.PlayerLifeChanges),
            SkillChanges = CopyStringList(source.SkillChanges),
            GainedItems = CopyStringList(source.GainedItems),
            ConsumedItems = CopyStringList(source.ConsumedItems),
            RelicChanges = CopyStringList(source.RelicChanges),
            RelicGainedCount = source.RelicGainedCount,
            PermanentPropertyChanges = ClonePropertyChangeRecords(source.PermanentPropertyChanges),
            NextBattleItemDropChance = source.NextBattleItemDropChance,
            Notes = CopyStringList(source.Notes),
            Summary = source.Summary,
        };
    }

    private static List<string> CopyStringList(List<string> source) =>
        source == null ? new List<string>() : new List<string>(source);

    private static List<LevelNodeLifeChangeRecord> CloneLifeChangeRecords(
        List<LevelNodeLifeChangeRecord> source
    )
    {
        var result = new List<LevelNodeLifeChangeRecord>();
        if (source == null)
            return result;

        foreach (var change in source)
        {
            if (change == null)
                continue;

            result.Add(
                new LevelNodeLifeChangeRecord
                {
                    CharacterName = change.CharacterName,
                    Amount = change.Amount,
                }
            );
        }

        return result;
    }

    private static List<LevelNodePropertyChangeRecord> ClonePropertyChangeRecords(
        List<LevelNodePropertyChangeRecord> source
    )
    {
        var result = new List<LevelNodePropertyChangeRecord>();
        if (source == null)
            return result;

        foreach (var change in source)
        {
            if (change == null)
                continue;

            result.Add(
                new LevelNodePropertyChangeRecord
                {
                    CharacterName = change.CharacterName,
                    PowerChange = change.PowerChange,
                    SurvivabilityChange = change.SurvivabilityChange,
                    MaxLifeChange = change.MaxLifeChange,
                }
            );
        }

        return result;
    }

    private static List<RunHistoryRelicRecord> BuildRunRelicRecords(List<RelicStack> relics)
    {
        var result = new List<RunHistoryRelicRecord>();
        if (relics == null || relics.Count == 0)
            return result;

        foreach (RelicStack stack in relics)
        {
            var relic = Relic.Create(stack.ID);
            result.Add(
                new RunHistoryRelicRecord
                {
                    RelicID = stack.ID,
                    RelicName = relic == null || string.IsNullOrWhiteSpace(relic.RelicName)
                        ? stack.ID.ToString()
                        : relic.RelicName,
                    Count = stack.Count,
                }
            );
        }

        return result;
    }
    private static List<RunHistoryCharacterSkillRecord> BuildRunCharacterSkillRecords(
        PlayerInfoStructure[] players
    )
    {
        var result = new List<RunHistoryCharacterSkillRecord>();
        if (players == null || players.Length == 0)
            return result;

        for (int i = 0; i < players.Length; i++)
        {
            var player = players[i];
            var grouped = new Dictionary<Skill.SkillTypes, List<SkillID>>();
            foreach (var skillId in player.GainedSkills ?? new List<SkillID>())
            {
                var skill = Skill.GetSkill(skillId);
                if (skill == null || skill.SkillType == Skill.SkillTypes.none || skill.IsStatusCard)
                    continue;

                if (!grouped.TryGetValue(skill.SkillType, out var skillIds))
                {
                    skillIds = new List<SkillID>();
                    grouped[skill.SkillType] = skillIds;
                }

                skillIds.Add(skillId);
            }

            var characterRecord = new RunHistoryCharacterSkillRecord
            {
                CharacterName = GetPlayerName(player, i),
                MaxLife = player.LifeMax,
                Power = TalentTree.GetEffectivePower(player),
                Survivability = TalentTree.GetEffectiveSurvivability(player),
                TalentPoints = player.TalentPoints,
                UnlockedTalentIds = CopyStringList(player.UnlockedTalents),
                UnlockedTalentNames = BuildUnlockedTalentNames(player),
                UnlockedTalentEffects = BuildUnlockedTalentEffects(player),
            };

            foreach (var skillType in GetDisplaySkillTypes())
            {
                if (!grouped.TryGetValue(skillType, out var skillIds) || skillIds.Count == 0)
                    continue;

                characterRecord.SkillTypeRecords.Add(
                    new RunHistorySkillTypeRecord
                    {
                        SkillType = skillType,
                        SkillNames = skillIds.Select(GetSkillDisplayName).ToList(),
                        SkillIds = new List<SkillID>(skillIds),
                    }
                );
            }

            result.Add(characterRecord);
        }

        return result;
    }

    private static Skill.SkillTypes[] GetDisplaySkillTypes() =>
        [
            Skill.SkillTypes.Attack,
            Skill.SkillTypes.Permanent,
            Skill.SkillTypes.Special,
            Skill.SkillTypes.Ability,
        ];

    private static void AppendRunNodeSection(StringBuilder sb, RunHistoryRecord record)
    {
        var nodes = record.NodeRecords ?? new List<LevelNodeCompletionRecord>();
        string result = record.Victory ? "胜利" : "战败";

        sb.Append("[b]节点路线[/b]");
        sb.Append($"\n本局结果：{result}");
        sb.Append($"\n游戏时长：{FormatRunDuration(record.SessionPlaySeconds)}");
        sb.Append($"\n种子：{record.Seed}");
        sb.Append($"\n难度：{record.Difficulty}");
        sb.Append($"\n经历节点：{record.NodesVisited}");
        sb.Append(
            $"\n击败：敌人 {record.EnemiesDefeated} / 精英 {record.EliteDefeated} / Boss {record.BossDefeated}"
        );
        sb.Append($"\n获得：电力币 {record.ElectricityCoinGained} / 遗物 {record.RelicGained}");

        sb.Append($"\n节点统计：{BuildNodeTypeSummary(nodes)}");
    }

    private static void AppendRunRelicSection(StringBuilder sb, RunHistoryRecord record)
    {
        var relics = record.RelicRecords ?? new List<RunHistoryRelicRecord>();
        sb.Append("\n\n[b]遗物[/b]");
        sb.Append($"\n总数：{CountRunRelics(relics)}");
    }

    private static void AppendRunSkillSection(StringBuilder sb, RunHistoryRecord record)
    {
        var characters = record.CharacterSkillRecords ?? new List<RunHistoryCharacterSkillRecord>();
        sb.Append("\n\n[b]角色技能[/b]");
        sb.Append($"\n总数：{CountRunSkills(characters)}");
    }

    private static void AppendRunCharacterSnapshotSection(StringBuilder sb, RunHistoryRecord record)
    {
        var characters =
            record.CharacterSkillRecords?.Where(character => character != null).ToList()
            ?? new List<RunHistoryCharacterSkillRecord>();
        if (characters.Count == 0)
            return;

        sb.Append("\n\n[b]最终角色[/b]");
        foreach (var character in characters)
        {
            string name = string.IsNullOrWhiteSpace(character.CharacterName)
                ? "角色"
                : character.CharacterName;
            int talentCount = character.UnlockedTalentIds?.Count
                ?? character.UnlockedTalentNames?.Count
                ?? 0;
            sb.Append(
                $"\n{name}：生命 {character.MaxLife} / 力量 {character.Power} / 生存 {character.Survivability} / 天赋 {talentCount} / 剩余点 {character.TalentPoints}"
            );

            string talentText = BuildJoinedText(character.UnlockedTalentNames, "、");
            if (!string.IsNullOrWhiteSpace(talentText))
                sb.Append($"\n  已点亮：{talentText}");
        }
    }

    private static void AppendHistoryNodeTotals(StringBuilder sb, RunHistoryRecord[] records)
    {
        var nodes = records
            .SelectMany(record => record.NodeRecords ?? new List<LevelNodeCompletionRecord>())
            .Where(node => node != null)
            .ToList();
        if (nodes.Count == 0)
            return;

        sb.Append($"\n累计节点记录：{nodes.Count}");
        sb.Append($"\n累计节点类型：{BuildNodeTypeSummary(nodes)}");
    }

    private static void AppendHistorySkillTotals(StringBuilder sb, RunHistoryRecord[] records)
    {
        int skillCount = records.Sum(record => CountRunSkills(record.CharacterSkillRecords));
        if (skillCount <= 0)
            return;

        sb.Append($"\n累计技能记录：{skillCount}");
    }

    private static string BuildRunHistoryRecordBriefText(RunHistoryRecord record)
    {
        if (record == null)
            return string.Empty;

        string index = record.RunIndex > 0 ? record.RunIndex.ToString() : "?";
        string result = record.Victory ? "胜利" : "战败";
        int relicCount = CountRunRelics(record.RelicRecords);
        int skillCount = CountRunSkills(record.CharacterSkillRecords);
        return $"#{index} {result}  难度 {record.Difficulty}  节点 {record.NodesVisited}  遗物 {relicCount}  技能 {skillCount}  {FormatRunDuration(record.SessionPlaySeconds)}";
    }

    private static string BuildNodeTypeSummary(IEnumerable<LevelNodeCompletionRecord> nodes)
    {
        var nodeList = nodes?.Where(node => node != null).ToList() ?? new List<LevelNodeCompletionRecord>();
        if (nodeList.Count == 0)
            return "无";

        LevelNode.LevelType[] order =
        [
            LevelNode.LevelType.Normal,
            LevelNode.LevelType.Elite,
            LevelNode.LevelType.Boss,
            LevelNode.LevelType.Event,
            LevelNode.LevelType.Shop,
            LevelNode.LevelType.Rest,
            LevelNode.LevelType.Treasure,
        ];

        return string.Join(
            " / ",
            order.Select(type => $"{GetLevelTypeShortLabel(type)} {nodeList.Count(node => node.NodeType == type)}")
        );
    }

    private static string BuildCompactNodeRecordText(LevelNodeCompletionRecord node)
    {
        if (node == null)
            return string.Empty;

        var parts = new List<string>();
        int totalTurnCount = GetNodeTotalTurnCount(node);
        if (totalTurnCount > 0)
            parts.Add($"回合 {totalTurnCount}");

        if (node.ElectricityCoinChange != 0)
            parts.Add($"电力币 {FormatSigned(node.ElectricityCoinChange)}");
        if (node.NodeType is LevelNode.LevelType.Event or LevelNode.LevelType.Rest)
            AddNodeRecordPart(parts, "角色恢复", BuildPlayerLifeRecoveryLines(node));
        else if (node.TransitionEnergyChange != 0)
            parts.Add($"队伍生命 {FormatSigned(node.TransitionEnergyChange)}");

        AddNodeRecordPart(parts, "技能", node.SkillChanges);
        AddNodeRecordPart(parts, "物品", node.GainedItems);
        AddNodeRecordPart(parts, "消耗", node.ConsumedItems);
        AddNodeRecordPart(parts, "遗物", node.RelicChanges);

        if (node.PermanentPropertyChanges != null && node.PermanentPropertyChanges.Count > 0)
        {
            var propertyLines = node
                .PermanentPropertyChanges.Select(BuildPropertyChangeLine)
                .Where(line => !string.IsNullOrWhiteSpace(line))
                .ToList();
            AddNodeRecordPart(parts, "属性", propertyLines);
        }

        AddNodeRecordPart(parts, "备注", node.Notes);
        return parts.Count == 0 ? "无额外记录" : string.Join("；", parts);
    }

    private static int GetNodeTotalTurnCount(LevelNodeCompletionRecord node)
    {
        if (node == null)
            return 0;

        return Math.Max(node.PlayerTotalTurnCount, node.EnemyTotalTurnCount);
    }

    private static void AddNodeRecordPart(List<string> parts, string label, List<string> values)
    {
        if (parts == null || values == null || values.Count == 0)
            return;

        string text = BuildJoinedText(values, "、");
        if (!string.IsNullOrWhiteSpace(text))
            parts.Add($"{label}：{text}");
    }

    private static string BuildJoinedText(List<string> values, string separator)
    {
        if (values == null || values.Count == 0)
            return string.Empty;

        return string.Join(separator, values.Where(value => !string.IsNullOrWhiteSpace(value)));
    }

    private static List<string> BuildUnlockedTalentNames(PlayerInfoStructure player)
    {
        var result = new List<string>();
        foreach (string talentId in player.UnlockedTalents ?? new List<string>())
        {
            var node = TalentTree.GetNodes(player).FirstOrDefault(talent => talent.Id == talentId);
            result.Add(string.IsNullOrWhiteSpace(node.DisplayName) ? talentId : node.DisplayName);
        }

        return result;
    }

    private static List<string> BuildUnlockedTalentEffects(PlayerInfoStructure player)
    {
        var result = new List<string>();
        foreach (string talentId in player.UnlockedTalents ?? new List<string>())
        {
            var node = TalentTree.GetNodes(player).FirstOrDefault(talent => talent.Id == talentId);
            if (string.IsNullOrWhiteSpace(node.Id))
                continue;

            string name = string.IsNullOrWhiteSpace(node.DisplayName) ? talentId : node.DisplayName;
            string effect = string.IsNullOrWhiteSpace(node.EffectDescription)
                ? "-"
                : node.EffectDescription;
            result.Add($"{name}：{effect}");
        }

        return result;
    }

    private static int CountRunRelics(List<RunHistoryRelicRecord> relics)
    {
        if (relics == null || relics.Count == 0)
            return 0;

        return relics.Where(relic => relic != null).Sum(relic => relic.Count > 0 ? relic.Count : 1);
    }

    private static int CountRunSkills(List<RunHistoryCharacterSkillRecord> characters)
    {
        if (characters == null || characters.Count == 0)
            return 0;

        return characters
            .Where(character => character != null)
            .Sum(character =>
                (character.SkillTypeRecords ?? new List<RunHistorySkillTypeRecord>())
                    .Where(typeRecord => typeRecord != null)
                    .Sum(typeRecord => typeRecord.SkillNames?.Count ?? 0)
            );
    }

    private static string GetLevelTypeShortLabel(LevelNode.LevelType type)
    {
        return type switch
        {
            LevelNode.LevelType.Normal => "普通",
            LevelNode.LevelType.Elite => "精英",
            LevelNode.LevelType.Boss => "Boss",
            LevelNode.LevelType.Event => "事件",
            LevelNode.LevelType.Shop => "商店",
            LevelNode.LevelType.Rest => "休息",
            LevelNode.LevelType.Treasure => "宝箱",
            _ => "未知",
        };
    }

    private static string GetSkillTypeLabel(Skill.SkillTypes type)
    {
        return type switch
        {
            Skill.SkillTypes.Attack => "攻击",
            Skill.SkillTypes.Permanent => "常驻",
            Skill.SkillTypes.Special => "特殊",
            Skill.SkillTypes.Ability => "能力",
            _ => "其它",
        };
    }

    public static void BeginLevelNodeTracking(LevelNode node)
    {
        EnsureActiveLevelNodeSnapshot(node);
    }

    public static void EnsureActiveLevelNodeSnapshot(LevelNode node)
    {
        if (node == null)
            return;

        if (_activeLevelNodeSnapshot?.Coordinate == node.SelfCoordinate)
            return;

        _activeLevelNodeSnapshot = ActiveLevelNodeSnapshot.Capture(node);
    }

    internal static void AttachLevelNodeReplay(LevelNode node, string id) {
        if (node == null) return;
        EnsureActiveLevelNodeSnapshot(node);
        _activeLevelNodeSnapshot.BattleReplayIds.Add(id);
    }

    public static void AppendActiveLevelNodeNote(string note)
    {
        if (string.IsNullOrWhiteSpace(note) || _activeLevelNodeSnapshot == null)
            return;

        _activeLevelNodeSnapshot.Notes ??= new List<string>();
        if (!_activeLevelNodeSnapshot.Notes.Contains(note))
            _activeLevelNodeSnapshot.Notes.Add(note);
    }

    public static void UpdateActiveLevelNodeBattleStatistics(LevelNode node)
    {
        if (node == null)
            return;

        if (_activeLevelNodeSnapshot == null || _activeLevelNodeSnapshot.Coordinate != node.SelfCoordinate)
            _activeLevelNodeSnapshot = ActiveLevelNodeSnapshot.Capture(node);

        _activeLevelNodeSnapshot.PlayerTotalTurnCount = node.PlayerTotalTurnCount;
        _activeLevelNodeSnapshot.EnemyTotalTurnCount = node.EnemyTotalTurnCount;
        _activeLevelNodeSnapshot.PlayerDamageSummaryLines = CopyStringList(node.PlayerDamageSummaryLines);
    }

    public static void CompleteLevelNodeTracking(LevelNode node)
    {
        if (node == null)
            return;

        var snapshot = _activeLevelNodeSnapshot;
        bool missingSnapshot = snapshot == null || snapshot.Coordinate != node.SelfCoordinate;
        if (missingSnapshot)
            snapshot = ActiveLevelNodeSnapshot.Capture(node);

        var record = snapshot.BuildRecord(node);
        record.CompletionOrder = ++CompletedLevelNodeRecordOrder;
        record.CompletedAtUtcTicks = DateTime.UtcNow.Ticks;
        record.MapLevel = CurrentLevel;
        if (missingSnapshot)
        {
            record.Notes.Add("完成时缺少进入节点前快照，本次记录仅保留最终状态可推导出的变化。");
        }

        CompletedLevelNodeRecords ??= new Dictionary<string, LevelNodeCompletionRecord>();
        CompletedLevelNodeRecords[GetLevelNodeRecordKey(record.MapLevel, node.SelfCoordinate)] = record;
        RecordEnemyLifeGrowth(record, completed: true);
        record.Summary = BuildLevelNodeSummary(record);

        if (IsBattleNode(node.Type))
            RefreshBattleItemDropChancePreview();

        if (_activeLevelNodeSnapshot?.Coordinate == node.SelfCoordinate)
            _activeLevelNodeSnapshot = null;
    }

    private static void RecordEnemyLifeGrowth(LevelNodeCompletionRecord record, bool completed) {
        var (total, next) = GetRegionLifeGrowth();
        // The completed node is already in the route, so next includes its step.
        double added = completed && record.NodeType != LevelNode.LevelType.Boss
            ? next - LifeGrowthStep(record.NodeType) : 0;
        record.Notes ??= new();
        record.Notes.Insert(0, $"敌人生命上限：本节点 +{added:0.#}% · 本区累计 +{total:0.#}%");
    }

    public static bool HasCompletedRegionBoss(int level) =>
        CompletedLevelNodeRecords?.Values.Any(record =>
            record != null && record.MapLevel == level && record.NodeType == LevelNode.LevelType.Boss
        ) == true;

    // Only a boss in the saved region can indicate an interrupted transition.
    public static bool NeedsRegionTransitionRecovery() =>
        !RunFinished && HasNextRegion && HasCompletedRegionBoss(CurrentLevel);

    public static string GetLevelNodeCompletionSummary(Vector2I coordinate)
    {
        string key = GetLevelNodeRecordKey(CurrentLevel, coordinate);
        if (
            CompletedLevelNodeRecords == null
            || !CompletedLevelNodeRecords.TryGetValue(key, out var record)
            || record == null
        )
        {
            record = CompletedLevelNodeRecords
                ?.Values.FirstOrDefault(record =>
                    record != null
                    && record.MapLevel == CurrentLevel
                    && record.Coordinate == coordinate
                );

            if (record == null)
                return string.Empty;
        }

        record.Summary = BuildLevelNodeSummary(record);
        CompletedLevelNodeRecords[key] = record;
        return record.Summary;
    }

    internal static string GetLevelNodeRecordKey(int mapLevel, Vector2I coordinate) =>
        $"{mapLevel}:{coordinate.X}:{coordinate.Y}";

    private static string BuildLevelNodeSummary(LevelNodeCompletionRecord record)
    {
        if (record == null)
            return string.Empty;

        var sb = new StringBuilder(256);
        sb.Append($"类型：{GetLevelTypeLabel(record.NodeType)}");

        if (record.EnemyNames != null && record.EnemyNames.Count > 0)
            sb.Append($"\n敌人：{string.Join("，", record.EnemyNames)}");

        int totalTurnCount = GetNodeTotalTurnCount(record);
        if (totalTurnCount > 0)
            sb.Append($"\n回合数：{totalTurnCount}");

        AppendJoinedLines(sb, "角色受伤", record.PlayerDamageSummaryLines);

        if (record.ElectricityCoinChange != 0)
            sb.Append($"\n电力币：{FormatSigned(record.ElectricityCoinChange)}");

        if (record.NodeType is LevelNode.LevelType.Event or LevelNode.LevelType.Rest)
            AppendJoinedLines(sb, "角色恢复", BuildPlayerLifeRecoveryLines(record));
        else if (record.TransitionEnergyChange != 0)
            sb.Append($"\n队伍生命：{FormatSigned(record.TransitionEnergyChange)}");

        sb.Append($"\n下一场战斗掉率：道具 {record.NextBattleItemDropChance}%");

        AppendJoinedLines(sb, "技能", record.SkillChanges);
        AppendJoinedLines(sb, "获得物品", record.GainedItems);
        AppendJoinedLines(sb, "消耗物品", record.ConsumedItems);
        AppendJoinedLines(sb, "遗物变化", record.RelicChanges);

        if (record.PermanentPropertyChanges != null && record.PermanentPropertyChanges.Count > 0)
        {
            var propertyLines = record
                .PermanentPropertyChanges.Select(BuildPropertyChangeLine)
                .Where(line => !string.IsNullOrWhiteSpace(line))
                .ToList();
            AppendJoinedLines(sb, "永久属性变化", propertyLines);
        }

        AppendJoinedLines(sb, "备注", record.Notes);

        if (
            record.ElectricityCoinChange == 0
            && record.TransitionEnergyChange == 0
            && (record.PlayerLifeChanges == null || record.PlayerLifeChanges.Count == 0)
            && (record.SkillChanges == null || record.SkillChanges.Count == 0)
            && (record.GainedItems == null || record.GainedItems.Count == 0)
            && (record.ConsumedItems == null || record.ConsumedItems.Count == 0)
            && (record.RelicChanges == null || record.RelicChanges.Count == 0)
            && (record.PermanentPropertyChanges == null || record.PermanentPropertyChanges.Count == 0)
            && (record.Notes == null || record.Notes.Count == 0)
        )
        {
            sb.Append("\n无额外变化");
        }

        return sb.ToString();
    }

    private static void AppendJoinedLines(StringBuilder sb, string label, List<string> values)
    {
        if (values == null || values.Count == 0)
            return;

        sb.Append($"\n{label}：{string.Join("；", values)}");
    }

    private static List<string> BuildPlayerLifeRecoveryLines(LevelNodeCompletionRecord record)
    {
        if (record?.PlayerLifeChanges == null || record.PlayerLifeChanges.Count == 0)
            return new List<string>();

        return record.PlayerLifeChanges
            .Where(change => change != null && change.Amount > 0)
            .Select(change => $"{change.CharacterName} {FormatSigned(change.Amount)}")
            .ToList();
    }

    private static string BuildPropertyChangeLine(LevelNodePropertyChangeRecord change)
    {
        if (change == null)
            return string.Empty;

        var segments = new List<string>(4);
        AppendStatSegment(segments, PropertyType.Power, change.PowerChange);
        AppendStatSegment(segments, PropertyType.Survivability, change.SurvivabilityChange);
        AppendStatSegment(segments, PropertyType.MaxLife, change.MaxLifeChange);

        if (segments.Count == 0)
            return string.Empty;

        string characterName = string.IsNullOrWhiteSpace(change.CharacterName)
            ? "未知角色"
            : change.CharacterName;
        return $"{characterName} {string.Join("，", segments)}";
    }

    private static void AppendStatSegment(List<string> segments, PropertyType type, int delta)
    {
        if (delta == 0)
            return;
        segments.Add($"{type.GetDescription()}{FormatSigned(delta)}");
    }

    private static string GetLevelTypeLabel(LevelNode.LevelType type)
    {
        return type switch
        {
            LevelNode.LevelType.Normal => "普通战斗",
            LevelNode.LevelType.Elite => "精英战斗",
            LevelNode.LevelType.Boss => "首领战斗",
            LevelNode.LevelType.Event => "事件",
            LevelNode.LevelType.Shop => "商店",
            LevelNode.LevelType.Rest => "休息",
            LevelNode.LevelType.Treasure => "宝箱",
            _ => "未知节点",
        };
    }

    private static bool IsBattleNode(LevelNode.LevelType type) =>
        type is LevelNode.LevelType.Normal or LevelNode.LevelType.Elite or LevelNode.LevelType.Boss;

    private static string FormatSigned(int value) => value >= 0 ? $"+{value}" : value.ToString();

    private static string FormatRunDuration(long totalSeconds)
    {
        totalSeconds = Math.Max(0, totalSeconds);
        long hours = totalSeconds / 3600;
        long minutes = (totalSeconds % 3600) / 60;
        long seconds = totalSeconds % 60;

        if (hours > 0)
            return $"{hours}小时{minutes}分{seconds}秒";
        if (minutes > 0)
            return $"{minutes}分{seconds}秒";
        return $"{seconds}秒";
    }

    private static List<string> CaptureEnemyNames(LevelNode node)
    {
        if (node == null)
            return new List<string>();

        var source =
            node.EnemiesRegeditList
            ?? (
                node.Type == LevelNode.LevelType.Normal
                || node.Type == LevelNode.LevelType.Elite
                || node.Type == LevelNode.LevelType.Boss
                    ? node.ProduceEnemies(allocateVisitIndex: false)
                    : null
            );

        if (source == null || source.Count == 0)
            return new List<string>();

        return source
            .Where(enemy => enemy != null)
            .Select(enemy => string.IsNullOrWhiteSpace(enemy.CharacterName) ? "未知敌人" : enemy.CharacterName)
            .ToList();
    }

    private static Dictionary<RelicID, int> CloneRelicMap(List<RelicStack> source)
    {
        return source == null
            ? new Dictionary<RelicID, int>()
            : source.ToDictionary(stack => stack.ID, stack => stack.Count);
    }

    private static List<ItemID> CloneItemList(List<ItemID> source)
    {
        return source == null ? new List<ItemID>() : new List<ItemID>(source);
    }
    private static List<Dictionary<SkillID, int>> CapturePlayerGainedSkills(
        PlayerInfoStructure[] players
    )
    {
        var result = new List<Dictionary<SkillID, int>>();
        if (players == null || players.Length == 0)
            return result;

        for (int i = 0; i < players.Length; i++)
        {
            result.Add(CountSkillIds(players[i].GainedSkills));
        }

        return result;
    }

    private static PlayerPropertySnapshot[] CapturePlayerProperties(PlayerInfoStructure[] players)
    {
        if (players == null || players.Length == 0)
            return Array.Empty<PlayerPropertySnapshot>();

        var result = new PlayerPropertySnapshot[players.Length];
        for (int i = 0; i < players.Length; i++)
        {
            var player = players[i];
            result[i] = new PlayerPropertySnapshot
            {
                CharacterName = GetPlayerName(player, i),
                Power = player.Power,
                Survivability = player.Survivability,
                Life = Math.Clamp(player.Life, 0, Math.Max(player.LifeMax, 0)),
                MaxLife = player.LifeMax,
            };
        }

        return result;
    }

    private static Dictionary<SkillID, int> CountSkillIds(IEnumerable<SkillID> skillIds)
    {
        var result = new Dictionary<SkillID, int>();
        if (skillIds == null)
            return result;

        foreach (SkillID skillId in skillIds)
        {
            result.TryGetValue(skillId, out int count);
            result[skillId] = count + 1;
        }

        return result;
    }

    private static List<string> BuildSkillChanges(
        List<Dictionary<SkillID, int>> before,
        PlayerInfoStructure[] currentPlayers
    )
    {
        var result = new List<string>();
        if (currentPlayers == null || currentPlayers.Length == 0)
            return result;

        for (int i = 0; i < currentPlayers.Length; i++)
        {
            var current = currentPlayers[i];
            var previous = i < before.Count ? before[i] : new Dictionary<SkillID, int>();
            var currentCounts = CountSkillIds(current.GainedSkills);
            foreach (
                var pair in currentCounts.OrderBy(pair => pair.Key.ToString(), StringComparer.Ordinal)
            )
            {
                previous.TryGetValue(pair.Key, out int previousCount);
                int gainedCount = pair.Value - previousCount;
                if (gainedCount <= 0)
                    continue;

                SkillID skillId = pair.Key;
                for (int copyIndex = 1; copyIndex < gainedCount; copyIndex++)
                    result.Add($"{GetPlayerName(current, i)} 路 {GetSkillDisplayName(skillId)}");
                result.Add($"{GetPlayerName(current, i)} · {GetSkillDisplayName(skillId)}");
            }
        }

        return result;
    }

    private static List<string> BuildPositiveItemChanges(List<ItemID> before, List<ItemID> after)
    {
        return BuildCountedChanges(
            CountItems(after),
            CountItems(before),
            itemId => ConsumeItem.GetItemName(itemId)
        );
    }

    private static List<string> BuildNegativeItemChanges(List<ItemID> before, List<ItemID> after)
    {
        return BuildCountedChanges(
            CountItems(before),
            CountItems(after),
            itemId => ConsumeItem.GetItemName(itemId)
        );
    }

    private static Dictionary<ItemID, int> CountItems(List<ItemID> items)
    {
        var result = new Dictionary<ItemID, int>();
        if (items == null)
            return result;

        for (int i = 0; i < items.Count; i++)
        {
            ItemID itemId = items[i];
            result.TryGetValue(itemId, out int count);
            result[itemId] = count + 1;
        }

        return result;
    }
    private static Dictionary<string, int> CountStrings(List<string> values)
    {
        var result = new Dictionary<string, int>(StringComparer.Ordinal);
        if (values == null)
            return result;

        for (int i = 0; i < values.Count; i++)
        {
            string value = values[i];
            if (string.IsNullOrWhiteSpace(value))
                continue;

            result.TryGetValue(value, out int count);
            result[value] = count + 1;
        }

        return result;
    }

    private static List<string> BuildRelicChanges(
        Dictionary<RelicID, int> beforeRelics,
        Dictionary<RelicID, int> afterRelics
    )
    {
        var result = new List<string>();
        beforeRelics ??= new Dictionary<RelicID, int>();
        afterRelics ??= new Dictionary<RelicID, int>();

        HashSet<RelicID> allIds = new(beforeRelics.Keys);
        allIds.UnionWith(afterRelics.Keys);

        foreach (var relicId in allIds.OrderBy(id => id.ToString(), StringComparer.Ordinal))
        {
            int acquireAmount = Relic.GetAcquireAmount(relicId);
            string relicName = Relic.Create(relicId).RelicName;

            bool hadBefore = beforeRelics.TryGetValue(relicId, out int beforeValue);
            bool hasAfter = afterRelics.TryGetValue(relicId, out int afterValue);

            if (acquireAmount < 0)
            {
                if (hadBefore == hasAfter)
                    continue;

                result.Add(hasAfter ? $"{relicName} +1" : $"{relicName} -1");
                continue;
            }

            int diff = (hasAfter ? afterValue : 0) - (hadBefore ? beforeValue : 0);
            if (diff == 0)
                continue;

            result.Add($"{relicName} {FormatSigned(diff)}");
        }

        return result;
    }

    private static int CountRelicsGained(
        Dictionary<RelicID, int> beforeRelics,
        Dictionary<RelicID, int> afterRelics
    )
    {
        beforeRelics ??= new Dictionary<RelicID, int>();
        afterRelics ??= new Dictionary<RelicID, int>();
        return CountPositiveCountDifference(afterRelics, beforeRelics);
    }

    private static List<LevelNodePropertyChangeRecord> BuildPropertyChanges(
        PlayerPropertySnapshot[] before,
        PlayerInfoStructure[] currentPlayers
    )
    {
        var result = new List<LevelNodePropertyChangeRecord>();
        if (
            before == null
            || before.Length == 0
            || currentPlayers == null
            || currentPlayers.Length == 0
        )
            return result;

        int count = Math.Min(before.Length, currentPlayers.Length);
        for (int i = 0; i < count; i++)
        {
            var previous = before[i];
            var current = currentPlayers[i];
            var change = new LevelNodePropertyChangeRecord
            {
                CharacterName = GetPlayerName(current, i),
                PowerChange = current.Power - previous.Power,
                SurvivabilityChange = current.Survivability - previous.Survivability,
                MaxLifeChange = current.LifeMax - previous.MaxLife,
            };

            if (
                change.PowerChange == 0
                && change.SurvivabilityChange == 0
                && change.MaxLifeChange == 0
            )
            {
                continue;
            }

            result.Add(change);
        }

        return result;
    }

    private static List<LevelNodeLifeChangeRecord> BuildPlayerLifeChanges(
        PlayerPropertySnapshot[] before,
        PlayerInfoStructure[] currentPlayers
    )
    {
        var result = new List<LevelNodeLifeChangeRecord>();
        if (before == null || before.Length == 0 || currentPlayers == null || currentPlayers.Length == 0)
            return result;

        int count = Math.Min(before.Length, currentPlayers.Length);
        for (int i = 0; i < count; i++)
        {
            var previous = before[i];
            var current = currentPlayers[i];
            int currentLife = Math.Clamp(current.Life, 0, Math.Max(current.LifeMax, 0));
            int amount = currentLife - previous.Life;
            if (amount == 0)
                continue;

            result.Add(
                new LevelNodeLifeChangeRecord
                {
                    CharacterName = GetPlayerName(current, i),
                    Amount = amount,
                }
            );
        }

        return result;
    }

    private static List<string> BuildCountedChanges<T>(
        Dictionary<T, int> larger,
        Dictionary<T, int> smaller,
        Func<T, string> labelSelector
    )
    {
        var result = new List<string>();
        foreach (var pair in larger.OrderBy(pair => pair.Key?.ToString(), StringComparer.Ordinal))
        {
            smaller.TryGetValue(pair.Key, out int baseline);
            int diff = pair.Value - baseline;
            if (diff <= 0)
                continue;

            string label = labelSelector(pair.Key);
            result.Add(diff > 1 ? $"{label} x{diff}" : label);
        }

        return result;
    }

    private static int CountPositiveCountDifference<T>(
        Dictionary<T, int> larger,
        Dictionary<T, int> smaller
    )
    {
        int result = 0;
        larger ??= new Dictionary<T, int>();
        smaller ??= new Dictionary<T, int>();

        foreach (var pair in larger)
        {
            smaller.TryGetValue(pair.Key, out int baseline);
            int diff = pair.Value - baseline;
            if (diff > 0)
                result += diff;
        }

        return result;
    }

    private static string GetPlayerName(PlayerInfoStructure info, int index)
    {
        return string.IsNullOrWhiteSpace(info.CharacterName) ? $"角色{index + 1}" : info.CharacterName;
    }

    private static string GetSkillDisplayName(SkillID skillId)
    {
        var skill = Skill.GetSkill(skillId);
        return skill == null || string.IsNullOrWhiteSpace(skill.SkillName)
            ? skillId.ToString()
            : skill.SkillName;
    }
}
