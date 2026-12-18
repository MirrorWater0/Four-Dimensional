using System.Threading.Tasks;

public partial class BellLeviathan : EnemyCharacter {
    internal static int InterruptLifeLoss => EnemyTuning.GetRequiredInt(nameof(BellLeviathan), nameof(InterruptLifeLoss));
    private static int InterruptThresholdGain => EnemyTuning.GetRequiredInt(nameof(BellLeviathan), nameof(InterruptThresholdGain));
    internal static int PassivePowerGain => EnemyTuning.GetRequiredInt(nameof(BellLeviathan), nameof(PassivePowerGain));

    public static string PassiveText => $"「终末长鸣」可被本轮累计生命损失打断，初始阈值为{InterruptLifeLoss}点。每次被打断立即获得{PassivePowerGain}点力量，阈值提高{InterruptThresholdGain}点。";

    private int _lostLife;
    private int _interruptCount;
    private int InterruptThreshold => InterruptLifeLoss + _interruptCount * InterruptThresholdGain;
    internal bool WillInterrupt(int additionalLoss) => CurrentIntentionSkill is BellLeviathanToll
        && _lostLife + additionalLoss >= InterruptThreshold;

    public override string PassiveDescription {
        get {
            if (CurrentIntentionSkill is BellLeviathanToll)
                return $"{base.PassiveDescription} 打断进度 {_lostLife}/{InterruptThreshold}。";
            return _interruptCount > 0 ? $"{base.PassiveDescription} 当前阈值为{InterruptThreshold}点。" : base.PassiveDescription;
        }
        set => base.PassiveDescription = value;
    }

    protected override string BuildIntentionDamageTargetSummary(Skill.PreviewEffectEntry[] damage) {
        string summary = base.BuildIntentionDamageTargetSummary(damage);
        return CurrentIntentionSkill is BellLeviathanToll
            ? $"{summary} · 打断 {_lostLife}/{InterruptThreshold}" : summary;
    }

    protected override async Task OnLifeLostAsync(int amount) {
        if (CurrentIntentionSkill is not BellLeviathanToll) return;
        _lostLife += amount;
        if (!WillInterrupt(0)) {
            RefreshIntentionDisplayForCurrentState();
            return;
        }

        using var effect = BeginEffectSource("失声");
        _interruptCount++;
        ReplaceIntention(SkillID.BellLeviathanSilence);
        if (PassivePowerGain > 0)
            await IncreaseProperties(PropertyType.Power, PassivePowerGain, this);
    }

    public override void OnTurnEnd() {
        _lostLife = 0;
        base.OnTurnEnd();
    }
}

public partial class BellLeviathanRegedit : EnemyRegedit {
    public BellLeviathanRegedit() {
        CharacterName = "鸣钟鲸";
        PortaitPath = "res://asset/EnemyCharater/BellLeviathan.png";
        CharacterScenePath = "res://character/EnemyCharacter/BellLeviathan.tscn";
        PassiveName = "失声";
        PassiveDescription = BellLeviathan.PassiveText;
        IntentionCycle = [
            SkillID.BellLeviathanTide, SkillID.BellLeviathanToll,
            SkillID.BellLeviathanDive, SkillID.BellLeviathanTide, SkillID.BellLeviathanToll,
        ];
        ConditionalSkillIDs = [SkillID.BellLeviathanSilence];
    }
}

public partial class BellLeviathanTide : Skill {
    public override SkillTypes SkillType => SkillTypes.Attack;
    public override string SkillName { get; set; } = "潮汐";
    protected override SkillPlan BuildPlan() => new(this,
        AttackStep(V("BaseDamage"), multiplier: V("Multiplier"), times: V("HitCount")));
}

public partial class BellLeviathanToll : Skill {
    public override SkillTypes SkillType => SkillTypes.Attack;
    public override string SkillName { get; set; } = "终末长鸣";
    protected override SkillPlan BuildPlan() => new(this,
        AttackStep(V("BaseDamage"), multiplier: V("Multiplier"), target: HostileTargetReference.All, times: V("HitCount")));
}

public partial class BellLeviathanDive : Skill {
    public override SkillTypes SkillType => SkillTypes.Survive;
    public override string SkillName { get; set; } = "深潜";
    protected override SkillPlan BuildPlan() => new(this,
        BlockStep(V("BaseBlock"), multiplier: V("Multiplier")),
        ModifyPropertyStep(PropertyType.Power, V("PowerGain")));
}

public partial class BellLeviathanSilence : Skill {
    public override SkillTypes SkillType => SkillTypes.Special;
    public override string SkillName { get; set; } = "失声";
    protected override SkillPlan BuildPlan() => new(this,
        TextStep("本次行动不攻击。"));
}
