using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using Godot;

// SSOT Step Catalog（与下方 protected Step 工厂保持同步）
// - 数值参数：多数 int 参数支持常量、V("Key", fallback)；需要自定义计算时使用 Func<Skill, int> 重载。
// - 目标规则：HostileTargetReference 用于敌方目标；TargetReference 用于友方、相对位、手动选择及已储存目标。
// - AttackStep: 对敌方造成攻击伤害（baseDamage/multiplier/times/target/targetCondition/storeAs）。
// - DoubleStrikeStep: 使用 Attack2 执行固定二段攻击（baseDamage/multiplier/target/storeAs）。
// - ApplyBuffHostile: 对敌方目标施加 Buff（buffName/stacks/target；支持动态层数与隐藏描述）。
// - LowerTargetPropertyStep: 降低敌方目标属性（type/value/target/permanent）。
// - SummonStep: 按位置规则召唤 PackedScene（后一格/前一格/随机/有敌人的横排随机）。
// - ApplyBuffSummonsStep: 对自身召唤物施加 Buff（count：正数前N个、负数后N个、0全部）。
// - ModifySummonPropertyStep: 调整自身召唤物属性（type/value/count；value 正增负减）。
// - BlockSummonsStep: 给予自身召唤物格挡（baseBlock/count/multiplier/clampMax）。
// - HealSummonsStep: 治疗自身召唤物（baseHeal/count/clampMax）。
// - ApplyBuffFriendly: 对友方目标施加 Buff（target/includeSummonsWhenAll/hideDescription）。
// - HealStep: 治疗友方目标（preferNonFull/rebirth/storeAs/includeSummonsWhenAll/repeatCount）。
// - HurtFriendly: 对友方目标造成伤害（damage/target/includeSummonsWhenAll/ignoreBlock）。
// - ModifyPropertyStep: 调整友方目标属性（type/value/target/includeSummonsWhenAll；value 正增负减）。
// - BlockStep: 给予友方目标格挡（baseBlock/target/multiplier/includeSummonsWhenAll）。
// - EnergyStep: 改变技能持有者能量（delta 正数增加、负数减少）。
// - DoubleEnergyStep: 使技能持有者当前能量翻倍。
// - DrawCardsStep: 抽取指定数量的牌。
// - DiscardCardsStep: 选择指定数量的手牌丢弃。
// - ShuffleDiscardPileIntoDrawPileStep: 将弃牌堆放回抽牌堆并立即洗牌。
// - ExhaustCardsStep: 从手牌/抽牌堆/弃牌堆消耗指定数量卡牌（random 控制随机或手选）。
// - SelectDrawPileCardsToHandStep: 从抽牌堆选择指定数量卡牌加入手牌。
// - SelectDiscardPileCardsToHandStep: 从弃牌堆选择指定数量卡牌加入手牌。
// - SelectCardsAddKeywordStep: 从指定牌区选择卡牌并添加保留/消耗/虚无关键词。
// - TransformCardsStep: 从指定牌区手选或随机选牌，变化为同角色随机牌或 replacementSkillId 指定牌。
// - AddCardsStep: 向指定牌区加入卡牌（SkillID.None/random 生成随机所属角色卡牌；cardOwner 指定归属）。
// - AddCardsToHandStep: AddCardsStep 的手牌快捷版本。
// - PlayDrawPileCardStep: 从共享抽牌堆依次免费打出 count 张指定类型卡牌（默认 1 张）。
// - TriggerInstalledCardsStep: 从右到左额外触发目标的安装牌，可在触发后卸下、回手或消耗。
// - SwapPositionFriendlyStep: 交换两个相对位友方角色的位置，并同步出手顺序。
// - WhileStep: 循环执行 loopSteps；传 times/setTimes 时按外部次数状态循环，否则按本技能已支付能量循环。
// - ConditionStep: 条件成立时执行 onPassSteps。
// - BranchStep: 按条件执行 onPassSteps 或 onFailSteps。
// - TextStep: 仅生成描述文本，不执行效果。
// - CustomStep: 自定义异步执行与描述生成逻辑。
public enum SummonPositionMode
{
    Next,
    Previous,
    Random,
    RandomHasEnemy,
}

public enum BattleCardPileTarget
{
    HandCards,
    DrawPileCards,
    DiscardPileCards,
}

public partial class Skill
{
    private const string BuiltinAttackTargetKey = "__attack_target";
    private const string BuiltinHealTargetKey = "__heal_target";
    private readonly Dictionary<string, Character[]> _lockedHostileTargetSelections = new();
    private readonly Dictionary<string, int[]> _lockedHostileTargetPositions = new();
    private bool _capturingLockedHostileTargets;
    private bool _useLockedHostileTargetsForExecution;
    private int _previewQueryDepth;
    private bool IsReadingUncommittedPreview => _previewQueryDepth > 0 && !_capturingLockedHostileTargets;

    public readonly struct PreviewDamageEntry
    {
        public PreviewDamageEntry(
            Character target,
            int damage,
            int hitCount,
            int powerMultiplier = 1
        )
        {
            Target = target;
            Damage = damage;
            HitCount = hitCount;
            PowerMultiplier = powerMultiplier;
        }

        public Character Target { get; }
        public int Damage { get; }
        public int HitCount { get; }
        public int PowerMultiplier { get; }
    }

    public enum PreviewEffectKind
    {
        Damage,
        Heal,
        Block,
        Property,
        Buff,
        Message,
        InsertCards, // Ordered intention preview only (not a character buff).
        Disrupt,
    }

    public readonly struct PreviewEffectEntry
    {
        private PreviewEffectEntry(
            Character target,
            PreviewEffectKind kind,
            int value,
            int hitCount,
            int powerMultiplier,
            Character source,
            PropertyType? propertyType,
            Buff.BuffName? buffName,
            string targetSummary,
            string text,
            bool isDirectDamage = false
        )
        {
            Target = target;
            IsDirectDamage = isDirectDamage;
            Kind = kind;
            Value = value;
            HitCount = Math.Max(1, hitCount);
            PowerMultiplier = Math.Max(1, powerMultiplier);
            Source = source;
            PropertyType = propertyType;
            BuffName = buffName;
            TargetSummary = targetSummary;
            Text = text;
        }

        public Character Target { get; }
        public PreviewEffectKind Kind { get; }
        public int Value { get; }
        public int HitCount { get; }
        public int PowerMultiplier { get; }
        public Character Source { get; }
        public PropertyType? PropertyType { get; }
        public Buff.BuffName? BuffName { get; }
        public string TargetSummary { get; }
        public string Text { get; }
        public bool IsDirectDamage { get; }

        public static PreviewEffectEntry Damage(
            Character target,
            int damage,
            int hitCount,
            int powerMultiplier,
            Character source,
            string targetSummary = null,
            bool isDirectDamage = false
        ) =>
            new(
                target,
                PreviewEffectKind.Damage,
                damage,
                hitCount,
                powerMultiplier,
                source,
                null,
                null,
                targetSummary,
                null,
                isDirectDamage
            );

        public static PreviewEffectEntry Block(Character target, int block, Character source) =>
            new(target, PreviewEffectKind.Block, block, 1, 1, source, null, null, null, null);

        public static PreviewEffectEntry Heal(Character target, int heal, Character source) =>
            new(target, PreviewEffectKind.Heal, heal, 1, 1, source, null, null, null, null);

        public static PreviewEffectEntry Property(
            Character target,
            PropertyType propertyType,
            int value,
            Character source
        ) =>
            new(
                target,
                PreviewEffectKind.Property,
                value,
                1,
                1,
                source,
                propertyType,
                null,
                null,
                null
            );

        public static PreviewEffectEntry Buff(
            Character target,
            Buff.BuffName buffName,
            int stacks,
            Character source
        ) =>
            new(target, PreviewEffectKind.Buff, stacks, 1, 1, source, null, buffName, null, null);

        internal static PreviewEffectEntry IntentMarker(PreviewEffectKind kind, Character target, Character source) =>
            new(target, kind, 1, 1, 1, source, null, null, null, null);

        public static PreviewEffectEntry Message(Character target, string text, Character source) =>
            new(target, PreviewEffectKind.Message, 1, 1, 1, source, null, null, null, text);
    }

    protected sealed class PreviewDamageContext
    {
        public bool ForIntention { get; init; }
        public int AdditionalPower { get; init; }
        private readonly Character _attacker;
        private readonly bool _includeTargetVulnerable;
        private readonly AttackBuff.PreviewState _attackBuffState = new();
        private readonly ActionPreviewContext _simulation;

        internal PreviewDamageContext(Character attacker, bool includeTargetVulnerable = true,
            ActionPreviewContext simulation = null)
        {
            _attacker = attacker;
            _includeTargetVulnerable = includeTargetVulnerable;
            _simulation = simulation;
        }

        public int TakeVigor() => AttackBuff.TakeVigor(_attacker, _attackBuffState);

        public int PredictDamage(Character target, int baseDamage, bool applyAttackBuff = true)
        {
            int damage = baseDamage;
            if (applyAttackBuff)
            {
                if (_simulation != null)
                    return _simulation.OutgoingDamage(_attacker, baseDamage);
                damage = Math.Max(
                    AttackBuff.ApplyOutgoingDamageModifiers(
                        _attacker,
                        baseDamage,
                        target,
                        consumeStacks: false,
                        previewState: _attackBuffState
                    ),
                    0
                );
            }

            if (_includeTargetVulnerable && target != null)
            {
                int stacks = target.HurtBuffs?.FirstOrDefault(buff =>
                    buff != null && buff.ThisBuffName == Buff.BuffName.Vulnerable && buff.Stack > 0
                )?.Stack ?? 0;
                damage = Math.Max((int)Buff.ApplyVulnerableDamage(damage, target, _attacker, stacks), 0);
            }

            return damage;
        }
    }

    private SkillPlan _cachedPlan;
    private int _cachedPlanTuningRevision = -1;
    private bool _stopRemainingPlanExecution;
    private readonly Dictionary<string, Character> _storedTargets = new();
    private readonly Dictionary<string, Character[]> _storedTargetArrays = new();
    private readonly Dictionary<string, Character[]> _previewableRandomHostileTargets = new();
    private Character _manualFriendlyTarget;

    public enum AbsoluteFriendlySelector
    {
        FrontMost,
        BackMost,
        LowestLife,
        All,
    }

    protected enum TargetReference
    {
        DefaultRule,
        Self,
        Previous,
        Next,
        FrontMost,
        BackMost,
        LowestLife,
        All,
        Others,
        HealKey,
        ManualFriendly,
        ManualOthers,
    }

    private enum TargetSelectionKind
    {
        DefaultRule,
        Relative,
        Absolute,
        Stored,
        StoredArray,
        ManualFriendly,
    }

    private readonly struct TargetSelection
    {
        public TargetSelectionKind Kind { get; }
        public AbsoluteFriendlySelector AbsoluteSelector { get; }
        public int RelativeIndex { get; }
        public string StoredKey { get; }
        public bool ExcludeSelf { get; }
        public bool UsesStoredTarget =>
            Kind == TargetSelectionKind.Stored || Kind == TargetSelectionKind.StoredArray;

        private TargetSelection(
            TargetSelectionKind kind,
            AbsoluteFriendlySelector absoluteSelector,
            int relativeIndex,
            string storedKey,
            bool excludeSelf = false
        )
        {
            Kind = kind;
            AbsoluteSelector = absoluteSelector;
            RelativeIndex = relativeIndex;
            StoredKey = storedKey;
            ExcludeSelf = excludeSelf;
        }

        public static TargetSelection FromRelative(int relativeIndex) =>
            new TargetSelection(TargetSelectionKind.Relative, default, relativeIndex, null);

        public static TargetSelection FromAbsolute(
            AbsoluteFriendlySelector selector,
            bool excludeSelf = false
        ) =>
            new TargetSelection(TargetSelectionKind.Absolute, selector, 0, null, excludeSelf);

        public static TargetSelection FromStored(string storedKey) =>
            new TargetSelection(TargetSelectionKind.Stored, default, 0, storedKey);

        public static TargetSelection FromStoredArray(string storedKey) =>
            new TargetSelection(TargetSelectionKind.StoredArray, default, 0, storedKey);

        public static TargetSelection FromManualFriendly(bool excludeSelf = false) =>
            new TargetSelection(TargetSelectionKind.ManualFriendly, default, 0, null, excludeSelf);

        public static TargetSelection FromEnum(TargetReference target) =>
            target switch
            {
                TargetReference.Self => FromRelative(0),
                TargetReference.Previous => FromRelative(-1),
                TargetReference.Next => FromRelative(1),
                TargetReference.FrontMost => FromAbsolute(AbsoluteFriendlySelector.FrontMost),
                TargetReference.BackMost => FromAbsolute(AbsoluteFriendlySelector.BackMost),
                TargetReference.LowestLife => FromAbsolute(AbsoluteFriendlySelector.LowestLife),
                TargetReference.All => FromAbsolute(AbsoluteFriendlySelector.All),
                TargetReference.Others => FromAbsolute(
                    AbsoluteFriendlySelector.All,
                    excludeSelf: true
                ),
                TargetReference.HealKey => FromStored(BuiltinHealTargetKey),
                TargetReference.ManualFriendly => FromManualFriendly(),
                TargetReference.ManualOthers => FromManualFriendly(excludeSelf: true),
                _ => default,
            };

        public static implicit operator TargetSelection(TargetReference target) => FromEnum(target);
    }

    protected enum HostileTargetReference
    {
        One,
        All,
        Random,
        RandomPreview,
        AttackKey,
        Manual,
    }

    protected readonly struct HostileTargetSelection
    {
        public enum _Kind
        {
            DefaultRule,
            Ordered,
            Random,
            PreviewableRandom,
            Stored,
            All,
            Manual,
        }

        public _Kind Kind { get; }
        public int MaxTargets { get; }
        public bool ByBehindRow { get; }
        public bool RandomForEnemies { get; }
        public string StoredKey { get; }
        public string RandomKey { get; }

        private HostileTargetSelection(
            _Kind kind,
            int maxTargets,
            bool byBehindRow,
            string storedKey,
            string randomKey,
            bool randomForEnemies = false
        )
        {
            Kind = kind;
            MaxTargets = maxTargets;
            ByBehindRow = byBehindRow;
            RandomForEnemies = randomForEnemies;
            StoredKey = storedKey;
            RandomKey = randomKey;
        }

        public static HostileTargetSelection Ordered(
            int maxTargets = 1,
            bool byBehindRow = false
        ) =>
            new HostileTargetSelection(
                HostileTargetSelection._Kind.Ordered,
                maxTargets,
                byBehindRow,
                null,
                null
            );

        public static HostileTargetSelection Random(int maxTargets = 1, bool byBehindRow = false) =>
            new HostileTargetSelection(
                HostileTargetSelection._Kind.Random,
                maxTargets,
                byBehindRow,
                null,
                null
            );

        public static HostileTargetSelection PreviewableRandom(
            int maxTargets = 1,
            bool byBehindRow = false,
            string randomKey = null
        ) =>
            new HostileTargetSelection(
                HostileTargetSelection._Kind.PreviewableRandom,
                maxTargets,
                byBehindRow,
                null,
                string.IsNullOrWhiteSpace(randomKey) ? Guid.NewGuid().ToString("N") : randomKey
            );

        public static HostileTargetSelection Default(bool byBehindRow = false, bool randomForEnemies = true) =>
            new HostileTargetSelection(
                HostileTargetSelection._Kind.DefaultRule,
                1,
                byBehindRow,
                null,
                null,
                randomForEnemies
            );

        public static HostileTargetSelection Stored(string storedKey) =>
            new HostileTargetSelection(
                HostileTargetSelection._Kind.Stored,
                0,
                false,
                storedKey,
                null
            );

        public static HostileTargetSelection All() =>
            new HostileTargetSelection(
                HostileTargetSelection._Kind.All,
                0,
                false,
                null,
                null
            );

        public static HostileTargetSelection Manual() =>
            new HostileTargetSelection(_Kind.Manual, 1, false, null, null);

        public static implicit operator HostileTargetSelection(HostileTargetReference target)
        {
            return target switch
            {
                HostileTargetReference.One => Ordered(1),
                HostileTargetReference.All => All(),
                HostileTargetReference.Random => PreviewableRandom(1),
                HostileTargetReference.RandomPreview => PreviewableRandom(1),
                HostileTargetReference.AttackKey => Stored(BuiltinAttackTargetKey),
                HostileTargetReference.Manual => Manual(),
                _ => default,
            };
        }
    }

    protected virtual SkillPlan BuildPlan()
    {
        return null;
    }

    protected SkillPlan GetPlan()
    {
        if (_cachedPlan == null || _cachedPlanTuningRevision != SkillTuning.Revision)
        {
            _cachedPlan = BuildPlan();
            _cachedPlanTuningRevision = SkillTuning.Revision;
        }

        return _cachedPlan;
    }

    public Character[] GetPreviewHostileTargets()
    {
        return CardEffectPreviewEcs.GetSnapshot(this).HostileTargets;
    }

    public Character[] GetPreviewFriendlyTargets()
    {
        return CardEffectPreviewEcs.GetSnapshot(this).FriendlyTargets;
    }

    public PreviewDamageEntry[] GetPreviewHostileDamageEntries(bool includeTargetVulnerable = true)
    {
        return CardEffectPreviewEcs
            .GetSnapshot(this, includeTargetVulnerable)
            .HostileDamageEntries;
    }

    public PreviewEffectEntry[] GetPreviewEffectEntries(bool includeTargetVulnerable = true)
    {
        return CardEffectPreviewEcs.GetSnapshot(this, includeTargetVulnerable).EffectEntries;
    }

    internal Character[] BuildPreviewHostileTargetsRaw()
    {
        var plan = GetPlan();
        return ReadPreview(() => plan?.GetPreviewHostileTargets() ?? Array.Empty<Character>());
    }

    internal Character[] BuildPreviewFriendlyTargetsRaw()
    {
        var plan = GetPlan();
        return ReadPreview(() => plan?.GetPreviewFriendlyTargets() ?? Array.Empty<Character>());
    }

    internal PreviewDamageEntry[] BuildPreviewHostileDamageEntriesRaw(
        bool includeTargetVulnerable = true
    )
    {
        var plan = GetPlan();
        return ReadPreview(() => plan?.GetPreviewHostileDamageEntries(includeTargetVulnerable)
            ?? Array.Empty<PreviewDamageEntry>());
    }

    internal PreviewEffectEntry[] BuildPreviewEffectEntriesRaw(
        bool includeTargetVulnerable = true
    )
    {
        var plan = GetPlan();
        return ReadPreview(() => plan?.GetPreviewEffectEntries(includeTargetVulnerable)
            ?? Array.Empty<PreviewEffectEntry>());
    }

    // Unlike the per-target hover summary, the overhead queue must keep execution order.
    protected PreviewEffectEntry[] ReadIntentionEffects(PreviewDamageContext context, SkillPlan plan = null) =>
        ReadPreview(() => (plan ?? GetPlan())?.GetPreviewEffectEntries(intentionContext: context) ?? []);

    public PreviewEffectEntry[] GetOrderedIntentionEffects() =>
        ReadIntentionEffects(new PreviewDamageContext(OwnerCharater) { ForIntention = true });

    internal PreviewEffectEntry[] PreviewIntentionWithPowerGain(int gain) =>
        ReadIntentionEffects(new PreviewDamageContext(OwnerCharater, includeTargetVulnerable: false) {
            ForIntention = true, AdditionalPower = gain,
        });

    private T ReadPreview<T>(Func<T> query)
    {
        _previewQueryDepth++;
        try
        {
            return query();
        }
        finally
        {
            _previewQueryDepth--;
        }
    }

    public void LockPreviewTargetsForExecution()
    {
        var plan = GetPlan();
        if (plan == null)
        {
            ClearLockedExecutionTargets();
            return;
        }

        plan.LockPreviewTargetsForExecution();
        CardEffectPreviewEcs.InvalidateSkill(this);
    }

    public void ClearLockedExecutionTargets()
    {
        _lockedHostileTargetSelections.Clear();
        _lockedHostileTargetPositions.Clear();
        _capturingLockedHostileTargets = false;
        _useLockedHostileTargetsForExecution = false;
        CardEffectPreviewEcs.InvalidateSkill(this);
    }

    public Character[] GetPreviewHostileDebuffTargets()
    {
        var plan = GetPlan();
        return ReadPreview(() => plan?.GetPreviewHostileDebuffTargets() ?? Array.Empty<Character>());
    }

    internal void ClearPreviewableRandomHostileTargets()
    {
        _previewableRandomHostileTargets.Clear();
    }

    public bool RequiresManualFriendlyTarget()
    {
        var plan = GetPlan();
        return plan?.RequiresManualFriendlyTarget() == true;
    }

    public bool ManualFriendlyTargetExcludesSelf()
    {
        var plan = GetPlan();
        return plan?.ManualFriendlyTargetExcludesSelf() == true;
    }

    public bool ManualFriendlyTargetAllowsDying()
    {
        var plan = GetPlan();
        return plan?.ManualFriendlyTargetAllowsDying() == true;
    }

    public void SetManualFriendlyTarget(Character target)
    {
        _manualFriendlyTarget = IsValidManualFriendlyTarget(
            target,
            dyingFilter: !ManualFriendlyTargetAllowsDying(),
            excludeSelf: ManualFriendlyTargetExcludesSelf()
        )
            ? target
            : null;
    }

    public void ClearManualFriendlyTarget()
    {
        _manualFriendlyTarget = null;
    }

    public bool HasManualFriendlyTarget() =>
        IsValidManualFriendlyTarget(
            _manualFriendlyTarget,
            dyingFilter: !ManualFriendlyTargetAllowsDying(),
            excludeSelf: ManualFriendlyTargetExcludesSelf()
        );

    public Character GetManualFriendlyTarget() =>
        HasManualFriendlyTarget() ? _manualFriendlyTarget : null;

    private static TargetSelection TargetValue(TargetReference target) =>
        TargetSelection.FromEnum(target);

    private static HostileTargetSelection ResolveHostileTargetSelection(
        HostileTargetReference? target,
        bool byBehindRow = false,
        bool randomForEnemies = true
    )
    {
        if (!target.HasValue)
            return HostileTargetSelection.Default(byBehindRow, randomForEnemies);

        return target.Value switch
        {
            HostileTargetReference.One => HostileTargets(1, byBehindRow),
            HostileTargetReference.All => HostileTargetSelection.All(),
            HostileTargetReference.Random => HostilePreviewableRandomTargets(1, byBehindRow),
            HostileTargetReference.RandomPreview => HostilePreviewableRandomTargets(1, byBehindRow),
            HostileTargetReference.AttackKey => HostileTargetSelection.Stored(BuiltinAttackTargetKey),
            HostileTargetReference.Manual => HostileTargetSelection.Manual(),
            _ => HostileTargets(1, byBehindRow),
        };
    }

    protected static HostileTargetSelection HostileTargets(
        int maxTargets = 1,
        bool byBehindRow = false
    ) => HostileTargetSelection.Ordered(maxTargets, byBehindRow);

    protected static HostileTargetSelection HostileRandomTargets(
        int maxTargets = 1,
        bool byBehindRow = false
    ) => HostileTargetSelection.Random(maxTargets, byBehindRow);

    protected static HostileTargetSelection HostilePreviewableRandomTargets(
        int maxTargets = 1,
        bool byBehindRow = false
    ) => HostileTargetSelection.PreviewableRandom(maxTargets, byBehindRow);

    private void StoreTarget(string storedKey, Character target)
    {
        if (string.IsNullOrWhiteSpace(storedKey))
            return;

        if (target == null)
            _storedTargets.Remove(storedKey);
        else
            _storedTargets[storedKey] = target;
    }

    private void StoreTarget(string storedKey, Character[] targets)
    {
        if (string.IsNullOrWhiteSpace(storedKey))
            return;

        if (targets == null || targets.Length == 0)
            _storedTargetArrays.Remove(storedKey);
        else
            _storedTargetArrays[storedKey] = targets.Where(x => x != null).ToArray();
    }

    private void StoreAutoAttackTarget(Character target)
    {
        StoreTarget(BuiltinAttackTargetKey, target);
        StoreTarget(BuiltinAttackTargetKey, SingleTargetArray(target));
    }

    private void StoreAutoAttackTargets(Character[] targets)
    {
        Character[] filteredTargets = targets?.Where(x => x != null).ToArray() ?? Array.Empty<Character>();
        StoreTarget(BuiltinAttackTargetKey, filteredTargets.FirstOrDefault());
        StoreTarget(BuiltinAttackTargetKey, filteredTargets);
    }

    private void StoreAutoHealTargets(Character[] targets)
    {
        Character[] filteredTargets = targets?.Where(x => x != null).ToArray() ?? Array.Empty<Character>();
        StoreTarget(BuiltinHealTargetKey, filteredTargets.FirstOrDefault());
        StoreTarget(BuiltinHealTargetKey, filteredTargets);
    }

    private Character GetStoredTarget(string storedKey)
    {
        if (string.IsNullOrWhiteSpace(storedKey))
            return null;

        _storedTargets.TryGetValue(storedKey, out Character cached);
        return cached;
    }

    private Character[] GetStoredTargetArray(string storedKey)
    {
        if (string.IsNullOrWhiteSpace(storedKey))
            return Array.Empty<Character>();

        _storedTargetArrays.TryGetValue(storedKey, out Character[] cached);
        return cached ?? Array.Empty<Character>();
    }

    protected Character GetAttackTarget() => GetStoredTarget(BuiltinAttackTargetKey);

    protected Character[] GetAttackTargets() => GetStoredTargetArray(BuiltinAttackTargetKey);

    protected Character GetHealTarget() => GetStoredTarget(BuiltinHealTargetKey);

    protected Character[] GetHealTargets() => GetStoredTargetArray(BuiltinHealTargetKey);

    private Character[] ResolveHostileTargets(
        TargetSelection target,
        int maxTargets,
        bool byBehindRow,
        bool applyTaunt = false,
        bool respectInvisible = true
    )
    {
        if (
            _useLockedHostileTargetsForExecution
            && !_capturingLockedHostileTargets
            && target.Kind == TargetSelectionKind.DefaultRule
            && TryGetLockedHostileTargets(
                BuildTargetSelectionLockKey(target, maxTargets, byBehindRow, applyTaunt, respectInvisible),
                out Character[] lockedTargets
            )
        )
        {
            return lockedTargets;
        }

        if (target.Kind == TargetSelectionKind.StoredArray)
        {
            Character[] stored = GetStoredTargetArray(target.StoredKey);
            Character dummy = OwnerCharater?.BattleNode?.dummy;
            return stored
                .Where(x => x != null && x != dummy && IsAllowedHostileTarget(x))
                .ToArray();
        }

        if (target.UsesStoredTarget)
        {
            Character stored = GetStoredTarget(target.StoredKey);
            if (
                stored == null
                || stored == OwnerCharater?.BattleNode?.dummy
                || !IsAllowedHostileTarget(stored)
            )
            {
                return Array.Empty<Character>();
            }

            return [stored];
        }

        if (target.Kind != TargetSelectionKind.DefaultRule)
            return Array.Empty<Character>();

        var targets = ChosetargetByOrder(
            byBehindRow: byBehindRow,
            applyTaunt: applyTaunt,
            respectInvisible: respectInvisible
        );
        int count = maxTargets <= 0 ? targets.Length : Math.Min(maxTargets, targets.Length);
        if (count <= 0)
            return Array.Empty<Character>();

        Character[] selected = targets.Take(count).Where(x => x != null).ToArray();
        CaptureLockedHostileTargets(
            BuildTargetSelectionLockKey(target, maxTargets, byBehindRow, applyTaunt, respectInvisible),
            selected
        );
        return selected;
    }

    private Character ResolveHostileTarget(
        TargetSelection target,
        bool byBehindRow,
        bool applyTaunt = false,
        bool respectInvisible = true
    ) =>
        ResolveHostileTargets(target, 1, byBehindRow, applyTaunt, respectInvisible)
            .FirstOrDefault();

    private Character[] ResolveHostileTargets(
        HostileTargetSelection target,
        Func<Character, bool> targetCondition = null,
        bool applyTaunt = false,
        bool respectInvisible = true
    )
    {
        HostileTargetSelection value = target;
        value = ResolveDefaultHostileSelection(value);
        if (value.Kind == HostileTargetSelection._Kind.Manual) {
            Character selected = GetManualHostileTarget();
            return selected != null && (targetCondition == null || targetCondition(selected))
                ? [selected] : Array.Empty<Character>();
        }
        string lockKey = BuildHostileTargetSelectionLockKey(
            value,
            targetCondition,
            applyTaunt,
            respectInvisible
        );
        if (
            _useLockedHostileTargetsForExecution
            && !_capturingLockedHostileTargets
            && value.Kind != HostileTargetSelection._Kind.Stored
            && TryGetLockedHostileTargets(lockKey, out Character[] lockedTargets)
        )
        {
            return lockedTargets;
        }

        if (value.Kind == HostileTargetSelection._Kind.Stored)
        {
            Character[] storedTargets = GetStoredTargetArray(value.StoredKey);
            if (storedTargets.Length > 0)
                return storedTargets
                    .Where(x => x != null && IsAllowedHostileTarget(x))
                    .ToArray();

            Character storedTarget = GetStoredTarget(value.StoredKey);
            if (storedTarget == null || !IsAllowedHostileTarget(storedTarget))
                return Array.Empty<Character>();

            return [storedTarget];
        }

        Character[] ordered =
            value.Kind == HostileTargetSelection._Kind.Ordered
            || value.Kind == HostileTargetSelection._Kind.Random
            || value.Kind == HostileTargetSelection._Kind.PreviewableRandom
                ? ChosetargetByOrder(
                    byBehindRow: value.ByBehindRow,
                    applyTaunt: applyTaunt,
                    respectInvisible: respectInvisible
                )
                : GetAllHostileWithOrder(
                    this,
                    dyingFilter: true,
                    applyTaunt: applyTaunt,
                    respectInvisible: respectInvisible
                );

        if (ordered.Length == 0)
            return Array.Empty<Character>();

        Character[] matched =
            targetCondition == null ? ordered : ordered.Where(targetCondition).ToArray();

        if (_actionPreview != null && value.Kind == HostileTargetSelection._Kind.Random) {
            _actionPreview.MarkApproximate();
            return matched.Take(Math.Max(1, value.MaxTargets)).ToArray();
        }
        if (IsReadingUncommittedPreview && value.Kind == HostileTargetSelection._Kind.Random)
            return matched;
        if (value.Kind == HostileTargetSelection._Kind.PreviewableRandom)
        {
            Character[] selected = GetOrPickPreviewableRandomHostileTargets(value, matched);
            CaptureLockedHostileTargets(lockKey, selected);
            return selected;
        }

        Character[] resolvedTargets = SelectHostileTargets(
            matched,
            target,
            OwnerCharater?.BattleNode?.GetTargetRandom(OwnerCharater)
        );
        CaptureLockedHostileTargets(lockKey, resolvedTargets);
        return resolvedTargets;
    }

