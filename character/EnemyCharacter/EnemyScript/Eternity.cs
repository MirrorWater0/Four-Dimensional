using System;
using System.Threading.Tasks;
using Godot;

public partial class Eternity : EnemyCharacter {
    internal static int ClockLimit => EnemyTuning.GetRequiredInt(nameof(Eternity), nameof(ClockLimit));
    internal static int MidnightDamage => EnemyTuning.GetRequiredInt(nameof(Eternity), nameof(MidnightDamage));
    internal static int PassivePowerGain => EnemyTuning.GetRequiredInt(nameof(Eternity), nameof(PassivePowerGain));

    private SpecialBuff _midnight;
    internal int Ticks => _midnight?.Stack ?? 0;

    internal static string MidnightDescription =>
        $"敌方打牌每消耗1点能量，获得1层。满{ClockLimit}层时，对敌方全阵造成{MidnightDamage}点伤害，自身获得{PassivePowerGain}点力量。触发后清零。";

    internal event Action Midnight;

    public override void Initialize() {
        base.Initialize();
        _midnight = SpecialBuff.AttachMidnight(this);
    }

    internal async Task AdvanceClockAsync(int paidEnergy) {
        var battle = BattleNode;
        if (paidEnergy <= 0 || Life <= 0 || State != CharacterState.Normal
            || battle == null || battle.ShouldAbortSkillResolution() || battle.HasBattleEnded()) return;

        _midnight.SetMidnightTicks((int)Math.Min((long)Ticks + paidEnergy, ClockLimit));
        if (Ticks < ClockLimit) return;

        using var source = BeginEffectSource("零点");
        _midnight.FlashTrigger();
        Midnight?.Invoke();
        BuffHintLabel.Spawn(this, "零点", GlobalPosition + new Vector2(0, -110));

        // All living targets take the same blockable, non-attack hit before any death resolves.
        battle.BeginDeferredDyingResolution();
        try {
            foreach (var target in battle.GetOrderedTeamCharacters(true, includeSummons: true, dyingFilter: true)) {
                if (battle.ShouldAbortSkillResolution()) return;
                if (IsInstanceValid(target) && target.State == CharacterState.Normal && MidnightDamage > 0)
                    await target.GetHurt(MidnightDamage, this, DamageKind.Other);
            }
        } finally {
            await battle.EndDeferredDyingResolutionAsync();
        }

        if (await battle.ResolveBattleOverAfterSkillAsync() || !IsInstanceValid(this)
            || State != CharacterState.Normal || Life <= 0) return;
        if (PassivePowerGain > 0)
            await IncreaseProperties(PropertyType.Power, PassivePowerGain, this);
        if (battle.ShouldAbortSkillResolution()) return;

        _midnight.SetMidnightTicks(0);
    }
}

public partial class EternityRegedit : EnemyRegedit {
    public EternityRegedit() {
        CharacterName = "永劫";
        PortaitPath = "res://asset/EnemyCharater/Eternity.png";
        CharacterScenePath = "res://character/EnemyCharacter/Eternity.tscn";
        PassiveName = "子夜";
        PassiveDescription = "战斗开始时获得「子夜」。";
        IntentionCycle = [SkillID.EternityAnchor, SkillID.EternityUndertow, SkillID.EternitySink, SkillID.EternityCalm];
    }
}

public partial class EternityAnchor : Skill {
    public override SkillTypes SkillType => SkillTypes.Attack;
    public override string SkillName { get; set; } = "落锚";
    protected override SkillPlan BuildPlan() => new(this,
        AttackStep(V("BaseDamage"), multiplier: V("Multiplier"), times: V("HitCount")),
        BlockStep(V("BaseBlock"), multiplier: V("Multiplier")));
}

public partial class EternityUndertow : Skill {
    public override SkillTypes SkillType => SkillTypes.Attack;
    public override string SkillName { get; set; } = "暗流";
    protected override SkillPlan BuildPlan() => new(this,
        AttackStep(V("BaseDamage"), multiplier: V("Multiplier"), times: V("HitCount")),
        ApplyBuffHostile(Buff.BuffName.Frail, V("FrailStacks"), HostileTargetReference.All),
        LockHighestBlockStep());
}

public partial class EternitySink : Skill {
    public override SkillTypes SkillType => SkillTypes.Attack;
    public override string SkillName { get; set; } = "沉没";
    protected override SkillPlan BuildPlan() => new(this,
        AttackStep(V("BaseDamage"), multiplier: V("Multiplier"), times: V("HitCount"),
            target: HostileTargetReference.All));
}

public partial class EternityCalm : Skill {
    public override SkillTypes SkillType => SkillTypes.Survive;
    public override string SkillName { get; set; } = "静海";
    protected override SkillPlan BuildPlan() => new(this,
        BlockStep(V("BaseBlock"), multiplier: V("Multiplier")),
        ModifyPropertyStep(PropertyType.Power, V("PowerGain")));
}
