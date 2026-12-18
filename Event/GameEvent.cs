using System;
using System.Collections.Generic;
using System.Linq;

public partial class GameEvent
{
    public string EventName { get; private set; }
    public string Text { get; private set; }
    public EventOption[] Options { get; private set; }
    public bool IsRestSite { get; private set; }
    public bool IsTreasureChest { get; private set; }
    public bool IsStarterBonus { get; private set; }
    public int BossRewardRegion { get; private set; }
    public bool IsBossRelicChoice => BossRewardRegion > 0;

    private const int BossRelicOfferCount = 3;
    private const int BossRelicOfferSeedSalt = unchecked((int)0xB05571C);

    public static readonly GameEvent[] Catalog =
    [
        Event(
            "能量场",
            "蓝白色的电弧在队员之间跳跃。每次脉冲都比上一次更强。\n"
                + "终端能把下一道脉冲引向指定的人，但稳压器会分走一部分能量。",
            Calibration("让电弧自行落下", Stats((PropertyType.Power, 3)), random: true),
            Calibration("锁定脉冲落点", Stats((PropertyType.Power, 2)), cost: 25)
        ),
        Event(
            "镜像编译器",
            "镜面里，另一个你正演示一套熟悉的战术。\n"
                + "你可以把它带回来。也可以让镜中的人观摩整支队伍，每名队员每种可选卡牌付 6 电力币，保底 30，最多 120。",
            Option("带走镜中的招式", actionType: EventOptionActionType.CopyCard),
            Option("授权全队演示", coinRule: EventCoinRule.DistinctCards)
        ),
        Event(
            "遗失补给舱",
            "舱门的裂缝里透出金光。破门会让整条走廊瞬间失压。\n"
                + "外壁还挂着一只完好的救生包。取走它，舱门就会永久封死。",
            Option("破门取出遗物", actionType: EventOptionActionType.GainRelic),
            Option("解下舱外救生包", partyHealPercent: 12, electricityChange: 40)
        ),
        Event(
            "轨道黑匣",
            "救援站肯为最后一段航迹付一笔定金。录音里却有人在反复念一串坐标。\n"
                + "只剩一次读取机会。若坐标确实指向失踪船队，悬赏远高于定金。",
            Option("交付已核实的航迹", electricityChange: 85),
            Option("追查录音里的坐标", coinRule: EventCoinRule.BlackBox)
        ),
        Event(
            "记忆铸炉",
            "熔池里漂着半枚战术印章。炉工伸出两根手指。\n"
                + "“拿旧招式来换新招式。或者，付钱让我把这枚双印直接刻在你身上。”",
            Option("投下一枚旧印", actionType: EventOptionActionType.TransformCard),
            Calibration("刻下双印", Stats((PropertyType.Power, 2), (PropertyType.Survivability, 2)), cost: 65),
            Calibration("拾起冷却的护甲片", Stats((PropertyType.Survivability, 1)))
        ),
        Event(
            "清除协议站",
            "“冗余会拖慢生还速度。”维护站已经替你圈出了重复指令。\n"
                + "回收商却愿意买下这份报告：同一队员每多一张同名可选牌，底价 30 再加 10 电力币，最多 130。",
            Option("永久清除一条指令", actionType: EventOptionActionType.RemoveCard),
            Option("只出售报告，保留卡牌", coinRule: EventCoinRule.DuplicateCards)
        ),
        Event(
            "静默圣所",
            "舱内没有声音。坐上祭台的人能听见自己的心跳，接着是同伴的。\n"
                + "顺着其中一道节拍走下去，或让所有人的心跳慢慢合拍。",
            Option("倾听独奏", actionType: EventOptionActionType.GainTalentPoint, talentPointAmount: 1),
            Option("同步全队心跳", actionType: EventOptionActionType.PartyVitality)
        ),
        Event(
            "废弃军械舱",
            "整排训练舱只剩一台还亮着。屏幕上定格着一支小队最后的合练记录。\n"
                + "单人课程还能直接播放。想让全队一起上场，就得买回断供的电力。",
            Calibration("独自复盘防守动作", Stats((PropertyType.Survivability, 2))),
            Option("重启全队协同训练", actionType: EventOptionActionType.PartyPower, electricityChange: -55)
        ),
        Event(
            "低温休眠仓",
            "玻璃上的霜正在融化。最后一罐冷媒足够让一个人好好睡一觉。\n"
                + "你也可以让全队小憩片刻，或趁冷媒还没挥发，用它改造一件维生服。",
            Option("集中冷媒，深度休眠", actionType: EventOptionActionType.RestSingleHeal),
            Option("打开全部舱位", partyHealPercent: 26),
            Calibration("改造一件维生服", Stats((PropertyType.MaxLife, 8)))
        ),
    ];

