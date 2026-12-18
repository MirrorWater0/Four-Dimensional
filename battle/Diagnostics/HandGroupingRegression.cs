using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using Godot;

public partial class HandGroupingDebugRunner
{
    private const BindingFlags PrivateInstance = BindingFlags.Instance | BindingFlags.NonPublic;

    private async Task RunHandAnimationRegressionAsync()
    {
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        var registry = new PlayerCharacterRegistry();
        GameInfo.PlayerCharacters = new[] { registry.Echo, registry.Mariya, registry.Kasiya };
        for (int i = 0; i < GameInfo.PlayerCharacters.Length; i++)
        {
            var info = GameInfo.PlayerCharacters[i];
            info.PositionIndex = i + 1;
            info.GainedSkills = new List<SkillID> { SkillID.BasicAttack, SkillID.BasicDefense };
            GameInfo.PlayerCharacters[i] = info;
        }

        var map = GD.Load<PackedScene>("res://Map/Map.tscn").Instantiate<Map>();
        map.Name = "Map";
        map.WarmupMode = true;
        GetTree().Root.AddChild(map);
        Battle battle = GD.Load<PackedScene>("res://battle/Battle.tscn").Instantiate<Battle>();
        battle.WarmupMode = true;
        AddChild(battle);
        try
        {
            var players = new PlayerCharacter[3];
            for (int i = 0; i < players.Length; i++)
            {
                players[i] = GD.Load<PackedScene>(GameInfo.PlayerCharacters[i].CharacterScenePath)
                    .Instantiate<PlayerCharacter>();
                players[i].WarmupMode = true;
                players[i].CharacterIndex = i;
                players[i].BattleNode = battle;
                battle.Left.AddChild(players[i]);
                battle.PlayersList.Add(players[i]);
                players[i].Initialize();
            }
            var enemy = GD.Load<PackedScene>("res://character/EnemyCharacter/Evil.tscn")
                .Instantiate<EnemyCharacter>();
            enemy.WarmupMode = true;
            enemy.BattleNode = battle;
            enemy.Registry = new EvilRegedit { MaxLife = 1000, CurrentLife = 1000, PositionIndex = 2 };
            battle.Right.AddChild(enemy);
            battle.EnemiesList.Add(enemy);
            enemy.Initialize();
            SetPrivate(battle, "_isResolvingPlayerTeamActionPhase", true);
            battle.UpdataPlayerEnergySilently(20);
            CharacterControl control = battle.CharacterControl;
            control.ShowPlayerTurn(players[0]);
            await WaitSecondsAsync(0.1);

            // Insert a second batch before the first batch's shuffle delay has expired.
            Skill[] oldHand = battle.GetPlayerTeamBattleHand().ToArray();
            InsertCard(battle, CardFor(players[0]));
            InsertCard(battle, CardFor(players[1]));
            control.PlayBattleDeckShuffleAnimation(4);
            control.QueueBatchDrawMakeRoomAnimation(oldHand, battle.GetPlayerTeamBattleHand());
            control.RefreshCurrentTurnUi();
            await WaitSecondsAsync(0.03);
            Check(GetPrivate<HashSet<int>>(control, "_hiddenPendingDrawEntrySlotIndexes").Count > 0,
                "shuffle holds first batch hidden");
            oldHand = battle.GetPlayerTeamBattleHand().ToArray();
            InsertCard(battle, CardFor(players[2]));
            InsertCard(battle, CardFor(players[1]));
            control.QueueBatchDrawMakeRoomAnimation(oldHand, battle.GetPlayerTeamBattleHand());
            control.RefreshCurrentTurnUi();
            await WaitForHandEntriesAsync(control);
            CheckSettledHand(battle, "insertion during shuffle delay");

            // Insert while entries are already flying; callbacks used to retain stale indexes.
            oldHand = battle.GetPlayerTeamBattleHand().ToArray();
            InsertCard(battle, CardFor(players[0]));
            InsertCard(battle, CardFor(players[1]));
            control.QueueBatchDrawMakeRoomAnimation(oldHand, battle.GetPlayerTeamBattleHand());
            control.RefreshCurrentTurnUi();
            await WaitSecondsAsync(0.06);
            Check(GetPrivate<Dictionary<int, SkillCard>>(control, "_drawEntryPreviewCards").Count > 0,
                "first batch actively flying");
            oldHand = battle.GetPlayerTeamBattleHand().ToArray();
            InsertCard(battle, CardFor(players[2]));
            control.QueueBatchDrawMakeRoomAnimation(oldHand, battle.GetPlayerTeamBattleHand());
            control.RefreshCurrentTurnUi();
            await WaitForHandEntriesAsync(control);
            CheckSettledHand(battle, "insertion during active flight");

            // Play twice while a new batch is still entering, as the queued-play path does.
            oldHand = battle.GetPlayerTeamBattleHand().ToArray();
            for (int i = 0; i < 3; i++)
                InsertCard(battle, CardFor(players[0]));
            control.QueueBatchDrawMakeRoomAnimation(oldHand, battle.GetPlayerTeamBattleHand());
            control.RefreshCurrentTurnUi();
            var flying = GetPrivate<Dictionary<int, SkillCard>>(control, "_drawEntryPreviewCards");
            var pending = GetPrivate<HashSet<int>>(control, "_pendingDrawEntryAnimations");
            var slots = GetPrivate<Control[]>(control, "_cardSlots");
            Check(flying.Count > 0 && pending.Count > 0, "batch has flying and delayed cards");
            int tracked = flying.Keys.Max();
            float normalProgress = MeasureDrawProgress(control, slots[tracked], tracked);
            for (int play = 0; play < 2; play++)
            {
                var flights = flying.Select(pair => (index: pair.Key, card: pair.Value,
                    slot: slots[pair.Key], position: slots[pair.Key].Position)).ToArray();
                int[] waiting = pending.ToArray();
                battle.RemovePlayerTeamBattleHandCardAt(0, queueReorderAnimation: false);
                control.RefreshCurrentTurnUi();
                foreach (var flight in flights)
                {
                    int next = flight.index - 1;
                    Check(flying.TryGetValue(next, out var current) && current == flight.card,
                        $"play {play}: draw flight survives compaction at {next}");
                    Check(slots[next] == flight.slot && slots[next].Position.IsEqualApprox(flight.position),
                        $"play {play}: moving card keeps its position");
                }
                Check(waiting.All(index => pending.Contains(index - 1)), "delayed cards remain pending");
                tracked--;
                float progress = MeasureDrawProgress(control, slots[tracked], tracked);
                Check(Mathf.IsEqualApprox(progress, normalProgress),
                    $"play {play}: draw progress changed from {normalProgress:P2} to {progress:P2}");
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            }
            await WaitForHandEntriesAsync(control);
            CheckSettledHand(battle, "rapid plays during staggered entry");

            // Exercise the real turn-start path: empty draw pile, shuffle discard, continue drawing.
            foreach (int i in Enumerable.Range(0, PlayerCharacter.MaxBattleHandSize).Reverse())
                battle.RemovePlayerTeamBattleHandCardAt(i, queueReorderAnimation: false);
            control.RefreshCurrentTurnUi();
            object piles = Activator.CreateInstance(typeof(Battle)
                .GetNestedType("PlayerTeamBattleCardPiles", BindingFlags.NonPublic), nonPublic: true);
            SetPrivate(battle, "_playerTeamBattleCardPiles", piles);
            var draw = (List<Battle.BattleCardPileEntry>)piles.GetType().GetField("DrawPile").GetValue(piles);
            var discard = (List<Battle.BattleCardPileEntry>)piles.GetType().GetField("DiscardPile").GetValue(piles);
            draw.Add(new(players[0], SkillID.BasicDefense, 201));
            draw.Add(new(players[1], SkillID.BasicDefense, 202));
            discard.Add(new(players[2], SkillID.BasicDefense, 203));
            discard.Add(new(players[1], SkillID.BasicDefense, 204));
            discard.Add(new(players[0], SkillID.BasicDefense, 205));
            var drawTask = (Task)typeof(Battle)
                .GetMethod("DrawPlayerTeamTurnStartCardsWithShuffleBreaksAsync", PrivateInstance)
                .Invoke(battle, new object[] { 5, CancellationToken.None });
            await drawTask;
            await WaitForHandEntriesAsync(control);
            Check(battle.GetPlayerTeamBattleHand().Count(card => card != null) == 5, "five actual drawn cards");
            Check(discard.Count == 0 && draw.Count == 0, "discard reshuffled and drawn");
            CheckSettledHand(battle, "real turn-start shuffle and draw");

            Skill[] hand = battle.GetPlayerTeamBattleHand();
            Skill frontFirst = hand.First(card => card?.OwnerCharater == players[0]);
            Check(frontFirst.BattleCardInstanceId == 201, "same owner's draw order remains stable across shuffle");
            SetGrouping(false);
            Skill appended = CardFor(players[2]);
            int index = InsertCard(battle, appended);
            Check(index == 5 && ReferenceEquals(battle.GetPlayerTeamBattleHand()[5], appended), "disabled appends");
            SetGrouping(true);
            GD.Print("[HandGroupingDebugRunner] PASS stable owner order and disabled append");

            battle.RemovePlayerTeamBattleHandCardAt(5, queueReorderAnimation: false);
            await CheckDiscardDuringShuffleAsync(battle, players[2]);
            await CheckReplayRetirementAsync(control, players[2]);
            await CheckWoundsAcrossTurnAsync(battle, players, enemy);
        }
        finally
        {
            battle.QueueFree();
            map.QueueFree();
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        }
    }

