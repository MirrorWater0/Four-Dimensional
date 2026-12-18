using System.Linq;
using System.Threading.Tasks;
using Godot;

public partial class ObsessionElite : EnemyCharacter {
    internal static int DisasterStacks => EnemyTuning.GetRequiredInt(nameof(ObsessionElite), nameof(DisasterStacks));
    public static string PassiveText => $"每轮首张手动打出的角色牌决定攻击目标。每段攻击后，给予目标{DisasterStacks}层灾祸。完全格挡也会触发。";

    private Character _lastVictim;
    private Character _chosen;
    private bool _firstCardPlayed;

    internal void BeginPlayerTurn() {
        _firstCardPlayed = false;
        _chosen = null;
        RefreshIntentionDisplayForCurrentState();
    }

    internal Character SelectVictim(Character[] candidates, Skill hovered = null) {
        if (!_firstCardPlayed && Eligible(hovered) && candidates.Contains(hovered.OwnerCharater))
            return hovered.OwnerCharater;
        if (_chosen != null && candidates.Contains(_chosen)) return _chosen;
        if (_lastVictim != null && candidates.Contains(_lastVictim)) return _lastVictim;
        return candidates.FirstOrDefault();
    }

    private static bool Eligible(Skill card) =>
        card is { IsColorless: false, IsStatusCard: false, OwnerCharater: PlayerCharacter };

    internal void OnManualCard(Skill card) {
        if (_firstCardPlayed || !Eligible(card)) return;
        _firstCardPlayed = true;
        if (Skill.IsCurrentlyHostileTargetable(this, card.OwnerCharater))
            _chosen = card.OwnerCharater;
        BattleNode.NotifyHandPreviewContextChanged();
        BattleNode.RefreshEnemyIntentionPreviews();
    }

    internal void FinishAttackHit(Character victim) {
        if (!IsInstanceValid(victim) || victim == BattleNode.dummy) return;
        _lastVictim = victim;
        if (victim.State == CharacterState.Normal && DisasterStacks > 0)
            EndActionBuff.BuffAdd(Buff.BuffName.Disaster, victim, DisasterStacks, this);
    }

    public override void OnTurnEnd() {
        _chosen = null;
        base.OnTurnEnd();
    }

    protected override string BuildIntentionDamageTargetSummary(Skill.PreviewEffectEntry[] damage) {
        string summary = base.BuildIntentionDamageTargetSummary(damage);
        int stacks = DisasterStacks * damage.Sum(hit => hit.HitCount);
        if (stacks <= 0) return summary;
        return string.IsNullOrEmpty(summary) ? $"灾祸 +{stacks}" : $"{summary} · 灾祸 +{stacks}";
    }
}

public partial class ObsessionEliteRegedit : EnemyRegedit {
    public ObsessionEliteRegedit() {
        CharacterName = "执念";
        PortaitPath = "res://asset/EnemyCharater/ObsessionElite.png";
        CharacterScenePath = "res://character/EnemyCharacter/ObsessionElite.tscn";
        PassiveName = "牵丝";
        PassiveDescription = ObsessionElite.PassiveText;
        IntentionCycle = [SkillID.ObsessionHook, SkillID.ObsessionSnare, SkillID.ObsessionSever];
    }
}

public partial class Skill {
    // Gameplay applies the passive after each resolved hit. Preview each application separately.
    protected SkillStep PreviewRedThread() => CustomStep(_ => Task.CompletedTask, _ => [], _ => {
        if (OwnerCharater is not ObsessionElite hunter || ObsessionElite.DisasterStacks <= 0
            || GetAttackTarget() is not { State: Character.CharacterState.Normal } target
            || target == hunter.BattleNode?.dummy)
            return [];
        return Enumerable.Repeat(PreviewEffectEntry.Buff(target, Buff.BuffName.Disaster,
            ObsessionElite.DisasterStacks, hunter), V("HitCount")).ToArray();
    });
}

public partial class ObsessionHook : Skill {
    public override SkillTypes SkillType => SkillTypes.Attack;
    public override string SkillName { get; set; } = "落钩";
    protected override SkillPlan BuildPlan() => new(this,
        AttackStep(V("BaseDamage"), multiplier: V("Multiplier"), times: V("HitCount")),
        PreviewRedThread(),
        BlockStep(V("BaseBlock"), multiplier: V("Multiplier")));
}

public partial class ObsessionSnare : Skill {
    public override SkillTypes SkillType => SkillTypes.Attack;
    public override string SkillName { get; set; } = "绞索";
    protected override SkillPlan BuildPlan() => new(this,
        AttackStep(V("BaseDamage"), multiplier: V("Multiplier"), times: V("HitCount")),
        PreviewRedThread());
}

public partial class ObsessionSever : Skill {
    public override SkillTypes SkillType => SkillTypes.Attack;
    public override string SkillName { get; set; } = "断线";
    protected override SkillPlan BuildPlan() => new(this,
        AttackStep(V("BaseDamage"), multiplier: V("Multiplier"), times: V("HitCount")),
        PreviewRedThread(),
        ModifyPropertyStep(PropertyType.Power, V("PowerGain")));
}
