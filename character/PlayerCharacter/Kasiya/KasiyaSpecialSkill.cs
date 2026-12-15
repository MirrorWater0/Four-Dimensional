using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;

public partial class KasiyaSpecialSkill : Node { }

public partial class KasiyaBasicSpecial : Skill
{

    public override SkillTypes SkillType => SkillTypes.Special;

    public override string SkillName { get; set; } =
        I18n.Tr("skill.kasiya_basic_special.name", "侵袭");

    protected override SkillPlan BuildPlan()
    {
        return new SkillPlan(
            this,
            ApplyBuffHostile(Buff.BuffName.Vulnerable, V("VulnerableStacks"), HostileTargetReference.Manual),
            PlayDrawPileCardStep(SkillTypes.Attack, random: true)
        );
    }
}

public partial class BattleCommand : Skill
{
    public override SkillRarity Rarity => SkillRarity.Common;

    public override string SkillName { get; set; } =
        I18n.Tr("skill.battle_command.name", "战术号令");

    public override SkillTypes SkillType => SkillTypes.Special;
    public override bool RetainsAtTurnEndInHand => true;
    protected override SkillPlan BuildPlan()
    {
        return new SkillPlan(
            this,
            TriggerInstalledCardsStep(target: TargetReference.ManualFriendly,
                exhaustAfterTrigger: true)
        );
    }
}

public partial class ReadyStance : Skill
{
    public override SkillRarity Rarity => SkillRarity.Common;

    public override string SkillName { get; set; } = "能量爆发";

    public override SkillTypes SkillType => SkillTypes.Special;

    protected override SkillPlan BuildPlan()
    {
        return new SkillPlan(
            this,
            DoubleEnergyStep(),
            AddCardsStep(
                SkillID.VoidStatus,
                V("VoidCount"),
                BattleCardPileTarget.DiscardPileCards
            )
        );
    }
}

public class HolySeal : Skill
{
    public override SkillRarity Rarity => SkillRarity.Uncommon;
    private int StunStacks => V(nameof(StunStacks));

    public override SkillTypes SkillType => SkillTypes.Special;

    public override string SkillName { get; set; } = "圣光封印";

    protected override SkillPlan BuildPlan()
    {
        return new SkillPlan(
            this,
            ApplyBuffHostile(
                buffName: Buff.BuffName.Stun,
                stacks: StunStacks,
                target: HostileTargetReference.One
            )
        );
    }
}

public class TacticalPreparation : Skill
{
    public override SkillRarity Rarity => SkillRarity.Uncommon;
    private int ExtraDrawStacks => V(nameof(ExtraDrawStacks));

    public override SkillTypes SkillType => SkillTypes.Special;

    public override string SkillName { get; set; } = "战术整备";

    protected override SkillPlan BuildPlan()
    {
        return new SkillPlan(
            this,
            ExhaustCardsStep(BattleCardPileTarget.HandCards, V("ExhaustCount"), random: false),
            DrawCardsStep(V("DrawCount")),
            ApplyBuffFriendly(
                buffName: Buff.BuffName.ExtraDraw,
                stacks: ExtraDrawStacks,
                target: TargetReference.Self
            )
        );
    }
}

public class RadiantOverload : Skill
{
    public override SkillRarity Rarity => SkillRarity.Common;
    private int DazeCount => V(nameof(DazeCount));
    private int EnergyGain => V(nameof(EnergyGain));

    public override SkillTypes SkillType => SkillTypes.Special;

    public override string SkillName { get; set; } = "辉光";

    protected override SkillPlan BuildPlan()
    {
        return new SkillPlan(
            this,
            AddCardsStep(SkillID.DazeStatus, DazeCount),
            AddCardsStep(SkillID.DazeStatus, V("DiscardDazeCount"), BattleCardPileTarget.DiscardPileCards),
            EnergyStep(EnergyGain)
        );
    }
}

public partial class WeakpointBulwark : Skill
{
    public override SkillRarity Rarity => SkillRarity.Uncommon;

    public override string SkillName { get; set; } = "蓄势待发";

    public override SkillTypes SkillType => SkillTypes.Special;

    protected override SkillPlan BuildPlan()
    {
        return new SkillPlan(
            this,
            new DoubleEnemyFormationVulnerableStep()
        );
    }

    private sealed class DoubleEnemyFormationVulnerableStep : SkillStep
    {
        public override Task Execute(Skill skill)
        {
            foreach (var target in GetTargets(skill))
            {
                DoubleDebuffs(target, skill?.OwnerCharater);
            }

            return Task.CompletedTask;
        }

