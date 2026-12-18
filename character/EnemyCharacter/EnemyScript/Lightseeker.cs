using System.Linq;

public partial class Lightseeker : EnemyCharacter {
    public static string PassiveText => "生成攻击意图时，锁定当前生命值最高的可选角色。";

    internal override Character[] PreferredIntentionTargets(Character[] candidates) {
        if (candidates.Length <= 1) return candidates;
        int highestLife = candidates.Max(target => target.Life);
        return candidates.Where(target => target.Life == highestLife).ToArray();
    }
}

public partial class LightseekerRegedit : EnemyRegedit {
    public LightseekerRegedit() {
        CharacterName = "逐光者";
        PortaitPath = "res://asset/EnemyCharater/Lightseeker.png";
        CharacterScenePath = "res://character/EnemyCharacter/Lightseeker.tscn";
        PassiveName = "追光";
        PassiveDescription = Lightseeker.PassiveText;
        IntentionCycle = [
            SkillID.LightseekerPounce, SkillID.LightseekerBite, SkillID.LightseekerHunt,
        ];
    }
}

public partial class LightseekerPounce : Skill {
    public override SkillTypes SkillType => SkillTypes.Attack;
    public override string SkillName { get; set; } = "追袭";
    protected override SkillPlan BuildPlan() => new(this,
        AttackStep(V("BaseDamage"), multiplier: V("Multiplier"), times: V("HitCount")),ApplyBuffHostile(Buff.BuffName.Vulnerable,V("vulnerablestack")));
}

public partial class LightseekerBite : Skill {
    public override SkillTypes SkillType => SkillTypes.Attack;
    public override string SkillName { get; set; } = "撕咬";
    protected override SkillPlan BuildPlan() => new(this,
        AttackStep(V("BaseDamage"), multiplier: V("Multiplier"), times: V("HitCount")),LowerTargetPropertyStep(PropertyType.Survivability,V("surdown")));
}

public partial class LightseekerHunt : Skill {
    public override SkillTypes SkillType => SkillTypes.Attack;
    public override string SkillName { get; set; } = "猎杀";
    protected override SkillPlan BuildPlan() => new(this,
        AttackStep(V("BaseDamage"), multiplier: V("Multiplier"), times: V("HitCount")),ModifyPropertyStep(PropertyType.Power,V("power")));
}