    public static GameEvent ForVisit(int visitIndex) {
        // Rebuild the same deck from the saved visit index without storing mutable draw state.
        int round = visitIndex / Catalog.Length;
        int slot = visitIndex % Catalog.Length;
        var deck = (GameEvent[])Catalog.Clone();
        var rng = GameInfo.CreateRunRng(RunRngStream.Event, round, GameInfo.EventContentSalt);
        rng.Shuffle(deck);
        if (round > 0 && deck.Length > 2) {
            var previous = (GameEvent[])Catalog.Clone();
            GameInfo.CreateRunRng(RunRngStream.Event, round - 1, GameInfo.EventContentSalt).Shuffle(previous);
            // Only swap the first two, so the previous round's last card is always reproducible.
            if (deck[0] == previous[^1]) (deck[0], deck[1]) = (deck[1], deck[0]);
        }
        return deck[slot];
    }

    private static EventOption Calibration(string text, Dictionary<PropertyType, int> stats, int cost = 0, bool random = false) =>
        Option(text, propertyChange: stats, randomChange: random,
            propertyChangeElectricityCostMin: cost, propertyChangeElectricityCostMax: cost);

    public static GameEvent BuildStarterBonus()
    {
        return new GameEvent
        {
            EventName = I18n.Tr("ui.starter_bonus.title", "选择开局增益"),
            Text = I18n.Tr(
                "ui.starter_bonus.story",
                "启程之前，终端列出了三项可携带的初始增益。\n规则很简单：本次冒险只能保留其中一项。"
            ),
            IsStarterBonus = true,
            Options = GameInfo.RollStarterBonusOptions().Select(CreateStarterBonusOption).ToArray(),
        };
    }

    public static GameEvent BuildBossRelicChoice() =>
        BuildBossRelicChoice(GameInfo.CurrentLevel, GameInfo.Seed, GameInfo.HasRelic);

    internal static GameEvent BuildBossRelicChoice(int targetLevel, int seed, Func<RelicID, bool> hasRelic) {
        var rng = new Random(seed ^ (targetLevel * 7919) ^ BossRelicOfferSeedSalt);
        var offers = Relic.GetBossRelicOfferPool(targetLevel)
            .Where(id => !hasRelic(id))
            .OrderBy(_ => rng.Next())
            .Take(BossRelicOfferCount)
            .ToArray();
        if (offers.Length == 0)
            return null;

        return new GameEvent
        {
            EventName = I18n.Tr("ui.boss_relic.title", "选择一件Boss遗物"),
            Text = targetLevel == 2
                ? I18n.Tr("ui.boss_relic.story_2", "通往失时星海的航道已开启。选择一件遗物带入第三区域。")
                : I18n.Tr(
                    "ui.boss_relic.story",
                    "第一区域的威胁已被清除，更深层的航道正在解锁。\n终端列出了三件可携带的高阶遗物，你只能保留其中一件。"
                ),
            BossRewardRegion = targetLevel,
            Options = offers.Select(CreateBossRelicOption).ToArray(),
        };
    }

    private static EventOption CreateBossRelicOption(RelicID relicId)
    {
        return new EventOption
        {
            Text = Relic.Create(relicId).RelicName,
            ActionType = EventOptionActionType.GainRelic,
            RelicReward = relicId,
            Exit = true,
        };
    }

    private static EventOption CreateStarterBonusOption(StarterBonusOption option)
    {
        string title = option switch
        {
            StarterBonusOption.Blessing => Relic.Create(RelicID.Blessing).RelicName,
            StarterBonusOption.ExtraBattleSkillRewards => I18n.Tr(
                "starter_bonus.extra_rewards.title",
                "额外战利"
            ),
            StarterBonusOption.RandomRareSkill => I18n.Tr(
                "starter_bonus.rare_skill.title",
                "稀有卡牌"
            ),
            StarterBonusOption.RandomRelic => I18n.Tr(
                "starter_bonus.random_relic.title",
                "随机遗物"
            ),
            StarterBonusOption.RandomTalentPoints => I18n.Tr(
                "starter_bonus.random_talent.title",
                "天赋点"
            ),
            StarterBonusOption.TransformTwoCards => I18n.Tr(
                "starter_bonus.transform_two_cards.title",
                "变化卡牌"
            ),
            _ => string.Empty,
        };

        int electricityCost = GameInfo.GetStarterBonusElectricityCost(option);
        return new EventOption
        {
            Text = title,
            ActionType = EventOptionActionType.StarterBonus,
            StarterBonusOption = option,
            PropertyChangeElectricityCostMin = electricityCost,
            PropertyChangeElectricityCostMax = electricityCost,
            Exit = true,
        };
    }

