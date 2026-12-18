using System.Threading.Tasks;
using Godot;

public partial class LanternMedusa : EnemyCharacter {
    internal static int DeathBlock => EnemyTuning.GetRequiredInt(nameof(LanternMedusa), nameof(DeathBlock));
    internal static int DeathFrailStacks => EnemyTuning.GetRequiredInt(nameof(LanternMedusa), nameof(DeathFrailStacks));

    public static string PassiveText => $"被击败时，玩家全阵先获得{DeathBlock}点格挡，随后各获得{DeathFrailStacks}层脆弱。";

    private bool _released;

    public override async Task Dying(Character source = null) {
        await base.Dying(source);
        if (_released || State != CharacterState.Dying || BattleNode == null) return;
        _released = true;
        using var effect = BeginEffectSource("余晖");
        var players = BattleNode.GetTeamCharacters(true, includeSummons: true);
        foreach (var player in players)
            if (player.State == CharacterState.Normal && player.Life > 0)
                player.UpdataBlock(DeathBlock, source: this);
        int stacks = DeathFrailStacks;
        if (stacks <= 0) return;
        foreach (var player in players)
            if (player.State == CharacterState.Normal && player.Life > 0)
                EndActionBuff.BuffAdd(Buff.BuffName.Frail, player, stacks, this);
    }
}

public partial class LanternMedusaRegedit : EnemyRegedit {
    public LanternMedusaRegedit() {
        CharacterName = "引航灯母";
        PortaitPath = "res://asset/EnemyCharater/LanternMedusa.png";
        CharacterScenePath = "res://character/EnemyCharacter/LanternMedusa.tscn";
        PassiveName = "余晖";
        PassiveDescription = LanternMedusa.PassiveText;
        IntentionCycle = [
            SkillID.LanternMedusaGlow, SkillID.LanternMedusaScorch,
        ];
    }
}

public partial class LanternMedusaGlow : Skill {
    public override SkillTypes SkillType => SkillTypes.Survive;
    public override string SkillName { get; set; } = "微光";
    protected override SkillPlan BuildPlan() => new(this,
        BlockStep(V("BaseBlock"), TargetReference.Others, multiplier: V("Multiplier")),
        ModifyPropertyStep(PropertyType.Power, V("PowerGain"), TargetReference.Others));
}

public partial class LanternMedusaScorch : Skill {
    public override SkillTypes SkillType => SkillTypes.Attack;
    public override string SkillName { get; set; } = "灼光";
    protected override SkillPlan BuildPlan() => new(this,
        AttackStep(V("BaseDamage"), multiplier: V("Multiplier"), times: V("HitCount")));
}

public partial class LanternMedusaGuide : Skill {
    public override SkillTypes SkillType => SkillTypes.Special;
    public override string SkillName { get; set; } = "指引";
    protected override SkillPlan BuildPlan() => new(this,
        ModifyPropertyStep(PropertyType.Power, V("PowerGain"), TargetReference.Others));
}
