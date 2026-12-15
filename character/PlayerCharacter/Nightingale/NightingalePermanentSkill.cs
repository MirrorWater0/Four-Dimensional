public partial class NightingalePermanentSkill { }

public partial class FlashOfLight : Skill
{
    private int VulnerableStacks => V(nameof(VulnerableStacks));
    private int BaseBlock => V(nameof(BaseBlock));

    public override SkillTypes SkillType => SkillTypes.Permanent;

    public override string SkillName { get; set; } = "闪耀之光";

    protected override SkillPlan BuildPlan()
    {
        return new SkillPlan(
            this,
            ApplyBuffHostile(
                buffName: Buff.BuffName.Vulnerable,
                stacks: VulnerableStacks,
                target: HostileTargetReference.RandomPreview
            ),
            BlockStep(target: TargetReference.Self, baseBlock: BaseBlock, multiplier: V("Multiplier"))
        );
    }
}

public partial class AfterimageWard : Skill
{
    public override SkillRarity Rarity => SkillRarity.Uncommon;
    private int BaseBlock => V(nameof(BaseBlock));
    private int AfterimageStacks => V(nameof(AfterimageStacks));

    public override SkillTypes SkillType => SkillTypes.Permanent;

    public override string SkillName { get; set; } = "月落残影";

    protected override SkillPlan BuildPlan()
    {
        return new SkillPlan(
            this,
            BlockStep(baseBlock: BaseBlock, multiplier: V("Multiplier")),
            BlockStep(target: TargetReference.Next, baseBlock: BaseBlock, multiplier: V("Multiplier")),
            ApplyBuffFriendly(
                buffName: Buff.BuffName.Afterimage,
                stacks: AfterimageStacks,
                target: TargetReference.Next
            )
        );
    }
}

public partial class NightwovenBarrier : Skill
{
    public override string SkillName { get; set; } = I18n.Tr("skill.nightwoven_barrier.name", "织夜屏障");
    public override SkillTypes SkillType => SkillTypes.Permanent;
    protected override bool PreviewDependsOnEnemyTargets => true;

    protected override SkillPlan BuildPlan() =>
        new SkillPlan(
            this,
            BlockTargetedAlliesStep(V("BaseBlock")),
            AddCardsStep(SkillID.DazeStatus, V("DazeCount"), BattleCardPileTarget.DrawPileCards)
        );
}

public partial class MoonveilRelay : Skill
{
    public override string SkillName { get; set; } = I18n.Tr("skill.moonveil_relay.name", "月幕分护");
    public override SkillTypes SkillType => SkillTypes.Permanent;
    public override SkillRarity Rarity => SkillRarity.Uncommon;
    protected override SkillPlan BuildPlan()
    {
        return new SkillPlan(
            this,
            BlockStep(baseBlock: V("BaseBlock"), multiplier: 1),
            ShareAllBlockWhileInvisibleStep(V("BaseBlock"))
        );
    }
}

public partial class ShadowBladeWard : Skill
{
    private int BaseBlock => V(nameof(BaseBlock));

    public override SkillTypes SkillType => SkillTypes.Permanent;

    public override string SkillName { get; set; } = "隐刃守势";

    protected override SkillPlan BuildPlan()
    {
        string powerName = "力量";
        string invisibleName = Buff.BuffName.Invisible.GetDescription();

        return new SkillPlan(
            this,
            BlockStep(target: TargetReference.Self, baseBlock: BaseBlock, multiplier: V("Multiplier")),
            CustomStep(
                async skill =>
                {
                    Character caster = skill?.OwnerCharater;
                    Battle battle = caster?.BattleNode;
                    if (battle == null)
                        return;

                    foreach (
                        Character ally in battle.GetOrderedTeamCharacters(
                            isPlayer: true,
                            includeSummons: false,
                            dyingFilter: true
                        )
                    )
                    {
                        if (
                            ally is not PlayerCharacter player
                            || !player.HasActiveStartActionBuff(Buff.BuffName.Invisible)
                        )
                            continue;

                        await player.IncreaseProperties(PropertyType.Power, V("InvisiblePowerGain"), caster);
                    }

                    return;
                },
                _ =>
                    new[]
                    {
                        $"每一位拥有{invisibleName}的角色获得{V("InvisiblePowerGain")}点{powerName}。",
                    }
            )
        );
    }
}