    private static string BuildTargetSelectionLockKey(
        TargetSelection target,
        int maxTargets,
        bool byBehindRow,
        bool applyTaunt,
        bool respectInvisible
    ) =>
        $"target:{target.Kind}:{target.StoredKey}:{target.RelativeIndex}:{target.AbsoluteSelector}:{target.ExcludeSelf}:{maxTargets}:{byBehindRow}:{applyTaunt}:{respectInvisible}";

    private static string BuildHostileTargetSelectionLockKey(
        HostileTargetSelection target,
        Func<Character, bool> targetCondition,
        bool applyTaunt,
        bool respectInvisible
    ) =>
        $"hostile:{target.Kind}:{target.MaxTargets}:{target.ByBehindRow}:{target.StoredKey}:{target.RandomKey}:{targetCondition?.GetHashCode() ?? 0}:{applyTaunt}:{respectInvisible}";

    private void CaptureLockedHostileTargets(string key, Character[] targets)
    {
        if (!_capturingLockedHostileTargets || string.IsNullOrWhiteSpace(key))
            return;

        // Pursuits and unrestricted attacks re-evaluate the current formation at execution.
        if (OwnerCharater?.IgnoresTargetRestrictions == true || OwnerCharater is ObsessionElite || this is GreedCollect) return;
        if (OwnerCharater != null && !OwnerCharater.IsPlayer)
        {
            Character dummy = OwnerCharater.BattleNode?.dummy;
            int[] positions =
                targets
                    ?.Where(target =>
                        target != null
                        && GodotObject.IsInstanceValid(target)
                        && target != dummy
                        && target.IsPlayer != OwnerCharater.IsPlayer
                        && target.State == Character.CharacterState.Normal
                    )
                    .Select(target => target.PositionIndex)
                    .Distinct()
                    .ToArray() ?? Array.Empty<int>();
            _lockedHostileTargetSelections.Remove(key);
            if (positions.Length == 0)
                _lockedHostileTargetPositions.Remove(key);
            else
                _lockedHostileTargetPositions[key] = positions;
            return;
        }

        Character[] filteredTargets = FilterLockedHostileTargets(targets);
        if (filteredTargets.Length == 0)
            _lockedHostileTargetSelections.Remove(key);
        else
            _lockedHostileTargetSelections[key] = filteredTargets;
    }

    private bool TryGetLockedHostileTargets(string key, out Character[] targets)
    {
        targets = Array.Empty<Character>();
        if (
            OwnerCharater != null
            && !OwnerCharater.IsPlayer
            && !string.IsNullOrWhiteSpace(key)
            && _lockedHostileTargetPositions.TryGetValue(key, out int[] lockedPositions)
        )
        {
            Character[] currentTargets = OwnerCharater.BattleNode?.GetOrderedTeamCharacters(
                isPlayer: !OwnerCharater.IsPlayer,
                includeSummons: true,
                dyingFilter: true
            ) ?? Array.Empty<Character>();
            targets = lockedPositions
                .Select(position => currentTargets.FirstOrDefault(target =>
                    target.PositionIndex == position
                    && target.State == Character.CharacterState.Normal
                ))
                .Where(target => target != null)
                .ToArray();
            return true;
        }

        if (
            string.IsNullOrWhiteSpace(key)
            || !_lockedHostileTargetSelections.TryGetValue(key, out Character[] lockedTargets)
        )
        {
            return false;
        }

        targets = FilterLockedHostileTargets(lockedTargets);
        return targets.Length > 0;
    }

    private bool AllowsLockedDyingHostileTargets => _useLockedHostileTargetsForExecution;

    private bool IsAllowedHostileTarget(Character target) =>
        _actionPreview != null ? _actionPreview.IsAlive(target) && target.IsPlayer != OwnerCharater.IsPlayer
        : AllowsLockedDyingHostileTargets
            ? IsValidHostileExecutionTarget(OwnerCharater, target)
            : IsSelectableHostileTarget(OwnerCharater, target);

    private Character[] FilterLockedHostileTargets(Character[] targets)
    {
        Character dummy = OwnerCharater?.BattleNode?.dummy;
        Character[] valid =
            targets
                ?.Where(target =>
                    target != null
                    && GodotObject.IsInstanceValid(target)
                    && target != dummy
                    && IsValidHostileExecutionTarget(OwnerCharater, target)
                )
                .Distinct()
                .ToArray() ?? Array.Empty<Character>();
        if (valid.Length == 0)
            return valid;

        HashSet<Character> selectable = GetHostileTargetsInTeamOrder(
            dyingFilter: true,
            applyTaunt: true
        ).ToHashSet();
        Character[] filtered = valid.Where(selectable.Contains).ToArray();
        if (filtered.Length > 0)
            return filtered;

        Character[] selectableOrdered = GetHostileTargetsInTeamOrder(
            dyingFilter: true,
            applyTaunt: true
        );
        if (selectableOrdered.Length > 0 && valid.Length > 0)
            return selectableOrdered.Take(valid.Length).ToArray();

        return valid;
    }

    private Character[] ResolveFriendlyTargets(
        TargetSelection target,
        bool dyingFilter,
        bool preferNonFull = false,
        bool rebirth = false,
        bool includeSummonsWhenAll = false
    )
    {
        return target.Kind switch
        {
            TargetSelectionKind.StoredArray => GetStoredTargetArray(target.StoredKey),
            TargetSelectionKind.Stored => SingleTargetArray(GetStoredTarget(target.StoredKey)),
            TargetSelectionKind.Relative => SingleTargetArray(
                GetAllyByRelative(target.RelativeIndex, dyingFilter: dyingFilter)
            ),
            TargetSelectionKind.Absolute => SelectFriendlyTargets(
                this,
                target.AbsoluteSelector,
                dyingFilter,
                preferNonFull,
                rebirth,
                includeSummonsWhenAll,
                target.ExcludeSelf
            ),
            TargetSelectionKind.ManualFriendly => SingleTargetArray(
                IsValidManualFriendlyTarget(
                    _manualFriendlyTarget,
                    dyingFilter,
                    target.ExcludeSelf
                )
                    ? _manualFriendlyTarget
                    : null
            ),
            _ => SingleTargetArray(GetAllyByRelative(0, dyingFilter: dyingFilter)),
        };
    }

    private bool IsValidManualFriendlyTarget(
        Character target,
        bool dyingFilter,
        bool excludeSelf = false
    )
    {
        if (
            target == null
            || OwnerCharater?.BattleNode == null
            || target.IsPlayer != OwnerCharater.IsPlayer
            || !GodotObject.IsInstanceValid(target)
        )
        {
            return false;
        }

        if (excludeSelf && target == OwnerCharater)
            return false;

        if (dyingFilter && (target.State == Character.CharacterState.Dying
            || (_actionPreview != null && !_actionPreview.IsAlive(target))))
            return false;

        return OwnerCharater
            .BattleNode.GetTeamCharacters(OwnerCharater.IsPlayer, includeSummons: true)
            .Any(character => character == target);
    }

    private Character ResolveFriendlyTarget(
        TargetSelection target,
        bool dyingFilter,
        bool preferNonFull = false,
        bool rebirth = false
    )
    {
        Character[] targets = ResolveFriendlyTargets(target, dyingFilter, preferNonFull, rebirth);
        return targets.Length > 0 ? targets[0] : null;
    }

    private static IEnumerable<Character> PreviewHostileTargets(
        Skill skill,
        int maxTargets,
        bool byBehindRow,
        bool applyTaunt = false,
        bool respectInvisible = true
    )
    {
        if (skill?.OwnerCharater?.BattleNode == null)
            return Array.Empty<Character>();

        Character[] targets = skill.ChosetargetByOrder(
            byBehindRow: byBehindRow,
            applyTaunt: applyTaunt
        );
        int count = Math.Min(maxTargets, targets.Length);
        if (count <= 0)
            return Array.Empty<Character>();

        return targets.Take(count);
    }

    private static IEnumerable<Character> PreviewHostileTargets(
        Skill skill,
        HostileTargetSelection target,
        Func<Character, bool> targetCondition = null,
        bool applyTaunt = false
    )
    {
        if (skill == null)
            return Array.Empty<Character>();

        HostileTargetSelection value = target;
        value = skill.ResolveDefaultHostileSelection(value);
        if (value.Kind == HostileTargetSelection._Kind.Manual) {
            Character selected = skill.GetManualHostileTarget();
            return selected != null && (targetCondition == null || targetCondition(selected))
                ? [selected] : Array.Empty<Character>();
        }
        if (value.Kind == HostileTargetSelection._Kind.Stored)
        {
            Character[] storedTargets = skill.GetStoredTargetArray(value.StoredKey);
            if (storedTargets.Length > 0)
                return storedTargets
                    .Where(x => x != null && skill.IsAllowedHostileTarget(x))
                    .ToArray();

            Character storedTarget = skill.GetStoredTarget(value.StoredKey);
            return storedTarget != null && skill.IsAllowedHostileTarget(storedTarget)
                ? [storedTarget]
                : Array.Empty<Character>();
        }

        Character[] ordered =
            value.Kind == HostileTargetSelection._Kind.Ordered
            || value.Kind == HostileTargetSelection._Kind.Random
            || value.Kind == HostileTargetSelection._Kind.PreviewableRandom
                ? skill.ChosetargetByOrder(
                    byBehindRow: value.ByBehindRow,
                    applyTaunt: applyTaunt
                )
                : GetAllHostileWithOrder(skill, dyingFilter: true, applyTaunt: applyTaunt);

        if (ordered.Length == 0)
            return Array.Empty<Character>();

        Character[] matched =
            targetCondition == null ? ordered : ordered.Where(targetCondition).ToArray();

        if (skill._actionPreview != null && value.Kind == HostileTargetSelection._Kind.Random) {
            skill._actionPreview.MarkApproximate();
            return matched.Take(Math.Max(1, value.MaxTargets)).ToArray();
        }
        if (value.Kind == HostileTargetSelection._Kind.PreviewableRandom)
            return skill.GetOrPickPreviewableRandomHostileTargets(value, matched);

        return SelectHostileTargets(matched, target, previewRandomAsAll: true);
    }

    private Character[] GetOrPickPreviewableRandomHostileTargets(
        HostileTargetSelection target,
        Character[] candidates
    )
    {
        candidates = candidates?.Where(x => x != null).ToArray() ?? Array.Empty<Character>();
        if (candidates.Length == 0)
            return Array.Empty<Character>();

        if (OwnerCharater is ObsessionElite hunter)
            return [hunter.SelectVictim(candidates)];

        string key = string.IsNullOrWhiteSpace(target.RandomKey)
            ? $"{target.Kind}:{target.MaxTargets}:{target.ByBehindRow}"
            : target.RandomKey;

        if (
            _previewableRandomHostileTargets.TryGetValue(key, out Character[] cached)
            && IsCachedPreviewableRandomTargetValid(OwnerCharater, cached, candidates)
        )
        {
            return cached;
        }

        if (_actionPreview != null) {
            // Only a target invalidated in the shadow world needs an estimate.
            _actionPreview.MarkApproximate();
            return candidates.Take(Math.Max(1, target.MaxTargets)).ToArray();
        }

        // Gameplay preparation commits action-card choices before UI queries reach this fallback.
        // Uncommitted intentions still expose candidates without advancing the target RNG.
        if (IsReadingUncommittedPreview)
            return candidates;

        // Rank legal candidates only when committing a new target, never on hover.
        if (target.MaxTargets == 1 && OwnerCharater is EnemyCharacter enemy)
            candidates = enemy.PreferredIntentionTargets(candidates);
        Character[] picked = SelectRandomHostileTargets(
            candidates,
            target.MaxTargets,
            OwnerCharater?.BattleNode?.GetTargetRandom(OwnerCharater)
        );
        _previewableRandomHostileTargets[key] = picked;
        return picked;
    }

    private static bool IsCachedPreviewableRandomTargetValid(
        Character owner,
        Character[] cached,
        Character[] candidates
    )
    {
        if (cached == null || cached.Length == 0)
            return false;

        var candidateSet = candidates.ToHashSet();
        return cached.All(target =>
            target != null
            && GodotObject.IsInstanceValid(target)
            && IsSelectableHostileTarget(owner, target)
            && candidateSet.Contains(target)
        );
    }

    private static Character[] SelectHostileTargets(
        Character[] ordered,
        HostileTargetSelection target,
        Random random = null,
        bool previewRandomAsAll = false
    )
    {
        if (ordered == null || ordered.Length == 0)
            return Array.Empty<Character>();

        HostileTargetSelection value = target;
        return value.Kind switch
        {
            HostileTargetSelection._Kind.DefaultRule => SelectOrderedHostileTargets(ordered, 1),
            HostileTargetSelection._Kind.Stored => Array.Empty<Character>(),
            HostileTargetSelection._Kind.Ordered => SelectOrderedHostileTargets(
                ordered,
                value.MaxTargets
            ),
            HostileTargetSelection._Kind.Random => previewRandomAsAll
                ? ordered.Where(x => x != null).ToArray()
                : SelectRandomHostileTargets(ordered, value.MaxTargets, random),
            HostileTargetSelection._Kind.PreviewableRandom =>
                SelectRandomHostileTargets(ordered, value.MaxTargets, random),
            HostileTargetSelection._Kind.All => ordered.Where(x => x != null).ToArray(),
            _ => Array.Empty<Character>(),
        };
    }

    private static Character[] SelectOrderedHostileTargets(Character[] ordered, int maxTargets)
    {
        if (ordered == null || ordered.Length == 0)
            return Array.Empty<Character>();

        int count = Math.Min(maxTargets, ordered.Length);
        if (count <= 0)
            return Array.Empty<Character>();

        return ordered.Take(count).Where(x => x != null).ToArray();
    }

    private HostileTargetSelection ResolveDefaultHostileSelection(HostileTargetSelection target)
    {
        if (OwnerCharater?.IsPlayer == true && IsManualHostileTargetSelection(target, includePlayerDefaults: true))
            return HostileTargetSelection.Manual();

        if (target.Kind != HostileTargetSelection._Kind.DefaultRule)
            return target;

        return OwnerCharater != null && !OwnerCharater.IsPlayer && target.RandomForEnemies
            ? HostileTargetSelection.PreviewableRandom(
                1,
                target.ByBehindRow,
                "enemy_default_attack"
            )
            : HostileTargetSelection.Ordered(1, target.ByBehindRow);
    }

    private static Character[] SelectRandomHostileTargets(
        Character[] ordered,
        int maxTargets,
        Random random
    )
    {
        List<Character> candidates = ordered.Where(x => x != null).ToList();
        if (candidates.Count == 0)
            return Array.Empty<Character>();

        int count = Math.Min(maxTargets, candidates.Count);
        if (count <= 0)
            return Array.Empty<Character>();

        // No battle (e.g. a detached preview): do not invent a wall-clock RNG stream.
        if (random == null) return candidates.Take(count).ToArray();
        for (int i = 0; i < count; i++)
        {
            int swapIndex = random.Next(i, candidates.Count);
            (candidates[i], candidates[swapIndex]) = (candidates[swapIndex], candidates[i]);
        }

        return candidates.Take(count).ToArray();
    }

    private static IEnumerable<Character> CollectPreviewTargets(
        Skill skill,
        IEnumerable<SkillStep> steps
    )
    {
        if (steps == null)
            return Array.Empty<Character>();

        return steps.SelectMany(step => step?.PreviewTargets(skill) ?? Array.Empty<Character>());
    }

    private static IEnumerable<PreviewDamageEntry> CollectPreviewDamage(
        Skill skill,
        IEnumerable<SkillStep> steps,
        PreviewDamageContext context
    )
    {
        if (steps == null)
            return Array.Empty<PreviewDamageEntry>();

        return steps.SelectMany(step =>
            step?.PreviewDamage(skill, context) ?? Array.Empty<PreviewDamageEntry>()
        );
    }

    private static IEnumerable<PreviewEffectEntry> CollectPreviewEffects(
        Skill skill,
        IEnumerable<SkillStep> steps,
        PreviewDamageContext context
    )
    {
        if (steps == null)
            return Array.Empty<PreviewEffectEntry>();

        return steps.SelectMany(step =>
            step?.PreviewEffects(skill, context) ?? Array.Empty<PreviewEffectEntry>()
        );
    }

    private static IEnumerable<Character> CollectPreviewHostileDebuffTargets(
        Skill skill,
        IEnumerable<SkillStep> steps
    )
    {
        if (steps == null)
            return Array.Empty<Character>();

        return steps.SelectMany(step =>
            step?.PreviewHostileDebuffTargets(skill) ?? Array.Empty<Character>()
        );
    }

    protected sealed partial class SkillPlan
    {
        private readonly Skill _skill;
        private readonly SkillStep[] _steps;

        public SkillPlan(Skill skill, params SkillStep[] steps)
        {
            _skill = skill;
            _steps = steps ?? Array.Empty<SkillStep>();
        }

        public async Task Execute()
        {
            _skill._stopRemainingPlanExecution = false;
            ClearStoredTargets();
            try {
                foreach (SkillStep step in _steps) {
                    if (ShouldAbortStepExecution(_skill))
                        break;
                    await ExecuteSkillStepAsync(_skill, step);
                }
            }
            finally {
                _skill._stopRemainingPlanExecution = false;
                ClearStoredTargets();
            }
        }

        public void LockPreviewTargetsForExecution()
        {
            Dictionary<string, Character> storedTargetSnapshot = new(_skill._storedTargets);
            Dictionary<string, Character[]> storedTargetArraySnapshot = new(
                _skill._storedTargetArrays
            );
            _skill._lockedHostileTargetSelections.Clear();
            _skill._lockedHostileTargetPositions.Clear();
            _skill._capturingLockedHostileTargets = true;
            _skill._useLockedHostileTargetsForExecution = false;
            try
            {
                ClearStoredTargets();

                var context = new PreviewDamageContext(_skill.OwnerCharater);
                for (int i = 0; i < _steps.Length; i++)
                {
                    _ = (_steps[i]?.PreviewTargets(_skill) ?? Array.Empty<Character>()).ToArray();
                    _ = (
                        _steps[i]?.PreviewEffects(_skill, context)
                        ?? Array.Empty<PreviewEffectEntry>()
                    ).ToArray();
                }
            }
            finally
            {
                RestoreStoredTargets(storedTargetSnapshot, storedTargetArraySnapshot);
                _skill._capturingLockedHostileTargets = false;
                _skill._useLockedHostileTargetsForExecution =
                    _skill._lockedHostileTargetSelections.Count > 0
                    || _skill._lockedHostileTargetPositions.Count > 0;
            }
        }

        public string[] DescribeLines()
        {
            var lines = new List<string>();
            bool groupManualFriendlySteps = ManualFriendlyTargetReferenceCount() > 1;
            var manualFriendlyGroupLines = new List<string>();
            bool manualFriendlyGroupExcludesSelf = false;

            for (int i = 0; i < _steps.Length; i++)
            {
                string[] stepLines = DescribeStepLines(_skill, _steps, ref i)
                    .Where(line => !string.IsNullOrWhiteSpace(line))
                    .ToArray();
                if (stepLines.Length == 0)
                    continue;

                if (groupManualFriendlySteps && StepRequiresManualFriendlyTarget(_steps[i]))
                {
                    manualFriendlyGroupLines.AddRange(stepLines);
                    manualFriendlyGroupExcludesSelf |= StepManualFriendlyTargetExcludesSelf(_steps[i]);
                    continue;
                }

                FlushManualFriendlyGroup(
                    lines,
                    manualFriendlyGroupLines,
                    manualFriendlyGroupExcludesSelf
                );
                manualFriendlyGroupExcludesSelf = false;
                lines.AddRange(stepLines);
            }
            FlushManualFriendlyGroup(
                lines,
                manualFriendlyGroupLines,
                manualFriendlyGroupExcludesSelf
            );
            return lines.ToArray();
        }

        private static void FlushManualFriendlyGroup(
            List<string> lines,
            List<string> manualFriendlyGroupLines,
            bool excludesSelf
        )
        {
            if (manualFriendlyGroupLines.Count == 0)
                return;

            lines.Add(excludesSelf ? "选择一名其他己方角色：" : "选择一名己方角色：");
            lines.Add(
                FormatBracketedDescriptionLines(
                    manualFriendlyGroupLines.Select(StripGroupedManualFriendlyTargetText)
                )
            );
            manualFriendlyGroupLines.Clear();
        }

        private static string StripGroupedManualFriendlyTargetText(string line)
        {
            if (string.IsNullOrWhiteSpace(line))
                return line;

            string result = line.Trim();
            string[] targetTexts =
            [
                "选择的其他己方角色",
                "选择的己方角色",
            ];
            string[] removablePrefixes = targetTexts
                .SelectMany(targetText => new[]
                {
                    $"令{targetText}",
                    $"使{targetText}",
                    $"{targetText}，",
                    targetText,
                })
                .ToArray();

            for (int i = 0; i < removablePrefixes.Length; i++)
            {
                string prefix = removablePrefixes[i];
                if (!result.StartsWith(prefix, StringComparison.Ordinal))
                    continue;

                result = result[prefix.Length..].TrimStart();
                break;
            }

            return result.TrimStart('，', '、', ' ');
        }

        public Character[] GetPreviewHostileTargets()
        {
            Dictionary<string, Character> storedTargetSnapshot = new(_skill._storedTargets);
            Dictionary<string, Character[]> storedTargetArraySnapshot = new(
                _skill._storedTargetArrays
            );
            try
            {
                ClearStoredTargets();

                Character dummy = _skill.OwnerCharater?.BattleNode?.dummy;
                return CollectPreviewTargets(_skill, _steps)
                    .Where(target =>
                        target != null
                        && target != dummy
                        && target.IsPlayer != _skill.OwnerCharater?.IsPlayer
                        && target.State == Character.CharacterState.Normal
                    )
                    .Distinct()
                    .ToArray();
            }
            finally
            {
                RestoreStoredTargets(storedTargetSnapshot, storedTargetArraySnapshot);
            }
        }

        public Character[] GetPreviewFriendlyTargets()
        {
            Dictionary<string, Character> storedTargetSnapshot = new(_skill._storedTargets);
            Dictionary<string, Character[]> storedTargetArraySnapshot = new(
                _skill._storedTargetArrays
            );
            try
            {
                ClearStoredTargets();

                Character dummy = _skill.OwnerCharater?.BattleNode?.dummy;
                return CollectPreviewTargets(_skill, _steps)
                    .Where(target =>
                        target != null
                        && target != dummy
                        && target.IsPlayer == _skill.OwnerCharater?.IsPlayer
                        && target.State == Character.CharacterState.Normal
                    )
                    .Distinct()
                    .ToArray();
            }
            finally
            {
                RestoreStoredTargets(storedTargetSnapshot, storedTargetArraySnapshot);
            }
        }

        public PreviewDamageEntry[] GetPreviewHostileDamageEntries(
            bool includeTargetVulnerable = true
        )
        {
            Dictionary<string, Character> storedTargetSnapshot = new(_skill._storedTargets);
            Dictionary<string, Character[]> storedTargetArraySnapshot = new(
                _skill._storedTargetArrays
            );
            try
            {
                ClearStoredTargets();

                Character dummy = _skill.OwnerCharater?.BattleNode?.dummy;
                var context = new PreviewDamageContext(
                    _skill.OwnerCharater,
                    includeTargetVulnerable
                );
                var aggregated = new Dictionary<
                    Character,
                    (int damage, int hits, int powerMultiplier)
                >();
                var orderedTargets = new List<Character>();

                for (int i = 0; i < _steps.Length; i++)
                {
                    IEnumerable<PreviewDamageEntry> entries =
                        _steps[i]?.PreviewDamage(_skill, context)
                        ?? Array.Empty<PreviewDamageEntry>();
                    foreach (PreviewDamageEntry entry in entries)
                    {
                        if (
                            entry.Target == null
                            || entry.Target == dummy
                            || entry.Target.State != Character.CharacterState.Normal
                        )
                        {
                            continue;
                        }

                        if (!aggregated.TryGetValue(entry.Target, out var current))
                        {
                            aggregated[entry.Target] = (
                                entry.Damage,
                                entry.HitCount,
                                entry.PowerMultiplier
                            );
                            orderedTargets.Add(entry.Target);
                            continue;
                        }

                        aggregated[entry.Target] = (
                            current.damage + entry.Damage,
                            current.hits + entry.HitCount,
                            Math.Max(current.powerMultiplier, entry.PowerMultiplier)
                        );
                    }
                }

                return orderedTargets
                    .Select(target =>
                    {
                        var data = aggregated[target];
                        return new PreviewDamageEntry(
                            target,
                            data.damage,
                            data.hits,
                            data.powerMultiplier
                        );
                    })
                    .ToArray();
            }
            finally
            {
                RestoreStoredTargets(storedTargetSnapshot, storedTargetArraySnapshot);
            }
        }

        public PreviewEffectEntry[] GetPreviewEffectEntries(bool includeTargetVulnerable = true, PreviewDamageContext intentionContext = null)
        {
            Dictionary<string, Character> storedTargetSnapshot = new(_skill._storedTargets);
            Dictionary<string, Character[]> storedTargetArraySnapshot = new(
                _skill._storedTargetArrays
            );
            try
            {
                ClearStoredTargets();

                Character dummy = _skill.OwnerCharater?.BattleNode?.dummy;
                var context = intentionContext ?? new PreviewDamageContext(
                    _skill.OwnerCharater,
                    includeTargetVulnerable
                );
                var effects = new List<PreviewEffectEntry>();
                for (int i = 0; i < _steps.Length; i++)
                {
                    IEnumerable<PreviewEffectEntry> entries =
                        _steps[i]?.PreviewEffects(_skill, context)
                        ?? Array.Empty<PreviewEffectEntry>();
                    foreach (PreviewEffectEntry entry in entries)
                    {
                        if (
                            entry.Target == null
                            || entry.Target == dummy
                            || entry.Target.State != Character.CharacterState.Normal
                            || (entry.Value == 0 && !(context.ForIntention && entry.Kind == PreviewEffectKind.Damage))
                        )
                        {
                            continue;
                        }

                        // Reduce each individual gain before aggregation so rounding matches gameplay.
                        effects.Add(entry.Kind == PreviewEffectKind.Block
                            ? PreviewEffectEntry.Block(entry.Target, entry.Target.PreviewBlockGain(entry.Value), entry.Source)
                            : entry);
                    }
                }

                return context.ForIntention ? effects.ToArray() : AggregatePreviewEffectEntries(effects).ToArray();
            }
            finally
            {
                RestoreStoredTargets(storedTargetSnapshot, storedTargetArraySnapshot);
            }
        }

        private static IEnumerable<PreviewEffectEntry> AggregatePreviewEffectEntries(
            IEnumerable<PreviewEffectEntry> entries
        )
        {
            var orderedKeys = new List<PreviewEffectKey>();
            var aggregated = new Dictionary<PreviewEffectKey, PreviewEffectEntry>();

            foreach (PreviewEffectEntry entry in entries ?? Array.Empty<PreviewEffectEntry>())
            {
                PreviewEffectKey key = PreviewEffectKey.From(entry);
                if (!key.IsValid)
                    continue;

                if (!aggregated.TryGetValue(key, out PreviewEffectEntry current))
                {
                    aggregated[key] = entry;
                    orderedKeys.Add(key);
                    continue;
                }

                aggregated[key] = entry.Kind switch
                {
                    PreviewEffectKind.Damage => PreviewEffectEntry.Damage(
                        entry.Target,
                        current.Value + entry.Value,
                        current.HitCount + entry.HitCount,
                        Math.Max(current.PowerMultiplier, entry.PowerMultiplier),
                        entry.Source ?? current.Source,
                        MergePreviewTargetSummary(current.TargetSummary, entry.TargetSummary),
                        isDirectDamage: entry.IsDirectDamage
                    ),
                    PreviewEffectKind.Block => PreviewEffectEntry.Block(
                        entry.Target,
                        current.Value + entry.Value,
                        entry.Source ?? current.Source
                    ),
                    PreviewEffectKind.Heal => PreviewEffectEntry.Heal(
                        entry.Target,
                        current.Value + entry.Value,
                        entry.Source ?? current.Source
                    ),
                    PreviewEffectKind.Property when entry.PropertyType.HasValue =>
                        PreviewEffectEntry.Property(
                            entry.Target,
                            entry.PropertyType.Value,
                            current.Value + entry.Value,
                            entry.Source ?? current.Source
                        ),
                    PreviewEffectKind.Buff when entry.BuffName.HasValue =>
                        PreviewEffectEntry.Buff(
                            entry.Target,
                            entry.BuffName.Value,
                            current.Value + entry.Value,
                            entry.Source ?? current.Source
                        ),
                    PreviewEffectKind.Message => entry,
                    _ => entry,
                };
            }

            foreach (PreviewEffectKey key in orderedKeys)
            {
                if (aggregated.TryGetValue(key, out PreviewEffectEntry entry) && entry.Value != 0)
                    yield return entry;
            }
        }