    public static GameEvent BuildRestSite(LevelNode node)
    {
        int singleHealPercent = (int)Math.Round(LevelProgress.RestSingleHealPercent * 100f);
        var options = new List<EventOption>(3)
        {
            new EventOption
            {
                Text = I18n.Tr("ui.rest.heal", "休息"),
                ActionType = EventOptionActionType.RestHeal,
                Exit = true,
            },
            new EventOption
            {
                Text = I18n.Format(
                    "ui.rest.single_heal",
                    "定向治疗（{percent}%）",
                    ("percent", singleHealPercent)
                ),
                ActionType = EventOptionActionType.RestSingleHeal,
                Exit = true,
            },
            Option(I18n.Tr("ui.rest.max_life", "体能训练"), actionType: EventOptionActionType.RestMaxLife),
        };

        return new GameEvent
        {
            EventName = I18n.Tr("ui.rest.title", "休息"),
            Text = I18n.Tr("ui.rest.subtitle", "选择一项奖励，然后继续冒险。"),
            Options = options.ToArray(),
            IsRestSite = true,
        };
    }

    public static GameEvent BuildTreasureChest(LevelNode node)
    {
        return new GameEvent
        {
            EventName = I18n.Tr("ui.treasure.title", "宝箱"),
            Text = I18n.Tr(
                "ui.treasure.story",
                "航道中央静静躺着一只补给箱，封条仍完好。\n"
                    + "终端识别到内部封存着一件未登记的遗物。"
            ),
            Options =
            [
                new EventOption
                {
                    Text = I18n.Tr("ui.treasure.open", "打开宝箱"),
                    ActionType = EventOptionActionType.GainRelic,
                    Exit = true,
                },
            ],
            IsTreasureChest = true,
        };
    }

    private static GameEvent Event(string name, string text, params EventOption[] options)
    {
        return new GameEvent
        {
            EventName = name,
            Text = text,
            Options = options ?? Array.Empty<EventOption>(),
        };
    }

    private static EventOption Option(
        string text,
        Dictionary<PropertyType, int> propertyChange = null,
        bool randomChange = false,
        bool exit = true,
        int partyHealPercent = 0,
        int partyHealPercentMin = 0,
        int partyHealPercentMax = 0,
        int electricityChange = 0,
        int electricityChangeMin = 0,
        int electricityChangeMax = 0,
        int propertyChangeElectricityCostMin = EventOption.AutoPropertyChangeElectricityCost,
        int propertyChangeElectricityCostMax = EventOption.AutoPropertyChangeElectricityCost,
        EventOptionActionType actionType = EventOptionActionType.None,
        RelicID? relicReward = null,
        EventCoinRule coinRule = EventCoinRule.None,
        int talentPointAmount = 0
    )
    {
        return new EventOption
        {
            Text = text,
            PropertyChange = propertyChange,
            RandomChange = randomChange,
            Exit = exit,
            PartyHealPercent = partyHealPercent,
            PartyHealPercentMin = partyHealPercentMin,
            PartyHealPercentMax = partyHealPercentMax,
            ElectricityChange = electricityChange,
            ElectricityChangeMin = electricityChangeMin,
            ElectricityChangeMax = electricityChangeMax,
            PropertyChangeElectricityCostMin = propertyChangeElectricityCostMin,
            PropertyChangeElectricityCostMax = propertyChangeElectricityCostMax,
            ActionType = actionType,
            RelicReward = relicReward,
            CoinRule = coinRule,
            TalentPointAmount = talentPointAmount,
        };
    }

    private static Dictionary<PropertyType, int> Stats(
        params (PropertyType type, int value)[] pairs
    )
    {
        if (pairs == null || pairs.Length == 0)
            return null;

        var result = new Dictionary<PropertyType, int>(pairs.Length);
        for (int i = 0; i < pairs.Length; i++)
            result[pairs[i].type] = pairs[i].value;
        return result;
    }
}

public enum EventOptionActionType
{
    None,
    CopyCard,
    TransformCard,
    RemoveCard,
    GainRelic,
    GainTalentPoint,
    RestHeal,
    RestSingleHeal,
    StarterBonus = 9, // Keep the existing value after removing the rest talent option.
    PartyVitality,
    PartyPower,
    RestMaxLife,
}

public enum EventCoinRule { None, DistinctCards, DuplicateCards, BlackBox }

