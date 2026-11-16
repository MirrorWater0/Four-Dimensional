using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

public static partial class GameInfo
{
    public const int ShopRelicQueueSlots = 3;
    private const int RelicQueueShuffleSalt = unchecked((int)0x8E11C0DE);
    private const int RelicQueueRegionKeyStride = 1000;

    public static List<RelicID> RelicQueue = new();
    /// <summary>下一段遗物内容将从队列的该下标开始分配。</summary>
    public static int RelicQueueNextIndex;
    public static Dictionary<Vector2I, int> NodeRelicQueueStarts = new();
    public static Dictionary<Vector2I, int> NodeRelicQueueSlots = new();

    private const int MaxShopNodesPerRegion = 5;
    private const int MaxEliteNodesPerRegion = 6;
    public const int MaxEventNodesPerRegion = 8;
    private const int MaxRegionalBonusRelicSlotsPerRegion = 1;
    private const int StarterRelicHeadroom = 4;

    public static int GetRelicQueueTargetLength()
    {
        int perRegion =
            MaxShopNodesPerRegion * ShopRelicQueueSlots
            + MaxEliteNodesPerRegion
            + MaxEventNodesPerRegion
            + MaxRegionalBonusRelicSlotsPerRegion;

        return StarterRelicHeadroom + RunRegionCount * perRegion;
    }

    public static void ResetRelicQueueState()
    {
        RelicQueue.Clear();
        RelicQueueNextIndex = 0;
        NodeRelicQueueStarts.Clear();
        NodeRelicQueueSlots.Clear();
    }

    public static void InitializeRelicQueue()
    {
        RelicQueue = new List<RelicID>();
        EnsureRelicQueueCapacity();
    }

    public static void EnsureRelicQueueCapacity()
    {
        RelicQueue ??= new List<RelicID>();
        int targetLength = GetRelicQueueTargetLength();
        if (RelicQueue.Count >= targetLength)
            return;

        RelicID[] pool = Relic.GetStandardOfferPool();
        if (pool.Length == 0)
            return;

        // Resume the run-start shuffle, preserving all saved offers and their indices.
        while (RelicQueue.Count < targetLength)
        {
            int passIndex = Math.DivRem(RelicQueue.Count, pool.Length, out int offset);
            var rng = new Random(
                CreateRunRngSeed(RunRngStream.BattleReward, passIndex, RelicQueueShuffleSalt, Seed, level: 0)
            );
            RelicQueue.AddRange(pool.OrderBy(_ => rng.Next()).Skip(offset).Take(targetLength - RelicQueue.Count));
        }
    }

    public static RelicID[] GetShopRelicOffers(LevelNode shopNode)
    {
        int start = ResolveShopRelicQueueStart(shopNode);
        if (start < 0)
            return Array.Empty<RelicID>();

        return GetRelicsAtSlots(start, ShopRelicQueueSlots);
    }

    public static RelicID? GetEventRelicOffer(LevelNode eventNode)
    {
        int slot = ResolveNodeRelicQueueSlot(eventNode);
        if (slot < 0)
            return null;

        return GetRelicAtSlot(slot);
    }

    public static RelicID? GetBattleRelicOffer(LevelNode battleNode, int rewardOffset = 0)
    {
        if (battleNode == null)
            return null;

        int slot = ResolveNodeRelicQueueSlot(battleNode);
        if (slot < 0)
            return null;

        return GetRelicAtSlot(slot + rewardOffset);
    }

    public static RelicID? DrawStarterRelicFromQueue()
    {
        RelicSelection selection = SelectRelicsAtSlots(RelicQueueNextIndex, 1);
        RelicQueueNextIndex = Math.Max(RelicQueueNextIndex, selection.NextIndex);
        return selection.Relics.Length > 0 ? selection.Relics[0] : null;
    }

    public static RelicID[] GetRelicsAtSlots(int start, int count)
    {
        return SelectRelicsAtSlots(start, count).Relics;
    }

    private static RelicSelection SelectRelicsAtSlots(int start, int count)
    {
        EnsureRelicQueueCapacity();

        var result = new List<RelicID>();
        if (count <= 0 || RelicQueue == null || RelicQueue.Count == 0)
            return new RelicSelection(result.ToArray(), Math.Max(0, start));

        var offered = new HashSet<RelicID>();
        int index = Math.Max(0, start);
        for (; index < RelicQueue.Count && result.Count < count; index++)
        {
            RelicID relic = RelicQueue[index];
            if (!HasRelic(relic) && offered.Add(relic))
                result.Add(relic);
        }

        return new RelicSelection(result.ToArray(), index);
    }

    public static RelicID? GetRelicAtSlot(int slot)
    {
        RelicID[] relics = GetRelicsAtSlots(slot, 1);
        return relics.Length > 0 ? relics[0] : null;
    }

    private static int ResolveShopRelicQueueStart(LevelNode shopNode)
    {
        if (shopNode == null)
            return -1;

        Vector2I queueKey = GetRelicQueueNodeKey(shopNode);
        if (NodeRelicQueueStarts.TryGetValue(queueKey, out int start))
        {
            shopNode.RelicQueueStart = start;
            return start;
        }

        start = RelicQueueNextIndex;
        RelicSelection selection = SelectRelicsAtSlots(start, ShopRelicQueueSlots);
        RelicQueueNextIndex = Math.Max(RelicQueueNextIndex, selection.NextIndex);
        shopNode.RelicQueueStart = start;
        NodeRelicQueueStarts[queueKey] = start;
        return start;
    }

    private static int ResolveNodeRelicQueueSlot(LevelNode node)
    {
        if (node == null)
            return -1;

        Vector2I queueKey = GetRelicQueueNodeKey(node);
        if (NodeRelicQueueSlots.TryGetValue(queueKey, out int slot))
        {
            node.RelicQueueSlot = slot;
            return slot;
        }

        slot = RelicQueueNextIndex;
        RelicSelection selection = SelectRelicsAtSlots(slot, 1);
        RelicQueueNextIndex = Math.Max(RelicQueueNextIndex, selection.NextIndex);
        node.RelicQueueSlot = slot;
        NodeRelicQueueSlots[queueKey] = slot;
        return slot;
    }

    private readonly struct RelicSelection(RelicID[] relics, int nextIndex)
    {
        public RelicID[] Relics { get; } = relics;
        public int NextIndex { get; } = nextIndex;
    }

    private static Vector2I GetRelicQueueNodeKey(LevelNode node)
    {
        int region = Math.Max(0, CurrentLevel);
        return new Vector2I(
            node.SelfCoordinate.X + region * RelicQueueRegionKeyStride,
            node.SelfCoordinate.Y
        );
    }
}
