using System.Collections.Generic;
using System.Linq;

public partial class Battle
{
    private readonly HashSet<(ulong InstanceId, BattleCardKeyword Keyword)> _battleCardKeywords = new();

    public void AddBattleCardKeyword(ulong instanceId, BattleCardKeyword keyword)
    {
        if (instanceId == 0)
            return;

        if (!_battleCardKeywords.Add((instanceId, keyword)))
            return;

        InvalidatePlayerTeamSkillTooltips();
        if (keyword == BattleCardKeyword.Lockdown)
            foreach (var (owner, cards) in _installedActionCards)
                if (cards.Any(entry => entry.Skill.BattleCardInstanceId == instanceId))
                    ActionCardsChanged?.Invoke(owner);
    }

    internal void ExpireCardLockdowns() {
        if (_battleCardKeywords.RemoveWhere(pair => pair.Keyword == BattleCardKeyword.Lockdown) == 0)
            return;
        InvalidatePlayerTeamSkillTooltips();
        foreach (var owner in _installedActionCards.Keys)
            ActionCardsChanged?.Invoke(owner);
    }

    public void AddBattleCardKeyword(Skill skill, BattleCardKeyword keyword)
    {
        if (skill == null)
            return;

        AddBattleCardKeyword(GetOrCreateBattleCardInstanceId(skill), keyword);
    }

    public bool HasBattleCardKeyword(Skill skill, BattleCardKeyword keyword) =>
        skill != null
        && skill.BattleCardInstanceId != 0
        && _battleCardKeywords.Contains((skill.BattleCardInstanceId, keyword));
}
