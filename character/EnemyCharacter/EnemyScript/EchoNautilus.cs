using System.Linq;

public partial class EchoNautilus : EnemyCharacter {
    public static string PassiveText => "下轮复唱其他敌人本轮最后一次攻击：单体沿用原目标，全体则攻击全阵。不复制附加效果，无记录时使用低语。";

    private Character _lastTarget;
    private bool _lastWasArea;
    private Character _echoTarget;

    public override void OnTurnStart() {
        base.OnTurnStart();
        // The current echo remains locked even if an ally acts before us.
        _lastTarget = null;
        _lastWasArea = false;
    }

    internal override void OnAllyAttack(Character target, bool area) {
        _lastTarget = target;
        _lastWasArea = area;
    }

    protected override SkillID ResolveCycleSkill(SkillID scheduled) {
        _echoTarget = _lastTarget;
        if (_lastWasArea) return SkillID.EchoNautilusChorus;
        return _lastTarget == null ? scheduled : SkillID.EchoNautilusRepeat;
    }

    internal override Character[] PreferredIntentionTargets(Character[] candidates) =>
        candidates.Contains(_echoTarget) ? [_echoTarget] : candidates;
}

public partial class EchoNautilusRegedit : EnemyRegedit {
    public EchoNautilusRegedit() {
        CharacterName = "复唱螺";
        PortaitPath = "res://asset/EnemyCharater/EchoNautilus.png";
        CharacterScenePath = "res://character/EnemyCharacter/EchoNautilus.tscn";
        PassiveName = "复唱";
        PassiveDescription = EchoNautilus.PassiveText;
        IntentionCycle = [SkillID.EchoNautilusWhisper];
        ConditionalSkillIDs = [SkillID.EchoNautilusRepeat, SkillID.EchoNautilusChorus];
    }
}

public partial class EchoNautilusWhisper : Skill {
    public override SkillTypes SkillType => SkillTypes.Attack;
    public override string SkillName { get; set; } = "低语";
    protected override SkillPlan BuildPlan() => new(this,
        AttackStep(V("BaseDamage"), multiplier: V("Multiplier"), times: V("HitCount")));
}

public partial class EchoNautilusRepeat : Skill {
    public override SkillTypes SkillType => SkillTypes.Attack;
    public override string SkillName { get; set; } = "复唱";
    protected override SkillPlan BuildPlan() => new(this,
        AttackStep(V("BaseDamage"), multiplier: V("Multiplier"), times: V("HitCount")));
}

public partial class EchoNautilusChorus : Skill {
    public override SkillTypes SkillType => SkillTypes.Attack;
    public override string SkillName { get; set; } = "合鸣";
    protected override SkillPlan BuildPlan() => new(this,
        AttackStep(V("BaseDamage"), multiplier: V("Multiplier"), target: HostileTargetReference.All, times: V("HitCount")));
}