public class EventOption
{
    public EventCoinRule CoinRule;
    public const int PartyVitalityGain = 3;
    public const int BeaconReward = 20;
    private const int FleetReward = 170;
    public static string BlackBoxOdds => $"各 50% 概率获得 {BeaconReward} 或 {FleetReward} 电力币";
    public const int AutoPropertyChangeElectricityCost = -1;
    private const int DefaultPropertyChangeElectricityCostMin = 10;
    private const int DefaultPropertyChangeElectricityCostMax = 30;

    public Dictionary<PropertyType, int> PropertyChange;
    public bool RandomChange = false;
    public bool Exit;
    public int PartyHealPercent;
    public int PartyHealPercentMin;
    public int PartyHealPercentMax;
    public int ElectricityChange;
    public int ElectricityChangeMin;
    public int ElectricityChangeMax;
    public int PropertyChangeElectricityCostMin = AutoPropertyChangeElectricityCost;
    public int PropertyChangeElectricityCostMax = AutoPropertyChangeElectricityCost;
    public EventOptionActionType ActionType;
    public RelicID? RelicReward;
    public int TalentPointAmount;
    public StarterBonusOption StarterBonusOption;
    public string Text;

    public bool RequiresCardSelection =>
        ActionType
            is EventOptionActionType.CopyCard
                or EventOptionActionType.TransformCard
                or EventOptionActionType.RemoveCard;

    public bool HasPartyHealPercent =>
        PartyHealPercent != 0 || PartyHealPercentMin != 0 || PartyHealPercentMax != 0;

    public bool HasPartyHealPercentRange => PartyHealPercentMin != 0 || PartyHealPercentMax != 0;

    public int RollPartyHealPercent(Random rng)
    {
        if (!HasPartyHealPercentRange)
            return PartyHealPercent;

        int min = Math.Min(PartyHealPercentMin, PartyHealPercentMax);
        int max = Math.Max(PartyHealPercentMin, PartyHealPercentMax);
        if (min == max)
            return min;

        rng ??= new Random();
        return rng.Next(min, max + 1);
    }

    public bool HasPropertyChangeElectricityCost =>
        HasExplicitPropertyChangeElectricityCost
        || (PropertyChange != null && PropertyChange.Count > 0);

    public int RollPropertyChangeElectricityCost(Random rng)
    {
        if (!HasPropertyChangeElectricityCost)
            return 0;

        if (!HasExplicitPropertyChangeElectricityCost)
            return RollDefaultPropertyChangeElectricityCost(rng);

        int min = Math.Min(PropertyChangeElectricityCostMin, PropertyChangeElectricityCostMax);
        int max = Math.Max(PropertyChangeElectricityCostMin, PropertyChangeElectricityCostMax);
        if (min == max)
            return min;

        rng ??= new Random();
        return rng.Next(min, max + 1);
    }

    private bool HasExplicitPropertyChangeElectricityCost =>
        PropertyChangeElectricityCostMin != AutoPropertyChangeElectricityCost
        || PropertyChangeElectricityCostMax != AutoPropertyChangeElectricityCost;

    private static int RollDefaultPropertyChangeElectricityCost(Random rng)
    {
        rng ??= new Random();
        return rng.Next(
            DefaultPropertyChangeElectricityCostMin,
            DefaultPropertyChangeElectricityCostMax + 1
        );
    }

    public bool HasElectricityChange =>
        CoinRule != EventCoinRule.None || ElectricityChange != 0 || ElectricityChangeMin != 0 || ElectricityChangeMax != 0;

    public bool HasElectricityRange => ElectricityChangeMin != 0 || ElectricityChangeMax != 0;

    public int RollElectricityChange(Random rng)
    {
        switch (CoinRule) {
            case EventCoinRule.DistinctCards:
                return Math.Clamp(GameInfo.BuildSelectableDeckCardEntries().Count * 6, 30, 120);
            case EventCoinRule.DuplicateCards:
                int extras = GameInfo.BuildSelectableDeckCardEntries().Sum(entry => entry.Count - 1);
                return Math.Min(130, 30 + extras * 10);
            case EventCoinRule.BlackBox:
                return (rng ?? Random.Shared).Next(2) == 0 ? BeaconReward : FleetReward;
        }
        if (!HasElectricityRange)
            return ElectricityChange;

        int min = Math.Min(ElectricityChangeMin, ElectricityChangeMax);
        int max = Math.Max(ElectricityChangeMin, ElectricityChangeMax);
        if (min == max)
            return min;

        rng ??= new Random();
        return rng.Next(min, max + 1);
    }
}
