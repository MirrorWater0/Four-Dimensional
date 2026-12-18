using System.Linq;
using System.Threading.Tasks;
using Godot;

public partial class GreedElite : EnemyCharacter {
    public const string PassiveText = "每回合将1张「预支」加入玩家手牌。";

    private readonly Node2D[] _pearls = new Node2D[3];
    internal int Debt => SpecialBuffs.FirstOrDefault(b => b?.ThisBuffName == Buff.BuffName.Debt)?.Stack ?? 0;
    internal void BeginPlayerTurn() {
        PlayerCharacter player = BattleNode?.GetOrderedTeamCharacters(true, includeSummons: false, dyingFilter: true)
            .OfType<PlayerCharacter>().FirstOrDefault();
        if (player != null)
            BattleNode.AddPlayerBattleStatusCardsToHand(player, SkillID.GreedAdvance, 1, this);
    }

    internal void Borrow(int stacks) {
        if (stacks <= 0) return;
        int debt = Debt;
        for (int i = debt; i < _pearls.Length && i - debt < stacks; i++)
            DarkenPearl(i);
        SpecialBuff.BuffAdd(Buff.BuffName.Debt, this, stacks, this);
        BattleNode.NotifyHandPreviewContextChanged();
        BattleNode.RefreshEnemyIntentionPreviews();
    }

    // The three gold discs are painted into GreedElite.png. Overlay dark shards in sprite space.
    private void DarkenPearl(int index) {
        Vector2[] centers = [new(-550, -9), new(-320, -5), new(-69, 0)];
        var pearl = new Node2D { Position = centers[index] };
        Sprite.AddChild(pearl);
        _pearls[index] = pearl;
        for (int i = 0; i < 6; i++) {
            var points = new Vector2[7];
            for (int j = 0; j < 6; j++)
                points[j + 1] = Vector2.Right.Rotated((5 * i + j) * Mathf.Tau / 30) * (83 + index * 5);
            pearl.AddChild(new Polygon2D { Polygon = points, Color = new Color("10101d") });
        }
        pearl.AddChild(new Polygon2D {
            Position = new(-22, -30), Color = new Color("66648c"),
            Polygon = Enumerable.Range(0, 16).Select(i => Vector2.Right.Rotated(i * Mathf.Tau / 16) * 18).ToArray(),
        });
    }

    internal void Settle() {
        SpecialBuff debt = SpecialBuffs.FirstOrDefault(b => b?.ThisBuffName == Buff.BuffName.Debt);
        debt?.RemoveDebt();
        for (int i = 0; i < _pearls.Length; i++) {
            var pearl = _pearls[i];
            if (!IsInstanceValid(pearl)) continue;
            _pearls[i] = null;
            var tween = pearl.CreateTween().SetParallel();
            for (int j = 0; j < 6; j++)
                tween.TweenProperty(pearl.GetChild(j), "position",
                    Vector2.Right.Rotated((j + 0.5f) * Mathf.Tau / 6) * 125, 0.28).SetDelay(i * 0.12);
            tween.TweenProperty(pearl, "modulate:a", 0f, 0.28).SetDelay(i * 0.12);
            tween.Chain().TweenCallback(Callable.From(pearl.QueueFree));
        }
    }
}

public partial class GreedAdvance : Skill {
    public override SkillTypes SkillType => SkillTypes.Special;
    private int TurnEndPower => V(nameof(TurnEndPower));
    private int DebtStacks => V(nameof(DebtStacks));
    public override bool TriggersAtTurnEndInHand => true;

    public override async Task OnTurnEndInHand(PlayerCharacter player) {
        if (player?.BattleNode == null) return;
        foreach (var enemy in player.BattleNode.GetOrderedTeamCharacters(false, includeSummons: true, dyingFilter: true)) {
            if (GodotObject.IsInstanceValid(enemy))
                await enemy.IncreaseProperties(PropertyType.Power, TurnEndPower, enemy);
        }
    }

    internal static void OnExhausted(Battle battle) {
        var greed = battle.EnemiesList.OfType<GreedElite>()
            .FirstOrDefault(enemy => GodotObject.IsInstanceValid(enemy) && enemy.State == Character.CharacterState.Normal);
        greed?.Borrow(SkillTuning.GetRequiredInt(nameof(GreedAdvance), nameof(DebtStacks)));
    }

    public override string SkillName { get; set; } = "预支";
    protected override SkillPlan BuildPlan() => new(this,
        EnergyStep(_ => V("EnergyGain")),
        DrawCardsStep(_ => V("DrawCount")),
        TextStep($"被消耗时，贪婪获得{DebtStacks}层欠款。"),
        TextStep($"回合结束时若仍在手中，敌方全体获得{TurnEndPower}点力量。"));
}

public partial class GreedEliteRegedit : EnemyRegedit {
    public GreedEliteRegedit() {
        CharacterName = "贪婪";
        PortaitPath = "res://asset/EnemyCharater/GreedElite.png";
        CharacterScenePath = "res://character/EnemyCharacter/GreedElite.tscn";
        PassiveName = "高利贷";
        PassiveDescription = GreedElite.PassiveText;
        IntentionCycle = [SkillID.GreedSeize, SkillID.GreedCollect, SkillID.GreedSettle];
    }
}

public partial class GreedSeize : Skill {
    public override SkillTypes SkillType => SkillTypes.Attack;
    public override string SkillName { get; set; } = "收押";
    protected override SkillPlan BuildPlan() => new(this,
        AttackStep(V("BaseDamage"), multiplier: V("Multiplier"), times: V("HitCount")),
        ApplyBuffHostile(Buff.BuffName.Taunt, V("TauntStacks"), HostileTargetReference.AttackKey),
        BlockStep(_ => ((OwnerCharater as GreedElite)?.Debt ?? 0) * V("BlockPerDebt"), multiplier: 0, describe: false),
        TextStep($"每层欠款获得{V("BlockPerDebt")}点格挡。"));
}

public partial class GreedCollect : Skill {
    public override SkillTypes SkillType => SkillTypes.Attack;
    public override string SkillName { get; set; } = "追债";
    protected override SkillPlan BuildPlan() => new(this,
        AttackStep(V("BaseDamage"), multiplier: V("Multiplier"), times: V("HitCount")),
        CustomStep(_ => {
            if (OwnerCharater is GreedElite { Debt: > 0 } greed) {
                int vigor = greed.Debt * V("VigorPerDebt");
                greed.Settle();
                AttackBuff.BuffAdd(Buff.BuffName.Vigor, greed, vigor, greed);
            }
            return Task.CompletedTask;
        }, _ => [$"移除全部欠款，每层获得{V("VigorPerDebt")}点活力。"]));
}

public partial class GreedSettle : Skill {
    public override SkillTypes SkillType => SkillTypes.Attack;
    public override string SkillName { get; set; } = "清算";
    protected override SkillPlan BuildPlan() => new(this,
        AttackStep(V("BaseDamage"), multiplier: V("Multiplier"),
            target: HostileTargetReference.All, times: V("HitCount")));
}
