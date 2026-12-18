using System.Linq;
using Godot;

public static class BossRelicChoice
{
    private const string NodeName = "BossRelicEvent";

    public static bool ShouldShowPendingChoice() =>
        !GameInfo.RunFinished && GameInfo.PendingBossRelicChoice
        && GameInfo.CurrentLevel is > 0 and < GameInfo.RunRegionCount;

    // Only infer the choice for saves that predate the pending flag.
    public static bool HasUnclaimedLegacyChoice() =>
        !GameInfo.RunFinished && GameInfo.CurrentLevel == 1
        && GameInfo.HasCompletedRegionBoss(0)
        && !Relic.GetBossRelicOfferPool(1).Any(GameInfo.HasRelic);

    public static EventInterface Show(Node caller)
    {
        var root = caller?.GetTree()?.Root;
        if (root == null)
            return null;

        var siteUi =
            root.GetNodeOrNull<CanvasLayer>("Map/SiteUI")
            ?? root.GetNodeOrNull<CanvasLayer>("/root/Map/SiteUI");
        if (siteUi == null)
            return null;

        var existing = siteUi.GetNodeOrNull<EventInterface>(NodeName);
        if (existing != null && !existing.IsQueuedForDeletion())
            return existing;

        GameEvent gameEvent = GameEvent.BuildBossRelicChoice();
        if (gameEvent == null)
        {
            GameInfo.PendingBossRelicChoice = false;
            return null;
        }

        var eventInterface = LevelNode.EventScene.Instantiate() as EventInterface;
        if (eventInterface == null)
            return null;

        eventInterface.Name = NodeName;
        eventInterface.ThisEvent = gameEvent;
        siteUi.AddChild(eventInterface);
        return eventInterface;
    }
}