    private async Task CheckReplayRetirementAsync(CharacterControl control, PlayerCharacter player)
    {
        // Replay holds the active play until the next recorded input, even after exhaustion.
        var type = typeof(CharacterControl);
        var card = (SkillCard)type.GetMethod("TakeBattleCardFromPool", PrivateInstance)
            .Invoke(control, new object[] { -1 });
        Skill skill = Skill.GetSkill(SkillID.Blade);
        skill.OwnerCharater = player;
        card.SetSkill(skill);
        card.Visible = true;
        var playType = type.GetNestedType("QueuedCardPlay", BindingFlags.NonPublic);
        var play = Activator.CreateInstance(playType, nonPublic: true);
        playType.GetProperty("Card").SetValue(play, card);
        playType.GetProperty("Skill").SetValue(play, skill);
        playType.GetProperty("IsHandCard").SetValue(play, true);
        playType.GetProperty("PendingBattlePileResolution").SetValue(play, true);
        SetPrivate(control, "_activeQueuedCardPlay", play);
        var refresh = type.GetMethod("RefreshQueuedPlayCardLayers", PrivateInstance);
        var retirement = (Task)type.GetMethod("RetireQueuedPlayCardVisualAsync", PrivateInstance)
            .Invoke(control, new[] { play });
        refresh.Invoke(control, null);
        Check(playType.GetProperty("MoveToCenterTask").GetValue(play) == null, "exiting card not recalled");
        await retirement;
        refresh.Invoke(control, null);
        Check(!card.Visible && card.CurrentSkill == null && playType.GetProperty("Card").GetValue(play) == null,
            "replay queue cannot show a pooled empty card");
        SetPrivate(control, "_activeQueuedCardPlay", null);
        GD.Print("[HandGroupingDebugRunner] PASS replay layer refresh during and after Blade retirement");
    }

