using Godot;

public partial class PhaseRay : EnemyCharacter {
    internal static int HitsPerRayDeath => EnemyTuning.GetRequiredInt(nameof(PhaseRay), nameof(HitsPerRayDeath));
    public static string PassiveText => $"每当另一只双相星鳐死亡，本场战斗中「日蚀」的攻击段数增加{HitsPerRayDeath}段。";

    internal int BonusHits { get; private set; }

    internal void OnOtherRayDefeated() {
        int gain = HitsPerRayDeath;
        if (gain <= 0) return;
        BonusHits += gain;
        // AttackStep caches its hit count even while 月隐 is the active intention.
        foreach (var skill in Skills) {
            if (skill is not PhaseRayEclipse) continue;
            skill.RefreshTuning();
            CardEffectPreviewEcs.InvalidateSkill(skill);
        }
        InvalidateSkillTooltipCache();
        BuffHintLabel.Spawn(this, $"日蚀 +{gain}段", GlobalPosition + new Vector2(0, 150));
    }

    protected override int InitialIntentionCycleStep => Registry.PositionIndex == 2 ? 1 : 0;

    protected override SkillID ResolveCycleSkill(SkillID scheduled) {
        if (Sprite != null)
            Sprite.SelfModulate = scheduled == SkillID.PhaseRayEclipse
                ? new Color(1.15f, 1.05f, 0.82f) : new Color(0.65f, 0.85f, 1.18f);
        return scheduled;
    }
}

public partial class PhaseRayRegedit : EnemyRegedit {
    public PhaseRayRegedit() {
        CharacterName = "双相星鳐";
        PortaitPath = "res://asset/EnemyCharater/PhaseRay.png";
        CharacterScenePath = "res://character/EnemyCharacter/PhaseRay.tscn";
        PassiveName = "双相";
        PassiveDescription = PhaseRay.PassiveText;
        IntentionCycle = [SkillID.PhaseRayEclipse, SkillID.PhaseRayVeil];
    }
}

public partial class PhaseRayEclipse : Skill {
    public override SkillTypes SkillType => SkillTypes.Attack;
    public override string SkillName { get; set; } = "日蚀";
    protected override SkillPlan BuildPlan() => new(this,
        AttackStep(V("BaseDamage"), multiplier: V("Multiplier"),
            times: Mathf.Max(1, V("HitCount")) + ((OwnerCharater as PhaseRay)?.BonusHits ?? 0)));
}

public partial class PhaseRayVeil : Skill {
    public override SkillTypes SkillType => SkillTypes.Survive;
    public override string SkillName { get; set; } = "月隐";
    protected override SkillPlan BuildPlan() => new(this,
        BlockStep(V("BaseBlock"), multiplier: V("Multiplier")),
        ModifyPropertyStep(PropertyType.Power, V("PowerGain")));
}
