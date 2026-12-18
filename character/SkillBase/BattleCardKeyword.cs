public enum BattleCardKeyword
{
    Retain,
    ExhaustAfterUse,
    Voidness,
    Lockdown,
}

public static class BattleCardKeywordExtensions
{
    public static string GetDisplayName(this BattleCardKeyword keyword) =>
        keyword switch
        {
            BattleCardKeyword.Retain => I18n.Tr("keyword.retain", Skill.RetainKeyword),
            BattleCardKeyword.ExhaustAfterUse => $"{I18n.Tr("keyword.exhaust", Skill.ExhaustKeyword)}1",
            BattleCardKeyword.Voidness => I18n.Tr("keyword.voidness", Skill.VoidnessKeyword),
            BattleCardKeyword.Lockdown => I18n.Tr("keyword.lockdown", "封锁"),
            _ => string.Empty,
        };

    public static string GetEffectText(this BattleCardKeyword keyword) =>
        keyword switch
        {
            BattleCardKeyword.Retain =>
                I18n.Tr("keyword.retain.effect", Skill.RetainKeywordEffectText),
            BattleCardKeyword.ExhaustAfterUse =>
                I18n.Tr("keyword.exhaust_execution.effect", "执行1次后，本场战斗中移出。"),
            BattleCardKeyword.Voidness =>
                I18n.Tr("keyword.voidness.effect", Skill.VoidnessKeywordEffectText),
            BattleCardKeyword.Lockdown => I18n.Tr("keyword.lockdown.effect", "该卡牌无效一回合。"),
            _ => string.Empty,
        };
}