    private async Task CheckWoundsAcrossTurnAsync(Battle battle, PlayerCharacter[] players, EnemyCharacter enemy)
    {
        var control = battle.CharacterControl;
        foreach (int i in Enumerable.Range(0, PlayerCharacter.MaxBattleHandSize).Reverse())
            battle.RemovePlayerTeamBattleHandCardAt(i, queueReorderAnimation: false);
        control.RefreshCurrentTurnUi();
        control.DisablePlayerActions(players[0]);
        SetPrivate(battle, "_isResolvingPlayerTeamActionPhase", false);
        players[0].State = players[1].State = Character.CharacterState.Dying;
        control.RefreshHandAfterDyingRemoval();
        battle.AddPlayerBattleStatusCardsToHand(null, SkillID.WoundStatus, 2, enemy, HandCardEntryOrigin.PlayedCard);
        await WaitSecondsAsync(0.15);
        var wounds = battle.GetPlayerTeamBattleHand().Take(2).ToArray();
        var visuals = new[] { control.GetCardSlot(0), control.GetCardSlot(1) };
        void CheckWounds(string phase)
        {
            for (int i = 0; i < wounds.Length; i++)
            {
                int slot = Array.IndexOf(battle.GetPlayerTeamBattleHand(), wounds[i]);
                Check(slot >= 0 && wounds[i]?.SkillId == SkillID.WoundStatus, $"{phase}: wound {i} in hand");
                var card = control.GetCardSlot(slot);
                Check(card != null && card.IsVisibleInTree(), $"{phase}: wound {i} visible");
                Check(card == visuals[i] && ReferenceEquals(card.CurrentSkill, wounds[i]), $"{phase}: wound {i} identity");
            }
        }
        CheckWounds("enemy turn");
        SetPrivate(battle, "_isResolvingPlayerTeamActionPhase", true);
        SetPrivate(battle, "_isPreparingPlayerTeamHand", true);
        control.ShowPlayerTurn(players[2]);
        control.SetPlayerInputsEnabled(players[2], false);
        CheckWounds("survivor takes turn");
        await WaitForHandEntriesAsync(control);
        var retainedPositions = visuals.Select(card => card.GlobalPosition).ToArray();
        Skill[] oldHand = battle.GetPlayerTeamBattleHand().ToArray();
        InsertCard(battle, CardFor(players[2]));
        control.QueueBatchDrawMakeRoomAnimation(oldHand, battle.GetPlayerTeamBattleHand());
        control.RefreshCurrentTurnUi();
        await WaitSecondsAsync(0.08);
        CheckWounds("turn draw pending");
        for (int i = 0; i < visuals.Length; i++)
            Check(visuals[i].GlobalPosition.IsEqualApprox(retainedPositions[i]),
                $"retained card {i} before shuffle: {retainedPositions[i]} -> {visuals[i].GlobalPosition}");
        control.PlayBattleDeckShuffleAnimation(4);
        control.RefreshCurrentTurnUi();
        SetPrivate(battle, "_isPreparingPlayerTeamHand", false);
        control.SetPlayerInputsEnabled(players[2], true);
        await WaitForHandEntriesAsync(control);
        CheckWounds("turn draw complete");
        GD.Print("[HandGroupingDebugRunner] PASS both wounds remain visible across team context change");
    }

