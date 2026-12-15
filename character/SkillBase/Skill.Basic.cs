public partial class BasicAttack : Skill
{
    public override SkillTypes SkillType => SkillTypes.Attack;

    public override string SkillName { get; set; } = I18n.Tr("skill.basic_attack.name", "基础攻击");

    protected override SkillPlan BuildPlan()
    {
        return new SkillPlan(
            this,
            AttackStep(baseDamage: V("BaseDamage"), multiplier: V("Multiplier"), times: V("HitCount"))
        );
    }
}

public partial class BasicDefense : Skill
{
    private int BaseBlock => V(nameof(BaseBlock));
    private int SurvivabilityMultiplier => V(nameof(SurvivabilityMultiplier));

    public override SkillTypes SkillType => SkillTypes.Permanent;

    public override string SkillName { get; set; } =
        I18n.Tr("skill.basic_defense.name", "基础防御");

    protected override SkillPlan BuildPlan()
    {
        return new SkillPlan(
            this,
            BlockStep(
                baseBlock: V("BaseBlock"),
                multiplier: V("SurvivabilityMultiplier")
            )
        );
    }
}