        private static string MergePreviewTargetSummary(string current, string next)
        {
            if (string.IsNullOrWhiteSpace(current))
                return next;
            if (string.IsNullOrWhiteSpace(next) || string.Equals(current, next, StringComparison.Ordinal))
                return current;

            return current;
        }

        private readonly struct PreviewEffectKey : IEquatable<PreviewEffectKey>
        {
            private PreviewEffectKey(
                ulong targetId,
                PreviewEffectKind kind,
                int detail,
                string text
            )
            {
                TargetId = targetId;
                Kind = kind;
                Detail = detail;
                Text = text;
            }

            private ulong TargetId { get; }
            private PreviewEffectKind Kind { get; }
            private int Detail { get; }
            private string Text { get; }
            public bool IsValid => TargetId != 0;

            public static PreviewEffectKey From(PreviewEffectEntry entry)
            {
                if (entry.Target == null || !GodotObject.IsInstanceValid(entry.Target))
                    return default;

                int detail = entry.Kind switch
                {
                    PreviewEffectKind.Damage when entry.IsDirectDamage => 1,
                    PreviewEffectKind.Property when entry.PropertyType.HasValue =>
                        (int)entry.PropertyType.Value,
                    PreviewEffectKind.Buff when entry.BuffName.HasValue =>
                        (int)entry.BuffName.Value,
                    _ => 0,
                };
                string text = entry.Kind == PreviewEffectKind.Message ? entry.Text : null;
                return new PreviewEffectKey(entry.Target.GetInstanceId(), entry.Kind, detail, text);
            }

            public bool Equals(PreviewEffectKey other)
            {
                return TargetId == other.TargetId
                    && Kind == other.Kind
                    && Detail == other.Detail
                    && string.Equals(Text, other.Text, StringComparison.Ordinal);
            }

            public override bool Equals(object obj) =>
                obj is PreviewEffectKey other && Equals(other);

            public override int GetHashCode()
            {
                HashCode hash = new();
                hash.Add(TargetId);
                hash.Add(Kind);
                hash.Add(Detail);
                hash.Add(Text, StringComparer.Ordinal);
                return hash.ToHashCode();
            }
        }

        public Character[] GetPreviewHostileDebuffTargets()
        {
            Dictionary<string, Character> storedTargetSnapshot = new(_skill._storedTargets);
            Dictionary<string, Character[]> storedTargetArraySnapshot = new(
                _skill._storedTargetArrays
            );
            try
            {
                ClearStoredTargets();

                Character dummy = _skill.OwnerCharater?.BattleNode?.dummy;
                return CollectPreviewHostileDebuffTargets(_skill, _steps)
                    .Where(target =>
                        target != null
                        && target != dummy
                        && target.State == Character.CharacterState.Normal
                    )
                    .Distinct()
                    .ToArray();
            }
            finally
            {
                RestoreStoredTargets(storedTargetSnapshot, storedTargetArraySnapshot);
            }
        }

        public bool RequiresManualFriendlyTarget() =>
            _steps.Any(step => StepRequiresManualFriendlyTarget(step));

        public bool ManualFriendlyTargetExcludesSelf() =>
            _steps.Any(step => StepManualFriendlyTargetExcludesSelf(step));

        public bool ManualFriendlyTargetAllowsDying() =>
            _steps.Any(step => StepManualFriendlyTargetAllowsDying(step));

        private int ManualFriendlyTargetReferenceCount() =>
            _steps.Sum(step => CountStepManualFriendlyTargetReferences(step));

        private void ClearStoredTargets()
        {
            _skill._storedTargets.Clear();
            _skill._storedTargetArrays.Clear();
        }

        private void RestoreStoredTargets(
            Dictionary<string, Character> storedTargetSnapshot,
            Dictionary<string, Character[]> storedTargetArraySnapshot
        )
        {
            ClearStoredTargets();
            foreach (var pair in storedTargetSnapshot)
                _skill._storedTargets[pair.Key] = pair.Value;
            foreach (var pair in storedTargetArraySnapshot)
                _skill._storedTargetArrays[pair.Key] = pair.Value;
        }
    }

    private static async Task ExecuteSkillStepAsync(Skill skill, SkillStep step) {
        if (step == null || ShouldAbortStepExecution(skill))
            return;
        Battle battle = skill?.OwnerCharater?.BattleNode;
        if (battle == null) {
            await step.Execute(skill);
            return;
        }
        await battle.ExecuteBattleEffectAsync(async () => {
            if (ShouldAbortStepExecution(skill))
                return;
            await step.Execute(skill);
            await battle.ResolvePendingTalentEffectsAsync();
            await battle.ResolvePendingSearchAfterShuffleAsync();
        }, step.GetType().Name);
    }

    private static Task ExecuteTargetEffectAsync(Skill skill, Character target, Func<Task> effect) {
        if (target == null || !GodotObject.IsInstanceValid(target) || ShouldAbortStepExecution(skill))
            return Task.CompletedTask;
        Battle battle = skill?.OwnerCharater?.BattleNode;
        return battle == null ? effect() : battle.ExecuteBattleEffectAsync(() =>
            GodotObject.IsInstanceValid(target) && !ShouldAbortStepExecution(skill)
                ? effect() : Task.CompletedTask, "目标效果");
    }

    protected abstract class SkillStep
    {
        public abstract Task Execute(Skill skill);

        public abstract IEnumerable<string> Describe(Skill skill);

        public virtual IEnumerable<Character> PreviewTargets(Skill skill)
        {
            return Array.Empty<Character>();
        }

        public virtual IEnumerable<PreviewDamageEntry> PreviewDamage(
            Skill skill,
            PreviewDamageContext context
        )
        {
            return Array.Empty<PreviewDamageEntry>();
        }

        public virtual IEnumerable<PreviewEffectEntry> PreviewEffects(
            Skill skill,
            PreviewDamageContext context
        )
        {
            return Array.Empty<PreviewEffectEntry>();
        }

        public virtual IEnumerable<Character> PreviewHostileDebuffTargets(Skill skill)
        {
            return Array.Empty<Character>();
        }
    }

    private static bool StepRequiresManualFriendlyTarget(SkillStep step)
    {
        if (step == null)
            return false;

        var fields = step.GetType()
            .GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        for (int i = 0; i < fields.Length; i++)
        {
            object value = fields[i].GetValue(step);
            if (
                value is TargetSelection target
                && target.Kind == TargetSelectionKind.ManualFriendly
            )
                return true;

            if (value is SkillStep nestedStep && StepRequiresManualFriendlyTarget(nestedStep))
                return true;

            if (value is IEnumerable<SkillStep> nestedSteps)
            {
                foreach (SkillStep item in nestedSteps)
                {
                    if (StepRequiresManualFriendlyTarget(item))
                        return true;
                }
            }
        }

        return false;
    }