    private async Task CheckDiscardDuringShuffleAsync(Battle battle, PlayerCharacter player)
    {
        var control = battle.CharacterControl;
        var hand = battle.GetPlayerTeamBattleHand();
        Skill last = hand[4];
        control.PlayBattleDeckShuffleAnimation(10);
        // The first draw was visible before the shuffle; the rest of its batch is still waiting.
        Skill[] beforeShuffleDraw = hand.ToArray();
        Skill delayed = CardFor((PlayerCharacter)last.OwnerCharater);
        InsertCard(battle, delayed);
        control.QueueBatchDrawMakeRoomAnimation(beforeShuffleDraw, battle.GetPlayerTeamBattleHand());
        Task<int> choice = control.SelectAndDiscardHandCardsAsync(player, 2);
        var select = typeof(CharacterControl).GetMethod("HandleDiscardSelectionCardPressedAsync", PrivateInstance);
        foreach (int index in new[] { 2, 3 })
            await (Task)select.Invoke(control, new object[] { index });
        var discard = (Task)typeof(CharacterControl).GetMethod("CompleteDiscardSelectionAsync", PrivateInstance)
            .Invoke(control, null);
        control.RefreshCurrentTurnUi();
        Check(!control.GetCardSlot(5).Visible, "shuffle holds the rest of the draw during discard");
        CheckCenteredTargets(control, 0, 1, 4);
        await discard;
        Check(await choice == 2, "two middle cards discarded");
        control.RefreshCurrentTurnUi();
        CheckCenteredTargets(control, 0, 1, 2);

        // A queued draw must not reserve space until the shuffle releases it.
        Skill[] beforeDraw = battle.GetPlayerTeamBattleHand().ToArray();
        Skill incoming = CardFor(player);
        InsertCard(battle, incoming);
        control.QueueBatchDrawMakeRoomAnimation(beforeDraw, battle.GetPlayerTeamBattleHand());
        control.RefreshCurrentTurnUi();
        CheckCenteredTargets(control, 0, 2, 3);
        battle.RemovePlayerTeamBattleHandCardAt(Array.IndexOf(battle.GetPlayerTeamBattleHand(), last),
            queueReorderAnimation: false);
        control.RefreshCurrentTurnUi();
        int hidden = Array.IndexOf(battle.GetPlayerTeamBattleHand(), incoming);
        Check(!control.GetCardSlot(hidden).Visible, "pending draw stays hidden while shuffling");
        Check(hidden == 1, "grouped pending draw is between the two visible cards");
        CheckCenteredTargets(control, 0, 2);
        var visible = (int[])typeof(CharacterControl).GetMethod("GetVisibleHandSlotIndexes", PrivateInstance)
            .Invoke(control, new object[] { false });
        Check(visible.SequenceEqual(new[] { 0, 2 }), "key shortcuts skip the pending draw");
        await WaitForHandEntriesAsync(control);
        CheckSettledHand(battle, "discard and play during shuffle");
        CheckCenteredTargets(control, 0, 1, 2, 3);
    }

