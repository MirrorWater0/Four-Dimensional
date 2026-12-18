using System.Linq;
using System.Threading.Tasks;

public partial class Chronomoth : EnemyCharacter {
    internal static int PassivePowerGain => EnemyTuning.GetRequiredInt(nameof(Chronomoth), nameof(PassivePowerGain));
    public static string PassiveText => $"每受到一段攻击，己方全阵各获得{PassivePowerGain}点力量。";

    public override Task GetHurt(float damage, Character source = null,
        DamageKind damageKind = DamageKind.Other, bool ignoreBlock = false) {
        if (damageKind != DamageKind.Attack || BattleNode is not Battle battle || Life <= 0)
            return base.GetHurt(damage, source, damageKind, ignoreBlock);
        return battle.ExecuteBattleEffectAsync(async () => {
            await base.GetHurt(damage, source, damageKind, ignoreBlock);
            int gain = PassivePowerGain;
            if (gain <= 0 || battle.ShouldAbortSkillResolution()) return;
            using var effect = BeginEffectSource("食刻");
            foreach (var ally in battle.GetTeamCharacters(IsPlayer, includeSummons: true).ToArray())
                if (ally.State == CharacterState.Normal && ally.Life > 0)
                    await ally.IncreaseProperties(PropertyType.Power, gain, this);
        }, "食刻");
    }
}

public partial class ChronomothRegedit : EnemyRegedit {
    public ChronomothRegedit() {
        CharacterName = "噬刻蛾";
        PortaitPath = "res://asset/EnemyCharater/Chronomoth.png";
        CharacterScenePath = "res://character/EnemyCharacter/Chronomoth.tscn";
        PassiveName = "食刻";
        PassiveDescription = Chronomoth.PassiveText;
        RandomizeIntentionCycleStart = true;
        IntentionCycle = [
            SkillID.ChronomothFlutter, SkillID.ChronomothFeed,
            SkillID.ChronomothRewind, SkillID.ChronomothFlutter,
        ];
    }
}

public partial class ChronomothFlutter : Skill {
    public override SkillTypes SkillType => SkillTypes.Attack;
    public override string SkillName { get; set; } = "振翅";
    protected override SkillPlan BuildPlan() => new(this,
        AttackStep(V("BaseDamage"),
            multiplier: V("Multiplier"), target: HostileTargetReference.All, times: V("HitCount")));
}

public partial class ChronomothFeed : Skill {
    public override SkillTypes SkillType => SkillTypes.Attack;
    public override string SkillName { get; set; } = "啃噬";
    protected override SkillPlan BuildPlan() => new(this,
        AttackStep(V("BaseDamage"),
            multiplier: V("Multiplier"), times: V("HitCount")));
}

public partial class ChronomothRewind : Skill {
    public override SkillTypes SkillType => SkillTypes.Survive;
    public override string SkillName { get; set; } = "逆时";
    protected override SkillPlan BuildPlan() => new(this,
        BlockStep(V("BaseBlock"), multiplier: V("Multiplier"),target: TargetReference.All));
}
