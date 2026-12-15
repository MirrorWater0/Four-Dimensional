public partial class KasiyaPermanentSkill { }

public partial class ShockWave : Skill
{
    private int WeakenStacks => V(nameof(WeakenStacks));
    private int BaseBlock => V(nameof(BaseBlock));

    public override string SkillName { get; set; } = "冲击波";

    public override SkillTypes SkillType => SkillTypes.Permanent;

    protected override SkillPlan BuildPlan()
    {
        return new SkillPlan(
            this,
            BlockStep(baseBlock: BaseBlock, multiplier: V("Multiplier"),target: TargetReference.All),
            ApplyBuffHostile(
                buffName: Buff.BuffName.Weaken,
                stacks: WeakenStacks,
                target: HostileTargetReference.All
            )
        );
    }
}

public partial class ReNewedSpirit : Skill
{
    private int PowerGain => V(nameof(PowerGain));
    private int SurvivabilityGain => V(nameof(SurvivabilityGain));

    public override string SkillName { get; set; } = "重振精神";

    public override SkillTypes SkillType => SkillTypes.Permanent;

    protected override SkillPlan BuildPlan()
    {
        return new SkillPlan(
            this,
            BlockStep(baseBlock: V("BaseBlock"), multiplier: V("Multiplier")),
            ModifyPropertyStep(PropertyType.Power, PowerGain),
            ModifyPropertyStep(PropertyType.Survivability, SurvivabilityGain)
        );
    }
}

public partial class AbsouluteDefense : Skill
{
    public override string SkillName { get; set; } = "绝对防御";

    public override SkillRarity Rarity => SkillRarity.Rare;

    public override SkillTypes SkillType => SkillTypes.Permanent;

    protected override SkillPlan BuildPlan()
    {
        return new SkillPlan(
            this,
            WhileStep(
                loopSteps: [BlockStep(baseBlock: V("BaseBlock"), multiplier: V("Multiplier"))]
            ),
            ApplyBuffFriendly(Buff.BuffName.Taunt, V("TauntStacks"))
        );
    }
}

public partial class TauntingGuard : Skill
{
    private int TauntStacks => V(nameof(TauntStacks));
    private int BaseBlock => V(nameof(BaseBlock));

    public override string SkillName { get; set; } = "嘲讽守势";

    public override SkillTypes SkillType => SkillTypes.Permanent;

    protected override SkillPlan BuildPlan()
    {
        return new SkillPlan(
            this,
            ApplyBuffFriendly(
                buffName: Buff.BuffName.Taunt,
                stacks: TauntStacks,
                target: TargetReference.Self
            ),
            BlockStep(baseBlock: BaseBlock, multiplier: V("Multiplier"))
        );
    }
}

public partial class FractureRiposte : Skill
{
    public override string SkillName { get; set; } = I18n.Tr("skill.fracture_riposte.name", "裂痕反震");
    public override SkillTypes SkillType => SkillTypes.Permanent;

    protected override SkillPlan BuildPlan()
    {
        return new SkillPlan(
            this,
            BlockStep(baseBlock: V("BaseBlock"), multiplier: 1),
            HurtHostilesWithBuffStep(Buff.BuffName.Vulnerable, V("Damage"))
        );
    }
}

public partial class BloodforgedGuard : Skill
{
    public override string SkillName { get; set; } = I18n.Tr("skill.bloodforged_guard.name", "血铸壁垒");
    public override SkillTypes SkillType => SkillTypes.Permanent;
    public override SkillRarity Rarity => SkillRarity.Uncommon;
    protected override SkillPlan BuildPlan()
    {
        return new SkillPlan(
            this,
            BlockStep(baseBlock: V("BaseBlock"), target: TargetReference.All, multiplier: 2),
            AddCardsToHandStep(SkillID.WoundStatus, V("WoundCount"))
        );
    }
}

public partial class Resistance : Skill
{
    public override string SkillName { get; set; } = "抵御";

    public override SkillTypes SkillType => SkillTypes.Permanent;

    protected override SkillPlan BuildPlan()
    {
        return new SkillPlan(
            this,
            BlockStep(V("BaseBlock"), TargetReference.Self, multiplier: V("Multiplier")),
            ExhaustCardsStep(BattleCardPileTarget.HandCards, V("ExhaustCount"), false)
        );
    }
}