    private static int CountStepManualFriendlyTargetReferences(SkillStep step)
    {
        if (step == null)
            return 0;

        int count = 0;
        var fields = step.GetType()
            .GetFields(BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
        foreach (var field in fields)
        {
            object value = field.GetValue(step);
            if (
                value is TargetSelection target
                && target.Kind == TargetSelectionKind.ManualFriendly
            )
            {
                count++;
                continue;
            }

            if (value is SkillStep nestedStep)
            {
                count += CountStepManualFriendlyTargetReferences(nestedStep);
                continue;
            }

            if (value is IEnumerable<SkillStep> nestedSteps)
            {
                foreach (var item in nestedSteps)
                    count += CountStepManualFriendlyTargetReferences(item);
            }
        }

        return count;
    }

    private static bool StepManualFriendlyTargetExcludesSelf(SkillStep step)
    {
        if (step == null)
            return false;

        var fields = step.GetType()
            .GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        for (int i = 0; i < fields.Length; i++)
        {
            object value = fields[i].GetValue(step);
            if (
                value is TargetSelection target
                && target.Kind == TargetSelectionKind.ManualFriendly
                && target.ExcludeSelf
            )
            {
                return true;
            }

            if (value is SkillStep nestedStep && StepManualFriendlyTargetExcludesSelf(nestedStep))
                return true;

            if (value is IEnumerable<SkillStep> nestedSteps)
            {
                foreach (SkillStep item in nestedSteps)
                {
                    if (StepManualFriendlyTargetExcludesSelf(item))
                        return true;
                }
            }
        }

        return false;
    }

    private static bool StepManualFriendlyTargetAllowsDying(SkillStep step)
    {
        if (step == null)
            return false;

        if (step is HealFriendlySkillStep healStep && healStep.AllowsDyingManualFriendlyTarget)
            return true;

        var fields = step.GetType()
            .GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        for (int i = 0; i < fields.Length; i++)
        {
            object value = fields[i].GetValue(step);
            if (value is SkillStep nestedStep && StepManualFriendlyTargetAllowsDying(nestedStep))
                return true;

            if (value is IEnumerable<SkillStep> nestedSteps)
            {
                foreach (SkillStep item in nestedSteps)
                {
                    if (StepManualFriendlyTargetAllowsDying(item))
                        return true;
                }
            }
        }

        return false;
    }

    // Offensive hostile steps
    protected SkillStep AttackStep(
        int baseDamage = 0,
        int multiplier = 1,
        string prefix = "造成",
        string suffix = "点伤害。",
        int times = 1,
        int clampMax = 9999,
        bool byBehindRow = false,
        HostileTargetReference? target = null,
        Func<Character, bool> targetCondition = null,
        string conditionText = null,
        string storeAs = null,
        [CallerArgumentExpression(nameof(baseDamage))] string baseDamageExpression = null,
        Action<Character[]> onTargetsResolved = null
    )
    {
        Func<Skill, int> baseDamageProvider = TuningProviderFromExpression(baseDamageExpression);
        return AttackStepCore(
            baseDamageProvider == null ? baseDamage : 0,
            multiplier,
            prefix,
            suffix,
            times,
            clampMax,
            ResolveHostileTargetSelection(target, byBehindRow),
            storeAs,
            baseDamageProvider,
            targetCondition,
            conditionText,
            onTargetsResolved
        );
    }

    protected SkillStep AttackStep(
        Func<Skill, int> baseDamage,
        int multiplier = 1,
        string prefix = "造成",
        string suffix = "点伤害。",
        int times = 1,
        int clampMax = 9999,
        bool byBehindRow = false,
        HostileTargetReference? target = null,
        Func<Character, bool> targetCondition = null,
        string conditionText = null,
        string storeAs = null,
        Action<Character[]> onTargetsResolved = null
    ) =>
        AttackStepCore(
            0,
            multiplier,
            prefix,
            suffix,
            times,
            clampMax,
            ResolveHostileTargetSelection(target, byBehindRow),
            storeAs,
            baseDamage,
            targetCondition,
            conditionText,
            onTargetsResolved
        );

    private SkillStep AttackStepCore(
        int baseDamage,
        int multiplier,
        string prefix,
        string suffix,
        int times,
        int clampMax,
        HostileTargetSelection target,
        string storeAs,
        Func<Skill, int> baseDamageFunc,
        Func<Character, bool> targetCondition,
        string conditionText,
        Action<Character[]> onTargetsResolved
    ) =>
        new HostileAttackSkillStep(
            baseDamage,
            multiplier,
            prefix,
            suffix,
            times,
            clampMax,
            target,
            storeAs,
            baseDamageFunc,
            targetCondition,
            conditionText,
            onTargetsResolved
        );

    protected SkillStep DoubleStrikeStep(
        int baseDamage = 0,
        int multiplier = 1,
        string prefix = "每段造成",
        string suffix = "点伤害。",
        int clampMax = 9999,
        bool includeTwoHitText = true,
        bool byBehindRow = false,
        TargetReference target = TargetReference.DefaultRule,
        string storeAs = null,
        [CallerArgumentExpression(nameof(baseDamage))] string baseDamageExpression = null
    )
    {
        Func<Skill, int> baseDamageProvider = TuningProviderFromExpression(baseDamageExpression);
        return DoubleStrikeStepCore(
            baseDamageProvider == null ? baseDamage : 0,
            multiplier,
            prefix,
            suffix,
            clampMax,
            includeTwoHitText,
            byBehindRow,
            TargetValue(target),
            storeAs,
            baseDamageProvider
        );
    }

    protected SkillStep DoubleStrikeStep(
        Func<Skill, int> baseDamage,
        int multiplier = 1,
        string prefix = "每段造成",
        string suffix = "点伤害。",
        int clampMax = 9999,
        bool includeTwoHitText = true,
        bool byBehindRow = false,
        TargetReference target = TargetReference.DefaultRule,
        string storeAs = null
    ) =>
        DoubleStrikeStepCore(
            0,
            multiplier,
            prefix,
            suffix,
            clampMax,
            includeTwoHitText,
            byBehindRow,
            TargetValue(target),
            storeAs,
            baseDamage
        );

    private SkillStep DoubleStrikeStepCore(
        int baseDamage,
        int multiplier,
        string prefix,
        string suffix,
        int clampMax,
        bool includeTwoHitText,
        bool byBehindRow,
        TargetSelection target,
        string storeAs,
        Func<Skill, int> baseDamageFunc
    ) =>
        new DoubleStrikeSkillStep(
            baseDamage,
            multiplier,
            prefix,
            suffix,
            clampMax,
            includeTwoHitText,
            byBehindRow,
            target,
            storeAs,
            baseDamageFunc
        );

    protected SkillStep ApplyBuffHostile(
        Buff.BuffName buffName,
        int stacks,
        bool hideDescription = false,
        [CallerArgumentExpression(nameof(stacks))] string stacksExpression = null
    )
    {
        Func<Skill, int> stacksProvider = TuningProviderFromExpression(stacksExpression);
        return new ApplyBuffHostileSkillStep(
            buffName,
            stacksProvider == null ? stacks : 0,
            HostileTargetSelection.Default(randomForEnemies: false),
            stacksFunc: stacksProvider,
            hideDescription: hideDescription
        );
    }

    protected SkillStep ApplyBuffHostile(
        Buff.BuffName buffName,
        int stacks,
        HostileTargetSelection target,
        bool hideDescription = false,
        [CallerArgumentExpression(nameof(stacks))] string stacksExpression = null
    )
    {
        Func<Skill, int> stacksProvider = TuningProviderFromExpression(stacksExpression);
        return new ApplyBuffHostileSkillStep(
            buffName,
            stacksProvider == null ? stacks : 0,
            target,
            stacksFunc: stacksProvider,
            hideDescription: hideDescription
        );
    }

    protected SkillStep ApplyBuffHostile(
        Buff.BuffName buffName,
        Func<Skill, int> stacks,
        bool hideDescription = false
    ) =>
        new ApplyBuffHostileSkillStep(
            buffName,
            0,
            HostileTargetSelection.Default(randomForEnemies: false),
            stacksFunc: stacks,
            hideDescription: hideDescription
        );

    protected SkillStep ApplyBuffHostile(
        Buff.BuffName buffName,
        Func<Skill, int> stacks,
        HostileTargetSelection target,
        bool hideDescription = false
    ) =>
        new ApplyBuffHostileSkillStep(
            buffName,
            0,
            target,
            stacksFunc: stacks,
            hideDescription: hideDescription
        );

    // Summon and summon-support steps
    /// <param name="positionMode">召唤位置规则。</param>
    /// <param name="summonScene">用于实例化召唤物的 PackedScene，实例必须继承 SummonCharacter。</param>
    protected SkillStep SummonStep(SummonPositionMode positionMode, PackedScene summonScene) =>
        new SummonSkillStep(positionMode, summonScene);

    protected SkillStep ApplyBuffSummonsStep(
        Buff.BuffName buffName,
        int stacks,
        int count = 0,
        [CallerArgumentExpression(nameof(stacks))] string stacksExpression = null
    )
    {
        Func<Skill, int> stacksProvider = TuningProviderFromExpression(stacksExpression);
        return new ApplyBuffSummonsSkillStep(
            buffName,
            stacksProvider == null ? stacks : 0,
            count,
            stacksProvider
        );
    }

    protected SkillStep ApplyBuffSummonsStep(
        Buff.BuffName buffName,
        Func<Skill, int> stacks,
        int count = 0
    ) => new ApplyBuffSummonsSkillStep(buffName, 0, count, stacks);

    protected SkillStep ModifySummonPropertyStep(
        PropertyType type,
        int value,
        int count = 0,
        [CallerArgumentExpression(nameof(value))] string valueExpression = null
    ) =>
        new ModifySummonPropertySkillStep(type, value, count, TuningProviderFromExpression(valueExpression));

    protected SkillStep BlockSummonsStep(
        int baseBlock = 0,
        int count = 0,
        int multiplier = 1,
        int clampMax = 999,
        [CallerArgumentExpression(nameof(baseBlock))] string baseBlockExpression = null
    )
    {
        Func<Skill, int> baseBlockProvider = TuningProviderFromExpression(baseBlockExpression);
        return BlockSummonsStepCore(
            baseBlockProvider == null ? baseBlock : 0,
            count,
            multiplier,
            clampMax,
            baseBlockProvider
        );
    }

    protected SkillStep BlockSummonsStep(
        Func<Skill, int> baseBlock,
        int count = 0,
        int multiplier = 1,
        int clampMax = 999
    ) => BlockSummonsStepCore(0, count, multiplier, clampMax, baseBlock);

    private SkillStep BlockSummonsStepCore(
        int baseBlock,
        int count,
        int multiplier,
        int clampMax,
        Func<Skill, int> baseBlockProvider
    ) =>
        new BlockSummonsSkillStep(
            baseBlock,
            multiplier,
            count,
            clampMax,
            baseBlockProvider
        );

    protected SkillStep HealSummonsStep(
        int baseHeal = 0,
        int count = 0,
        int clampMax = 999,
        [CallerArgumentExpression(nameof(baseHeal))] string baseHealExpression = null
    )
    {
        Func<Skill, int> baseHealProvider = TuningProviderFromExpression(baseHealExpression);
        return HealSummonsStepCore(
            baseHealProvider == null ? baseHeal : 0,
            count,
            clampMax,
            baseHealProvider
        );
    }

    protected SkillStep HealSummonsStep(
        Func<Skill, int> baseHeal,
        int count = 0,
        int clampMax = 999
    ) => HealSummonsStepCore(0, count, clampMax, baseHeal);

    private SkillStep HealSummonsStepCore(
        int baseHeal,
        int count,
        int clampMax,
        Func<Skill, int> baseHealFunc
    ) => new HealSummonsSkillStep(baseHeal, count, clampMax, baseHealFunc);

    protected SkillStep LowerTargetPropertyStep(
        PropertyType type,
        int value,
        bool permanent = false,
        [CallerArgumentExpression(nameof(value))] string valueExpression = null
    ) => LowerTargetPropertyStep(type, value,
        HostileTargetSelection.Default(randomForEnemies: false), permanent, valueExpression);

    protected SkillStep LowerTargetPropertyStep(
        PropertyType type,
        int value,
        HostileTargetReference target,
        bool permanent = false,
        [CallerArgumentExpression(nameof(value))] string valueExpression = null
    )
    {
        Func<Skill, int> valueProvider = TuningProviderFromExpression(valueExpression);
        return new LowerTargetPropertySkillStep(type, value,
            ResolveHostileTargetSelection(target, randomForEnemies: false), permanent, valueProvider);
    }

    protected SkillStep LowerTargetPropertyStep(
        PropertyType type,
        int value,
        HostileTargetSelection target,
        bool permanent = false,
        [CallerArgumentExpression(nameof(value))] string valueExpression = null
    )
    {
        Func<Skill, int> valueProvider = TuningProviderFromExpression(valueExpression);
        return new LowerTargetPropertySkillStep(type, value, target, permanent, valueProvider);
    }

    // Friendly support steps
    protected SkillStep ApplyBuffFriendly(
        Buff.BuffName buffName,
        int stacks,
        TargetReference target = TargetReference.Self,
        bool includeSummonsWhenAll = false,
        bool hideDescription = false,
        [CallerArgumentExpression(nameof(stacks))] string stacksExpression = null
    )
    {
        Func<Skill, int> stacksProvider = TuningProviderFromExpression(stacksExpression);
        return new ApplyBuffFriendlySkillStep(
            buffName,
            stacksProvider == null ? stacks : 0,
            TargetValue(target),
            includeSummonsWhenAll,
            stacksFunc: stacksProvider,
            hideDescription: hideDescription
        );
    }

    protected SkillStep ApplyBuffFriendly(
        Buff.BuffName buffName,
        Func<Skill, int> stacks,
        TargetReference target = TargetReference.Self,
        bool includeSummonsWhenAll = false,
        bool hideDescription = false
    ) =>
        new ApplyBuffFriendlySkillStep(
            buffName,
            0,
            TargetValue(target),
            includeSummonsWhenAll,
            stacksFunc: stacks,
            hideDescription: hideDescription
        );

    protected SkillStep HealStep(
        int baseHeal = 0,
        TargetReference target = TargetReference.Self,
        bool preferNonFull = false,
        bool rebirth = false,
        int clampMax = 999,
        string descriptionOverride = null,
        string storeAs = null,
        bool includeSummonsWhenAll = false,
        int repeatCount = 1
        ,
        [CallerArgumentExpression(nameof(baseHeal))] string baseHealExpression = null
    )
    {
        Func<Skill, int> baseHealProvider = TuningProviderFromExpression(baseHealExpression);
        return HealFriendlyCore(
            baseHealProvider == null ? baseHeal : 0,
            TargetValue(target),
            preferNonFull,
            rebirth,
            clampMax,
            baseHealProvider,
            descriptionOverride,
            storeAs,
            includeSummonsWhenAll,
            repeatCount
        );
    }

    protected SkillStep HealStep(
        Func<Skill, int> baseHeal,
        TargetReference target = TargetReference.Self,
        bool preferNonFull = false,
        bool rebirth = false,
        int clampMax = 999,
        string descriptionOverride = null,
        string storeAs = null,
        bool includeSummonsWhenAll = false,
        int repeatCount = 1
    ) =>
        HealFriendlyCore(
            0,
            TargetValue(target),
            preferNonFull,
            rebirth,
            clampMax,
            baseHeal,
            descriptionOverride,
            storeAs,
            includeSummonsWhenAll,
            repeatCount
        );

    private SkillStep HealFriendlyCore(
        int baseHeal,
        TargetSelection target,
        bool preferNonFull,
        bool rebirth,
        int clampMax,
        Func<Skill, int> baseHealFunc,
        string descriptionOverride,
        string storeAs,
        bool includeSummonsWhenAll,
        int repeatCount
    ) =>
        new HealFriendlySkillStep(
            baseHeal,
            target,
            preferNonFull,
            rebirth,
            clampMax,
            baseHealFunc,
            descriptionOverride,
            storeAs,
            includeSummonsWhenAll,
            repeatCount
        );

    protected SkillStep HurtFriendly(
        int damage,
        TargetReference target = TargetReference.Self,
        bool includeSummonsWhenAll = true,
        bool ignoreBlock = false,
        [CallerArgumentExpression(nameof(damage))] string damageExpression = null
    ) =>
        new HurtFriendlySkillStep(
            damage,
            TargetValue(target),
            includeSummonsWhenAll,
            ignoreBlock,
            TuningProviderFromExpression(damageExpression)
        );

    protected SkillStep HurtHostilesWithBuffStep(
        Buff.BuffName buff,
        int damage,
        [CallerArgumentExpression(nameof(damage))] string damageExpression = null
    ) => new HurtHostilesWithBuffSkillStep(buff, TuningProviderFromExpression(damageExpression) ?? (_ => damage));

    protected SkillStep EnergyStep(
        int delta,
        [CallerArgumentExpression(nameof(delta))] string deltaExpression = null
    ) => new EnergySkillStep(TuningProviderFromExpression(deltaExpression) ?? (_ => delta));

    protected SkillStep EnergyStep(Func<Skill, int> delta) => new EnergySkillStep(delta);

    protected SkillStep DoubleEnergyStep() => new DoubleEnergySkillStep();

    protected SkillStep DrawCardsStep(
        int count,
        [CallerArgumentExpression(nameof(count))] string countExpression = null
    )
    {
        Func<Skill, int> countProvider = TuningProviderFromExpression(countExpression);
        return countProvider == null ? new DrawCardsSkillStep(count) : new DrawCardsSkillStep(countProvider);
    }

    protected SkillStep DrawCardsStep(Func<Skill, int> count, string description = null) =>
        new DrawCardsSkillStep(count, description);

    protected SkillStep DiscardCardsStep(
        int count,
        [CallerArgumentExpression(nameof(count))] string countExpression = null
    )
    {
        Func<Skill, int> countProvider = TuningProviderFromExpression(countExpression);
        return countProvider == null
            ? new DiscardCardsSkillStep(count)
            : new DiscardCardsSkillStep(countProvider);
    }

    protected SkillStep DiscardCardsStep(Func<Skill, int> count, string description = null) =>
        new DiscardCardsSkillStep(count, description);

    protected SkillStep ShuffleDiscardPileIntoDrawPileStep() =>
        new ShuffleDiscardPileIntoDrawPileSkillStep();

    protected SkillStep FilterCardStep(
        int viewCount,
        [CallerArgumentExpression(nameof(viewCount))] string viewCountExpression = null
    )
    {
        Func<Skill, int> viewCountProvider = TuningProviderFromExpression(viewCountExpression);
        return viewCountProvider == null
            ? new FilterCardSkillStep(viewCount)
            : new FilterCardSkillStep(viewCountProvider);
    }

    protected SkillStep FilterCardStep(
        Func<Skill, int> viewCount,
        string description = null
    ) => new FilterCardSkillStep(viewCount, description);

    protected SkillStep ExhaustCardsStep(
        BattleCardPileTarget pileTarget,
        int count,
        bool random = true
    ) => new ExhaustCardsSkillStep(pileTarget, count, random);

    protected SkillStep SelectDrawPileCardsToHandStep(
        int count,
        [CallerArgumentExpression(nameof(count))] string countExpression = null
    )
    {
        Func<Skill, int> countProvider = TuningProviderFromExpression(countExpression);
        return countProvider == null
            ? new SelectPileCardsToHandSkillStep(count, fromDiscardPile: false)
            : new SelectPileCardsToHandSkillStep(countProvider, fromDiscardPile: false);
    }

    protected SkillStep SelectDrawPileCardsToHandStep(
        Func<Skill, int> count,
        string description = null
    ) => new SelectPileCardsToHandSkillStep(count, fromDiscardPile: false, description);

    protected SkillStep SelectDiscardPileCardsToHandStep(
        int count,
        [CallerArgumentExpression(nameof(count))] string countExpression = null
    )
    {
        Func<Skill, int> countProvider = TuningProviderFromExpression(countExpression);
        return countProvider == null
            ? new SelectPileCardsToHandSkillStep(count, fromDiscardPile: true)
            : new SelectPileCardsToHandSkillStep(countProvider, fromDiscardPile: true);
    }

    protected SkillStep SelectDiscardPileCardsToHandStep(
        Func<Skill, int> count,
        string description = null
    ) => new SelectPileCardsToHandSkillStep(count, fromDiscardPile: true, description);

    protected SkillStep SelectCardsAddKeywordStep(
        BattleCardKeyword keyword,
        int count,
        BattleCardPileTarget pileTarget = BattleCardPileTarget.HandCards,
        TargetReference cardOwner = TargetReference.Self,
        [CallerArgumentExpression(nameof(count))] string countExpression = null
    )
    {
        Func<Skill, int> countProvider = TuningProviderFromExpression(countExpression);
        return countProvider == null
            ? new SelectCardsAddKeywordSkillStep(keyword, count, pileTarget, TargetValue(cardOwner))
            : new SelectCardsAddKeywordSkillStep(
                keyword,
                countProvider,
                pileTarget,
                TargetValue(cardOwner)
            );
    }

    protected SkillStep SelectCardsAddKeywordStep(
        BattleCardKeyword keyword,
        Func<Skill, int> count,
        BattleCardPileTarget pileTarget = BattleCardPileTarget.HandCards,
        TargetReference cardOwner = TargetReference.Self,
        string description = null
    ) =>
        new SelectCardsAddKeywordSkillStep(
            keyword,
            count,
            pileTarget,
            TargetValue(cardOwner),
            description
        );

    protected SkillStep TransformCardsStep(
        int count,
        BattleCardPileTarget pileTarget = BattleCardPileTarget.HandCards,
        TargetReference cardOwner = TargetReference.Self,
        bool random = false,
        SkillID replacementSkillId = SkillID.None,
        [CallerArgumentExpression(nameof(count))] string countExpression = null
    )
    {
        Func<Skill, int> countProvider = TuningProviderFromExpression(countExpression);
        return new TransformCardsSkillStep(
            countProvider == null ? count : 0,
            pileTarget,
            TargetValue(cardOwner),
            random,
            replacementSkillId,
            countProvider
        );
    }

    protected SkillStep TransformCardsStep(
        Func<Skill, int> count,
        BattleCardPileTarget pileTarget = BattleCardPileTarget.HandCards,
        TargetReference cardOwner = TargetReference.Self,
        bool random = false,
        SkillID replacementSkillId = SkillID.None,
        string description = null
    ) =>
        new TransformCardsSkillStep(
            0,
            pileTarget,
            TargetValue(cardOwner),
            random,
            replacementSkillId,
            count,
            description
        );

    protected SkillStep AddCardsStep(
        SkillID SkillId,
        int count,
        BattleCardPileTarget pileTarget = BattleCardPileTarget.DrawPileCards,
        TargetReference cardOwner = TargetReference.Self,
        bool random = false,
        [CallerArgumentExpression(nameof(count))] string countExpression = null
    ) =>
        new AddCardsSkillStep(
            SkillId,
            count,
            pileTarget,
            TargetValue(cardOwner),
            random,
            TuningProviderFromExpression(countExpression)
        );

    protected SkillStep AddCardsToHandStep(
        SkillID skillId,
        int count,
        TargetReference cardOwner = TargetReference.Self,
        bool random = false,
        [CallerArgumentExpression(nameof(count))] string countExpression = null
    ) =>
        new AddCardsSkillStep(
            skillId,
            count,
            BattleCardPileTarget.HandCards,
            TargetValue(cardOwner),
            random,
            TuningProviderFromExpression(countExpression)
        );

    // Friendly property / defense / utility steps
    protected SkillStep ModifyPropertyStep(
        PropertyType type,
        int value,
        TargetReference target = TargetReference.Self,
        bool includeSummonsWhenAll = false,
        [CallerArgumentExpression(nameof(value))] string valueExpression = null
    )
    {
        Func<Skill, int> valueProvider = TuningProviderFromExpression(valueExpression);
        return new ModifyFriendlyPropertySkillStep(
            type,
            valueProvider == null ? value : 0,
            TargetValue(target),
            includeSummonsWhenAll,
            valueProvider
        );
    }

    protected SkillStep ModifyPropertyStep(
        PropertyType type,
        Func<Skill, int> value,
        TargetReference target = TargetReference.Self,
        bool includeSummonsWhenAll = false
    ) =>
        new ModifyFriendlyPropertySkillStep(
            type,
            0,
            TargetValue(target),
            includeSummonsWhenAll,
            value
        );

    protected SkillStep BlockStep(
        int baseBlock = 0,
        TargetReference target = TargetReference.Self,
        int multiplier = 1,
        int clampMax = 999,
        bool describe = true,
        string descriptionPrefix = null,
        bool includeSummonsWhenAll = false,
        [CallerArgumentExpression(nameof(baseBlock))] string baseBlockExpression = null
    )
    {
        Func<Skill, int> baseBlockProvider = TuningProviderFromExpression(baseBlockExpression);
        return BlockStepCore(
            TargetValue(target),
            baseBlockProvider == null ? baseBlock : 0,
            multiplier,
            clampMax,
            describe,
            descriptionPrefix,
            includeSummonsWhenAll,
            baseBlockProvider
        );
    }

    protected SkillStep BlockStep(
        Func<Skill, int> baseBlock,
        TargetReference target = TargetReference.Self,
        int multiplier = 1,
        int clampMax = 999,
        bool describe = true,
        string descriptionPrefix = null,
        bool includeSummonsWhenAll = false
    ) =>
        BlockStepCore(
            TargetValue(target),
            0,
            multiplier,
            clampMax,
            describe,
            descriptionPrefix,
            includeSummonsWhenAll,
            baseBlock
        );

    private SkillStep BlockStepCore(
        TargetSelection target,
        int baseBlock,
        int multiplier,
        int clampMax,
        bool describe,
        string descriptionPrefix,
        bool includeSummonsWhenAll,
        Func<Skill, int> baseBlockProvider,
        bool onlyTargetedAllies = false
    ) =>
        new BlockFriendlySkillStep(
            target,
            baseBlock,
            multiplier,
            clampMax,
            describe,
            descriptionPrefix,
            includeSummonsWhenAll,
            baseBlockProvider,
            onlyTargetedAllies
        );

    protected SkillStep BlockTargetedAlliesStep(
        int baseBlock,
        [CallerArgumentExpression(nameof(baseBlock))] string baseBlockExpression = null
    ) => BlockStepCore(
        TargetValue(TargetReference.All),
        baseBlock,
        multiplier: 1,
        clampMax: 999,
        describe: true,
        descriptionPrefix: null,
        includeSummonsWhenAll: true,
        baseBlockProvider: TuningProviderFromExpression(baseBlockExpression),
        onlyTargetedAllies: true
    );

    protected SkillStep ShareAllBlockWhileInvisibleStep(
        int priorBlockGain,
        [CallerArgumentExpression(nameof(priorBlockGain))] string priorBlockGainExpression = null
    ) => new ShareAllBlockWhileInvisibleSkillStep(
        TuningProviderFromExpression(priorBlockGainExpression) ?? (_ => priorBlockGain)
    );

    private SkillStep TriggerInstalledCardsStep(
        TargetSelection target,
        bool describe = true,
        string descriptionLine = null,
        bool discardAfterTrigger = false,
        bool exhaustAfterTrigger = false,
        bool returnToHandAfterTrigger = false
    ) => new TriggerInstalledCardsSkillStep(target, describe, descriptionLine, discardAfterTrigger, exhaustAfterTrigger, returnToHandAfterTrigger);

    protected SkillStep TriggerInstalledCardsStep(
        TargetReference target,
        bool describe = true,
        string descriptionLine = null,
        bool discardAfterTrigger = false,
        bool exhaustAfterTrigger = false,
        bool returnToHandAfterTrigger = false
    ) => TriggerInstalledCardsStep(TargetValue(target), describe, descriptionLine, discardAfterTrigger, exhaustAfterTrigger, returnToHandAfterTrigger);

    protected SkillStep SwapPositionFriendlyStep(
        int relativeIndexA,
        int relativeIndexB,
        bool describe = true,
        string descriptionLine = null
    ) =>
        new SwapPositionFriendlySkillStep(
            relativeIndexA,
            relativeIndexB,
            describe,
            descriptionLine
        );

    protected SkillStep WhileStep(
        Func<int> times = null,
        Action<int> setTimes = null,
        params SkillStep[] loopSteps
    ) => new EnergyTimesWhileSkillStep(times, setTimes, loopSteps);

    protected SkillStep RepeatPerStep(
        string repeatCondition,
        Func<int> times,
        params SkillStep[] loopSteps
    ) => RepeatPerStep(repeatCondition, times, 0, loopSteps);

    protected SkillStep RepeatPerStep(
        string repeatCondition,
        Func<int> times,
        int baseTimes,
        params SkillStep[] loopSteps
    ) => new EnergyTimesWhileSkillStep(times, null, loopSteps, repeatCondition, baseTimes);

    private (Func<int> GetTimes, Action<int> SetTimes) ResolveEnergyTimesMember(
        string memberExpression
    )
    {
        string memberName = NormalizeEnergyTimesMemberName(memberExpression);
        if (string.IsNullOrWhiteSpace(memberName))
        {
            throw new InvalidOperationException("次数成员名不能为空。");
        }

        const BindingFlags flags =
            BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        for (Type current = GetType(); current != null; current = current.BaseType)
        {
            FieldInfo field = current.GetField(memberName, flags);
            if (field != null)
            {
                if (field.FieldType != typeof(int))
                {
                    throw new InvalidOperationException(
                        $"次数成员 `{memberName}` 必须是 int 字段。"
                    );
                }

                return (
                    () => (int)(field.GetValue(this) ?? 0),
                    value => field.SetValue(this, value)
                );
            }

            PropertyInfo property = current.GetProperty(memberName, flags);
            if (property != null)
            {
                if (property.PropertyType != typeof(int) || !property.CanRead || !property.CanWrite)
                {
                    throw new InvalidOperationException(
                        $"次数成员 `{memberName}` 必须是可读写的 int 属性。"
                    );
                }

                return (
                    () => (int)(property.GetValue(this) ?? 0),
                    value => property.SetValue(this, value)
                );
            }
        }

        throw new InvalidOperationException(
            $"未在 `{GetType().Name}` 上找到次数成员 `{memberExpression}`。简写仅支持当前技能实例上的 int 字段或属性。"
        );
    }

    private static string NormalizeEnergyTimesMemberName(string memberExpression)
    {
        if (string.IsNullOrWhiteSpace(memberExpression))
            return null;

        string memberName = memberExpression.Trim();
        if (memberName.StartsWith("this.", StringComparison.Ordinal))
            memberName = memberName["this.".Length..];

        return memberName;
    }

    protected SkillStep ConditionStep(
        Func<bool> condition,
        string conditionDescription,
        params SkillStep[] onPassSteps
    ) => new ConditionSkillStep(condition, conditionDescription, onPassSteps);

    protected SkillStep BranchStep(
        Func<bool> condition,
        string conditionDescription,
        SkillStep[] onPassSteps,
        SkillStep[] onFailSteps
    ) => new BranchSkillStep(condition, conditionDescription, onPassSteps, onFailSteps);

    protected SkillStep TextStep(string line) => new TextSkillStep(line);

    protected SkillStep CustomStep(
        Func<Skill, Task> execute,
        Func<Skill, IEnumerable<string>> describe,
        Func<Skill, IEnumerable<PreviewEffectEntry>> preview = null
    ) => new DelegateSkillStep(execute, describe, preview);

    private sealed class HostileAttackSkillStep : SkillStep
    {
        private readonly int _baseDamage;
        private readonly Func<Skill, int> _baseDamageFunc;
        private readonly int _powerMultiplier;
        private readonly string _prefix;
        private readonly string _suffix;
        private readonly int _times;
        private readonly int _clampMax;
        private readonly HostileTargetSelection _target;
        private readonly string _storeAs;
        private readonly Func<Character, bool> _targetCondition;
        private readonly string _conditionText;
        private readonly Action<Character[]> _onTargetsResolved;

        public HostileAttackSkillStep(
            int baseDamage,
            int powerMultiplier,
            string prefix,
            string suffix,
            int times,
            int clampMax,
            HostileTargetSelection target,
            string storeAs,
            Func<Skill, int> baseDamageFunc,
            Func<Character, bool> targetCondition,
            string conditionText,
            Action<Character[]> onTargetsResolved
        )
        {
            _baseDamage = baseDamage;
            _baseDamageFunc = baseDamageFunc;
            _powerMultiplier = powerMultiplier;
            _prefix = prefix;
            _suffix = suffix;
            _times = Math.Max(1, times);
            _clampMax = clampMax;
            _target = target;
            _storeAs = storeAs;
            _targetCondition = targetCondition;
            _conditionText = conditionText;
            _onTargetsResolved = onTargetsResolved;
        }

        public override async Task Execute(Skill skill)
        {
            Character[] targets = SelectTargets(skill);
            StoreResolvedTargets(skill, targets);
            // Capture values needed after damage, before a killed summon can be freed.
            // Preview target selection must not invoke this execution-only callback.
            _onTargetsResolved?.Invoke(targets);
            if (targets.Length == 0)
                return;

            int baseDamage = ResolveStepBaseValue(skill, _baseDamage, _baseDamageFunc);
            int damage = skill.DamageFromPower(baseDamage, _powerMultiplier, _clampMax);
            if (targets.Length == 1)
                await AttackTargetTimes(skill, targets[0], damage, _times);
            else
                await skill.AttackAreaAsync(targets, damage, _times);

            // Notify once per executed attack step, not once per hit, target or preview.
            if (skill.OwnerCharater is EnemyCharacter { IsPlayer: false, BattleNode: Battle battle } attacker)
                foreach (var ally in battle.EnemiesList)
                    if (ally != attacker && ally.State == Character.CharacterState.Normal)
                        ally.OnAllyAttack(targets[0], _target.Kind == HostileTargetSelection._Kind.All);
        }

        public override IEnumerable<string> Describe(Skill skill)
        {
            int baseDamage = ResolveStepBaseValue(skill, _baseDamage, _baseDamageFunc);
            if (!ShouldDescribeHostileAttackTarget(_target, _targetCondition))
            {
                yield return skill.DamageLine(
                    baseDamage,
                    _powerMultiplier,
                    _prefix,
                    _suffix,
                    _clampMax,
                    _times
                );
                yield break;
            }

            string damageText = skill.DamageFromPowerText(
                baseDamage,
                _powerMultiplier,
                _clampMax,
                _times
            );

            if (_targetCondition != null)
            {
                string conditionText = string.IsNullOrWhiteSpace(_conditionText)
                    ? I18n.Tr("skill.step.condition.matching", "符合条件")
                    : _conditionText;
                string targetText = HostileTargetText(_target);
                yield return I18n.Format(
                    "skill.step.hostile_damage.condition",
                    "对{condition}的{target}造成{damage}点伤害。",
                    ("condition", conditionText),
                    ("target", targetText),
                    ("damage", damageText)
                );
                yield break;
            }

            yield return I18n.Format(
                "skill.step.hostile_damage",
                "对{target}造成{damage}点伤害。",
                ("target", HostileTargetText(_target)),
                ("damage", damageText)
            );
        }

        public override IEnumerable<Character> PreviewTargets(Skill skill)
        {
            Character[] targets = SelectTargets(skill);
            StoreResolvedTargets(skill, targets);
            return targets;
        }

        public override IEnumerable<PreviewDamageEntry> PreviewDamage(
            Skill skill,
            PreviewDamageContext context
        )
        {
            int baseDamage = ResolveStepBaseValue(skill, _baseDamage, _baseDamageFunc);
            int damage = skill.DamageFromPower(baseDamage + context.AdditionalPower * _powerMultiplier,
                _powerMultiplier, _clampMax);
            Character[] targets = PreviewTargets(skill).Where(x => x != null).ToArray();
            if (targets.Length == 0)
                yield break;

            int adjustedDamage = context.PredictDamage(null, damage + context.TakeVigor());
            foreach (var target in targets)
            {
                int perHit = context.PredictDamage(target, adjustedDamage, applyAttackBuff: false);
                yield return new PreviewDamageEntry(target, perHit * _times, _times, _powerMultiplier);
            }
        }

        public override IEnumerable<PreviewEffectEntry> PreviewEffects(
            Skill skill,
            PreviewDamageContext context
        )
        {
            return PreviewDamage(skill, context).Select(entry =>
                PreviewEffectEntry.Damage(
                    entry.Target,
                    entry.Damage,
                    entry.HitCount,
                    entry.PowerMultiplier,
                    skill?.OwnerCharater,
                    PreviewHostileTargetSummary(_target, PreviewTargets(skill).Count(target => target != null), context.ForIntention)
                )
            );
        }

        private Character[] SelectTargets(Skill skill)
        {
            return skill?.ResolveHostileTargets(
                    _target,
                    _targetCondition,
                    applyTaunt: true
                )
                ?? Array.Empty<Character>();
        }

        private void StoreResolvedTargets(Skill skill, Character[] targets)
        {
            Character[] resolvedTargets = targets?.Where(x => x != null).ToArray() ?? Array.Empty<Character>();
            skill.StoreAutoAttackTargets(resolvedTargets);
            skill.StoreTarget(_storeAs, resolvedTargets.FirstOrDefault());
            skill.StoreTarget(_storeAs, resolvedTargets);
        }
    }

    private sealed class DoubleStrikeSkillStep : SkillStep
    {
        private readonly int _baseDamage;
        private readonly Func<Skill, int> _baseDamageFunc;
        private readonly int _powerMultiplier;
        private readonly string _prefix;
        private readonly string _suffix;
        private readonly int _clampMax;
        private readonly bool _includeTwoHitText;
        private readonly bool _byBehindRow;
        private readonly TargetSelection _target;
        private readonly string _storeAs;

        public DoubleStrikeSkillStep(
            int baseDamage,
            int powerMultiplier,
            string prefix,
            string suffix,
            int clampMax,
            bool includeTwoHitText,
            bool byBehindRow,
            TargetSelection target,
            string storeAs,
            Func<Skill, int> baseDamageFunc
        )
        {
            _baseDamage = baseDamage;
            _baseDamageFunc = baseDamageFunc;
            _powerMultiplier = powerMultiplier;
            _prefix = prefix;
            _suffix = suffix;
            _clampMax = clampMax;
            _includeTwoHitText = includeTwoHitText;
            _byBehindRow = byBehindRow;
            _target = target;
            _storeAs = storeAs;
        }

        public override async Task Execute(Skill skill)
        {
            int baseDamage = ResolveStepBaseValue(skill, _baseDamage, _baseDamageFunc);
            int damage = skill.DamageFromPower(baseDamage, _powerMultiplier, _clampMax);
            if (
                _target.Kind == TargetSelectionKind.DefaultRule
                && string.IsNullOrWhiteSpace(_storeAs)
            )
            {
                skill.StoreAutoAttackTarget(
                    skill.ResolveHostileTarget(_target, _byBehindRow, applyTaunt: true)
                );
                await skill.Attack(
                    damage,
                    times: 2,
                    byBehindRow: _byBehindRow,
                    delayAfterLastHit: false
                );
                return;
            }

            Character target = skill.ResolveHostileTarget(
                _target,
                _byBehindRow,
                applyTaunt: true
            );
            skill.StoreAutoAttackTarget(target);
            skill.StoreTarget(_storeAs, target);
            if (target == null)
                return;
            await AttackTargetTimes(skill, target, damage, 2);
        }

        public override IEnumerable<string> Describe(Skill skill)
        {
            if (_includeTwoHitText)
                yield return I18n.Tr("skill.step.double_strike", "二段攻击。");

            int baseDamage = ResolveStepBaseValue(skill, _baseDamage, _baseDamageFunc);
            string line = skill.DamageLine(
                baseDamage,
                _powerMultiplier,
                _prefix,
                _suffix,
                _clampMax,
                2
            );
            if (_byBehindRow && !line.Contains("后排", StringComparison.Ordinal))
                line = I18n.Format(
                    "skill.step.hostile_back_prefix",
                    "对后排目标{line}",
                    ("line", line)
                );

            yield return line;
        }

        public override IEnumerable<Character> PreviewTargets(Skill skill)
        {
            if (
                _target.Kind == TargetSelectionKind.DefaultRule
                && string.IsNullOrWhiteSpace(_storeAs)
            )
            {
                Character[] targets = PreviewHostileTargets(
                    skill,
                    maxTargets: 1,
                    byBehindRow: _byBehindRow,
                    applyTaunt: true
                ).Where(x => x != null).ToArray();
                skill.StoreAutoAttackTargets(targets);
                return targets;
            }

            Character target = skill.ResolveHostileTarget(
                _target,
                _byBehindRow,
                applyTaunt: true
            );
            skill.StoreAutoAttackTarget(target);
            skill.StoreTarget(_storeAs, target);
            return SingleTargetArray(target);
        }

        public override IEnumerable<PreviewDamageEntry> PreviewDamage(
            Skill skill,
            PreviewDamageContext context
        )
        {
            int baseDamage = ResolveStepBaseValue(skill, _baseDamage, _baseDamageFunc);
            int damage = skill.DamageFromPower(baseDamage + context.AdditionalPower * _powerMultiplier,
                _powerMultiplier, _clampMax);
            Character[] targets = PreviewTargets(skill).Where(x => x != null).ToArray();
            if (targets.Length == 0)
                yield break;

            int adjustedDamage = context.PredictDamage(null, damage + context.TakeVigor());
            int totalDamage = 0;
            for (int hit = 0; hit < 2; hit++)
                totalDamage += context.PredictDamage(
                    targets[0],
                    adjustedDamage,
                    applyAttackBuff: false
                );

            yield return new PreviewDamageEntry(targets[0], totalDamage, 2, _powerMultiplier);
        }

        public override IEnumerable<PreviewEffectEntry> PreviewEffects(
            Skill skill,
            PreviewDamageContext context
        )
        {
            return PreviewDamage(skill, context).Select(entry =>
                PreviewEffectEntry.Damage(
                    entry.Target,
                    entry.Damage,
                    entry.HitCount,
                    entry.PowerMultiplier,
                    skill?.OwnerCharater
                )
            );
        }
    }

    private sealed class LowerTargetPropertySkillStep : SkillStep
    {
        private readonly PropertyType _type;
        private readonly int _value;
        private readonly TargetSelection _singleTarget;
        private readonly HostileTargetSelection _multiTarget;
        private readonly Func<Skill, int> _valueProvider;
        private readonly bool _useSingleTarget;
        private readonly bool _permanent;
        private readonly bool _byBehindRow;

        public LowerTargetPropertySkillStep(
            PropertyType type,
            int value,
            TargetSelection target,
            bool permanent,
            bool byBehindRow,
            Func<Skill, int> valueProvider = null
        )
        {
            _type = type;
            _value = value;
            _valueProvider = valueProvider;
            _singleTarget = target;
            _multiTarget = default;
            _useSingleTarget = true;
            _permanent = permanent;
            _byBehindRow = byBehindRow;
        }

        public LowerTargetPropertySkillStep(
            PropertyType type,
            int value,
            HostileTargetSelection target,
            bool permanent,
            Func<Skill, int> valueProvider = null
        )
        {
            _type = type;
            _value = value;
            _valueProvider = valueProvider;
            _singleTarget = default;
            _multiTarget = target;
            _useSingleTarget = false;
            _permanent = permanent;
            _byBehindRow = target.ByBehindRow;
        }

        public override async Task Execute(Skill skill)
        {
            if (ShouldAbortStepExecution(skill))
                return;

            int loss = Math.Abs(ResolveStepBaseValue(skill, _value, _valueProvider));
            if (loss == 0)
                return;

            Character[] targets = _useSingleTarget
                ? skill.ResolveHostileTargets(
                    _singleTarget,
                    1,
                    _byBehindRow,
                    respectInvisible: false
                )
                : skill.ResolveHostileTargets(_multiTarget, respectInvisible: false);
            if (targets.Length == 0)
                return;

            for (int i = 0; i < targets.Length; i++)
            {
                if (ShouldAbortStepExecution(skill))
                    return;
                if (targets[i] == null)
                    continue;
                bool tryPermanent = _permanent && targets[i] is PlayerCharacter;
                int before = 0;
                if (tryPermanent)
                    before = GetPropertyValue(targets[i], _type);
                await targets[i].DescendingProperties(_type, loss, skill?.OwnerCharater);
                if (tryPermanent)
                {
                    int after = GetPropertyValue(targets[i], _type);
                    if (after != before)
                        ApplyPermanentPropertyLoss(targets[i], _type, loss);
                }
            }
        }

        public override IEnumerable<string> Describe(Skill skill)
        {
            int loss = Math.Abs(ResolveStepBaseValue(skill, _value, _valueProvider));
            if (loss == 0)
                yield break;

            string loseText = LosePropertyText(_type, loss);
            string targetText = _useSingleTarget
                ? HostileTargetText(_singleTarget, 1, _byBehindRow)
                : HostileTargetText(_multiTarget);

            yield return I18n.Format(
                "skill.step.lower_target_property",
                "下降{target}{loss}{permanent}。",
                ("target", targetText),
                ("loss", loseText),
                ("permanent", PermanentTag())
            );
        }

        public override IEnumerable<Character> PreviewTargets(Skill skill)
        {
            if (Math.Abs(ResolveStepBaseValue(skill, _value, _valueProvider)) == 0)
                return Array.Empty<Character>();

            return _useSingleTarget
                ? skill.ResolveHostileTargets(
                    _singleTarget,
                    1,
                    _byBehindRow,
                    respectInvisible: false
                )
                : skill.ResolveHostileTargets(_multiTarget, respectInvisible: false);
        }

        public override IEnumerable<Character> PreviewHostileDebuffTargets(Skill skill)
        {
            return PreviewTargets(skill);
        }

        public override IEnumerable<PreviewEffectEntry> PreviewEffects(
            Skill skill,
            PreviewDamageContext context
        )
        {
            int loss = Math.Abs(ResolveStepBaseValue(skill, _value, _valueProvider));
            if (loss == 0)
                return Array.Empty<PreviewEffectEntry>();

            return PreviewTargets(skill)
                .Where(target => target != null)
                .Select(target =>
                    PreviewEffectEntry.Property(target, _type, -loss, skill?.OwnerCharater)
                );
        }

        private string PermanentTag()
        {
            return _permanent ? I18n.Tr("skill.step.permanent_tag", "(永久)") : string.Empty;
        }
    }

    private static void ApplyPermanentPropertyLoss(Character target, PropertyType type, int loss)
    {
        if (loss <= 0)
            return;

        if (target is not PlayerCharacter player)
            return;

        if (player.PersistentRoster == null || player.PersistentRoster.Length == 0)
            return;

        int index = player.CharacterIndex;
        if (index < 0 || index >= player.PersistentRoster.Length)
            return;

        PlayerInfoStructure info = player.PersistentRoster[index];
        switch (type)
        {
            case PropertyType.Power:
                info.Power -= loss;
                break;
            case PropertyType.Survivability:
                info.Survivability -= loss;
                break;
            case PropertyType.MaxLife:
                return;
            default:
                return;
        }
        player.PersistentRoster[index] = info;
    }

    private static int GetPropertyValue(Character target, PropertyType type)
    {
        if (target == null)
            return 0;

        return type switch
        {
            PropertyType.Power => target.BattlePower,
            PropertyType.Survivability => target.BattleSurvivability,
            PropertyType.MaxLife => target.BattleMaxLife,
            _ => 0,
        };
    }

    internal static bool TryApplyBuffToTarget(
        Buff.BuffName buffName,
        Character target,
        int stacks,
        Character source = null
    )
    {
        if (target == null || stacks == 0)
            return false;

        switch (buffName)
        {
            case Buff.BuffName.Explosion:
            case Buff.BuffName.RebirthI:
                DyingBuff.BuffAdd(buffName, target, stacks, source);
                return true;
            case Buff.BuffName.DamageImmune:
            case Buff.BuffName.Vulnerable:
            case Buff.BuffName.Taunt:
            case Buff.BuffName.Thorn:
            case Buff.BuffName.AutoArmor:
                HurtBuff.BuffAdd(buffName, target, stacks, source);
                return true;
            case Buff.BuffName.Weaken:
            case Buff.BuffName.Shadow:
            case Buff.BuffName.Vigor:
            case Buff.BuffName.CursePower:
                AttackBuff.BuffAdd(buffName, target, stacks, source);
                return true;
            case Buff.BuffName.Stun:
            case Buff.BuffName.Echo:
            case Buff.BuffName.Fear:
                SkillBuff.BuffAdd(buffName, target, stacks, source);
                return true;
            case Buff.BuffName.Pursuit:
            case Buff.BuffName.Disaster:
            case Buff.BuffName.Demon:
            case Buff.BuffName.Void:
            case Buff.BuffName.Sanctuary:
            case Buff.BuffName.NoDraw:
            case Buff.BuffName.Frail:
                EndActionBuff.BuffAdd(buffName, target, stacks, source);
                return true;
            case Buff.BuffName.Invisible:
            case Buff.BuffName.EternalDark:
            case Buff.BuffName.Swift:
            case Buff.BuffName.Barricade:
            case Buff.BuffName.Afterimage:
            case Buff.BuffName.Divinity:
            case Buff.BuffName.NextEnergy:
            case Buff.BuffName.Prediction:
            case Buff.BuffName.Broken:
                StartActionBuff.BuffAdd(buffName, target, stacks, source);
                return true;
            case Buff.BuffName.DebuffImmunity:
            case Buff.BuffName.ExtraPower:
            case Buff.BuffName.ExtraSurvivability:
            case Buff.BuffName.ExtraDraw:
            case Buff.BuffName.Source:
            case Buff.BuffName.EnergyStorage:
            case Buff.BuffName.Beacon:
            case Buff.BuffName.WeakeningField:
            case Buff.BuffName.VulnerabilityMastery:
            case Buff.BuffName.ExhaustShield:
            case Buff.BuffName.Foresight:
            case Buff.BuffName.Recycling:
            case Buff.BuffName.Search:
                SpecialBuff.BuffAdd(buffName, target, stacks, source);
                return true;
            default:
                return false;
        }
    }

    private static string RelativeFriendlyTargetText(int index)
    {
        return index switch
        {
            0 => "自己",
            -1 => "上一位队友",
            1 => "下一位队友",
            > 1 => $"下{index}位队友",
            _ => $"上{-index}位队友",
        };
    }

    private static string FriendlyTargetText(TargetSelection target)
    {
        return target.Kind switch
        {
            TargetSelectionKind.Stored => StoredTargetText(target.StoredKey),
            TargetSelectionKind.Relative => RelativeFriendlyTargetText(target.RelativeIndex),
            TargetSelectionKind.Absolute => target.ExcludeSelf
                && target.AbsoluteSelector == AbsoluteFriendlySelector.All
                    ? I18n.Tr("skill.step.target.other_allies", "其他己方角色")
                    : AbsoluteFriendlySelectorText(target.AbsoluteSelector),
            TargetSelectionKind.ManualFriendly => target.ExcludeSelf
                ? I18n.Tr(
                    "skill.step.target.selected_other_ally",
                    "选择的其他己方角色"
                )
                : I18n.Tr("skill.step.target.selected_ally", "选择的己方角色"),
            _ => RelativeFriendlyTargetText(0),
        };
    }

    private static bool IsSelfFriendlyTarget(TargetSelection target) =>
        target.Kind == TargetSelectionKind.Relative && target.RelativeIndex == 0;

    private static bool IsManualFriendlyTarget(TargetSelection target) =>
        target.Kind == TargetSelectionKind.ManualFriendly;

    private static bool IsImplicitSelfFriendlyTarget(TargetSelection target) =>
        target.Kind == TargetSelectionKind.DefaultRule || IsSelfFriendlyTarget(target);

    private static string FriendlyTargetTextForDescription(TargetSelection target) =>
        IsSelfFriendlyTarget(target)
            ? I18n.Tr("skill.step.target.current_character", "当前角色")
            : FriendlyTargetText(target);

    private static string FormatBracketedDescriptionLines(IEnumerable<string> rawLines)
    {
        string[] lines = rawLines?.Where(line => !string.IsNullOrWhiteSpace(line)).ToArray()
            ?? Array.Empty<string>();
        if (lines.Length == 0)
            return string.Empty;

        string Bracket(string mark) =>
            $"[color=#ffb347][font_size=18]{mark}[/font_size][/color]";

        var formatted = new List<string>(lines.Length);
        for (int i = 0; i < lines.Length; i++)
        {
            string line = lines[i];
            if (i == 0)
                line = $"{Bracket("「")}{line}";
            if (i == lines.Length - 1)
                line = $"{line}{Bracket("」")}";
            formatted.Add(line);
        }

        return string.Join("\n", formatted);
    }

    private static string RelativeFriendlyTargetTextForDescription(int index)
    {
        return index switch
        {
            0 => I18n.Tr("skill.step.target.current_character", "当前角色"),
            -1 => I18n.Tr("skill.step.target.previous_ally", "上一位队友"),
            1 => I18n.Tr("skill.step.target.next_ally", "下一位队友"),
            > 1 => I18n.Format(
                "skill.step.target.next_ally_n",
                "下{count}位队友",
                ("count", index)
            ),
            _ => I18n.Format(
                "skill.step.target.previous_ally_n",
                "上{count}位队友",
                ("count", -index)
            ),
        };
    }

    private static Character[] GetAllHostileWithOrder(
        Skill skill,
        bool dyingFilter,
        bool applyTaunt = false,
        bool respectInvisible = true
    )
    {
        if (skill?.OwnerCharater?.BattleNode == null)
            return Array.Empty<Character>();

        return skill.GetHostileTargetsInTeamOrder(
            dyingFilter,
            returnDummyWhenEmpty: false,
            applyTaunt: applyTaunt,
            respectInvisible: respectInvisible
        );
    }

    private static async Task ApplyPropertyDelta(
        Character target,
        PropertyType type,
        int value,
        Character source = null
    )
    {
        if (target == null || value == 0)
            return;

        if (value > 0)
            await target.IncreaseProperties(type, value, source);
        else
            await target.DescendingProperties(type, -value, source);
    }

    private static bool ShouldAbortStepExecution(Skill skill)
    {
        if (skill == null)
            return true;

        if (skill._stopRemainingPlanExecution)
            return true;

        if (skill.OwnerCharater != null && !GodotObject.IsInstanceValid(skill.OwnerCharater)) {
            skill._stopRemainingPlanExecution = true;
            return true;
        }

        if (skill.OwnerCharater?.State == Character.CharacterState.Dying)
        {
            skill._stopRemainingPlanExecution = true;
            return true;
        }

        if (skill.OwnerCharater?.BattleNode?.ShouldAbortSkillResolution() == true)
        {
            skill._stopRemainingPlanExecution = true;
            return true;
        }

        return false;
    }

    private static int ResolveStepBaseValue(
        Skill skill,
        int fixedValue,
        Func<Skill, int> valueProvider
    ) => valueProvider?.Invoke(skill) ?? fixedValue;

    private static int ResolveFriendlyHealAmount(int baseHeal, Character target, int clampMax)
    {
        return Math.Clamp(baseHeal, 0, clampMax);
    }

    private static string FriendlyHealAmountText(
        Skill skill,
        TargetSelection target,
        int baseHeal,
        int clampMax,
        bool preferNonFull = false,
        bool rebirth = false,
        bool includeSummonsWhenAll = false
    )
    {
        Character resolvedTarget = ResolveFriendlyDescriptionTarget(
            skill,
            target,
            preferNonFull,
            rebirth,
            includeSummonsWhenAll
        );
        return ResolveFriendlyHealAmount(baseHeal, resolvedTarget, clampMax).ToString();
    }

    private static Character ResolveFriendlyDescriptionTarget(
        Skill skill,
        TargetSelection target,
        bool preferNonFull,
        bool rebirth,
        bool includeSummonsWhenAll
    )
    {
        if (skill?.OwnerCharater == null || skill.OwnerCharater.BattleNode == null)
            return null;

        Character[] targets = skill.ResolveFriendlyTargets(
            target,
            !rebirth,
            preferNonFull,
            rebirth,
            includeSummonsWhenAll
        );
        return targets.FirstOrDefault(character => character != null);
    }

    private static string AppendRepeatSuffix(string line, int repeatCount)
    {
        if (repeatCount <= 1)
            return line;

        return line
            + I18n.Format(
                "skill.step.repeat_suffix",
                "(重复{count}次)",
                ("count", repeatCount)
            );
    }

    private static PlayerCharacter ResolveCardPileOwner(Character target)
    {
        if (target is PlayerCharacter player)
            return player;

        if (target is SummonCharacter summon)
        {
            if (summon.Summoner is PlayerCharacter summoner)
                return summoner;

            if (summon.LastSummoner is PlayerCharacter lastSummoner)
                return lastSummoner;
        }

        return null;
    }

    private static string PropertyDeltaActionText(PropertyType type, int value)
    {
        int amount = Math.Abs(value);
        string propertyText = $"{amount}{GetColoredPropertyLabel(type)}";
        return value >= 0
            ? I18n.Format(
                "skill.step.property.increase",
                "增加{property}",
                ("property", propertyText)
            )
            : I18n.Format(
                "skill.step.property.decrease",
                "减少{property}",
                ("property", propertyText)
            );
    }

    private static string HostileTargetText(
        TargetSelection target,
        int maxTargets,
        bool byBehindRow
    )
    {
        if (target.UsesStoredTarget)
            return StoredTargetText(target.StoredKey);

        if (maxTargets == 1)
            return byBehindRow
                ? I18n.Tr("skill.step.target.hostile_back", "后排目标")
                : I18n.Tr("skill.step.target.hostile", "目标");
        if (maxTargets <= 0)
            return I18n.Tr("skill.step.target.all_hit", "所有命中目标");

        return I18n.Tr("skill.step.target.all_hit", "所有命中目标");
    }

    private static bool ShouldDescribeHostileAttackTarget(
        HostileTargetSelection target,
        Func<Character, bool> targetCondition
    )
    {
        if (targetCondition != null)
            return true;

        return target.Kind switch
        {
            HostileTargetSelection._Kind.Ordered =>
                target.MaxTargets != 1 || target.ByBehindRow,
            HostileTargetSelection._Kind.All => true,
            _ => true,
        };
    }

    private static string HostileTargetText(HostileTargetSelection target)
    {
        return target.Kind switch
        {
            HostileTargetSelection._Kind.Manual => I18n.Tr("skill.step.target.manual_hostile", "选定的敌方目标"),
            HostileTargetSelection._Kind.Stored => StoredTargetText(target.StoredKey),
            HostileTargetSelection._Kind.Ordered => target.ByBehindRow
                ? I18n.Tr("skill.step.target.hostile_back", "后排目标")
                : I18n.Tr("skill.step.target.hostile", "目标"),
            HostileTargetSelection._Kind.Random => target.ByBehindRow
                ? I18n.Tr("skill.step.target.random_hostile_back", "随机1名后排目标")
                : I18n.Tr("skill.step.target.random_hostile", "随机1名目标"),
            HostileTargetSelection._Kind.PreviewableRandom => target.ByBehindRow
                ? I18n.Tr("skill.step.target.previewable_random_hostile_back", "随机1名后排目标")
                : I18n.Tr("skill.step.target.previewable_random_hostile", "随机1名目标"),
            HostileTargetSelection._Kind.All => I18n.Tr(
                "skill.step.target.all_hostile",
                "所有目标"
            ),
            _ => I18n.Tr("skill.step.target.hostile", "目标"),
        };
    }

    private static string PreviewHostileTargetSummary(
        HostileTargetSelection target,
        int resolvedTargetCount,
        bool forIntention = false
    )
    {
        int count = Math.Max(0, resolvedTargetCount);
        if (forIntention && count > 0)
        {
            if (target.Kind is HostileTargetSelection._Kind.Random or HostileTargetSelection._Kind.PreviewableRandom)
                return I18n.Tr("ui.intent.random_targets", "随机目标");
            if (target.Kind == HostileTargetSelection._Kind.Ordered && count > 1)
                return I18n.Tr("ui.intent.multiple_targets", "多个目标");
        }
        return target.Kind switch
        {
            HostileTargetSelection._Kind.Ordered when count > 1 =>
                I18n.Format("skill.preview.target_count", "{count}个", ("count", count)),
            HostileTargetSelection._Kind.Random when count > 0 =>
                I18n.Format("skill.preview.random_target_count", "随机{count}个", ("count", count)),
            HostileTargetSelection._Kind.PreviewableRandom when count > 0 =>
                I18n.Format("skill.preview.random_target_count", "随机{count}个", ("count", count)),
            HostileTargetSelection._Kind.All when count > 0 =>
                I18n.Tr("skill.preview.all_targets", "所有目标"),
            _ => string.Empty,
        };
    }

    private static string StoredTargetText(string storedKey)
    {
        if (string.IsNullOrWhiteSpace(storedKey))
            return I18n.Tr("skill.step.target.hostile", "目标");

        if (string.Equals(storedKey, BuiltinAttackTargetKey, StringComparison.Ordinal))
            return I18n.Tr("skill.target_ref.attack", "攻击目标");
        if (string.Equals(storedKey, BuiltinHealTargetKey, StringComparison.Ordinal))
            return I18n.Tr("skill.target_ref.heal", "治疗目标");

        return I18n.Tr($"skill.target_ref.{storedKey}", storedKey);
    }

    private static string AbsoluteFriendlySelectorText(AbsoluteFriendlySelector selector)
    {
        return selector switch
        {
            AbsoluteFriendlySelector.FrontMost => I18n.Tr(
                "skill.step.target.frontmost_ally",
                "站位最前队友"
            ),
            AbsoluteFriendlySelector.BackMost => I18n.Tr(
                "skill.step.target.backmost_ally",
                "站位最后队友"
            ),
            AbsoluteFriendlySelector.LowestLife => I18n.Tr(
                "skill.step.target.lowest_life_ally",
                "生命最少队友"
            ),
            AbsoluteFriendlySelector.All => I18n.Tr("skill.step.target.all_allies", "友方全阵"),
            _ => I18n.Tr("skill.step.target.ally", "队友"),
        };
    }

    private static Character SelectAbsoluteFriendlyTarget(
        Skill skill,
        AbsoluteFriendlySelector selector,
        bool preferNonFull,
        bool rebirth,
        ISet<Character> excludedTargets = null
    )
    {
        if (skill?.OwnerCharater?.BattleNode == null)
            return null;

        Character[] allies = skill
            .GetAllAllyWithOrder(false)
            .Where(x => x != null && (excludedTargets == null || !excludedTargets.Contains(x)))
            .ToArray();
        if (allies.Length == 0)
            return null;

        Character PickBySelector(IEnumerable<Character> source)
        {
            var list = source?.Where(x => x != null).ToArray() ?? Array.Empty<Character>();
            if (list.Length == 0)
                return null;

            return selector switch
            {
                AbsoluteFriendlySelector.FrontMost => list.OrderBy(x => x.PositionIndex)
                    .FirstOrDefault(),
                AbsoluteFriendlySelector.BackMost => list.OrderByDescending(x => x.PositionIndex)
                    .FirstOrDefault(),
                AbsoluteFriendlySelector.LowestLife => list.OrderBy(x => x.Life)
                    .ThenBy(x => x.PositionIndex)
                    .FirstOrDefault(),
                AbsoluteFriendlySelector.All => list.OrderBy(x => x.PositionIndex).FirstOrDefault(),
                _ => list.OrderBy(x => x.PositionIndex).FirstOrDefault(),
            };
        }

        if (rebirth)
            return PickBySelector(allies);

        var normal = allies.Where(x => x.State != Character.CharacterState.Dying);

        if (preferNonFull)
        {
            var nonFull = normal.Where(x => x.Life < x.BattleMaxLife);
            var nonFullTarget = PickBySelector(nonFull);
            if (nonFullTarget != null)
                return nonFullTarget;
        }

        var fallback = rebirth ? allies : normal;
        var fallbackTarget = PickBySelector(fallback);
        if (fallbackTarget != null)
            return fallbackTarget;

        return PickBySelector(allies);
    }

    private static Character[] SingleTargetArray(Character target)
    {
        return target == null ? Array.Empty<Character>() : [target];
    }

    private static Character[] SelectFriendlyTargets(
        Skill skill,
        AbsoluteFriendlySelector selector,
        bool dyingFilter,
        bool preferNonFull,
        bool rebirth,
        bool includeSummonsWhenAll,
        bool excludeSelf = false
    )
    {
        if (selector == AbsoluteFriendlySelector.All)
        {
            if (skill?.OwnerCharater?.BattleNode == null)
                return Array.Empty<Character>();

            return skill
                .GetAllAllyWithOrder(dyingFilter, includeSummons: includeSummonsWhenAll)
                .Where(x => x != null && (!excludeSelf || x != skill.OwnerCharater))
                .ToArray();
        }

        return SingleTargetArray(
            SelectAbsoluteFriendlyTarget(
                skill,
                selector,
                preferNonFull,
                rebirth,
                excludeSelf ? new HashSet<Character> { skill?.OwnerCharater } : null
            )
        );
    }

    private static SummonCharacter[] GetOwnedSummons(Skill skill, bool dyingFilter = true)
    {
        if (skill?.OwnerCharater?.Summons == null)
            return Array.Empty<SummonCharacter>();

        return skill
            .OwnerCharater.Summons.Where(x =>
                x != null
                && GodotObject.IsInstanceValid(x)
                && (!dyingFilter || x.State != Character.CharacterState.Dying)
            )
            .OrderBy(x => x.PositionIndex)
            .ToArray();
    }

    private static SummonCharacter[] SelectOwnedSummons(
        Skill skill,
        int count,
        bool dyingFilter = true
    )
    {
        SummonCharacter[] summons = GetOwnedSummons(skill, dyingFilter);
        if (summons.Length == 0)
            return Array.Empty<SummonCharacter>();

        if (count == 0)
            return summons;

        int safeCount = Math.Min(Math.Abs(count), summons.Length);
        if (count > 0)
            return summons.Take(safeCount).ToArray();

        return summons.Skip(summons.Length - safeCount).ToArray();
    }

    private static string SummonSelectionText(int count)
    {
        if (count == 0)
            return I18n.Tr("skill.step.target.all_summons", "全部召唤物");
        if (count > 0)
            return I18n.Format(
                "skill.step.target.front_summons",
                "最前{count}个召唤物",
                ("count", count)
            );

        return I18n.Format(
            "skill.step.target.back_summons",
            "最后{count}个召唤物",
            ("count", -count)
        );
    }

    private static string SummonPositionModeText(SummonPositionMode positionMode)
    {
        return positionMode switch
        {
            SummonPositionMode.Next => I18n.Tr(
                "skill.step.target.next_empty_slot",
                "自身后一格起向后寻找空位"
            ),
            SummonPositionMode.Previous => I18n.Tr(
                "skill.step.target.previous_empty_slot",
                "自身前一格起向前寻找空位"
            ),
            SummonPositionMode.Random => I18n.Tr(
                "skill.step.target.random_empty_slot",
                "随机空位"
            ),
            SummonPositionMode.RandomHasEnemy => I18n.Tr(
                "skill.step.target.random_enemy_row_empty_slot",
                "有敌人的横排随机空位"
            ),
            _ => I18n.Tr("skill.step.target.random_empty_slot", "随机空位"),
        };
    }

    private sealed class ApplyBuffHostileSkillStep : SkillStep
    {
        private readonly Buff.BuffName _buffName;
        private readonly int _stacks;
        private readonly HostileTargetSelection _hostileTarget;
        private readonly TargetSelection _targetReference;
        private readonly Func<Skill, int> _stacksFunc;
        private readonly bool _hideDescription;

        public ApplyBuffHostileSkillStep(
            Buff.BuffName buffName,
            int stacks,
            HostileTargetSelection target,
            Func<Skill, int> stacksFunc = null,
            bool hideDescription = false
        )
        {
            _buffName = buffName;
            _stacks = stacks;
            _hostileTarget = target;
            _targetReference = default;
            _stacksFunc = stacksFunc;
            _hideDescription = hideDescription;
        }

        public ApplyBuffHostileSkillStep(
            Buff.BuffName buffName,
            int stacks,
            TargetSelection target,
            Func<Skill, int> stacksFunc = null,
            bool hideDescription = false
        )
        {
            _buffName = buffName;
            _stacks = stacks;
            _hostileTarget = default;
            _targetReference = target;
            _stacksFunc = stacksFunc;
            _hideDescription = hideDescription;
        }

        internal int ResolveStacks(Skill skill)
        {
            if (_buffName == Buff.BuffName.Frail
                && skill?.OwnerCharater is EnemyCharacter { Registry: { CanApplyFrail: false } })
                return 0;

            return ResolveStepBaseValue(skill, _stacks, _stacksFunc);
        }

        public override async Task Execute(Skill skill)
        {
            int stacks = ResolveStacks(skill);
            if (stacks == 0)
                return;

            Character[] targets = ResolveTargets(skill);
            for (int i = 0; i < targets.Length; i++)
            {
                Character target = targets[i];
                await ExecuteTargetEffectAsync(skill, target, () => {
                    TryApplyBuffToTarget(_buffName, target, stacks, skill?.OwnerCharater);
                    return Task.CompletedTask;
                });
            }

        }

        public override IEnumerable<string> Describe(Skill skill)
        {
            if (_hideDescription)
                yield break;

            int stacks = ResolveStacks(skill);
            if (stacks == 0)
                yield break;

            string stacksText = BuffStacksText(_buffName, stacks);
            string targetText = _targetReference.UsesStoredTarget
                ? StoredTargetText(_targetReference.StoredKey)
                : HostileTargetText(_hostileTarget);
            yield return I18n.Format(
                "skill.step.apply_buff_hostile",
                "使{target}获得{stacks}。",
                ("target", targetText),
                ("stacks", stacksText)
            );
        }

        public override IEnumerable<Character> PreviewTargets(Skill skill)
        {
            return ResolveStacks(skill) == 0 ? Array.Empty<Character>() : ResolveTargets(skill);
        }

        public override IEnumerable<Character> PreviewHostileDebuffTargets(Skill skill)
        {
            return PreviewTargets(skill);
        }

        public override IEnumerable<PreviewEffectEntry> PreviewEffects(
            Skill skill,
            PreviewDamageContext context
        )
        {
            int stacks = ResolveStacks(skill);
            if (stacks == 0)
                return Array.Empty<PreviewEffectEntry>();

            return PreviewTargets(skill)
                .Where(target => target != null)
                .Select(target =>
                    PreviewEffectEntry.Buff(target, _buffName, stacks, skill?.OwnerCharater)
                );
        }

        private Character[] ResolveTargets(Skill skill)
        {
            if (_targetReference.Kind == TargetSelectionKind.StoredArray)
            {
                Character dummy = skill?.OwnerCharater?.BattleNode?.dummy;
                return skill
                    .GetStoredTargetArray(_targetReference.StoredKey)
                    .Where(x =>
                        x != null && x != dummy && skill.IsAllowedHostileTarget(x)
                    )
                    .ToArray();
            }

            if (_targetReference.Kind == TargetSelectionKind.Stored)
            {
                Character stored = skill.GetStoredTarget(_targetReference.StoredKey);
                if (
                    stored == null
                    || stored == skill?.OwnerCharater?.BattleNode?.dummy
                    || !skill.IsAllowedHostileTarget(stored)
                )
                {
                    return Array.Empty<Character>();
                }

                return [stored];
            }

            return skill.ResolveHostileTargets(_hostileTarget, respectInvisible: false);
        }
    }

    private sealed class SummonSkillStep : SkillStep
    {
        private readonly SummonPositionMode _positionMode;
        private readonly PackedScene _summonScene;

        /// <param name="positionMode">召唤位置规则。</param>
        /// <param name="summonScene">用于生成召唤物实例的 PackedScene，要求实例类型为 SummonCharacter。</param>
        public SummonSkillStep(SummonPositionMode positionMode, PackedScene summonScene)
        {
            _positionMode = positionMode;
            _summonScene = summonScene;
        }

        public override Task Execute(Skill skill)
        {
            if (skill?.OwnerCharater?.BattleNode == null || _summonScene == null)
                return Task.CompletedTask;

            Node instance = _summonScene.Instantiate();
            if (instance is not SummonCharacter summon)
            {
                instance?.Free();
                return Task.CompletedTask;
            }

            skill.OwnerCharater.BattleNode.AddSummon(summon, skill.OwnerCharater, _positionMode);
            return Task.CompletedTask;
        }

        public override IEnumerable<string> Describe(Skill skill)
        {
            yield return I18n.Format(
                "skill.step.summon",
                "在{slot}召唤1个召唤物。",
                ("slot", SummonPositionModeText(_positionMode))
            );
        }
    }

    private sealed class ApplyBuffSummonsSkillStep : SkillStep
    {
        private readonly Buff.BuffName _buffName;
        private readonly int _stacks;
        private readonly int _count;
        private readonly Func<Skill, int> _stacksFunc;

        public ApplyBuffSummonsSkillStep(
            Buff.BuffName buffName,
            int stacks,
            int count,
            Func<Skill, int> stacksFunc = null
        )
        {
            _buffName = buffName;
            _stacks = stacks;
            _count = count;
            _stacksFunc = stacksFunc;
        }

        public override async Task Execute(Skill skill)
        {
            int stacks = ResolveStepBaseValue(skill, _stacks, _stacksFunc);
            SummonCharacter[] targets = SelectOwnedSummons(skill, _count);
            for (int i = 0; i < targets.Length; i++)
            {
                Character target = targets[i];
                await ExecuteTargetEffectAsync(skill, target, () => {
                    TryApplyBuffToTarget(_buffName, target, stacks, skill?.OwnerCharater);
                    return Task.CompletedTask;
                });
            }

        }

        public override IEnumerable<string> Describe(Skill skill)
        {
            string targetText = SummonSelectionText(_count);
            int stacks = ResolveStepBaseValue(skill, _stacks, _stacksFunc);
            string stacksText = BuffStacksText(_buffName, stacks);
            yield return I18n.Format(
                "skill.step.apply_buff_target",
                "使{target}获得{stacks}。",
                ("target", targetText),
                ("stacks", stacksText)
            );
        }

        public override IEnumerable<Character> PreviewTargets(Skill skill)
        {
            int stacks = ResolveStepBaseValue(skill, _stacks, _stacksFunc);
            if (stacks == 0)
                return Array.Empty<Character>();

            return SelectOwnedSummons(skill, _count);
        }

        public override IEnumerable<PreviewEffectEntry> PreviewEffects(
            Skill skill,
            PreviewDamageContext context
        )
        {
            int stacks = ResolveStepBaseValue(skill, _stacks, _stacksFunc);
            if (stacks == 0)
                return Array.Empty<PreviewEffectEntry>();

            return SelectOwnedSummons(skill, _count)
                .Where(target => target != null)
                .Select(target =>
                    PreviewEffectEntry.Buff(target, _buffName, stacks, skill?.OwnerCharater)
                );
        }
    }

    private sealed class ApplyBuffFriendlySkillStep : SkillStep
    {
        private readonly Buff.BuffName _buffName;
        private readonly int _stacks;
        private readonly TargetSelection _target;
        private readonly bool _includeSummonsWhenAll;
        private readonly Func<Skill, int> _stacksFunc;
        private readonly bool _hideDescription;

        public ApplyBuffFriendlySkillStep(
            Buff.BuffName buffName,
            int stacks,
            TargetSelection target,
            bool includeSummonsWhenAll,
            Func<Skill, int> stacksFunc = null,
            bool hideDescription = false
        )
        {
            _buffName = buffName;
            _stacks = stacks;
            _target = target;
            _includeSummonsWhenAll = includeSummonsWhenAll;
            _stacksFunc = stacksFunc;
            _hideDescription = hideDescription;
        }

        public override async Task Execute(Skill skill)
        {
            int stacks = ResolveStepBaseValue(skill, _stacks, _stacksFunc);
            Character[] targets = skill.ResolveFriendlyTargets(
                _target,
                dyingFilter: true,
                includeSummonsWhenAll: _includeSummonsWhenAll
            );
            for (int i = 0; i < targets.Length; i++)
            {
                Character target = targets[i];
                await ExecuteTargetEffectAsync(skill, target, () => {
                    TryApplyBuffToTarget(_buffName, target, stacks, skill?.OwnerCharater);
                    return Task.CompletedTask;
                });
            }

        }

        public override IEnumerable<string> Describe(Skill skill)
        {
            if (_hideDescription)
                yield break;

            string targetText = FriendlyTargetTextForDescription(_target);
            int stacks = ResolveStepBaseValue(skill, _stacks, _stacksFunc);
            string stacksText = BuffStacksText(_buffName, stacks);
            if (IsSelfFriendlyTarget(_target))
                yield return I18n.Format(
                    "skill.step.gain_buff_self",
                    "获得{stacks}。",
                    ("stacks", stacksText)
                );
            else
                yield return I18n.Format(
                    "skill.step.apply_buff_target",
                    "使{target}获得{stacks}。",
                    ("target", targetText),
                    ("stacks", stacksText)
                );
        }

        public bool TryDescribeWith(Skill skill, ApplyBuffFriendlySkillStep other, out string line)
        {
            line = null;
            if (_hideDescription || other._hideDescription || _buffName != other._buffName
                || _target.Kind != TargetSelectionKind.Relative
                || other._target.Kind != TargetSelectionKind.Relative
                || Math.Abs(_target.RelativeIndex) != 1
                || other._target.RelativeIndex != -_target.RelativeIndex)
                return false;

            int stacks = ResolveStepBaseValue(skill, _stacks, _stacksFunc);
            if (stacks != ResolveStepBaseValue(skill, other._stacks, other._stacksFunc))
                return false;

            line = I18n.Format(
                "skill.step.apply_buff_adjacent_allies",
                "使上一位和下一位队友各获得{stacks}。",
                ("stacks", BuffStacksText(_buffName, stacks))
            );
            return true;
        }

        public override IEnumerable<Character> PreviewTargets(Skill skill)
        {
            return skill.ResolveFriendlyTargets(
                _target,
                dyingFilter: true,
                includeSummonsWhenAll: _includeSummonsWhenAll
            );
        }

        public override IEnumerable<PreviewEffectEntry> PreviewEffects(
            Skill skill,
            PreviewDamageContext context
        )
        {
            int stacks = ResolveStepBaseValue(skill, _stacks, _stacksFunc);
            if (stacks == 0)
                return Array.Empty<PreviewEffectEntry>();

            return PreviewTargets(skill)
                .Where(target => target != null)
                .Select(target =>
                    PreviewEffectEntry.Buff(target, _buffName, stacks, skill?.OwnerCharater)
                );
        }
    }

    private sealed class HurtHostilesWithBuffSkillStep(Buff.BuffName buff, Func<Skill, int> damage) : SkillStep
    {
        public override async Task Execute(Skill skill)
        {
            int amount = damage(skill);
            if (amount <= 0)
                return;

            foreach (Character target in PreviewTargets(skill).ToArray())
            {
                if (ShouldAbortStepExecution(skill))
                    break;
                if (GodotObject.IsInstanceValid(target) && target.State != Character.CharacterState.Dying)
                    await target.GetHurt(amount, skill.OwnerCharater, Character.DamageKind.Other);
            }
        }

        public override IEnumerable<string> Describe(Skill skill)
        {
            yield return I18n.Format(
                "skill.step.hurt.enemies_with_buff",
                "所有拥有{buff}的敌人受到{damage}点伤害。",
                ("buff", Buff.GetBuffDisplayName(buff)),
                ("damage", damage(skill))
            );
        }

        public override IEnumerable<Character> PreviewTargets(Skill skill)
        {
            Character owner = skill?.OwnerCharater;
            if (owner?.BattleNode is not Battle battle)
                return Array.Empty<Character>();

            if (skill._actionPreview is ActionPreviewContext simulation)
                return simulation.HostileTargets(owner, behind: false, taunt: false, invisible: false)
                    .Where(target => simulation.HasHurtBuff(target, buff));

            return battle.GetTeamCharacters(!owner.IsPlayer, includeSummons: true)
                .Where(target => target != null && GodotObject.IsInstanceValid(target) && target != battle.dummy
                    && target.State != Character.CharacterState.Dying && target.Life > 0
                    && target.HurtBuffs?.Any(active => active != null && active.ThisBuffName == buff
                        && active.Stack > 0) == true)
                .OrderBy(target => target.PositionIndex);
        }

        public override IEnumerable<PreviewDamageEntry> PreviewDamage(Skill skill, PreviewDamageContext context) =>
            PreviewTargets(skill).Select(target => new PreviewDamageEntry(target, damage(skill), 1, 0));

        public override IEnumerable<PreviewEffectEntry> PreviewEffects(Skill skill, PreviewDamageContext context) =>
            PreviewDamage(skill, context).Select(entry => PreviewEffectEntry.Damage(
                entry.Target, entry.Damage, entry.HitCount, entry.PowerMultiplier, skill.OwnerCharater,
                isDirectDamage: true
            ));
    }

    private sealed class HurtFriendlySkillStep : SkillStep
    {
        private readonly int _damage;
        private readonly Func<Skill, int> _damageProvider;
        private readonly TargetSelection _target;
        private readonly bool _includeSummonsWhenAll;
        private readonly bool _ignoreBlock;

        public HurtFriendlySkillStep(
            int damage,
            TargetSelection target,
            bool includeSummonsWhenAll,
            bool ignoreBlock,
            Func<Skill, int> damageProvider = null
        )
        {
            _damage = Math.Max(0, damage);
            _damageProvider = damageProvider;
            _target = target;
            _includeSummonsWhenAll = includeSummonsWhenAll;
            _ignoreBlock = ignoreBlock;
        }

        public override async Task Execute(Skill skill)
        {
            int damage = ResolveDamage(skill);
            if (damage <= 0)
                return;

            Character[] targets = ResolveTargets(skill);
            if (targets.Length == 0)
                return;

            foreach (Character target in targets) {
                if (ShouldAbortStepExecution(skill))
                    break;
                Battle battle = skill?.OwnerCharater?.BattleNode;
                if (battle != null)
                    await battle.ExecuteBattleEffectAsync(() => target.GetHurt(damage, skill.OwnerCharater,
                        ignoreBlock: _ignoreBlock), "己方伤害");
                else
                    await target.GetHurt(damage, skill?.OwnerCharater, ignoreBlock: _ignoreBlock);
            }
        }

        public override IEnumerable<string> Describe(Skill skill)
        {
            int damage = ResolveDamage(skill);
            if (damage <= 0)
                yield break;

            string targetText = FriendlyTargetTextForDescription(_target);
            if (IsSelfFriendlyTarget(_target))
                yield return I18n.Format(
                    _ignoreBlock ? "skill.step.hurt.self.ignore_block" : "skill.step.hurt.self",
                    _ignoreBlock ? "扣除{damage}点血量。" : "受到{damage}点伤害。",
                    ("damage", damage)
                );
            else
                yield return I18n.Format(
                    _ignoreBlock ? "skill.step.hurt.target.ignore_block" : "skill.step.hurt.target",
                    _ignoreBlock ? "使{target}扣除{damage}点血量。" : "对{target}造成{damage}点伤害。",
                    ("target", targetText),
                    ("damage", damage)
                );
        }

        public override IEnumerable<Character> PreviewTargets(Skill skill)
        {
            if (ResolveDamage(skill) <= 0)
                return Array.Empty<Character>();

            return ResolveTargets(skill);
        }

        public override IEnumerable<PreviewDamageEntry> PreviewDamage(
            Skill skill,
            PreviewDamageContext context
        )
        {
            int damage = ResolveDamage(skill);
            if (damage <= 0)
                return Array.Empty<PreviewDamageEntry>();

            var targets = PreviewTargets(skill).Where(x => x != null).ToArray();
            if (targets.Length == 0)
                return Array.Empty<PreviewDamageEntry>();

            return targets.Select(target => new PreviewDamageEntry(target, damage, 1));
        }

        public override IEnumerable<PreviewEffectEntry> PreviewEffects(
            Skill skill,
            PreviewDamageContext context
        )
        {
            return PreviewDamage(skill, context).Select(entry =>
                PreviewEffectEntry.Damage(
                    entry.Target,
                    entry.Damage,
                    entry.HitCount,
                    entry.PowerMultiplier,
                    skill?.OwnerCharater
                )
            );
        }

        private Character[] ResolveTargets(Skill skill)
        {
            return skill
                .ResolveFriendlyTargets(
                    _target,
                    dyingFilter: true,
                    includeSummonsWhenAll: _includeSummonsWhenAll
                )
                .Where(target => target != null)
                .ToArray();
        }

        private int ResolveDamage(Skill skill) =>
            Math.Max(0, ResolveStepBaseValue(skill, _damage, _damageProvider));
    }

    private sealed class HealFriendlySkillStep : SkillStep
    {
        private readonly int _baseHeal;
        private readonly Func<Skill, int> _baseHealFunc;
        private readonly TargetSelection _target;
        private readonly bool _preferNonFull;
        private readonly bool _rebirth;
        private readonly int _clampMax;
        private readonly string _descriptionOverride;
        private readonly string _storeAs;
        private readonly bool _includeSummonsWhenAll;
        private readonly int _repeatCount;
        public bool AllowsDyingManualFriendlyTarget => false;

        public HealFriendlySkillStep(
            int baseHeal,
            TargetSelection target,
            bool preferNonFull,
            bool rebirth,
            int clampMax,
            Func<Skill, int> baseHealFunc,
            string descriptionOverride,
            string storeAs,
            bool includeSummonsWhenAll,
            int repeatCount
        )
        {
            _baseHeal = baseHeal;
            _baseHealFunc = baseHealFunc;
            _target = target;
            _preferNonFull = preferNonFull;
            _rebirth = rebirth;
            _clampMax = clampMax;
            _descriptionOverride = descriptionOverride;
            _storeAs = storeAs;
            _includeSummonsWhenAll = includeSummonsWhenAll;
            _repeatCount = Math.Max(1, repeatCount);
        }

        public override async Task Execute(Skill skill)
        {
            bool canRebirth = CanApplyRebirth(skill);
            List<Character> allTargets = new();
            HashSet<Character> selectedTargets = _repeatCount > 1 ? new() : null;
            for (int repeat = 0; repeat < _repeatCount; repeat++)
            {
                Character[] targets;
                bool useUniqueAbsoluteTarget =
                    selectedTargets != null
                    && _target.Kind == TargetSelectionKind.Absolute
                    && _target.AbsoluteSelector != AbsoluteFriendlySelector.All;
                if (useUniqueAbsoluteTarget)
                {
                    Character uniqueTarget = SelectAbsoluteFriendlyTarget(
                        skill,
                        _target.AbsoluteSelector,
                        _preferNonFull,
                        canRebirth,
                        selectedTargets
                    );
                    if (uniqueTarget == null)
                        break;

                    selectedTargets.Add(uniqueTarget);
                    targets = SingleTargetArray(uniqueTarget);
                }
                else
                {
                    targets = skill.ResolveFriendlyTargets(
                        _target,
                        !canRebirth,
                        _preferNonFull,
                        canRebirth,
                        _includeSummonsWhenAll
                    );
                }
                allTargets.AddRange(targets.Where(x => x != null));
                skill.StoreTarget(_storeAs, targets.FirstOrDefault());
                if (targets.Length == 0)
                    continue;

                int baseHeal = ResolveStepBaseValue(skill, _baseHeal, _baseHealFunc);
                for (int i = 0; i < targets.Length; i++)
                {
                    Character target = targets[i];
                    await ExecuteTargetEffectAsync(skill, target, () => {
                        target.Recover(baseHeal, rebirth: canRebirth, source: skill?.OwnerCharater);
                        return Task.CompletedTask;
                    });
                }
            }

            skill.StoreAutoHealTargets(allTargets.ToArray());
        }

        private bool CanApplyRebirth(Skill skill)
        {
            if (!_rebirth)
                return false;

            Character owner = skill?.OwnerCharater;
            if (owner == null)
                return false;

            return !owner.IsPlayer || owner.BattleNode?.CanReviveDyingPlayerNow() == true;
        }

        public override IEnumerable<string> Describe(Skill skill)
        {
            if (!string.IsNullOrWhiteSpace(_descriptionOverride))
            {
                yield return _descriptionOverride;
                yield break;
            }

            string targetText = FriendlyTargetTextForDescription(_target);
            int baseHeal = ResolveStepBaseValue(skill, _baseHeal, _baseHealFunc);
            string healText = Math.Clamp(baseHeal, 0, _clampMax).ToString();

            if (CanApplyRebirth(skill))
            {
                if (IsImplicitSelfFriendlyTarget(_target))
                {
                    yield return AppendRepeatSuffix(
                        I18n.Format(
                            "skill.step.rebirth.self",
                            "复生{heal}点生命。",
                            ("heal", healText)
                        ),
                        _repeatCount
                    );
                    yield break;
                }

                yield return AppendRepeatSuffix(
                    I18n.Format(
                        "skill.step.rebirth.target",
                        "使{target}复生{heal}点生命。",
                        ("target", targetText),
                        ("heal", healText)
                    ),
                    _repeatCount
                );
                yield break;
            }

            yield return AppendRepeatSuffix(
                IsImplicitSelfFriendlyTarget(_target)
                    ? I18n.Format(
                        "skill.step.heal.self",
                        "回复{heal}点生命。",
                        ("heal", healText)
                    )
                    : I18n.Format(
                        "skill.step.heal.target",
                        "使{target}回复{heal}点生命。",
                        ("target", targetText),
                        ("heal", healText)
                    ),
                _repeatCount
            );
        }

        public override IEnumerable<Character> PreviewTargets(Skill skill)
        {
            bool canRebirth = CanApplyRebirth(skill);
            Character[] targets = skill.ResolveFriendlyTargets(
                _target,
                !canRebirth,
                _preferNonFull,
                canRebirth,
                _includeSummonsWhenAll
            );
            skill.StoreAutoHealTargets(targets);
            return targets;
        }

        public override IEnumerable<PreviewEffectEntry> PreviewEffects(
            Skill skill,
            PreviewDamageContext context
        )
        {
            int baseHeal = ResolveStepBaseValue(skill, _baseHeal, _baseHealFunc);
            return PreviewTargets(skill)
                .Where(target => target != null)
                .Select(target =>
                    PreviewEffectEntry.Heal(
                        target,
                        ResolveFriendlyHealAmount(baseHeal, target, _clampMax) * _repeatCount,
                        skill?.OwnerCharater
                    )
                )
                .Where(entry => entry.Value > 0);
        }
    }

    private sealed class ModifyFriendlyPropertySkillStep : SkillStep
    {
        private readonly PropertyType _type;
        private readonly int _value;
        private readonly Func<Skill, int> _valueProvider;
        private readonly TargetSelection _target;
        private readonly bool _includeSummonsWhenAll;

        public ModifyFriendlyPropertySkillStep(
            PropertyType type,
            int value,
            TargetSelection target,
            bool includeSummonsWhenAll,
            Func<Skill, int> valueProvider = null
        )
        {
            _type = type;
            _value = value;
            _valueProvider = valueProvider;
            _target = target;
            _includeSummonsWhenAll = includeSummonsWhenAll;
        }

        public override async Task Execute(Skill skill)
        {
            if (ShouldAbortStepExecution(skill))
                return;

            int value = ResolveStepBaseValue(skill, _value, _valueProvider);
            if (value == 0)
                return;

            Character[] targets = skill.ResolveFriendlyTargets(
                _target,
                dyingFilter: true,
                includeSummonsWhenAll: _includeSummonsWhenAll
            );
            for (int i = 0; i < targets.Length; i++)
            {
                if (ShouldAbortStepExecution(skill))
                    return;
                Character target = targets[i];
                await ExecuteTargetEffectAsync(skill, target, () =>
                    ApplyPropertyDelta(target, _type, value, skill?.OwnerCharater));
            }
        }

        public override IEnumerable<string> Describe(Skill skill)
        {
            int value = ResolveStepBaseValue(skill, _value, _valueProvider);
            if (value == 0)
                yield break;

            string targetText = FriendlyTargetTextForDescription(_target);
            string deltaText = PropertyDeltaActionText(_type, value);
            if (IsSelfFriendlyTarget(_target))
                yield return I18n.Format(
                    "skill.step.modify_property.self",
                    "{delta}。",
                    ("delta", deltaText)
                );
            else
                yield return I18n.Format(
                    "skill.step.modify_property.target",
                    "使{target}{delta}。",
                    ("target", targetText),
                    ("delta", deltaText)
                );
        }

        public override IEnumerable<Character> PreviewTargets(Skill skill)
        {
            int value = ResolveStepBaseValue(skill, _value, _valueProvider);
            if (value == 0)
                return Array.Empty<Character>();

            return skill.ResolveFriendlyTargets(
                _target,
                dyingFilter: true,
                includeSummonsWhenAll: _includeSummonsWhenAll
            );
        }

        public override IEnumerable<PreviewEffectEntry> PreviewEffects(
            Skill skill,
            PreviewDamageContext context
        )
        {
            int value = ResolveStepBaseValue(skill, _value, _valueProvider);
            if (value == 0)
                return Array.Empty<PreviewEffectEntry>();

            return PreviewTargets(skill)
                .Where(target => target != null)
                .Select(target =>
                    PreviewEffectEntry.Property(target, _type, value, skill?.OwnerCharater)
                );
        }
    }

    private sealed class ModifySummonPropertySkillStep : SkillStep
    {
        private readonly PropertyType _type;
        private readonly int _value;
        private readonly Func<Skill, int> _valueProvider;
        private readonly int _count;

        public ModifySummonPropertySkillStep(
            PropertyType type,
            int value,
            int count,
            Func<Skill, int> valueProvider = null
        )
        {
            _type = type;
            _value = value;
            _valueProvider = valueProvider;
            _count = count;
        }

        public override async Task Execute(Skill skill)
        {
            if (ShouldAbortStepExecution(skill))
                return;

            SummonCharacter[] targets = SelectOwnedSummons(skill, _count);
            for (int i = 0; i < targets.Length; i++)
            {
                if (ShouldAbortStepExecution(skill))
                    return;
                Character target = targets[i];
                await ExecuteTargetEffectAsync(skill, target, () =>
                    ApplyPropertyDelta(target, _type, ResolveValue(skill), skill?.OwnerCharater));
            }
        }

        public override IEnumerable<string> Describe(Skill skill)
        {
            int value = ResolveValue(skill);
            if (value == 0)
                yield break;

            string targetText = SummonSelectionText(_count);
            string deltaText = PropertyDeltaActionText(_type, value);
            yield return I18n.Format(
                "skill.step.modify_property.target",
                "使{target}{delta}。",
                ("target", targetText),
                ("delta", deltaText)
            );
        }

        public override IEnumerable<Character> PreviewTargets(Skill skill)
        {
            if (ResolveValue(skill) == 0)
                return Array.Empty<Character>();

            return SelectOwnedSummons(skill, _count);
        }

        public override IEnumerable<PreviewEffectEntry> PreviewEffects(
            Skill skill,
            PreviewDamageContext context
        )
        {
            int value = ResolveValue(skill);
            if (value == 0)
                return Array.Empty<PreviewEffectEntry>();

            return SelectOwnedSummons(skill, _count)
                .Where(target => target != null)
                .Select(target =>
                    PreviewEffectEntry.Property(target, _type, value, skill?.OwnerCharater)
                );
        }

        private int ResolveValue(Skill skill) =>
            ResolveStepBaseValue(skill, _value, _valueProvider);
    }

    private sealed class BlockSummonsSkillStep : SkillStep
    {
        private readonly int _baseBlock;
        private readonly Func<Skill, int> _baseBlockProvider;
        private readonly int _survivabilityMultiplier;
        private readonly int _count;
        private readonly int _clampMax;

        public BlockSummonsSkillStep(
            int baseBlock,
            int survivabilityMultiplier,
            int count,
            int clampMax,
            Func<Skill, int> baseBlockProvider
        )
        {
            _baseBlock = baseBlock;
            _baseBlockProvider = baseBlockProvider;
            _survivabilityMultiplier = survivabilityMultiplier;
            _count = count;
            _clampMax = clampMax;
        }

        public override async Task Execute(Skill skill)
        {
            if (skill?.OwnerCharater?.BattleNode == null)
                return;

            int baseBlock = ResolveStepBaseValue(skill, _baseBlock, _baseBlockProvider);
            int block = skill.BlockFromSurvivability(
                baseBlock,
                _survivabilityMultiplier,
                _clampMax
            );
            SummonCharacter[] targets = SelectOwnedSummons(skill, _count);
            for (int i = 0; i < targets.Length; i++)
            {
                Character target = targets[i];
                await ExecuteTargetEffectAsync(skill, target, () => {
                    target.UpdataBlock(block, source: skill?.OwnerCharater);
                    return Task.CompletedTask;
                });
            }

        }

        public override IEnumerable<string> Describe(Skill skill)
        {
            string targetText = SummonSelectionText(_count);
            int baseBlock = ResolveStepBaseValue(skill, _baseBlock, _baseBlockProvider);
            string blockText = skill.BlockFromSurvivabilityText(
                baseBlock,
                _survivabilityMultiplier,
                _clampMax
            );
            yield return I18n.Format(
                "skill.step.block.target",
                "令{target}获得{block}点格挡。",
                ("target", targetText),
                ("block", blockText)
            );
        }

        public override IEnumerable<Character> PreviewTargets(Skill skill)
        {
            int baseBlock = ResolveStepBaseValue(skill, _baseBlock, _baseBlockProvider);
            int block = skill.BlockFromSurvivability(
                baseBlock,
                _survivabilityMultiplier,
                _clampMax
            );
            if (block == 0)
                return Array.Empty<Character>();

            return SelectOwnedSummons(skill, _count);
        }

        public override IEnumerable<PreviewEffectEntry> PreviewEffects(
            Skill skill,
            PreviewDamageContext context
        )
        {
            int baseBlock = ResolveStepBaseValue(skill, _baseBlock, _baseBlockProvider);
            int block = skill.BlockFromSurvivability(
                baseBlock,
                _survivabilityMultiplier,
                _clampMax
            );
            if (block == 0)
                return Array.Empty<PreviewEffectEntry>();

            return SelectOwnedSummons(skill, _count)
                .Where(target => target != null)
                .Select(target => PreviewEffectEntry.Block(target, block, skill?.OwnerCharater));
        }
    }

    private sealed class HealSummonsSkillStep : SkillStep
    {
        private readonly int _baseHeal;
        private readonly Func<Skill, int> _baseHealFunc;
        private readonly int _count;
        private readonly int _clampMax;

        public HealSummonsSkillStep(
            int baseHeal,
            int count,
            int clampMax,
            Func<Skill, int> baseHealFunc
        )
        {
            _baseHeal = baseHeal;
            _baseHealFunc = baseHealFunc;
            _count = count;
            _clampMax = clampMax;
        }

        public override async Task Execute(Skill skill)
        {
            SummonCharacter[] targets = SelectOwnedSummons(skill, _count, dyingFilter: true);
            int baseHeal = ResolveStepBaseValue(skill, _baseHeal, _baseHealFunc);
            for (int i = 0; i < targets.Length; i++)
            {
                Character target = targets[i];
                await ExecuteTargetEffectAsync(skill, target, () => {
                    target.Recover(baseHeal, rebirth: false, source: skill?.OwnerCharater);
                    return Task.CompletedTask;
                });
            }

        }

        public override IEnumerable<string> Describe(Skill skill)
        {
            string targetText = SummonSelectionText(_count);
            int baseHeal = ResolveStepBaseValue(skill, _baseHeal, _baseHealFunc);
            int heal = Math.Clamp(baseHeal, 0, _clampMax);
            yield return I18n.Format(
                "skill.step.heal.target",
                "使{target}回复{heal}点生命。",
                ("target", targetText),
                ("heal", heal)
            );
        }

        public override IEnumerable<Character> PreviewTargets(Skill skill)
        {
            int baseHeal = ResolveStepBaseValue(skill, _baseHeal, _baseHealFunc);
            return SelectOwnedSummons(skill, _count, dyingFilter: true)
                .Where(target => ResolveFriendlyHealAmount(baseHeal, target, _clampMax) > 0);
        }

        public override IEnumerable<PreviewEffectEntry> PreviewEffects(
            Skill skill,
            PreviewDamageContext context
        )
        {
            int baseHeal = ResolveStepBaseValue(skill, _baseHeal, _baseHealFunc);
            return SelectOwnedSummons(skill, _count, dyingFilter: true)
                .Where(target => target != null)
                .Select(target =>
                    PreviewEffectEntry.Heal(
                        target,
                        ResolveFriendlyHealAmount(baseHeal, target, _clampMax),
                        skill?.OwnerCharater
                    )
                )
                .Where(entry => entry.Value > 0);
        }
    }

    // Action simulation has already applied the preceding block step; standalone previews have not.
    protected int PreviewBlockAfterGain(int baseBlock, int multiplier = 1) =>
        _actionPreview?.CurrentBlock(OwnerCharater)
        ?? Math.Clamp(OwnerCharater.Block + OwnerCharater.PreviewBlockGain(BlockFromSurvivability(baseBlock, multiplier)), 0, 999);

    private sealed class ShareAllBlockWhileInvisibleSkillStep(Func<Skill, int> priorBlockGain) : SkillStep
    {
        public override async Task Execute(Skill skill)
        {
            Character owner = skill?.OwnerCharater;
            if (owner?.BattleNode == null || !owner.HasActiveStartActionBuff(Buff.BuffName.Invisible))
                return;

            int amount = owner.Block;
            if (amount <= 0)
                return;

            owner.UpdataBlock(-amount, source: owner);
            foreach (Character ally in ResolveOtherAllies(skill))
            {
                await ExecuteTargetEffectAsync(skill, ally, () =>
                {
                    ally.UpdataBlock(amount, source: owner);
                    return Task.CompletedTask;
                });
            }
        }

        public override IEnumerable<string> Describe(Skill skill)
        {
            yield return I18n.Format(
                "skill.step.block.share_all_while_invisible",
                "若自身拥有{buff}，移除自身全部格挡，其他己方角色各获得等量格挡。",
                ("buff", Buff.GetBuffDisplayName(Buff.BuffName.Invisible))
            );
        }

        public override IEnumerable<Character> PreviewTargets(Skill skill) =>
            skill?.OwnerCharater?.HasActiveStartActionBuff(Buff.BuffName.Invisible) == true
                ? ResolveOtherAllies(skill)
                : Array.Empty<Character>();

        public override IEnumerable<PreviewEffectEntry> PreviewEffects(Skill skill, PreviewDamageContext context)
        {
            Character owner = skill?.OwnerCharater;
            if (owner?.BattleNode == null)
                yield break;

            ActionPreviewContext simulation = skill._actionPreview;
            if (!(simulation?.IsInvisible(owner) ?? owner.HasActiveStartActionBuff(Buff.BuffName.Invisible)))
                yield break;

            // The action preview has already applied the preceding BlockStep.
            int amount = skill.PreviewBlockAfterGain(priorBlockGain(skill));
            if (amount <= 0)
                yield break;

            yield return PreviewEffectEntry.Block(owner, -amount, owner);
            foreach (Character ally in ResolveOtherAllies(skill))
                yield return PreviewEffectEntry.Block(ally, amount, owner);
        }

        private static Character[] ResolveOtherAllies(Skill skill) =>
            skill.ResolveFriendlyTargets(TargetValue(TargetReference.Others), dyingFilter: true,
                includeSummonsWhenAll: true);
    }

    private sealed class BlockFriendlySkillStep : SkillStep
    {
        private readonly int _relativeIndex;
        private readonly TargetSelection _target;
        private readonly int _baseBlock;
        private readonly Func<Skill, int> _baseBlockProvider;
        private readonly int _survivabilityMultiplier;
        private readonly int _clampMax;
        private readonly bool _describe;
        private readonly string _descriptionPrefix;
        private readonly bool _includeSummonsWhenAll;
        private readonly bool _onlyTargetedAllies;

        public BlockFriendlySkillStep(
            TargetSelection target,
            int baseBlock,
            int survivabilityMultiplier,
            int clampMax,
            bool describe,
            string descriptionPrefix,
            bool includeSummonsWhenAll,
            Func<Skill, int> baseBlockProvider,
            bool onlyTargetedAllies
        )
        {
            _onlyTargetedAllies = onlyTargetedAllies;
            _relativeIndex = target.RelativeIndex;
            _target = target;
            _baseBlock = baseBlock;
            _baseBlockProvider = baseBlockProvider;
            _survivabilityMultiplier = survivabilityMultiplier;
            _clampMax = clampMax;
            _describe = describe;
            _descriptionPrefix = descriptionPrefix;
            _includeSummonsWhenAll = includeSummonsWhenAll;
        }

        public override async Task Execute(Skill skill)
        {
            if (skill.OwnerCharater?.BattleNode == null)
                return;

            int baseBlock = ResolveStepBaseValue(skill, _baseBlock, _baseBlockProvider);
            int block = skill.BlockFromSurvivability(
                baseBlock,
                _survivabilityMultiplier,
                _clampMax
            );

            Character[] targets = ResolveTargets(skill);
            for (int i = 0; i < targets.Length; i++)
            {
                Character target = targets[i];
                await ExecuteTargetEffectAsync(skill, target, () => {
                    target.UpdataBlock(block, source: skill?.OwnerCharater);
                    return Task.CompletedTask;
                });
            }

        }

        public override IEnumerable<string> Describe(Skill skill)
        {
            if (!_describe)
                yield break;

            int baseBlock = ResolveStepBaseValue(skill, _baseBlock, _baseBlockProvider);
            string blockText = skill.BlockFromSurvivabilityText(
                baseBlock,
                _survivabilityMultiplier,
                _clampMax
            );

            if (_onlyTargetedAllies)
            {
                yield return I18n.Format(
                    "skill.step.block.enemy_attack_targets",
                    "所有被敌人攻击锁定的角色各获得{block}点格挡。",
                    ("block", blockText)
                );
                yield break;
            }

            if (!string.IsNullOrWhiteSpace(_descriptionPrefix))
            {
                yield return I18n.Format(
                    "skill.step.block.prefix",
                    "{prefix}{block}点格挡。",
                    ("prefix", _descriptionPrefix),
                    ("block", blockText)
                );
                yield break;
            }

            if (_target.Kind != TargetSelectionKind.Relative)
            {
                string directTargetText = FriendlyTargetTextForDescription(_target);
                if (IsSelfFriendlyTarget(_target))
                    yield return I18n.Format(
                        "skill.step.block.self",
                        "获得{block}点格挡。",
                        ("block", blockText)
                    );
                else
                    yield return I18n.Format(
                        "skill.step.block.target",
                        "令{target}获得{block}点格挡。",
                        ("target", directTargetText),
                        ("block", blockText)
                    );
                yield break;
            }
            string targetText = RelativeFriendlyTargetTextForDescription(_relativeIndex);
            if (_relativeIndex == 0)
                yield return I18n.Format(
                    "skill.step.block.self",
                    "获得{block}点格挡。",
                    ("block", blockText)
                );
            else
                yield return I18n.Format(
                    "skill.step.block.target",
                    "令{target}获得{block}点格挡。",
                    ("target", targetText),
                    ("block", blockText)
                );
        }

        public override IEnumerable<Character> PreviewTargets(Skill skill) => ResolveTargets(skill);

        private Character[] ResolveTargets(Skill skill)
        {
            Character[] targets = skill.ResolveFriendlyTargets(
                _target,
                dyingFilter: true,
                includeSummonsWhenAll: _includeSummonsWhenAll
            );

            if (!_onlyTargetedAllies)
                return targets;

            ActionPreviewContext simulation = skill._actionPreview;
            return targets.Where(target => target != null && GodotObject.IsInstanceValid(target)
                && (simulation?.IsAlive(target) ?? target.Life > 0)
                && skill.OwnerCharater?.BattleNode?.IsEnemyAttackTarget(target) == true).ToArray();
        }

        public override IEnumerable<PreviewEffectEntry> PreviewEffects(
            Skill skill,
            PreviewDamageContext context
        )
        {
            int baseBlock = ResolveStepBaseValue(skill, _baseBlock, _baseBlockProvider);
            int block = skill.BlockFromSurvivability(
                baseBlock,
                _survivabilityMultiplier,
                _clampMax
            );
            if (block == 0)
                return Array.Empty<PreviewEffectEntry>();

            return PreviewTargets(skill)
                .Where(target => target != null)
                .Select(target => PreviewEffectEntry.Block(target, block, skill?.OwnerCharater));
        }
    }

    private sealed class TriggerInstalledCardsSkillStep : SkillStep
    {
        private readonly TargetSelection _target;
        internal bool DiscardAfterTrigger { get; }
        internal bool ExhaustAfterTrigger { get; }
        internal bool ReturnToHandAfterTrigger { get; }
        private readonly bool _describe;
        private readonly string _descriptionLine;
        public TriggerInstalledCardsSkillStep(TargetSelection target, bool describe, string descriptionLine,
            bool discardAfterTrigger, bool exhaustAfterTrigger, bool returnToHandAfterTrigger)
        {
            if ((discardAfterTrigger ? 1 : 0) + (exhaustAfterTrigger ? 1 : 0) + (returnToHandAfterTrigger ? 1 : 0) > 1)
                throw new ArgumentException("Installed cards can only have one destination after triggering.");
            _target = target;
            DiscardAfterTrigger = discardAfterTrigger;
            ExhaustAfterTrigger = exhaustAfterTrigger;
            ReturnToHandAfterTrigger = returnToHandAfterTrigger;
            _describe = describe;
            _descriptionLine = descriptionLine;
        }

        public override async Task Execute(Skill skill)
        {
            var target = skill.ResolveFriendlyTarget(_target, dyingFilter: true);
            if (target is not PlayerCharacter player)
                return;

            if (player.BattleNode != null)
                await player.BattleNode.TriggerInstalledCardsAsync(player);
            // Retain the selected target even if its triggered cards change its state.
            if (GodotObject.IsInstanceValid(player))
            {
                if (ExhaustAfterTrigger)
                    player.BattleNode?.ExhaustAllActionCards(player);
                else if (ReturnToHandAfterTrigger)
                    player.BattleNode?.ReturnInstalledActionCardsToHand(player);
                else if (DiscardAfterTrigger)
                    player.BattleNode?.UninstallAllActionCards(player);
            }
        }

        public override IEnumerable<string> Describe(Skill skill)
        {
            if (!_describe)
                yield break;
            string targetText = _target.Kind == TargetSelectionKind.Relative
                ? RelativeFriendlyTargetTextForDescription(_target.RelativeIndex) : FriendlyTargetText(_target);
            if (string.IsNullOrWhiteSpace(_descriptionLine))
            {
                yield return ReturnToHandAfterTrigger
                    ? I18n.Format("skill.step.trigger_installed.all_return_to_hand",
                        "触发{target}的安装牌，然后放回手牌。", ("target", targetText))
                    : ExhaustAfterTrigger
                    ? I18n.Format("skill.step.trigger_installed.all_exhaust",
                        "触发{target}的安装牌，然后消耗。", ("target", targetText))
                    : DiscardAfterTrigger
                    ? I18n.Format("skill.step.trigger_installed.all_discard",
                        "触发{target}的安装牌，然后卸下。", ("target", targetText))
                    : I18n.Format("skill.step.trigger_installed.all", "触发{target}的安装牌。", ("target", targetText));
                yield break;
            }
            yield return _descriptionLine;
        }

        public override IEnumerable<Character> PreviewTargets(Skill skill) =>
            SingleTargetArray(skill.ResolveFriendlyTarget(_target, dyingFilter: true));

        public override IEnumerable<PreviewEffectEntry> PreviewEffects(Skill skill, PreviewDamageContext context)
        {
            foreach (Character target in PreviewTargets(skill))
            {
                if (target is PlayerCharacter player && player.BattleNode?.HasInstalledActionCards(player) != true)
                    yield return PreviewEffectEntry.Message(target,
                        I18n.Tr("battle.trigger_installed.no_installed_card", "无安装牌"), skill?.OwnerCharater);
                else if (ReturnToHandAfterTrigger)
                    yield return PreviewEffectEntry.Message(target,
                        I18n.Tr("skill.step.trigger_installed.return_to_hand_preview", "触发后将安装牌放回手牌；手牌已满时放入弃牌堆。"),
                        skill?.OwnerCharater);
                else if (ExhaustAfterTrigger)
                    yield return PreviewEffectEntry.Message(target,
                        I18n.Tr("skill.step.trigger_installed.exhaust_preview", "触发后消耗所有安装牌。"),
                        skill?.OwnerCharater);
                else if (DiscardAfterTrigger)
                    yield return PreviewEffectEntry.Message(target,
                        I18n.Tr("skill.step.trigger_installed.discard_preview", "触发后卸下所有安装牌，放入弃牌堆。"),
                        skill?.OwnerCharater);
            }
        }
    }

    private sealed class SwapPositionFriendlySkillStep : SkillStep
    {
        private readonly int _relativeIndexA;
        private readonly int _relativeIndexB;
        private readonly bool _describe;
        private readonly string _descriptionLine;

        public SwapPositionFriendlySkillStep(
            int relativeIndexA,
            int relativeIndexB,
            bool describe,
            string descriptionLine
        )
        {
            _relativeIndexA = relativeIndexA;
            _relativeIndexB = relativeIndexB;
            _describe = describe;
            _descriptionLine = descriptionLine;
        }

        public override async Task Execute(Skill skill)
        {
            if (skill?.OwnerCharater?.BattleNode == null)
                return;

            var first = skill.GetAllyByRelative(_relativeIndexA, dyingFilter: true);
            var second = skill.GetAllyByRelative(_relativeIndexB, dyingFilter: true);
            if (first == null || second == null || first == second)
                return;

            await skill.SwapPositionIndex(first, second);
        }

        public override IEnumerable<string> Describe(Skill skill)
        {
            if (!_describe)
                yield break;

            if (!string.IsNullOrWhiteSpace(_descriptionLine))
            {
                yield return _descriptionLine;
                yield break;
            }

            string firstText = RelativeFriendlyTargetTextForDescription(_relativeIndexA);
            string secondText = RelativeFriendlyTargetTextForDescription(_relativeIndexB);
            yield return I18n.Format(
                "skill.step.swap_position",
                "交换{first}与{second}的位置。",
                ("first", firstText),
                ("second", secondText)
            );
        }

        public override IEnumerable<Character> PreviewTargets(Skill skill)
        {
            return new[]
            {
                skill.GetAllyByRelative(_relativeIndexA, dyingFilter: true),
                skill.GetAllyByRelative(_relativeIndexB, dyingFilter: true),
            }.Where(target => target != null);
        }
    }

    private sealed class EnergySkillStep : SkillStep
    {
        private readonly int _delta;
        private readonly Func<Skill, int> _deltaProvider;

        public EnergySkillStep(int delta)
        {
            _delta = delta;
            _deltaProvider = null;
        }

        public EnergySkillStep(Func<Skill, int> delta)
        {
            _delta = 0;
            _deltaProvider = delta;
        }

        public override Task Execute(Skill skill)
        {
            int delta = ResolveStepBaseValue(skill, _delta, _deltaProvider);
            if (delta == 0)
                return Task.CompletedTask;

            if (skill.OwnerCharater == null)
                return Task.CompletedTask;

            skill.OwnerCharater.BattleNode?.UpdataEnergy(
                skill.OwnerCharater,
                delta,
                skill.OwnerCharater
            );
            return Task.CompletedTask;
        }

        public override IEnumerable<string> Describe(Skill skill)
        {
            int delta = ResolveStepBaseValue(skill, _delta, _deltaProvider);
            if (delta == 0)
                yield break;

            if (delta > 0)
                yield return I18n.Format(
                    "skill.step.energy.gain_self",
                    "获得{amount}点能量。",
                    ("amount", delta)
                );
            else
                yield return I18n.Format(
                    "skill.step.energy.lose_self",
                    "失去{amount}点能量。",
                    ("amount", -delta)
                );
        }

        public override IEnumerable<Character> PreviewTargets(Skill skill)
        {
            return Array.Empty<Character>();
        }
    }

    private sealed class DoubleEnergySkillStep : SkillStep
    {
        public override Task Execute(Skill skill)
        {
            Character owner = skill?.OwnerCharater;
            if (owner == null || !GodotObject.IsInstanceValid(owner))
                return Task.CompletedTask;

            int energyGain = Math.Max(0, owner.CurrentEnergy);
            if (energyGain > 0)
                owner.BattleNode?.UpdataEnergy(owner, energyGain, owner);
            return Task.CompletedTask;
        }

        public override IEnumerable<string> Describe(Skill skill)
        {
            yield return I18n.Tr("skill.step.energy.double_self", "使能量翻倍。");
        }

        public override IEnumerable<Character> PreviewTargets(Skill skill)
        {
            return Array.Empty<Character>();
        }
    }

    private sealed class DrawCardsSkillStep : SkillStep
    {
        private readonly int _count;
        private readonly Func<Skill, int> _countProvider;
        private readonly string _description;

        public DrawCardsSkillStep(int count)
        {
            _count = count;
            _countProvider = null;
        }

        public DrawCardsSkillStep(Func<Skill, int> count, string description = null)
        {
            _count = 0;
            _countProvider = count;
            _description = description;
        }

        public override async Task Execute(Skill skill)
        {
            int count = ResolveStepBaseValue(skill, _count, _countProvider);
            if (count <= 0 || skill?.OwnerCharater is not PlayerCharacter player)
                return;

            if (player.BattleNode?.IsResolvingPlayerTeamActionPhase == true)
                await player.BattleNode.DrawPlayerTeamBattleCardsAsync(count);
            else {
                player.TryDrawBattleCards(count);
                if (player.BattleNode is Battle battle)
                    await battle.WaitForBattleEffectFrameAsync();
            }
        }

        public override IEnumerable<string> Describe(Skill skill)
        {
            if (!string.IsNullOrWhiteSpace(_description))
            {
                yield return _description.EndsWith("。")
                    ? _description
                    : I18n.Format("skill.step.with_period", "{text}。", ("text", _description));
                yield break;
            }

            int count = ResolveStepBaseValue(skill, _count, _countProvider);
            if (count <= 0)
                yield break;

            yield return I18n.Format(
                "skill.step.draw_cards",
                "抽{count}张牌。",
                ("count", count)
            );
        }
    }

    private sealed class DiscardCardsSkillStep : SkillStep
    {
        private readonly int _count;
        private readonly Func<Skill, int> _countProvider;
        private readonly string _description;

        public DiscardCardsSkillStep(int count)
        {
            _count = count;
            _countProvider = null;
        }

        public DiscardCardsSkillStep(Func<Skill, int> count, string description = null)
        {
            _count = 0;
            _countProvider = count;
            _description = description;
        }

        public override async Task Execute(Skill skill)
        {
            int count = ResolveStepBaseValue(skill, _count, _countProvider);
            if (count <= 0 || skill?.OwnerCharater is not PlayerCharacter player)
                return;

            CharacterControl characterControl = player.BattleNode?.CharacterControl;
            if (characterControl == null || !GodotObject.IsInstanceValid(characterControl))
                return;

            await characterControl.SelectAndDiscardHandCardsAsync(player, count);
        }

        public override IEnumerable<string> Describe(Skill skill)
        {
            if (!string.IsNullOrWhiteSpace(_description))
            {
                yield return _description.EndsWith("。")
                    ? _description
                    : I18n.Format("skill.step.with_period", "{text}。", ("text", _description));
                yield break;
            }

            int count = ResolveStepBaseValue(skill, _count, _countProvider);
            if (count <= 0)
                yield break;

            yield return I18n.Format(
                "skill.step.discard_cards",
                "选择{count}张手牌丢弃。",
                ("count", count)
            );
        }
    }

    private sealed class ShuffleDiscardPileIntoDrawPileSkillStep : SkillStep
    {
        public override Task Execute(Skill skill)
        {
            skill?.OwnerCharater?.BattleNode?.ShufflePlayerTeamBattleDeck(
                moveDiscardIntoDrawPile: true
            );
            return Task.CompletedTask;
        }

        public override IEnumerable<string> Describe(Skill skill)
        {
            yield return I18n.Tr(
                "skill.step.shuffle_discard_into_draw",
                "将弃牌堆放入抽牌堆并立即洗牌。"
            );
        }
    }

    private sealed class FilterCardSkillStep : SkillStep
    {
        private readonly int _viewCount;
        private readonly Func<Skill, int> _viewCountProvider;
        private readonly string _description;

        public FilterCardSkillStep(int viewCount)
        {
            _viewCount = viewCount;
        }

        public FilterCardSkillStep(
            Func<Skill, int> viewCount,
            string description = null
        )
        {
            _viewCountProvider = viewCount;
            _description = description;
        }

        public override async Task Execute(Skill skill)
        {
            int viewCount = ResolveStepBaseValue(skill, _viewCount, _viewCountProvider);
            if (viewCount <= 0 || skill?.OwnerCharater is not PlayerCharacter player)
                return;

            CharacterControl characterControl = player.BattleNode?.CharacterControl;
            if (characterControl == null || !GodotObject.IsInstanceValid(characterControl))
                return;

            await characterControl.FilterTopDrawPileCardsAsync(player, viewCount);
        }

        public override IEnumerable<string> Describe(Skill skill)
        {
            if (!string.IsNullOrWhiteSpace(_description))
            {
                yield return _description.EndsWith("。")
                    ? _description
                    : I18n.Format("skill.step.with_period", "{text}。", ("text", _description));
                yield break;
            }

            int viewCount = ResolveStepBaseValue(skill, _viewCount, _viewCountProvider);
            if (viewCount <= 0)
                yield break;

            yield return I18n.Format(
                "skill.step.filter_cards",
                "查看抽牌堆顶部{count}张牌，将其中任意张放入弃牌堆。",
                ("count", viewCount)
            );
        }
    }

    private sealed class SelectPileCardsToHandSkillStep : SkillStep
    {
        private readonly int _count;
        private readonly Func<Skill, int> _countProvider;
        private readonly bool _fromDiscardPile;
        private readonly string _description;

        public SelectPileCardsToHandSkillStep(int count, bool fromDiscardPile)
        {
            _count = count;
            _fromDiscardPile = fromDiscardPile;
            _countProvider = null;
        }

        public SelectPileCardsToHandSkillStep(
            Func<Skill, int> count,
            bool fromDiscardPile,
            string description = null
        )
        {
            _count = 0;
            _countProvider = count;
            _fromDiscardPile = fromDiscardPile;
            _description = description;
        }

        public override async Task Execute(Skill skill)
        {
            int count = ResolveStepBaseValue(skill, _count, _countProvider);
            if (count <= 0 || skill?.OwnerCharater is not PlayerCharacter player)
                return;

            CharacterControl characterControl = player.BattleNode?.CharacterControl;
            if (characterControl == null || !GodotObject.IsInstanceValid(characterControl))
                return;

            if (_fromDiscardPile)
                await characterControl.SelectDiscardPileCardsToHandAsync(player, count);
            else
                await characterControl.SelectDrawPileCardsToHandAsync(player, count);
        }

        public override IEnumerable<string> Describe(Skill skill)
        {
            if (!string.IsNullOrWhiteSpace(_description))
            {
                yield return _description.EndsWith("。")
                    ? _description
                    : I18n.Format("skill.step.with_period", "{text}。", ("text", _description));
                yield break;
            }

            int count = ResolveStepBaseValue(skill, _count, _countProvider);
            if (count <= 0)
                yield break;

            string key = _fromDiscardPile
                ? "skill.step.select_discard_pile_cards_to_hand"
                : "skill.step.select_draw_pile_cards_to_hand";
            string fallback = _fromDiscardPile
                ? "选择弃牌堆中的{count}张牌加入手牌。"
                : "选择抽牌堆中的{count}张牌加入手牌。";
            yield return I18n.Format(key, fallback, ("count", count));
        }
    }

    private sealed class SelectCardsAddKeywordSkillStep : SkillStep
    {
        private readonly BattleCardKeyword _keyword;
        private readonly int _count;
        private readonly Func<Skill, int> _countProvider;
        private readonly BattleCardPileTarget _pileTarget;
        private readonly TargetSelection _cardOwner;
        private readonly string _description;

        public SelectCardsAddKeywordSkillStep(
            BattleCardKeyword keyword,
            int count,
            BattleCardPileTarget pileTarget,
            TargetSelection cardOwner
        )
        {
            _keyword = keyword;
            _count = count;
            _countProvider = null;
            _pileTarget = pileTarget;
            _cardOwner = cardOwner;
            _description = null;
        }

        public SelectCardsAddKeywordSkillStep(
            BattleCardKeyword keyword,
            Func<Skill, int> count,
            BattleCardPileTarget pileTarget,
            TargetSelection cardOwner,
            string description = null
        )
        {
            _keyword = keyword;
            _count = 0;
            _countProvider = count;
            _pileTarget = pileTarget;
            _cardOwner = cardOwner;
            _description = description;
        }

        public override async Task Execute(Skill skill)
        {
            int count = ResolveStepBaseValue(skill, _count, _countProvider);
            if (count <= 0 || skill?.OwnerCharater == null)
                return;

            CharacterControl characterControl = skill.OwnerCharater.BattleNode?.CharacterControl;
            if (characterControl == null || !GodotObject.IsInstanceValid(characterControl))
                return;

            PlayerCharacter selectionPlayer = ResolveSelectionPlayer(skill);
            if (selectionPlayer == null)
                return;

            if (_pileTarget == BattleCardPileTarget.HandCards)
            {
                await characterControl.SelectHandCardsForKeywordAsync(
                    selectionPlayer,
                    count,
                    _keyword
                );
                return;
            }

            await characterControl.SelectPileCardsForKeywordAsync(
                selectionPlayer,
                _pileTarget,
                count,
                _keyword
            );
        }

        private PlayerCharacter ResolveSelectionPlayer(Skill skill)
        {
            Character target = skill.ResolveFriendlyTarget(_cardOwner, dyingFilter: true);
            PlayerCharacter player = ResolveCardPileOwner(target);
            if (player != null)
                return player;

            return skill.OwnerCharater as PlayerCharacter;
        }

        public override IEnumerable<string> Describe(Skill skill)
        {
            if (!string.IsNullOrWhiteSpace(_description))
            {
                yield return _description.EndsWith("。")
                    ? _description
                    : I18n.Format("skill.step.with_period", "{text}。", ("text", _description));
                yield break;
            }

            int count = ResolveStepBaseValue(skill, _count, _countProvider);
            if (count <= 0)
                yield break;

            string pileText = _pileTarget switch
            {
                BattleCardPileTarget.HandCards => I18n.Tr("ui.pile.hand", "手牌"),
                BattleCardPileTarget.DiscardPileCards => I18n.Tr("ui.pile.discard", "弃牌堆"),
                _ => I18n.Tr("ui.pile.draw", "抽牌堆"),
            };
            string keywordName = _keyword.GetDisplayName();
            yield return I18n.Format(
                "skill.step.select_cards_add_keyword",
                "选择{count}张{pile}，为其添加{keyword}。",
                ("count", count),
                ("pile", pileText),
                ("keyword", keywordName)
            );
        }
    }

    private sealed class TransformCardsSkillStep : SkillStep
    {
        private readonly int _count;
        private readonly Func<Skill, int> _countProvider;
        private readonly BattleCardPileTarget _pileTarget;
        private readonly TargetSelection _cardOwner;
        private readonly bool _random;
        private readonly SkillID _replacementSkillId;
        private readonly string _description;

        public TransformCardsSkillStep(
            int count,
            BattleCardPileTarget pileTarget,
            TargetSelection cardOwner,
            bool random,
            SkillID replacementSkillId,
            Func<Skill, int> countProvider = null,
            string description = null
        )
        {
            _count = count;
            _countProvider = countProvider;
            _pileTarget = pileTarget;
            _cardOwner = cardOwner;
            _random = random;
            _replacementSkillId = replacementSkillId;
            _description = description;
        }

        public override async Task Execute(Skill skill)
        {
            int count = ResolveCount(skill);
            Battle battle = skill?.OwnerCharater?.BattleNode;
            if (count <= 0 || battle == null)
                return;

            PlayerCharacter selectionPlayer = ResolveSelectionPlayer(skill);
            if (selectionPlayer == null)
                return;

            if (_random)
            {
                await battle.TransformPlayerTeamBattleCardsAsync(
                    _pileTarget,
                    count,
                    _replacementSkillId,
                    random: true,
                    teamContext: selectionPlayer
                );
                return;
            }

            CharacterControl characterControl = battle.CharacterControl;
            if (characterControl != null && GodotObject.IsInstanceValid(characterControl))
            {
                if (_pileTarget == BattleCardPileTarget.HandCards)
                {
                    await characterControl.SelectHandCardsToTransformAsync(
                        selectionPlayer,
                        count,
                        _replacementSkillId
                    );
                    return;
                }

                await characterControl.SelectPileCardsToTransformAsync(
                    selectionPlayer,
                    _pileTarget,
                    count,
                    _replacementSkillId
                );
                return;
            }

            await battle.TransformPlayerTeamBattleCardsAsync(
                _pileTarget,
                count,
                _replacementSkillId,
                random: false,
                teamContext: selectionPlayer
            );
        }

        public override IEnumerable<string> Describe(Skill skill)
        {
            if (!string.IsNullOrWhiteSpace(_description))
            {
                yield return _description.EndsWith("。")
                    ? _description
                    : I18n.Format("skill.step.with_period", "{text}。", ("text", _description));
                yield break;
            }

            int count = ResolveCount(skill);
            if (count <= 0)
                yield break;

            string pileText = _pileTarget switch
            {
                BattleCardPileTarget.HandCards => I18n.Format(
                    "skill.step.transform_cards.hand_part",
                    "{count}张手牌",
                    ("count", count)
                ),
                BattleCardPileTarget.DiscardPileCards => I18n.Format(
                    "skill.step.transform_cards.discard_part",
                    "弃牌堆中的{count}张牌",
                    ("count", count)
                ),
                _ => I18n.Format(
                    "skill.step.transform_cards.draw_part",
                    "抽牌堆中的{count}张牌",
                    ("count", count)
                ),
            };
            string replacementText = _replacementSkillId == SkillID.None
                ? I18n.Tr("skill.step.transform_cards.random_result", "同角色随机卡牌")
                : Skill.GetSkill(_replacementSkillId)?.SkillName
                    ?? _replacementSkillId.ToString();
            string actionKey = _random
                ? "skill.step.transform_cards.random"
                : "skill.step.transform_cards.manual";
            string actionFallback = _random
                ? "随机选择{cards}，将其变化为{result}。"
                : "选择{cards}，将其变化为{result}。";

            if (IsSelfFriendlyTarget(_cardOwner))
            {
                yield return I18n.Format(
                    actionKey,
                    actionFallback,
                    ("cards", pileText),
                    ("result", replacementText)
                );
                yield break;
            }

            yield return I18n.Format(
                $"{actionKey}.target",
                _random
                    ? "随机选择{target}的{cards}，将其变化为{result}。"
                    : "选择{target}的{cards}，将其变化为{result}。",
                ("target", FriendlyTargetTextForDescription(_cardOwner)),
                ("cards", pileText),
                ("result", replacementText)
            );
        }

        private int ResolveCount(Skill skill) =>
            Math.Max(0, ResolveStepBaseValue(skill, _count, _countProvider));

        private PlayerCharacter ResolveSelectionPlayer(Skill skill)
        {
            Character target = skill.ResolveFriendlyTarget(_cardOwner, dyingFilter: true);
            PlayerCharacter player = ResolveCardPileOwner(target);
            if (player != null)
                return player;

            return ResolveCardPileOwner(skill.OwnerCharater)
                ?? skill.OwnerCharater?.BattleNode?.PlayersList?.FirstOrDefault(candidate =>
                    candidate != null
                    && GodotObject.IsInstanceValid(candidate)
                    && candidate.State == Character.CharacterState.Normal
                );
        }

        public override IEnumerable<Character> PreviewTargets(Skill skill)
        {
            PlayerCharacter owner = ResolveSelectionPlayer(skill);
            return owner != null ? new[] { owner } : Array.Empty<Character>();
        }
    }

    private sealed class ExhaustCardsSkillStep : SkillStep
    {
        private readonly BattleCardPileTarget _pileTarget;
        private readonly int _count;
        private readonly bool _random;

        public ExhaustCardsSkillStep(BattleCardPileTarget pileTarget, int count, bool random)
        {
            _pileTarget = pileTarget;
            _count = Math.Max(0, count);
            _random = random;
        }

        public override async Task Execute(Skill skill)
        {
            if (skill?.OwnerCharater?.BattleNode == null)
                return;

            PlayerCharacter teamContext =
                ResolveCardPileOwner(skill.OwnerCharater)
                ?? skill.OwnerCharater.BattleNode.PlayersList?.FirstOrDefault(player =>
                    player != null
                    && GodotObject.IsInstanceValid(player)
                    && player.State == Character.CharacterState.Normal
                );

            if (_count <= 0)
                return;

            if (_random)
            {
                await skill.OwnerCharater.BattleNode.ExhaustPlayerTeamBattleCardsAsync(
                    _pileTarget,
                    _count,
                    random: true,
                    teamContext: teamContext
                );
                return;
            }

            CharacterControl characterControl = skill.OwnerCharater.BattleNode.CharacterControl;
            if (
                characterControl != null
                && GodotObject.IsInstanceValid(characterControl)
                && teamContext != null
                && GodotObject.IsInstanceValid(teamContext)
            )
            {
                if (_pileTarget == BattleCardPileTarget.HandCards)
                {
                    await characterControl.SelectAndExhaustHandCardsAsync(teamContext, _count);
                    return;
                }

                await characterControl.SelectPileCardsToExhaustAsync(teamContext, _pileTarget, _count);
                return;
            }

            await skill.OwnerCharater.BattleNode.ExhaustPlayerTeamBattleCardsAsync(
                _pileTarget,
                _count,
                random: false,
                teamContext: teamContext
            );
        }

        public override IEnumerable<string> Describe(Skill skill)
        {
            if (_count <= 0)
                yield break;

            yield return BuildDescriptionLine(_pileTarget, _count, _random);
        }

        private static string BuildDescriptionLine(
            BattleCardPileTarget pileTarget,
            int count,
            bool random
        )
        {
            string targetText = GetBattleCardPileTargetCountText(pileTarget, count);
            return I18n.Format(
                random ? "skill.step.exhaust_cards.random" : "skill.step.exhaust_cards.manual",
                random ? "随机消耗{targets}。" : "选择并消耗{targets}。",
                ("targets", targetText)
            );
        }

        private static string GetBattleCardPileTargetCountText(
            BattleCardPileTarget pileTarget,
            int count
        )
        {
            return pileTarget switch
            {
                BattleCardPileTarget.HandCards => I18n.Format(
                    "skill.step.exhaust_cards.hand_part",
                    "{count}张手牌",
                    ("count", count)
                ),
                BattleCardPileTarget.DiscardPileCards => I18n.Format(
                    "skill.step.exhaust_cards.discard_pile_part",
                    "弃牌堆中的{count}张牌",
                    ("count", count)
                ),
                _ => I18n.Format(
                    "skill.step.exhaust_cards.draw_pile_part",
                    "抽牌堆中的{count}张牌",
                    ("count", count)
                ),
            };
        }
    }

    private sealed class AddCardsSkillStep : SkillStep
    {
        private readonly SkillID _statusSkillId;
        private readonly int _count;
        private readonly Func<Skill, int> _countProvider;
        private readonly BattleCardPileTarget _pileTarget;
        private readonly TargetSelection _cardOwner;
        private readonly bool _random;

        private bool UsesRandomGeneratedCard => _random || _statusSkillId == SkillID.None;

        public AddCardsSkillStep(
            SkillID statusSkillId,
            int count,
            BattleCardPileTarget pileTarget,
            TargetSelection cardOwner,
            bool random = false,
            Func<Skill, int> countProvider = null
        )
        {
            _statusSkillId = statusSkillId;
            _count = count;
            _countProvider = countProvider;
            _pileTarget = pileTarget;
            _cardOwner = cardOwner;
            _random = random;
        }

        public override IEnumerable<PreviewEffectEntry> PreviewEffects(Skill skill, PreviewDamageContext context)
        {
            if (context.ForIntention && skill.OwnerCharater is { IsPlayer: false } owner && ResolveCount(skill) > 0)
                yield return PreviewEffectEntry.IntentMarker(PreviewEffectKind.InsertCards, owner, owner);
        }

        public override async Task Execute(Skill skill)
        {
            await ExecuteBatch(skill, new[] { this });
        }

        internal static async Task ExecuteBatch(
            Skill skill,
            IReadOnlyList<AddCardsSkillStep> steps
        )
        {
            if (skill == null || steps == null || steps.Count == 0)
                return;

            Battle battle = skill.OwnerCharater?.BattleNode;
            if (battle == null)
                return;

            CharacterControl characterControl = battle.CharacterControl;
            foreach (AddCardsSkillStep step in steps)
            {
                if (step.NeedsHandDrawEntryAnimation(skill, characterControl))
                {
                    foreach (AddCardsSkillStep sequentialStep in steps)
                        await sequentialStep.ExecuteSingle(skill);

                    return;
                }
            }

            var animationEntries = new List<CharacterControl.StatusCardInsertAnimationEntry>();
            var resolvedApplies = new List<(AddCardsSkillStep Step, SkillID[] SkillIds)>();
            foreach (AddCardsSkillStep step in steps)
            {
                SkillID[] resolvedSkillIds = step.ResolveSkillIds(skill);
                resolvedApplies.Add((step, resolvedSkillIds));

                if (resolvedSkillIds.Length == 0)
                    continue;

                PlayerCharacter cardOwner = step.ResolveCardOwner(skill);
                PlayerCharacter contextPlayer = battle.ResolveTeamCardContextPlayer(cardOwner);
                if (contextPlayer == null)
                    continue;

                if (step.UsesRandomGeneratedCard)
                {
                    foreach (SkillID skillId in resolvedSkillIds)
                    {
                        animationEntries.Add(
                            new CharacterControl.StatusCardInsertAnimationEntry(
                                contextPlayer,
                                skillId,
                                1,
                                skill.OwnerCharater,
                                step._pileTarget
                            )
                        );
                    }

                    continue;
                }

                if (step._pileTarget == BattleCardPileTarget.HandCards)
                    continue;

                animationEntries.Add(
                    new CharacterControl.StatusCardInsertAnimationEntry(
                        contextPlayer,
                        step._statusSkillId,
                        step.ResolveCount(skill),
                        skill.OwnerCharater,
                        step._pileTarget
                    )
                );
            }

            foreach ((AddCardsSkillStep step, SkillID[] skillIds) in resolvedApplies)
                step.ApplyBattleCards(skill, skillIds);

            if (
                animationEntries.Count > 0
                && characterControl != null
                && GodotObject.IsInstanceValid(characterControl)
            )
            {
                characterControl.PlayStatusCardInsertAnimation(animationEntries);
            }
        }

        private async Task ExecuteSingle(Skill skill)
        {
            int count = ResolveCount(skill);
            if (skill == null || count <= 0)
                return;

            PlayerCharacter cardOwner = ResolveCardOwner(skill);
            Battle battle = skill.OwnerCharater?.BattleNode;
            if (battle == null)
                return;

            PlayerCharacter contextPlayer = battle.ResolveTeamCardContextPlayer(cardOwner);
            CharacterControl characterControl = battle.CharacterControl;
            SkillID[] resolvedSkillIds = ResolveSkillIds(skill);
            bool spaceHandLayout = NeedsHandDrawEntryAnimation(skill, characterControl);
            ApplyBattleCards(skill, resolvedSkillIds);
            if (
                _pileTarget != BattleCardPileTarget.HandCards
                && characterControl != null
                && GodotObject.IsInstanceValid(characterControl)
                && contextPlayer != null
                && resolvedSkillIds.Length > 0
            )
            {
                if (UsesRandomGeneratedCard)
                {
                    var animationEntries = resolvedSkillIds
                        .Select(skillId => new CharacterControl.StatusCardInsertAnimationEntry(
                            contextPlayer,
                            skillId,
                            1,
                            skill.OwnerCharater,
                            _pileTarget
                        ))
                        .ToArray();
                    characterControl.PlayStatusCardInsertAnimation(
                        animationEntries
                    );
                }
                else
                {
                    characterControl.PlayStatusCardInsertAnimation(
                        new[]
                        {
                            new CharacterControl.StatusCardInsertAnimationEntry(
                                contextPlayer,
                                _statusSkillId,
                                count,
                                skill.OwnerCharater,
                                _pileTarget
                            ),
                        }
                    );
                }
            }

            if (
                _pileTarget == BattleCardPileTarget.HandCards
                && spaceHandLayout
                && characterControl != null
                && GodotObject.IsInstanceValid(characterControl)
            )
            {
                await battle.WaitForBattleEffectFrameAsync();
            }
        }

        private bool NeedsHandDrawEntryAnimation(Skill skill, CharacterControl characterControl)
        {
            int count = ResolveCount(skill);
            if (count <= 0 || _pileTarget != BattleCardPileTarget.HandCards)
                return false;

            Battle battle = skill?.OwnerCharater?.BattleNode;
            if (battle == null)
                return false;

            PlayerCharacter cardOwner = ResolveCardOwner(skill);
            PlayerCharacter contextPlayer = battle.ResolveTeamCardContextPlayer(cardOwner);
            if (
                contextPlayer == null
                || characterControl == null
                || !GodotObject.IsInstanceValid(characterControl)
            )
                return false;

            return characterControl.CanAnimateAddCardsToHand(contextPlayer, count);
        }

        private SkillID[] ResolveSkillIds(Skill skill)
        {
            int count = ResolveCount(skill);
            if (count <= 0)
                return Array.Empty<SkillID>();

            if (!UsesRandomGeneratedCard)
                return Enumerable.Repeat(_statusSkillId, count).ToArray();

            Battle battle = skill?.OwnerCharater?.BattleNode;
            PlayerCharacter cardOwner = ResolveCardOwner(skill);
            if (battle == null || cardOwner == null)
                return Array.Empty<SkillID>();

            var resolved = new List<SkillID>(count);
            for (int i = 0; i < count; i++)
            {
                SkillID? picked = battle.PickRandomGeneratedBattleSkillId(cardOwner);
                if (!picked.HasValue)
                    break;

                resolved.Add(picked.Value);
            }

            return resolved.ToArray();
        }

        private void ApplyBattleCards(Skill skill, IReadOnlyList<SkillID> skillIds = null)
        {
            if (skill == null || ResolveCount(skill) <= 0)
                return;

            Battle battle = skill.OwnerCharater?.BattleNode;
            if (battle == null)
                return;

            PlayerCharacter cardOwner = ResolveCardOwner(skill);
            if (!UsesRandomGeneratedCard) {
                int count = skillIds?.Count ?? ResolveCount(skill);
                battle.AddPlayerBattleStatusCards(cardOwner, _statusSkillId, count,
                    _pileTarget, skill.OwnerCharater);
                return;
            }
            foreach (SkillID skillId in skillIds ?? ResolveSkillIds(skill))
            {
                battle.AddPlayerBattleStatusCards(
                    cardOwner,
                    skillId,
                    1,
                    _pileTarget,
                    skill.OwnerCharater
                );
            }
        }

        private PlayerCharacter ResolveCardOwner(Skill skill)
        {
            Skill cardTemplate = Skill.GetSkill(_statusSkillId);
            if (cardTemplate?.IsStatusCard == true)
                return null;

            if (_cardOwner.Kind == TargetSelectionKind.DefaultRule)
                return ResolveStatusCardPilePlayer(skill);

            Character target = skill.ResolveFriendlyTarget(_cardOwner, dyingFilter: true);
            PlayerCharacter player = ResolveCardPileOwner(target);
            if (player != null)
                return player;

            return ResolveStatusCardPilePlayer(skill);
        }

        private static PlayerCharacter ResolveStatusCardPilePlayer(Skill skill)
        {
            Character owner = skill?.OwnerCharater;
            if (owner?.BattleNode == null)
                return null;

            PlayerCharacter ownerPlayer = ResolveCardPileOwner(owner);
            if (ownerPlayer != null)
                return ownerPlayer;

            return owner
                .BattleNode.GetOrderedTeamCharacters(
                    isPlayer: true,
                    includeSummons: false,
                    dyingFilter: true
                )
                .OfType<PlayerCharacter>()
                .FirstOrDefault()
                ?? owner
                    .BattleNode.GetOrderedTeamCharacters(
                        isPlayer: true,
                        includeSummons: false,
                        dyingFilter: false
                    )
                    .OfType<PlayerCharacter>()
                    .FirstOrDefault();
        }

        public override IEnumerable<string> Describe(Skill skill)
        {
            int count = ResolveCount(skill);
            if (count <= 0)
                yield break;

            string pileText = GetBattleCardPileTargetText(_pileTarget);
            if (UsesRandomGeneratedCard)
            {
                if (IsSelfFriendlyTarget(_cardOwner))
                {
                    yield return I18n.Format(
                        "skill.step.add_random_cards",
                        "从自身完整非基础牌池中随机生成{count}张卡牌，放入{pile}。",
                        ("pile", pileText),
                        ("count", count)
                    );
                    yield break;
                }

                yield return I18n.Format(
                    "skill.step.add_random_cards.target",
                    "从{target}的完整非基础牌池中随机生成{count}张卡牌，放入{pile}。",
                    ("target", FriendlyTargetTextForDescription(_cardOwner)),
                    ("pile", pileText),
                    ("count", count)
                );
                yield break;
            }

            string statusName =
                Skill.GetSkill(_statusSkillId)?.SkillName ?? _statusSkillId.ToString();
            bool isTeamStatusCard = Skill.GetSkill(_statusSkillId)?.IsStatusCard == true;
            if (isTeamStatusCard)
            {
                yield return I18n.Format(
                    "skill.step.add_team_status_cards",
                    "向全队{pile}塞入{count}张{status}。",
                    ("pile", pileText),
                    ("count", count),
                    ("status", statusName)
                );
                yield break;
            }

            if (IsSelfFriendlyTarget(_cardOwner))
            {
                yield return I18n.Format(
                    "skill.step.add_status_cards",
                    "向{pile}塞入{count}张{status}。",
                    ("pile", pileText),
                    ("count", count),
                    ("status", statusName)
                );
                yield break;
            }

            string targetText = FriendlyTargetTextForDescription(_cardOwner);
            yield return I18n.Format(
                "skill.step.add_cards.target",
                "向{target}的{pile}塞入{count}张{status}。",
                ("target", targetText),
                ("pile", pileText),
                ("count", count),
                ("status", statusName)
            );
        }

        private int ResolveCount(Skill skill) =>
            Math.Max(0, ResolveStepBaseValue(skill, _count, _countProvider));

        private static string GetBattleCardPileTargetText(BattleCardPileTarget target)
        {
            return target switch
            {
                BattleCardPileTarget.HandCards => I18n.Tr("ui.pile.hand", "手牌"),
                BattleCardPileTarget.DiscardPileCards => I18n.Tr("ui.pile.discard", "弃牌堆"),
                _ => I18n.Tr("ui.pile.draw", "抽牌堆"),
            };
        }

        public override IEnumerable<Character> PreviewHostileDebuffTargets(Skill skill)
        {
            return Array.Empty<Character>();
        }

        public override IEnumerable<Character> PreviewTargets(Skill skill)
        {
            if (!UsesRandomGeneratedCard && Skill.GetSkill(_statusSkillId)?.IsStatusCard == true)
                return Array.Empty<Character>();

            PlayerCharacter owner = ResolveCardOwner(skill);
            return owner != null ? new[] { owner } : Array.Empty<Character>();
        }
    }

    private sealed class EnergyTimesGateSkillStep : SkillStep
    {
        internal SkillStep[] ActionPreviewSteps(Skill skill) => CanPassTimesGate(skill, _times) ? _onPassSteps : Array.Empty<SkillStep>();
        private readonly Func<int> _times;
        private readonly Action<int> _setTimes;
        private readonly SkillStep[] _onPassSteps;

        public EnergyTimesGateSkillStep(
            Func<int> times,
            Action<int> setTimes,
            SkillStep[] onPassSteps
        )
        {
            _times = times;
            _setTimes = setTimes;
            _onPassSteps = onPassSteps ?? Array.Empty<SkillStep>();
        }

        public override async Task Execute(Skill skill)
        {
            if (ShouldAbortStepExecution(skill))
                return;

            if (!TryPassTimesGate(skill, _times, _setTimes))
                return;

            for (int i = 0; i < _onPassSteps.Length; i++)
            {
                if (ShouldAbortStepExecution(skill))
                    return;
                await ExecuteSkillStepAsync(skill, _onPassSteps[i]);
                if (ShouldAbortStepExecution(skill))
                    return;
            }
        }

        public override IEnumerable<string> Describe(Skill skill)
        {
            bool hasTimes = _times != null;
            bool consumesTimes = hasTimes && _setTimes != null;
            int currentTimes = hasTimes ? Math.Max(0, _times?.Invoke() ?? 0) : 0;

            if (hasTimes)
            {
                if (consumesTimes)
                    yield return I18n.Format(
                        "skill.step.times_gate.consume_header",
                        "次数-1(当前次数：{count})：",
                        ("count", currentTimes)
                    );
                else
                    yield return I18n.Format(
                        "skill.step.times_gate.current_header",
                        "当前次数：{count}：",
                        ("count", currentTimes)
                    );
            }

            for (int i = 0; i < _onPassSteps.Length; i++)
            {
                IEnumerable<string> lines = DescribeStepLines(skill, _onPassSteps, ref i);
                foreach (string line in lines.Where(x => !string.IsNullOrWhiteSpace(x)))
                    yield return I18n.Format(
                        "skill.step.effect_prefix",
                        "生效：{line}",
                        ("line", line)
                    );
            }
        }

        public override IEnumerable<Character> PreviewTargets(Skill skill)
        {
            if (!CanPassTimesGate(skill, _times))
                return Array.Empty<Character>();

            return CollectPreviewTargets(skill, _onPassSteps);
        }

        public override IEnumerable<PreviewDamageEntry> PreviewDamage(
            Skill skill,
            PreviewDamageContext context
        )
        {
            if (!CanPassTimesGate(skill, _times))
                return Array.Empty<PreviewDamageEntry>();

            return CollectPreviewDamage(skill, _onPassSteps, context);
        }

        public override IEnumerable<Character> PreviewHostileDebuffTargets(Skill skill)
        {
            if (!CanPassTimesGate(skill, _times))
                return Array.Empty<Character>();

            return CollectPreviewHostileDebuffTargets(skill, _onPassSteps);
        }

        public override IEnumerable<PreviewEffectEntry> PreviewEffects(
            Skill skill,
            PreviewDamageContext context
        )
        {
            if (!CanPassTimesGate(skill, _times))
                return Array.Empty<PreviewEffectEntry>();

            return CollectPreviewEffects(skill, _onPassSteps, context);
        }
    }

    private sealed class EnergyTimesWhileSkillStep : SkillStep
    {
        internal bool HasCustomTimes => _times != null;
        internal SkillStep[] ActionPreviewSteps => _loopSteps;
        internal int ActionPreviewLoopCount(Skill skill) => GetPreviewLoopCount(skill);
        private readonly Func<int> _times;
        private readonly Action<int> _setTimes;
        private readonly SkillStep[] _loopSteps;
        private readonly string _repeatCondition;
        private readonly int _baseTimes;

        public EnergyTimesWhileSkillStep(
            Func<int> times,
            Action<int> setTimes,
            SkillStep[] loopSteps,
            string repeatCondition = null,
            int baseTimes = 0
        )
        {
            _times = baseTimes > 0 ? () => baseTimes + Math.Max(0, times()) : times;
            _setTimes = setTimes;
            _loopSteps = loopSteps ?? Array.Empty<SkillStep>();
            _repeatCondition = repeatCondition;
            _baseTimes = baseTimes;
        }

        public override async Task Execute(Skill skill)
        {
            if (ShouldAbortStepExecution(skill))
                return;

            if (_loopSteps.Length == 0)
                return;

            if (_times == null)
            {
                int loopCount = skill.GetPaidEnergyLoopCount();
                for (int loopIndex = 0; loopIndex < loopCount; loopIndex++)
                {
                    if (ShouldAbortStepExecution(skill))
                        return;

                    for (int i = 0; i < _loopSteps.Length; i++)
                    {
                        if (ShouldAbortStepExecution(skill))
                            return;
                        await ExecuteSkillStepAsync(skill, _loopSteps[i]);
                        if (ShouldAbortStepExecution(skill))
                            return;
                    }
                }

                return;
            }

            // Delegate-only times mode: snapshot once, then consume locally.
            // This keeps WhileStep compatible with read-only Func<int> providers.
            if (_times != null && _setTimes == null)
            {
                int remainingTimes = Math.Max(0, _times());
                while (remainingTimes > 0)
                {
                    if (ShouldAbortStepExecution(skill))
                        return;

                    remainingTimes--;
                    for (int i = 0; i < _loopSteps.Length; i++)
                    {
                        if (ShouldAbortStepExecution(skill))
                            return;
                        await ExecuteSkillStepAsync(skill, _loopSteps[i]);
                        if (ShouldAbortStepExecution(skill))
                            return;
                    }
                }

                return;
            }

            while (TryPassTimesGate(skill, _times, _setTimes))
            {
                if (ShouldAbortStepExecution(skill))
                    return;

                for (int i = 0; i < _loopSteps.Length; i++)
                {
                    if (ShouldAbortStepExecution(skill))
                        return;
                    await ExecuteSkillStepAsync(skill, _loopSteps[i]);
                    if (ShouldAbortStepExecution(skill))
                        return;
                }
            }
        }

        public override IEnumerable<string> Describe(Skill skill)
        {
            bool hasTimes = _times != null;
            int loopCount = hasTimes
                ? Math.Max(0, _times?.Invoke() ?? 0)
                : skill?.GetPaidEnergyLoopCount() ?? 0;

            List<string> loopLines = CollectStepDescriptionLines(skill, _loopSteps);

            if (loopLines.Count == 0)
                yield break;

            if (!string.IsNullOrWhiteSpace(_repeatCondition))
            {
                yield return I18n.Format(
                    _baseTimes > 0 ? "skill.step.loop.repeat_per_with_base" : "skill.step.loop.repeat_per",
                    _baseTimes > 0
                        ? "先释放{base}次，{condition}额外释放一次（共{count}次）："
                        : "{condition}，释放一次({count})：",
                    ("condition", _repeatCondition),
                    ("base", _baseTimes),
                    ("count", loopCount)
                );
                foreach (string line in loopLines)
                    yield return line;
                yield break;
            }

            yield return I18n.Format(
                "skill.step.loop.times_prefix",
                "循环{count}次：\n{line}",
                ("count", loopCount),
                ("line", FormatBracketedDescriptionLines(loopLines))
            );
        }

        public override IEnumerable<Character> PreviewTargets(Skill skill)
        {
            if (!CanPassEnergyTimesLoop(skill, _times))
                return Array.Empty<Character>();

            return CollectPreviewTargets(skill, _loopSteps);
        }

        public override IEnumerable<PreviewDamageEntry> PreviewDamage(
            Skill skill,
            PreviewDamageContext context
        )
        {
            if (!CanPassEnergyTimesLoop(skill, _times))
                return Array.Empty<PreviewDamageEntry>();

            int loopCount = GetPreviewLoopCount(skill);
            if (loopCount <= 0)
                return Array.Empty<PreviewDamageEntry>();

            return CollectLoopPreviewDamage(skill, context, loopCount);
        }

        public override IEnumerable<Character> PreviewHostileDebuffTargets(Skill skill)
        {
            if (!CanPassEnergyTimesLoop(skill, _times))
                return Array.Empty<Character>();

            return CollectPreviewHostileDebuffTargets(skill, _loopSteps);
        }

        public override IEnumerable<PreviewEffectEntry> PreviewEffects(
            Skill skill,
            PreviewDamageContext context
        )
        {
            if (!CanPassEnergyTimesLoop(skill, _times))
                return Array.Empty<PreviewEffectEntry>();

            int loopCount = GetPreviewLoopCount(skill);
            if (loopCount <= 0)
                return Array.Empty<PreviewEffectEntry>();

            return CollectLoopPreviewEffects(skill, context, loopCount);
        }

        private int GetPreviewLoopCount(Skill skill)
        {
            if (_times != null)
                return Math.Max(0, _times());

            return skill?.GetPaidEnergyLoopCount() ?? 0;
        }

        private IEnumerable<PreviewDamageEntry> CollectLoopPreviewDamage(
            Skill skill,
            PreviewDamageContext context,
            int loopCount
        )
        {
            for (int loop = 0; loop < loopCount; loop++)
            {
                foreach (
                    PreviewDamageEntry entry in CollectPreviewDamage(skill, _loopSteps, context)
                )
                {
                    yield return entry;
                }
            }
        }

        private IEnumerable<PreviewEffectEntry> CollectLoopPreviewEffects(
            Skill skill,
            PreviewDamageContext context,
            int loopCount
        )
        {
            for (int loop = 0; loop < loopCount; loop++)
            {
                foreach (
                    PreviewEffectEntry entry in CollectPreviewEffects(skill, _loopSteps, context)
                )
                {
                    yield return entry;
                }
            }
        }
    }

    private static bool CanPassTimesGate(Skill skill, Func<int> times)
    {
        if (ShouldAbortStepExecution(skill) || skill?.OwnerCharater == null)
            return false;

        bool hasTimes = times != null;
        int currentTimes = hasTimes ? Math.Max(0, times()) : 0;
        if (hasTimes && currentTimes <= 0)
            return false;

        return true;
    }

    private static bool CanPassEnergyTimesLoop(Skill skill, Func<int> times)
    {
        if (!CanPassTimesGate(skill, times))
            return false;

        if (times == null)
            return skill.GetPaidEnergyLoopCount() > 0;

        return true;
    }

    private static bool TryPassTimesGate(Skill skill, Func<int> times, Action<int> setTimes)
    {
        if (ShouldAbortStepExecution(skill) || skill?.OwnerCharater == null)
            return false;

        bool hasTimes = times != null;
        int currentTimes = hasTimes ? Math.Max(0, times()) : 0;
        if (hasTimes && currentTimes <= 0)
            return false;

        if (hasTimes)
        {
            if (setTimes == null)
                return false;

            setTimes(Math.Max(0, currentTimes - 1));
        }

        return true;
    }

    private static async Task AttackTargetTimes(
        Skill skill,
        Character target,
        int damage,
        int times,
        bool applyAttackBuff = true
    )
    {
        if (ShouldAbortStepExecution(skill) || target == null || IsDummyTarget(skill, target))
            return;

        int totalHits = Math.Max(1, times);
        var slashSequence = new SwordSlashSequence(totalHits);
        int clamped = applyAttackBuff
            ? Math.Clamp(
                AttackBuff.ApplyOutgoingDamageModifiers(
                    skill.OwnerCharater,
                    damage + AttackBuff.TakeVigor(skill.OwnerCharater),
                    target,
                    consumeStacks: true
                ),
                0,
                9999
            )
            : Math.Clamp(damage, 0, 9999);

        for (int i = 0; i < totalHits; i++)
        {
            if (ShouldAbortStepExecution(skill) || target.State != Character.CharacterState.Normal)
                return;

            if (i == 0)
            {
                await skill.AttackAnimation(target, slashSequence);
            }
            else
            {
                Skill.PlayAttackSound(skill.OwnerCharater);
                skill.SpawnAttackHitEffect(target, slashSequence, i);
            }

            if (ShouldAbortStepExecution(skill))
                return;

            await target.GetHurt(
                clamped,
                skill?.OwnerCharater,
                damageKind: Character.DamageKind.Attack
            );
            if (skill.OwnerCharater is ObsessionElite hunter)
                hunter.FinishAttackHit(target);

            if (ShouldAbortStepExecution(skill))
                return;

            if (i < totalHits - 1)
                await Task.Delay(100);
        }
    }

    private static IEnumerable<string> DescribeStepLines(Skill skill, SkillStep[] steps, ref int index)
    {
        // Only combine neighboring steps with the same buff and displayed stack count.
        // Execution and target resolution still use the original individual steps.
        if (steps[index] is ApplyBuffFriendlySkillStep first
            && index + 1 < steps.Length
            && steps[index + 1] is ApplyBuffFriendlySkillStep second
            && first.TryDescribeWith(skill, second, out string line))
        {
            index++;
            return new[] { line };
        }

        return steps[index]?.Describe(skill) ?? Array.Empty<string>();
    }

    private static List<string> CollectStepDescriptionLines(Skill skill, SkillStep[] steps)
    {
        var result = new List<string>();
        if (steps == null || steps.Length == 0)
            return result;

        for (int i = 0; i < steps.Length; i++)
        {
            IEnumerable<string> lines = DescribeStepLines(skill, steps, ref i);
            result.AddRange(lines.Where(x => !string.IsNullOrWhiteSpace(x)));
        }

        return result;
    }

    private static string FormatQuotedStepBlock(IReadOnlyList<string> lines)
    {
        if (lines == null || lines.Count == 0)
            return string.Empty;

        return I18n.Format(
            "skill.step.quoted_block",
            "[color=#ffb347][font_size=18]「[/font_size][/color]{line}[color=#ffb347][font_size=18]」[/font_size][/color]",
            ("line", string.Join("\n", lines))
        );
    }

    private sealed class ConditionSkillStep : SkillStep
    {
        internal SkillStep[] ActionPreviewSteps => _condition?.Invoke() == true ? _onPassSteps : Array.Empty<SkillStep>();
        private readonly Func<bool> _condition;
        private readonly string _conditionDescription;
        private readonly SkillStep[] _onPassSteps;

        public ConditionSkillStep(
            Func<bool> condition,
            string conditionDescription,
            SkillStep[] onPassSteps
        )
        {
            _condition = condition;
            _conditionDescription = conditionDescription;
            _onPassSteps = onPassSteps ?? Array.Empty<SkillStep>();
        }

        public override async Task Execute(Skill skill)
        {
            if (ShouldAbortStepExecution(skill))
                return;

            if (_onPassSteps.Length == 0)
                return;

            bool pass = _condition?.Invoke() == true;
            if (!pass)
                return;

            for (int i = 0; i < _onPassSteps.Length; i++)
            {
                if (ShouldAbortStepExecution(skill))
                    return;
                await ExecuteSkillStepAsync(skill, _onPassSteps[i]);
                if (ShouldAbortStepExecution(skill))
                    return;
            }
        }

        public override IEnumerable<string> Describe(Skill skill)
        {
            if (_onPassSteps.Length == 0)
                yield break;

            List<string> passLines = CollectStepDescriptionLines(skill, _onPassSteps);
            if (passLines.Count == 0)
                yield break;

            if (!string.IsNullOrWhiteSpace(_conditionDescription))
                yield return I18n.Format(
                    "skill.step.condition.if",
                    "若{condition}：",
                    ("condition", _conditionDescription)
                );

            yield return FormatQuotedStepBlock(passLines);
        }

        public override IEnumerable<Character> PreviewTargets(Skill skill)
        {
            if (_condition?.Invoke() != true)
                return Array.Empty<Character>();

            return CollectPreviewTargets(skill, _onPassSteps);
        }

        public override IEnumerable<PreviewDamageEntry> PreviewDamage(
            Skill skill,
            PreviewDamageContext context
        )
        {
            if (_condition?.Invoke() != true)
                return Array.Empty<PreviewDamageEntry>();

            return CollectPreviewDamage(skill, _onPassSteps, context);
        }

        public override IEnumerable<Character> PreviewHostileDebuffTargets(Skill skill)
        {
            if (_condition?.Invoke() != true)
                return Array.Empty<Character>();

            return CollectPreviewHostileDebuffTargets(skill, _onPassSteps);
        }

        public override IEnumerable<PreviewEffectEntry> PreviewEffects(
            Skill skill,
            PreviewDamageContext context
        )
        {
            if (_condition?.Invoke() != true)
                return Array.Empty<PreviewEffectEntry>();

            return CollectPreviewEffects(skill, _onPassSteps, context);
        }
    }

    private sealed class BranchSkillStep : SkillStep
    {
        internal SkillStep[] ActionPreviewSteps => _condition?.Invoke() == true ? _onPassSteps : _onFailSteps;
        private readonly Func<bool> _condition;
        private readonly string _conditionDescription;
        private readonly SkillStep[] _onPassSteps;
        private readonly SkillStep[] _onFailSteps;

        public BranchSkillStep(
            Func<bool> condition,
            string conditionDescription,
            SkillStep[] onPassSteps,
            SkillStep[] onFailSteps
        )
        {
            _condition = condition;
            _conditionDescription = conditionDescription;
            _onPassSteps = onPassSteps ?? Array.Empty<SkillStep>();
            _onFailSteps = onFailSteps ?? Array.Empty<SkillStep>();
        }

        public override async Task Execute(Skill skill)
        {
            if (ShouldAbortStepExecution(skill))
                return;

            SkillStep[] activeSteps = _condition?.Invoke() == true ? _onPassSteps : _onFailSteps;
            if (activeSteps.Length == 0)
                return;

            for (int i = 0; i < activeSteps.Length; i++)
            {
                if (ShouldAbortStepExecution(skill))
                    return;
                await ExecuteSkillStepAsync(skill, activeSteps[i]);
                if (ShouldAbortStepExecution(skill))
                    return;
            }
        }

        public override IEnumerable<string> Describe(Skill skill)
        {
            bool hasPass = _onPassSteps.Length > 0;
            bool hasFail = _onFailSteps.Length > 0;
            if (!hasPass && !hasFail)
                yield break;

            if (!string.IsNullOrWhiteSpace(_conditionDescription))
                yield return I18n.Format(
                    "skill.step.condition.if",
                    "若{condition}：",
                    ("condition", _conditionDescription)
                );

            List<string> passLines = CollectStepDescriptionLines(skill, _onPassSteps);
            if (passLines.Count > 0)
                yield return FormatQuotedStepBlock(passLines);

            if (!hasFail)
                yield break;

            yield return I18n.Tr("skill.step.condition.else", "否则：");
            List<string> failLines = CollectStepDescriptionLines(skill, _onFailSteps);
            if (failLines.Count > 0)
                yield return FormatQuotedStepBlock(failLines);
        }

        public override IEnumerable<Character> PreviewTargets(Skill skill)
        {
            SkillStep[] activeSteps = _condition?.Invoke() == true ? _onPassSteps : _onFailSteps;
            return CollectPreviewTargets(skill, activeSteps);
        }

        public override IEnumerable<PreviewDamageEntry> PreviewDamage(
            Skill skill,
            PreviewDamageContext context
        )
        {
            SkillStep[] activeSteps = _condition?.Invoke() == true ? _onPassSteps : _onFailSteps;
            return CollectPreviewDamage(skill, activeSteps, context);
        }

        public override IEnumerable<Character> PreviewHostileDebuffTargets(Skill skill)
        {
            SkillStep[] activeSteps = _condition?.Invoke() == true ? _onPassSteps : _onFailSteps;
            return CollectPreviewHostileDebuffTargets(skill, activeSteps);
        }

        public override IEnumerable<PreviewEffectEntry> PreviewEffects(
            Skill skill,
            PreviewDamageContext context
        )
        {
            SkillStep[] activeSteps = _condition?.Invoke() == true ? _onPassSteps : _onFailSteps;
            return CollectPreviewEffects(skill, activeSteps, context);
        }
    }

    private sealed class TextSkillStep : SkillStep
    {
        private readonly string _line;

        public TextSkillStep(string line)
        {
            _line = line;
        }

        public override Task Execute(Skill skill)
        {
            return Task.CompletedTask;
        }

        public override IEnumerable<string> Describe(Skill skill)
        {
            if (!string.IsNullOrWhiteSpace(_line))
                yield return _line;
        }
    }

    private sealed class DelegateSkillStep : SkillStep
    {
        private readonly Func<Skill, Task> _execute;
        private readonly Func<Skill, IEnumerable<string>> _describe;

        private readonly Func<Skill, IEnumerable<PreviewEffectEntry>> _preview;

        public override IEnumerable<PreviewEffectEntry> PreviewEffects(Skill skill, PreviewDamageContext context) =>
            _preview?.Invoke(skill) ?? [];

        public DelegateSkillStep(
            Func<Skill, Task> execute,
            Func<Skill, IEnumerable<string>> describe,
            Func<Skill, IEnumerable<PreviewEffectEntry>> preview
        )
        {
            _execute = execute;
            _describe = describe;
            _preview = preview;
        }

        public override Task Execute(Skill skill)
        {
            if (_execute == null)
                return Task.CompletedTask;

            return _execute(skill) ?? Task.CompletedTask;
        }

        public override IEnumerable<string> Describe(Skill skill)
        {
            return _describe?.Invoke(skill) ?? Array.Empty<string>();
        }
    }
}