    private static void CheckCenteredTargets(CharacterControl control, params int[] visible)
    {
        var row = control.GetNode<BattleHandLayout>("ActionAreaRoot/CardRow");
        var targets = GetPrivate<Vector2?[]>(control, "_cardSlotLayoutTargets");
        Vector2 size = GetPrivate<Control[]>(control, "_cardSlots")[visible[0]].Size;
        float step = row.GetCardStep(visible.Length, size, row.Size.X);
        float start = (row.Size.X - size.X - step * (visible.Length - 1)) * 0.5f;
        for (int order = 0; order < visible.Length; order++)
        {
            float expected = start + step * order;
            float? actual = targets[visible[order]]?.X;
            Check(actual.HasValue && Mathf.IsEqualApprox(actual.Value, expected),
                $"slots {string.Join(",", visible)}: expected x={expected}, got {actual} at {order}");
        }
    }

    private static float MeasureDrawProgress(CharacterControl control, Control slot, int index)
    {
        // Compare the fraction of the remaining distance covered in the same simulated frame.
        Vector2 target = GetPrivate<Vector2?[]>(control, "_cardSlotLayoutTargets")[index].Value;
        float before = slot.Position.DistanceTo(target);
        typeof(CharacterControl).GetMethod("UpdateHandLayoutFollowers", PrivateInstance)
            .Invoke(control, new object[] { 1f / 60f });
        float after = slot.Position.DistanceTo(target);
        Check(after > 0f && after < before, "draw advances without snapping to the destination");
        return 1f - after / before;
    }

