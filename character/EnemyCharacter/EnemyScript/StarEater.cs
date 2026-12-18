using System.Threading.Tasks;

public partial class StarEater : EnemyCharacter {
    internal static int PassivePowerGain => EnemyTuning.GetRequiredInt(nameof(StarEater), nameof(PassivePowerGain));
    internal static int CollapseVulnerable => EnemyTuning.GetRequiredInt(nameof(StarEater), nameof(CollapseVulnerable));

    public static string PassiveText => $"每场战斗一次：生命首次降至一半或以下且存活时，获得{PassivePowerGain}点力量和{CollapseVulnerable}层易伤，本次意图替换为崩解。";

    public override bool IgnoresTargetRestrictions => true;
    private bool _collapsed;

    internal bool WillCollapse(int remainingLife) => !_collapsed && remainingLife > 0 && remainingLife <= BattleMaxLife / 2;

    protected override async Task OnLifeLostAsync(int amount) {
        if (!WillCollapse(Life)) return;
        _collapsed = true;
        using var effect = BeginEffectSource("星核崩解");
        ReplaceIntention(SkillID.StarEaterCollapse);
        if (CollapseVulnerable > 0)
            HurtBuff.BuffAdd(Buff.BuffName.Vulnerable, this, CollapseVulnerable, this);
        await IncreaseProperties(PropertyType.Power, PassivePowerGain, this);
    }
}

public partial class StarEaterRegedit : EnemyRegedit {
    public StarEaterRegedit() {
        CharacterName = "葬星者";
        PortaitPath = "res://asset/EnemyCharater/StarEater.png";
        CharacterScenePath = "res://character/EnemyCharacter/StarEater.tscn";
        PassiveName = "星核崩解";
        PassiveDescription = StarEater.PassiveText + "\n「星域必中」无视嘲讽、隐身等选敌限制，攻击必定命中敌方全阵。";
        IntentionCycle = [
            SkillID.StarEaterGravity, SkillID.StarEaterDevour,
            SkillID.StarEaterFall,
        ];
        ConditionalSkillIDs = [SkillID.StarEaterCollapse];
    }
}

public partial class StarEaterGravity : Skill {
    public override SkillTypes SkillType => SkillTypes.Attack;
    public override string SkillName { get; set; } = "引力";
    protected override SkillPlan BuildPlan() => new(this,
        AttackStep(V("BaseDamage"), multiplier: V("Multiplier"), target: HostileTargetReference.All, times: V("HitCount")),
        ApplyBuffHostile(Buff.BuffName.Weaken,V("stack"))
        );
}

public partial class StarEaterDevour : Skill {
    public override SkillTypes SkillType => SkillTypes.Attack;
    public override string SkillName { get; set; } = "吞星";
    protected override SkillPlan BuildPlan() => new(this,
        AttackStep(V("BaseDamage"), multiplier: V("Multiplier"), times: V("HitCount"), target: HostileTargetReference.All),
        ApplyBuffFriendly(Buff.BuffName.Explosion, V("ExplosionStacks"), TargetReference.Self));
}

public partial class StarEaterFall : Skill {
    public override SkillTypes SkillType => SkillTypes.Special;
    public override string SkillName { get; set; } = "星陨";
    protected override SkillPlan BuildPlan() => new(this,
        AttackStep(V("BaseDamage"), multiplier: V("Multiplier"), target: HostileTargetReference.All, times: V("HitCount")),
        ApplyBuffHostile(Buff.BuffName.Frail, V("FrailStacks"), HostileTargetReference.All));
}

public partial class StarEaterCollapse : Skill {
    public override SkillTypes SkillType => SkillTypes.Special;
    public override string SkillName { get; set; } = "崩解";
    protected override SkillPlan BuildPlan() => new(this,
        ApplyBuffFriendly(Buff.BuffName.Explosion, V("ExplosionStacks"), TargetReference.Self));
}