        public override IEnumerable<string> Describe(Skill skill)
        {
            if (skill != null || skill == null)
            {
                yield return "令敌方全阵的负面状态层数翻倍。";
                yield break;
            }

            yield return $"令敌方全阵的{Buff.BuffName.Vulnerable.GetDescription()}层数翻倍。";
        }

        public override IEnumerable<Character> PreviewTargets(Skill skill)
        {
            return GetTargets(skill);
        }

        public override IEnumerable<Character> PreviewHostileDebuffTargets(Skill skill)
        {
            return GetTargets(skill);
        }

        private static Character[] GetTargets(Skill skill)
        {
            Character dummy = skill?.OwnerCharater?.BattleNode?.dummy;
            return skill
                    ?.ChosetargetByOrder(byBehindRow: false)
                    .Where(target => target != null && target != dummy)
                    .ToArray() ?? Array.Empty<Character>();
        }

        private static void DoubleDebuffs(Character target, Character source)
        {
            if (target == null)
                return;

            foreach (var buff in GetNegativeBuffs(target).ToArray())
                AddDebuffStacks(buff.ThisBuffName, target, buff.Stack, source);
        }

        private static IEnumerable<Buff> GetNegativeBuffs(Character target)
        {
            IEnumerable<Buff> buffs = Enumerable.Empty<Buff>();
            if (target.HurtBuffs != null)
                buffs = buffs.Concat(target.HurtBuffs);
            if (target.AttackBuffs != null)
                buffs = buffs.Concat(target.AttackBuffs);
            if (target.SkillBuffs != null)
                buffs = buffs.Concat(target.SkillBuffs);
            if (target.EndActionBuffs != null)
                buffs = buffs.Concat(target.EndActionBuffs);

            return buffs.Where(buff =>
                buff != null && buff.Stack > 0 && Buff.IsDebuff(buff.ThisBuffName)
            );
        }

        private static void AddDebuffStacks(
            Buff.BuffName name,
            Character target,
            int stacks,
            Character source
        )
        {
            if (stacks <= 0)
                return;

            switch (name)
            {
                case Buff.BuffName.Vulnerable:
                    HurtBuff.BuffAdd(name, target, stacks, source);
                    break;
                case Buff.BuffName.Weaken:
                    AttackBuff.BuffAdd(name, target, stacks, source);
                    break;
                case Buff.BuffName.Stun:
                    SkillBuff.BuffAdd(name, target, stacks, source);
                    break;
                case Buff.BuffName.Disaster:
                case Buff.BuffName.Frail:
                    EndActionBuff.BuffAdd(name, target, stacks, source);
                    break;
            }
        }
    }
}

public partial class Purification : Skill
{
    public override string SkillName { get; set; } = "净化";

    public override SkillTypes SkillType => SkillTypes.Special;

    protected override SkillPlan BuildPlan()
    {
        return new SkillPlan(
            this,
            CustomStep(
                skill =>
                    skill?.OwnerCharater?.BattleNode?.ExhaustAllPlayerBattleStatusCardsAsync(
                        skill.OwnerCharater
                    ) ?? Task.CompletedTask,
                _ => new[] { "消耗所有状态牌。" }
            )
        );
    }
}

public partial class BarrierDuplication : Skill
{
    public override SkillRarity Rarity => SkillRarity.Uncommon;
    public override string SkillName { get; set; } = "固守";

    public override SkillTypes SkillType => SkillTypes.Special;

    protected override SkillPlan BuildPlan()
    {
        return new SkillPlan(
            this,
            BlockStep(baseBlock: V("BaseBlock"), target: TargetReference.Self, multiplier: V("Multiplier")),
            new DoubleBlockStep()
        );
    }

    private sealed class DoubleBlockStep : SkillStep
    {
        public override Task Execute(Skill skill)
        {
            Character target = skill?.OwnerCharater;
            if (target == null)
                return Task.CompletedTask;

            int currentBlock = target.Block;
            if (currentBlock > 0)
            {
                target.UpdataBlock(currentBlock, source: skill.OwnerCharater);
            }

            return Task.CompletedTask;
        }

        public override IEnumerable<PreviewEffectEntry> PreviewEffects(Skill skill, PreviewDamageContext context)
        {
            if (skill is not BarrierDuplication card || card.OwnerCharater == null)
                yield break;

            int amount = card.PreviewBlockAfterGain(card.V("BaseBlock"), card.V("Multiplier"));
            if (amount > 0)
                yield return PreviewEffectEntry.Block(card.OwnerCharater, amount, card.OwnerCharater);
        }

        public override IEnumerable<string> Describe(Skill skill)
        {
            yield return "令自身的格挡翻倍。";
        }
    }
}