    private void CheckSettledHand(Battle battle, string scenario)
    {
        Skill[] hand = battle.GetPlayerTeamBattleHand();
        int[] formation = hand.Where(card => card != null)
            .Select(card => card.OwnerCharater.PositionIndex).ToArray();
        Check(formation.SequenceEqual(formation.OrderByDescending(index => index)), $"{scenario}: right-to-left order");
        var control = battle.CharacterControl;
        var cards = GetPrivate<SkillCard[]>(control, "_cards");
        var slots = GetPrivate<Control[]>(control, "_cardSlots");
        for (int i = 0; i < hand.Length && hand[i] != null; i++)
        {
            Check(cards[i] != null && cards[i].Visible, $"{scenario}: slot {i} visible");
            Check(ReferenceEquals(cards[i].CurrentSkill, hand[i]), $"{scenario}: slot {i} skill identity");
            Check(!cards[i].Button.Disabled, $"{scenario}: slot {i} input enabled");
            if (i > 0)
                Check(slots[i].Position.X > slots[i - 1].Position.X, $"{scenario}: physical left-to-right slots");
        }
        Check(GetPrivate<HashSet<int>>(control, "_hiddenPendingDrawEntrySlotIndexes").Count == 0,
            $"{scenario}: no permanently hidden cards");
        Check(GetPrivate<HashSet<int>>(control, "_pendingDrawEntryAnimations").Count == 0,
            $"{scenario}: no stranded pending animations");
        Check(GetPrivate<HashSet<int>>(control, "_drawEntrySlotIndexes").Count == 0,
            $"{scenario}: all entries finished");
        Check(GetPrivate<Dictionary<int, SkillCard>>(control, "_drawEntryPreviewCards").Count == 0,
            $"{scenario}: no stranded flying cards");
        GD.Print($"[HandGroupingDebugRunner] PASS {scenario}: all cards visible, ordered, interactive, animations finished");
    }

    private async Task WaitSecondsAsync(double seconds) =>
        await ToSignal(GetTree().CreateTimer(seconds), SceneTreeTimer.SignalName.Timeout);

    private async Task WaitForHandEntriesAsync(CharacterControl control)
    {
        // Shuffle delays use wall-clock ticks. Headless frame time can advance faster
        // than wall time, so a SceneTreeTimer alone can finish before the shuffle does.
        ulong deadline = Time.GetTicksMsec() + 8000;
        int quietFrames = 0;
        while (Time.GetTicksMsec() < deadline)
        {
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            bool idle = GetPrivate<HashSet<int>>(control, "_hiddenPendingDrawEntrySlotIndexes").Count == 0
                && GetPrivate<HashSet<int>>(control, "_pendingDrawEntryAnimations").Count == 0
                && GetPrivate<HashSet<int>>(control, "_drawEntrySlotIndexes").Count == 0
                && GetPrivate<Dictionary<int, SkillCard>>(control, "_drawEntryPreviewCards").Count == 0
                && !GetPrivate<bool[]>(control, "_cardSlotLayoutFollowActive").Any(active => active);
            quietFrames = idle ? quietFrames + 1 : 0;
            if (quietFrames >= 3)
                return;
        }
    }

    private static Skill CardFor(PlayerCharacter player)
    {
        Skill card = Skill.GetSkill(SkillID.BasicDefense);
        card.OwnerCharater = player;
        card.UpdateDescription();
        return card;
    }

    private static int InsertCard(Battle battle, Skill card) => (int)typeof(Battle)
        .GetMethod("InsertPlayerTeamBattleHandCard", PrivateInstance).Invoke(battle, new object[] { card });

    private static T GetPrivate<T>(object target, string field) =>
        (T)target.GetType().GetField(field, PrivateInstance).GetValue(target);

    private static void SetPrivate(object target, string field, object value) =>
        target.GetType().GetField(field, PrivateInstance).SetValue(target, value);
}
