using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;

public partial class CharacterControl
{
    private async Task SelectManualTargetFromHandAndQueueAsync(int index, Skill skill)
    {
        if (
            skill == null
            || !IsCardIndexValid(index)
            || IsCardCommitted(index)
            || IsCardDrawEntryInputBlocked(index)
        )
        {
            return;
        }

        if (!HasManualTargetCandidates(skill))
        {
            // A manual-target card with no valid candidate is still playable, but its manual part
            // has no target to resolve. Keep the normal lift-then-click-outside interaction
            // instead of treating the first click as a confirmed play.
            if (_liftedCardIndex != index)
                LiftCard(index);
            return;
        }

        skill.ClearManualTargetSelection();
        SkillCard sourceCard = _cards[index];
        PrepareManualTargetArrowLiftedCard(index, skill);
        Character target = await ShowManualTargetArrowPickerAsync(skill, sourceCard, index);
        if (target == null || !GodotObject.IsInstanceValid(target))
        {
            skill.ClearManualTargetSelection();
            RequestTurnUiRefresh(refreshHover: true);
            return;
        }

        skill.SetManualTargetSelection(target);
        if (!skill.HasManualTargetSelection())
        {
            skill.ClearManualTargetSelection();
            RequestTurnUiRefresh(refreshHover: true);
            return;
        }

        QueueCardPlay(index, skill, keepManualTarget: true);
    }

    private void ClearCardButtonPressSuppression()
    {
        _suppressCardButtonPressUntilLeftRelease = false;
        _suppressCardButtonPressSerial = -1;
    }

    private void TrackCardLeftMouseButtonState(InputEventMouseButton mouseButton)
    {
        if (mouseButton == null || mouseButton.ButtonIndex != MouseButton.Left)
            return;

        if (mouseButton.Pressed)
        {
            if (!_leftMouseButtonPressed)
                BeginTrackedLeftMouseButtonPress();
            return;
        }

        _leftMouseButtonPressed = false;
        ClearCardButtonPressSuppression();
    }

    private bool IsLeftMouseButtonPressActive()
    {
        if (_leftMouseButtonPressed)
            return true;

        bool pressed = Input.IsMouseButtonPressed(MouseButton.Left);
        if (pressed)
            BeginTrackedLeftMouseButtonPress();
        else
            _leftMouseButtonPressed = false;

        return pressed;
    }

    private void BeginTrackedLeftMouseButtonPress()
    {
        _leftMouseButtonPressed = true;
        unchecked
        {
            _leftMouseButtonPressSerial++;
            if (_leftMouseButtonPressSerial < 0)
                _leftMouseButtonPressSerial = 1;
        }
    }

    private void SuppressCardButtonPressForCurrentLeftPress()
    {
        if (!IsLeftMouseButtonPressActive())
        {
            ClearCardButtonPressSuppression();
            return;
        }

        _suppressCardButtonPressUntilLeftRelease = true;
        _suppressCardButtonPressSerial = _leftMouseButtonPressSerial;
    }

    private bool IsCardButtonPressSuppressed()
    {
        if (!_suppressCardButtonPressUntilLeftRelease)
            return false;

        if (!IsLeftMouseButtonPressActive())
        {
            ClearCardButtonPressSuppression();
            return false;
        }

        return _suppressCardButtonPressSerial == _leftMouseButtonPressSerial;
    }

    private bool TryStartHandCardPress(int index, bool allowSuppressedPress = false)
    {
        if (!IsCardIndexValid(index) || _handLayoutSyncPending || IsCardDrawEntryInputBlocked(index))
            return false;

        if (IsLeftMouseButtonPressActive())
        {
            if (_handledHandCardPressSerial == _leftMouseButtonPressSerial)
                return false;

            _handledHandCardPressSerial = _leftMouseButtonPressSerial;
        }

        _ = HandleCardPressedAsync(index, allowSuppressedPress);
        return true;
    }

    private void SuppressHandHoverUntilMouseMove(bool requireMouseMove = false)
    {
        _suppressHandHoverUntilMouseMove = true;
        _handHoverSuppressionRequiresMouseMove = requireMouseMove;
        _handHoverSuppressionMousePosition = GetHandCardPointerPosition();
        _deferredHoverRefreshVersion++;
        _queuedHoverRefreshVersion = 0;
    }

    private bool QueueCardPlay(int index, Skill skill, bool keepManualTarget = false, bool confirmedReplay = false)
    {
        if (
            skill == null
            || !skill.CanBePlayed || skill.IsLockedDown
            || _endTurnQueued
            || _handLayoutSyncPending
            || _activePlayer == null
            || !GodotObject.IsInstanceValid(_activePlayer)
            || !IsCardIndexValid(index)
            || IsCardCommitted(index)
            || (!confirmedReplay && IsCardDrawEntryInputBlocked(index))
        )
        {
            return false;
        }

        Skill currentHandSkill = GetHandSkill(index);
        SkillCard currentVisualCard = _cards[index];
        if (
            !ReferenceEquals(currentHandSkill, skill)
            || (
                currentVisualCard != null
                && GodotObject.IsInstanceValid(currentVisualCard)
                && currentVisualCard.CurrentSkill != null
                && !ReferenceEquals(currentVisualCard.CurrentSkill, skill)
            )
        )
        {
            RequestTurnUiRefresh(refreshHover: true);
            return false;
        }

        if (!keepManualTarget)
            skill.ClearManualTargetSelection();

        Character actor = skill.IsStatusCard ? _activePlayer : skill.OwnerCharater ?? _activePlayer;
        Character previousOwner = skill.OwnerCharater;
        // Team status cards have no persistent owner; bind their actor only when they are played.
        if (skill.IsStatusCard)
            skill.OwnerCharater = actor;
        int settledBeforePayment = BattleNode?.RecordedSettlementCount ?? 0;
        bool hadStun = HasActiveStun(actor);
        if (!hadStun && !skill.TrySpendDisplayedEnergy())
        {
            if (skill.IsStatusCard)
                skill.OwnerCharater = previousOwner;
            ResetCardMotion(index, instant: false);
            RequestTurnUiRefresh(refreshHover: true);
            return false;
        }

        SkillCard sourceCard = _cards[index];
        PrepareHandVisualsBeforeQueuedPlay(index, sourceCard);

        SkillCard card = DetachHandCardForPlay(index);
        if (card == null || !GodotObject.IsInstanceValid(card))
        {
            skill.RefundDisplayedEnergy();
            if (skill.IsStatusCard)
                skill.OwnerCharater = previousOwner;
            ResetCardMotion(index, instant: false);
            RequestTurnUiRefresh(refreshHover: true);
            return false;
        }

        card.Button.Disabled = true;
        card.HoverHint.Visible = false;
        card.Modulate = QueuedCardModulate;
        card.ZIndex = PlayedCardZIndex + _queuedCardPlays.Count + 1;
        card.StopBattleMotion();

        var play = new QueuedCardPlay
        {
            Actor = actor,
            OriginalOwner = previousOwner,
            Index = index,
            Skill = skill,
            SkillId = skill.SkillId,
            SkillType = skill.SkillType,
            HadStun = hadStun,
            Card = card,
            IsHandCard = true,
            MoveToCenterBeforeEffect = true,
        };

        _queuedCardPlays.Enqueue(play);
        if (!confirmedReplay && BattleNode?.IsHistoryPlayback != true)
            HandCursor?.PulseCardPlay();
        BattleNode?.RecordDecision("play", skill, skill.SelectedReplayTarget, settledBefore: settledBeforePayment);
        _queuedCardSkills.Add(skill);
        if (BattleNode?.IsAutomationBattleLogActive == true)
        {
            BattleNode.RecordAutomationEvent(
                "card_queued",
                new Dictionary<string, object>
                {
                    ["slot"] = index + 1,
                    ["actor"] = Battle.CharacterAutomationId(actor),
                    ["skillId"] = skill.SkillId?.ToString(),
                    ["skillName"] = skill.SkillName,
                    ["skillType"] = skill.SkillType.ToString(),
                }
            );
        }

        ResolveHandSlotAfterQueuedPlay(play);
        _handLayoutSyncPending = true;
        RestoreStableHandInputAfterQueuedPlay();
        RefreshQueuedPlayCardLayers();
        RequestTurnUiRefresh();
        _ = ProcessCardQueueAsync();
        return true;
    }

    private void PrepareHandVisualsBeforeQueuedPlay(int playedIndex, SkillCard playedCard)
    {
        BattleNode?.ActionCardsUi?.ShowReplacementPreview(null);
        if (_liftedCardIndex != -1 && _liftedCardIndex != playedIndex)
            ClearLiftedCard(instant: true);
        else if (_liftedCardIndex == playedIndex)
        {
            _liftedCardIndex = -1;
            _liftedCardSkill = null;
            _liftedCard = null;
            _manualTargetArrowUsesLiftedCard = false;
        }

        SuppressCardButtonPressForCurrentLeftPress();
        SetHandInputBlockerVisible(false);
        if (!_manualTargetArrowSelectionActive)
            SetCardHoverUiEnabled(true);

        if (_hoveredCardIndex == playedIndex)
            _hoveredCardIndex = -1;
        else if (_hoveredCardIndex != -1)
            ClearHandCardHoverMotion(_hoveredCardIndex, instant: false);

        ClearAllHandCardHoverMotionExcept(playedIndex, instant: false);
        ClearCardEnergyPreview();
        HideCardHoverPreview(playedIndex);

        if (playedCard != null && GodotObject.IsInstanceValid(playedCard))
        {
            playedCard.HideHoverUi();
            playedCard.HoverHint.Visible = false;
        }

        SuppressHandHoverUntilMouseMove();
        UpdateProcessState();
    }

    private SkillCard DetachHandCardForPlay(int index)
    {
        if (!IsCardIndexValid(index))
            return null;

        SkillCard card = _cards[index];
        Control slot = _cardSlots[index];
        CanvasLayer overlay = EnsureCardPlayOverlay();
        if (
            card == null
            || !GodotObject.IsInstanceValid(card)
            || slot == null
            || !GodotObject.IsInstanceValid(slot)
            || overlay == null
            || !GodotObject.IsInstanceValid(overlay)
        )
        {
            return null;
        }

        DetachDrawEntryForInteraction(index, card);
        Vector2 globalPosition = card.GlobalPosition;
        Vector2 scale = card.Scale;
        float rotation = GetCanvasRotation(card);
        Vector2 pivotOffset = card.PivotOffset;

        _cardSlotLayoutTweens[index]?.Kill();
        _cardSlotLayoutTweens[index] = null;
        _cardSlotLayoutTargets[index] = null;
        _cardSlotLayoutRotationTargets[index] = null;
        _cardSlotLayoutFollowActive[index] = false;
        _cardSlotLayoutPixelsPerSecondOverrides[index] = 0f;

        Node parent = card.GetParent();
        parent?.RemoveChild(card);
        overlay.AddChild(card);

        card.GlobalPosition = globalPosition;
        card.Scale = scale;
        card.Rotation = rotation;
        card.PivotOffset = pivotOffset;
        card.SetHandIndexBadge(0, visible: false);
        card.MouseFilter = MouseFilterEnum.Ignore;
        SetCardButtonInputEnabled(card, false);
        card.HoverHint.Visible = false;
        card.ZIndex = PlayedCardZIndex + _queuedCardPlays.Count + 1;
        card.StopBattleMotion();
        RemoveHandCardIdentity(card.CurrentSkill, card);
        _cards[index] = null;

        return card;
    }

    public Task QueueDrawPileCardAsync(Character actor, Skill skill)
    {
        if (
            actor == null
            || !GodotObject.IsInstanceValid(actor)
            || actor.State == Character.CharacterState.Dying
            || skill == null
        )
        {
            _freezeHandLayout = false;
            return Task.CompletedTask;
        }

        Character previousOwner = skill.OwnerCharater;
        skill.OwnerCharater = actor;
        skill.UpdateDescription();

        bool hadStun = HasActiveStun(actor);
        SkillCard card = CreateTemporaryPlayCard(actor, skill, "打出", "DrawPileCard");
        var completion = new TaskCompletionSource<bool>(
            TaskCreationOptions.RunContinuationsAsynchronously
        );
        var play = new QueuedCardPlay
        {
            Actor = actor,
            OriginalOwner = previousOwner,
            Index = -1,
            Skill = skill,
            SkillId = skill.SkillId,
            SkillType = skill.SkillType,
            HadStun = hadStun,
            Card = card,
            IsTemporaryCard = card != null,
            FlyToDiscardPileAfterUse = card != null,
            FreeEnergyCost = true,
            IsDrawPileCard = true,
            Completion = completion,
        };
        if (card != null)
            play.MoveToCenterTask = ShowTemporaryCardAtCenterAsync(play, "打出");

        bool shouldWaitForCompletion = !_isProcessingCardQueue;
        if (_isProcessingCardQueue)
            _queuedFollowUpCardPlays.Enqueue(play);
        else
            _queuedCardPlays.Enqueue(play);

        _ = ProcessCardQueueAsync();
        return shouldWaitForCompletion ? completion.Task : Task.CompletedTask;
    }

    public async Task PlayEchoCardAsync(Character actor, Skill skill)
    {
        if (
            actor == null
            || !GodotObject.IsInstanceValid(actor)
            || actor.State == Character.CharacterState.Dying
            || skill == null
        )
        {
            return;
        }

        SkillCard card = CreateTemporaryPlayCard(actor, skill, "回响", "EchoCard");
        if (card == null)
            return;

        var play = new QueuedCardPlay
        {
            Actor = actor,
            Skill = skill,
            Card = card,
            IsTemporaryCard = true,
        };

        await ShowTemporaryCardAtCenterAsync(play, "回响");
        await PlayCardVanishAfterExecutionAsync(play);
        QueueFreeTemporaryCard(card);
    }

    private async Task ProcessCardQueueAsync()
    {
        if (_isProcessingCardQueue)
            return;

        _isProcessingCardQueue = true;
        try
        {
            while (_queuedCardPlays.Count > 0 || _queuedFollowUpCardPlays.Count > 0)
            {
                QueuedCardPlay play = DequeueNextCardPlay();
                _activeExecutingCardPlay = play;
                _activeQueuedCardPlay = play?.IsHandCard == true ? play : null;
                RefreshQueuedPlayCardLayers();

                bool shouldStop;
                try
                {
                    // Card presentation owns its lifetime here; Skill.Effect queues the
                    // gameplay work without holding the battle queue during card flights.
                    shouldStop = await ExecuteQueuedCardAsync(play);
                    await BattleNode.AdvanceReplayCardPhaseAsync();
                }
                catch
                {
                    try
                    {
                        RecoverInterruptedQueuedPlay(play);
                    }
                    catch (Exception recoverEx)
                    {
                        GD.PushWarning(
                            $"CharacterControl: failed to recover interrupted queued play: {recoverEx.Message}"
                        );
                    }

                    if (!GodotObject.IsInstanceValid(this) || !IsInsideTree())
                        break;

                    throw;
                }
                finally
                {
                    if (_activeExecutingCardPlay == play)
                        _activeExecutingCardPlay = null;
                    if (_activeQueuedCardPlay == play)
                    {
                        _activeQueuedCardPlay = null;
                        RefreshQueuedPlayCardLayers();
                    }
                }


                if (shouldStop)
                {
                    ClearCardQueue(resetCards: true);
                    break;
                }
            }
        }
        catch (Exception ex)
        {
            GD.PushError($"CharacterControl: card queue aborted: {ex}");
            HideManualTargetPicker();
            ClearCardQueue(resetCards: true);
        }
        finally
        {
            ResolveDeferredBattlePilesAfterCardQueue();
            _isProcessingCardQueue = false;
            if (GodotObject.IsInstanceValid(this))
            {
                if (_endTurnQueued)
                    await ExecuteQueuedEndTurnAsync();
                else
                {
                    RequestTurnUiRefresh(refreshHover: true);
                }
            }
        }
    }

    private QueuedCardPlay DequeueNextCardPlay()
    {
        if (_queuedFollowUpCardPlays.Count > 0)
            return _queuedFollowUpCardPlays.Dequeue();

        return _queuedCardPlays.Dequeue();
    }

    private async Task<bool> ExecuteQueuedCardAsync(QueuedCardPlay play)
    {
        if (
            play == null
            || play.Actor == null
            || !GodotObject.IsInstanceValid(play.Actor)
            || play.Skill == null
            || (
                play.IsHandCard
                && (_activePlayer == null || !GodotObject.IsInstanceValid(_activePlayer))
            )
        )
        {
            play?.Skill?.RefundDisplayedEnergy();
            RestoreHandSlotForQueuedPlay(play);
            QueueFreeQueuedPlayCard(play);
            CompleteQueuedPlay(play, succeeded: false);
            return play?.IsHandCard == true;
        }

        if (play.IsHandCard)
            RequestTurnUiRefresh();
        if (BattleNode?.IsAutomationBattleLogActive == true)
        {
            BattleNode.RecordAutomationEvent(
                "card_execute_start",
                new Dictionary<string, object>
                {
                    ["slot"] = play.Index + 1,
                    ["actor"] = Battle.CharacterAutomationId(play.Actor),
                    ["skillId"] = play.Skill.SkillId?.ToString(),
                    ["skillName"] = play.Skill.SkillName,
                    ["skillType"] = play.SkillType.ToString(),
                }
            );
        }

        if (!await SelectManualTargetIfNeededAsync(play))
        {
            play.Skill.RefundDisplayedEnergy();
            RestoreHandSlotForQueuedPlay(play);
            QueueFreeQueuedPlayCard(play);
            CompleteQueuedPlay(play, succeeded: false);
            return play.IsHandCard;
        }

        if (!play.FreeEnergyCost && !HasActiveStun(play.Actor)
            && !await BattleNode.PrepareActionCardInstallationAsync(play.Skill)) {
            play.Skill.RefundDisplayedEnergy();
            BattleNode.CancelActionCardInstallation(play.Skill);
            RestoreHandSlotForQueuedPlay(play);
            QueueFreeQueuedPlayCard(play);
            CompleteQueuedPlay(play, succeeded: false);
            RequestTurnUiRefresh(refreshHover: true);
            return false;
        }

        bool installingAction = (!play.FreeEnergyCost || play.IsDrawPileCard) && !HasActiveStun(play.Actor)
            && play.Skill.IsActionCard && play.Actor is PlayerCharacter;
        if (installingAction) {
            // Installation starts from the hand's release pose instead of waiting at the centre.
            play.AbilityActivationVisualInProgress = true;
            CancelQueuedPlayMoveTween(play);
        }
        else if (play.MoveToCenterTask != null)
            await play.MoveToCenterTask;
        else if (play.IsHandCard && play.MoveToCenterBeforeEffect)
            await MoveHandPlayCardToCenterAsync(play);

        await BattleNode.AdvanceReplayCardPhaseAsync();
        play.CachedDrawEntryStartCenter = TryGetQueuedPlayCardGlobalCenter(play);


        if (play.Skill.IsAbilityCard)
            await PlayAbilityCardActivationAsync(play);

        if (BattleNode.IsHistoryPlayback)
            await BattleNode.WaitForReplayInputsAsync(beforeEffect: true);

        Task installationAnimation = null;
        void StartInstallationAnimation(PlayerCharacter owner, Skill skill) {
            if (owner != play.Actor || !ReferenceEquals(skill, play.Skill) || installationAnimation != null)
                return;
            play.ResolvedToBattlePile = true;
            // Start at the installation mutation, before pending effects are drained.
            installationAnimation = PlayActionCardInstallationAsync(play);
        }
        Battle installationBattle = BattleNode;
        installationBattle.ActionCardInstalled += StartInstallationAnimation;
        try {
            if (play.FreeEnergyCost)
            {
                using (play.Skill.BeginEnergyCostWaiver())
                {
                    await play.Skill.Effect();
                }
            }
            else
            {
                await play.Skill.Effect();
                // Wait for the whole paid play, including echoes and the installation mutation.
                if (play.PaidEnergy > 0 && IsInstanceValid(installationBattle)
                    && !installationBattle.ShouldAbortSkillResolution()
                    && installationBattle.EnemiesList is [Eternity boss] && IsInstanceValid(boss)) {
                    await installationBattle.ExecuteBattleEffectAsync(
                        () => boss.AdvanceClockAsync(play.PaidEnergy), "子夜");
                }
            }
        }
        finally {
            installationBattle.ActionCardInstalled -= StartInstallationAnimation;
            try {
                // This card stays owned by its flight until it can safely be pooled.
                if (installationAnimation != null)
                    await installationAnimation;
            }
            finally {
                if (installingAction)
                    play.AbilityActivationVisualInProgress = false;
            }
        }

        if (BattleNode.IsActionCardInstalled(play.Skill)) {
            play.ResolvedToBattlePile = true; // The same physical card now belongs to the installed zone.
            if (installationAnimation == null)
                await PlayActionCardInstallationAsync(play);
        }
        else {
            BattleNode.CancelActionCardInstallation(play.Skill);
            DeferBattlePileResolutionUntilCardQueueCompletes(play);
        }
        if (BattleNode?.IsAutomationBattleLogActive == true)
        {
            BattleNode.RecordAutomationEvent(
                "card_execute_finished",
                new Dictionary<string, object>
                {
                    ["slot"] = play.Index + 1,
                    ["actor"] = Battle.CharacterAutomationId(play.Actor),
                    ["skillId"] = play.Skill.SkillId?.ToString(),
                    ["skillName"] = play.Skill.SkillName,
                    ["skillType"] = play.SkillType.ToString(),
                }
            );
        }

        if (BattleNode?.ShouldAbortSkillResolution() == true)
        {
            QueueFreeQueuedPlayCard(play);
            CompleteQueuedPlay(play, succeeded: true);
            return true;
        }

        if (!GodotObject.IsInstanceValid(this))
        {
            QueueFreeQueuedPlayCard(play);
            CompleteQueuedPlay(play, succeeded: false);
            return true;
        }

        if (play.IsHandCard && !IsHandPlayStillValid(play))
        {
            QueueFreeQueuedPlayCard(play);
            CompleteQueuedPlay(play, succeeded: false);
            return true;
        }

        if (CanRetireQueuedPlayCardVisualAsync(play))
        {
            _ = RetireQueuedPlayCardVisualAsync(play);
            CompleteQueuedPlay(play, succeeded: true);
            RequestTurnUiRefresh(refreshHover: true);
            return false;
        }

        await PlayCardVanishAfterExecutionAsync(play);

        if (play.IsTemporaryCard)
        {
            CompleteQueuedPlay(play, succeeded: true);
            QueueFreeTemporaryCard(play.Card);
            return false;
        }

        QueueFreeQueuedPlayCard(play);

        if (play.Actor.State == Character.CharacterState.Dying)
        {
            if (play.Actor != _activePlayer)
            {
                CompleteQueuedPlay(play, succeeded: true);
                RequestTurnUiRefresh();
                return false;
            }

            _isResolvingCard = false;
            play.Actor.EndAction();
            CompleteQueuedPlay(play, succeeded: true);
            return true;
        }

        CompleteQueuedPlay(play, succeeded: true);
        return false;
    }

    private bool CanRetireQueuedPlayCardVisualAsync(QueuedCardPlay play)
    {
        return play?.IsHandCard == true
            && play.Card != null
            && GodotObject.IsInstanceValid(play.Card)
            && play.Actor != null
            && GodotObject.IsInstanceValid(play.Actor)
            && play.Actor.State != Character.CharacterState.Dying;
    }

    private async Task RetireQueuedPlayCardVisualAsync(QueuedCardPlay play)
    {
        _retiringQueuedPlayVisualCount++;
        try
        {
            await PlayCardVanishAfterExecutionAsync(play);
        }
        catch (Exception ex)
        {
            GD.PushWarning($"CharacterControl: queued card visual retirement failed: {ex.Message}");
        }
        finally
        {
            if (GodotObject.IsInstanceValid(this))
            {
                _retiringQueuedPlayVisualCount = Math.Max(0, _retiringQueuedPlayVisualCount - 1);
                QueueFreeQueuedPlayCard(play);
                RequestTurnUiRefresh(refreshHover: true);
            }
        }
    }

    private void ResolveHandSlotAfterQueuedPlay(QueuedCardPlay play)
    {
        if (play?.IsHandCard != true)
            return;

        if (play.RemovedFromHand)
            return;

        if (BattleNode == null || !GodotObject.IsInstanceValid(BattleNode))
            return;

        // Lifting the card has already arranged the remaining hand. Do not
        // enqueue a second card-play-specific reorder here; any later hand
        // change flows through the normal layout path.
        BattleNode.RemovePlayerTeamBattleHandCardAt(play.Index, queueReorderAnimation: false);
        ResetCardDisplayTracking(play.Index);
        play.RemovedFromHand = true;
    }

    private void RestoreStableHandInputAfterQueuedPlay()
    {
        if (
            !_uiBuilt
            || _endTurnQueued
            || _isPileCardSelectionActive
            || _handLayoutSyncPending
            || IsManualTargetSelectionPending()
            || _manualTargetArrowSelectionActive
            || _liftedCardIndex != -1
        )
        {
            return;
        }

        Skill[] hand = GetActiveHandSkills();
        if (hand == null)
            return;

        int count = Math.Min(_cards.Length, hand.Length);
        for (int i = 0; i < count; i++)
        {
            Skill skill = hand[i];
            SkillCard card = _cards[i];
            if (
                skill == null
                || card == null
                || !GodotObject.IsInstanceValid(card)
                || !card.Visible
                || IsCardCommitted(i)
                || IsCardDrawEntryInputBlocked(i)
            )
            {
                continue;
            }

            card.SetHoverUiEnabled(true);
            SetCardButtonInputEnabled(card, true);
            card.Modulate = SkillButton.EnabledModulate;
        }
    }

    private void RestoreHandSlotForQueuedPlay(QueuedCardPlay play)
    {
        if (
            play?.IsHandCard != true
            || !play.RemovedFromHand
            || play.PendingBattlePileResolution
            || play.ResolvedToBattlePile
        )
        {
            return;
        }

        if (BattleNode == null || !GodotObject.IsInstanceValid(BattleNode))
            return;

        if (play.Skill == null)
            return;

        play.Skill.OwnerCharater = play.OriginalOwner;
        if (!BattleNode.TryRestorePlayerTeamBattleHandCardAt(play.Index, play.Skill)) {
            // Effects from earlier queued cards may have filled the released hand slot.
            play.ResolvedToBattlePile = BattleNode.AddPlayerTeamBattleHandCardOrDiscard(
                play.Skill, HandCardEntryOrigin.PlayedCard, play.Actor, play.Card) < 0;
        }
        _queuedCardSkills.Remove(play.Skill);
        play.RemovedFromHand = play.ResolvedToBattlePile;
        RequestTurnUiRefresh();
    }

    private void DeferBattlePileResolutionUntilCardQueueCompletes(QueuedCardPlay play)
    {
        if (
            (play == null || (!play.IsHandCard && !play.IsDrawPileCard))
            || play.PendingBattlePileResolution
            || play.ResolvedToBattlePile
        )
        {
            return;
        }

        play.PendingBattlePileResolution = true;
        _pendingBattlePileQueuedPlays.Add(play);
    }

    private void ResolveDeferredBattlePilesAfterCardQueue()
    {
        if (_pendingBattlePileQueuedPlays.Count == 0)
            return;

        for (int i = 0; i < _pendingBattlePileQueuedPlays.Count; i++)
        {
            QueuedCardPlay play = _pendingBattlePileQueuedPlays[i];
            if (play == null)
                continue;

            play.PendingBattlePileResolution = false;
            ResolveBattlePileAfterQueuedPlay(play);
        }

        _pendingBattlePileQueuedPlays.Clear();
    }

    private void ResolveBattlePileAfterQueuedPlay(QueuedCardPlay play)
    {
        if (
            (play == null || (!play.IsHandCard && !play.IsDrawPileCard))
            || play.ResolvedToBattlePile
            || play.Actor == null
            || !GodotObject.IsInstanceValid(play.Actor)
            || play.Skill == null
        )
        {
            return;
        }

        // Execution may borrow an actor for an ownerless card (e.g. Plague).
        // Restore its real owner before recording pile ownership and exhaust triggers.
        play.Skill.OwnerCharater = play.OriginalOwner;
        BattleNode?.DiscardBattleSkill(play.Actor, play.Skill);
        play.ResolvedToBattlePile = true;
    }

    private void RecoverInterruptedQueuedPlay(QueuedCardPlay play)
    {
        if (play == null)
            return;

        BattleNode?.CancelActionCardInstallation(play.Skill);
        if (play.IsDrawPileCard)
            ResolveBattlePileAfterQueuedPlay(play);
        if (BattleNode?.IsActionCardInstalled(play.Skill) == true)
            play.ResolvedToBattlePile = true;
        if (!play.PendingBattlePileResolution && !play.ResolvedToBattlePile)
            RestoreHandSlotForQueuedPlay(play);

        if (
            play.IsHandCard
            && !play.PendingBattlePileResolution
            && !play.ResolvedToBattlePile
            && GodotObject.IsInstanceValid(this)
            && IsInsideTree()
        )
        {
            ResetCardMotion(play.Index, instant: true);
        }

        QueueFreeQueuedPlayCard(play);
        CompleteQueuedPlay(play, succeeded: false);
    }

    private bool IsHandPlayStillValid(QueuedCardPlay play)
    {
        return play?.Actor != null
            && GodotObject.IsInstanceValid(play.Actor)
            && play.Actor.BattleNode != null
            && GodotObject.IsInstanceValid(play.Actor.BattleNode)
            && _activePlayer != null
            && GodotObject.IsInstanceValid(_activePlayer);
    }

    private void CompleteQueuedPlay(QueuedCardPlay play, bool succeeded)
    {
        if (play?.IsHandCard == true)
            _queuedCardSkills.Remove(play.Skill);

        play?.Completion?.TrySetResult(succeeded);
    }

    private async Task PlayCardVanishAfterExecutionAsync(QueuedCardPlay play)
    {
        SkillCard card = play?.Card;
        if (card == null || !GodotObject.IsInstanceValid(card) || !card.Visible)
            return;

        if (play.AbilityVisualConsumed)
            return;

        card.Button.Disabled = true;
        bool exhaust = play?.Skill?.ShouldExhaustAfterUse(BattleNode) == true;
        await PlayResolvedCardExitAsync(play,exhaust);
    }

    // Only the live caller decides gameplay disposition. Both modes render the exact same exit.
    private async Task PlayResolvedCardExitAsync(QueuedCardPlay play, bool exhaust) {
        var card = play.Card;
        if (exhaust)
            card.PlayExhaustEffect(CardPlayVanishDuration);
        else if (play?.IsHandCard == true || play?.FlyToDiscardPileAfterUse == true)
        {
            await PlayCardDiscardFlyAsync(card);
            return;
        }
        else
            card.PressEffect();
        await ToSignal(
            GetTree().CreateTimer(CardPlayVanishDuration),
            SceneTreeTimer.SignalName.Timeout
        );
    }

    private async Task PlayAbilityCardActivationAsync(QueuedCardPlay play)
    {
        SkillCard card = play?.Card;
        Character actor = play?.Actor;
        if (
            card == null
            || !GodotObject.IsInstanceValid(card)
            || actor == null
            || !GodotObject.IsInstanceValid(actor)
        )
        {
            return;
        }

        card.Button.Disabled = true;
        card.HoverHint.Visible = false;
        play.AbilityActivationVisualInProgress = true;

        try
        {
            bool flew = false;
            var options = new CardTrailMoveOptions
            {
                CompressDuration = 0.10f,
                FlyDuration = 0.30f,
                TrailFadeDuration = 0.12f,
                CompressedScaleFactor = 0.30f,
                TargetScaleFactor = 0.035f,
                CenterVanish = 1f,
                GlowMultiplier = 1.78f,
                HideCardVisualOnArrival = true,
                RotateWithVelocity = true,
                RotationSpinTurns = 1.35f,
                OnArrival = () => PlayAbilityCardArrivalImpact(actor),
            };

            if (actor.IsInsideTree())
                flew = await card.FlyWithTrailToPointAsync(
                    actor.GetVisualCenterGlobalPosition(),
                    options
                );

            if (!flew && GodotObject.IsInstanceValid(card))
            {
                card.PressEffectPartial(
                    centerVanish: 1f,
                    glowMultiplier: 1.46f,
                    duration: CardPlayVanishDuration
                );
                await ToSignal(
                    GetTree().CreateTimer(CardPlayVanishDuration),
                    SceneTreeTimer.SignalName.Timeout
                );
                if (GodotObject.IsInstanceValid(card))
                    card.SetCardVisualVisible(false);
            }
        }
        finally
        {
            play.AbilityActivationVisualInProgress = false;
            play.AbilityVisualConsumed = true;
        }
    }

    internal static void PlayAbilityCardArrivalImpact(Character actor)
    {
        if (
            actor == null
            || !GodotObject.IsInstanceValid(actor)
            || actor.State == Character.CharacterState.Dying
        )
        {
            return;
        }

        actor.PlayAbilityCardActivationPulse();
        CharacterEffect.Spawn(actor, "transition", new Vector2(0f, -42f), partOfCardFlight: true);
        actor.BattleNode?.PlayAbilityCardImpact();
    }

    public async Task PlayEndTurnHandDiscardAnimationsAsync(
        PlayerCharacter player,
        HashSet<int> handIndexes = null
    )
    {
        if (player == null || !GodotObject.IsInstanceValid(player))
            return;

        var animationTasks = new List<Task>(HandCardCapacity);
        var discardEntries = new List<(int Index, SkillCard Card)>(HandCardCapacity);
        var exhaustCards = new List<(int Index, SkillCard Card)>(HandCardCapacity);

        for (int i = 0; i < _cards.Length; i++)
        {
            if (handIndexes != null && !handIndexes.Contains(i))
                continue;

            SkillCard sourceCard = _cards[i];
            if (
                sourceCard == null
                || !GodotObject.IsInstanceValid(sourceCard)
                || !sourceCard.Visible
            )
                continue;

            sourceCard.Button.Disabled = true;
            sourceCard.HoverHint.Visible = false;

            Skill skill = sourceCard.CurrentSkill;
            Skill[] hand = GetActiveHandSkills();
            if (skill == null && hand != null && i < hand.Length)
                skill = hand[i];

            if (skill?.ResolvesExhaustsAtTurnEndInHand == true)
            {
                SkillCard animationCard = CreateEndTurnAnimationCard(
                    i,
                    sourceCard,
                    skill,
                    PlayedCardZIndex + i + 1
                );
                if (animationCard != null)
                    exhaustCards.Add((i, animationCard));
                HideDiscardedHandCardAfterSelection(i, sourceCard);
                continue;
            }

            SkillCard discardCard = CreateEndTurnAnimationCard(
                i,
                sourceCard,
                skill,
                PlayedCardZIndex + i + 1
            );
            if (discardCard != null)
                discardEntries.Add((i, discardCard));
            HideDiscardedHandCardAfterSelection(i, sourceCard);
        }

        var exhaustBatch = new SkillCard.ExhaustBatch();
        foreach (var entry in exhaustCards)
        {
            SkillCard card = entry.Card;
            exhaustBatch.Play(card, EndTurnCardVanishDuration);
            animationTasks.Add(FreeCardAfterDelayAsync(card, EndTurnCardVanishDuration));
        }

        for (int i = 0; i < discardEntries.Count; i++)
        {
            var entry = discardEntries[i];
            entry.Card.Button.Disabled = true;
            entry.Card.HoverHint.Visible = false;

            entry.Card.ZIndex = PlayedCardZIndex + i + 1;
            animationTasks.Add(PlayCardDiscardFlyAndFreeAsync(entry.Card));
        }

        for (int i = 0; i < animationTasks.Count; i++)
            await animationTasks[i];
        animationTasks.Clear();
        discardEntries.Clear();
        exhaustCards.Clear();
    }

    public void PlayEndTurnHandDiscardAnimations(PlayerCharacter player, HashSet<int> handIndexes = null) {
        // The async method captures independent overlay cards before its first await.
        StartBattleCardAnimation(() => PlayEndTurnHandDiscardAnimationsAsync(player, handIndexes), "回合末弃牌动画");
    }

    private SkillCard CreateEndTurnAnimationCard(
        int index,
        SkillCard sourceCard,
        Skill skill,
        int zIndex
    )
    {
        CanvasLayer overlay = EnsureCardPlayOverlay();
        if (
            overlay == null
            || !GodotObject.IsInstanceValid(overlay)
            || sourceCard == null
            || !GodotObject.IsInstanceValid(sourceCard)
            || skill == null
        )
        {
            return null;
        }

        SkillCard card = SkillCardScene.Instantiate<SkillCard>();
        card.Name = $"EndTurnAnimationCard{index}";
        card.AutoPressEffect = false;
        card.UseDefaultHoverEffect = false;
        card.HoverUiEnabled = false;
        card.ConfigureDisplayScale(BattleCardScale);
        overlay.AddChild(card);
        card.ResetState();
        card.SetSkill(skill);
        card.CharacterName.Text = sourceCard.CharacterName.Text;
        card.Visible = true;
        // The hand slot contributes rotation and scale; the overlay has no slot parent.
        Transform2D pose = card.GetCanvasTransform().AffineInverse() * sourceCard.GetGlobalTransformWithCanvas();
        card.PivotOffset = sourceCard.PivotOffset;
        card.Scale = pose.Scale;
        card.Rotation = pose.Rotation;
        card.Position += pose.Origin - card.GetTransform().Origin;
        card.MouseFilter = MouseFilterEnum.Ignore;
        card.Button.Disabled = true;
        card.HoverHint.Visible = false;
        card.ZIndex = zIndex;
        return card;
    }

    private async Task PlayCardDiscardFlyAndFreeAsync(SkillCard card)
    {
        try
        {
            await PlayCardDiscardFlyAsync(card);
        }
        finally
        {
            FreeAnimationCard(card);
        }
    }

    private async Task FreeCardAfterDelayAsync(SkillCard card, float delay)
    {
        try
        {
            if (delay > 0f && IsInsideTree())
            {
                await ToSignal(
                    GetTree().CreateTimer(delay),
                    SceneTreeTimer.SignalName.Timeout
                );
            }
        }
        finally
        {
            FreeAnimationCard(card);
        }
    }

    private static void FreeAnimationCard(SkillCard card)
    {
        if (card != null && GodotObject.IsInstanceValid(card))
            card.QueueFree();
    }

    public async Task PlayTurnEndStatusTriggerAnimationAsync(
        PlayerCharacter player,
        int handIndex,
        Skill skill,
        Func<Task> triggerEffect
    )
    {
        if (
            player == null
            || !GodotObject.IsInstanceValid(player)
            || skill?.TriggersAtTurnEndInHand != true
        )
        {
            if (triggerEffect != null)
                await triggerEffect();
            return;
        }

        // A frozen hand blocks input/layout, not a turn-end animation on the overlay.
        SkillCard source = player == _activePlayer && _uiBuilt && IsVisibleInTree() && IsCardIndexValid(handIndex)
            ? _cards[handIndex]
            : null;
        SkillCard card = GodotObject.IsInstanceValid(source) && source.IsVisibleInTree()
            && ReferenceEquals(source.CurrentSkill, skill)
            ? CreateEndTurnAnimationCard(handIndex, source, skill, PlayedCardZIndex)
            : null;
        if (card == null)
        {
            if (triggerEffect != null)
                await triggerEffect();
            return;
        }

        _turnEndTriggerSkills.Add(skill);
        source.Visible = false;
        bool retained = false;
        try
        {
            card.SetEnergyCostText(I18n.Tr("ui.status.trigger", "触发"));
            card.CharacterName.Text = string.Empty;
            await MoveHandPlayCardToCenterAsync(new QueuedCardPlay { Actor = player, Skill = skill, Card = card });

            if (triggerEffect != null)
                await triggerEffect();

            if (!GodotObject.IsInstanceValid(card) || !ContainsSkillReference(GetActiveHandSkills(), skill))
                return;

            if (skill.ResolvesExhaustsAtTurnEndInHand)
            {
                card.PlayExhaustEffect(EndTurnCardVanishDuration);
                await ToSignal(GetTree().CreateTimer(EndTurnCardVanishDuration), SceneTreeTimer.SignalName.Timeout);
            }
            else if (skill.ShowsRetainKeyword)
                retained = true;
            else
                await PlayCardDiscardFlyAsync(card);
        }
        finally
        {
            FreeAnimationCard(card);
            _turnEndTriggerSkills.Remove(skill);
            if (retained)
                RefreshTurnUi();
        }
    }

    private async Task PlayCardDiscardFlyAsync(SkillCard card, bool enableTrailParticles = true)
    {
        await PlayCardFlyToPileAsync(card, _discardPileButton, enableTrailParticles);
    }

    private async Task PlayCardFlyToPileAsync(SkillCard card, Button pileButton, bool enableTrailParticles = true)
    {
        if (
            card == null
            || !GodotObject.IsInstanceValid(card)
            || pileButton == null
            || !GodotObject.IsInstanceValid(pileButton)
            || !pileButton.IsInsideTree()
        )
        {
            card?.PressEffect();
            await ToSignal(
                GetTree().CreateTimer(CardPlayVanishDuration),
                SceneTreeTimer.SignalName.Timeout
            );
            return;
        }

        Rect2 startRect = card.GetGlobalRect();
        Vector2 startCenter = startRect.Position + startRect.Size * 0.5f;
        Vector2 endCenter = GetPileButtonVisualCenter(pileButton);
        if (startCenter.DistanceSquaredTo(endCenter) < 16f)
        {
            card.PressEffect();
            await ToSignal(
                GetTree().CreateTimer(CardPlayVanishDuration),
                SceneTreeTimer.SignalName.Timeout
            );
            return;
        }

        card.PivotOffset = BattleCardBaseSize * 0.5f;
        card.PressEffectPartial(
            centerVanish: 0.92f,
            glowMultiplier: 1.28f,
            duration: CardPlayDiscardCompressDuration
        );

        Tween compressTween = card.CreateTween();
        compressTween.SetParallel(true);
        compressTween
            .TweenProperty(
                card,
                "scale",
                Vector2.One * CardPlayDiscardCompressedScaleFactor,
                CardPlayDiscardCompressDuration
            )
            .SetTrans(Tween.TransitionType.Cubic)
            .SetEase(Tween.EaseType.In);
        compressTween
            .TweenMethod(
                Callable.From<float>(_ =>
                {
                    if (card == null || !GodotObject.IsInstanceValid(card))
                        return;

                    SetCardPivotCenterAt(card, startCenter);
                }),
                0f,
                1f,
                CardPlayDiscardCompressDuration
            )
            .SetTrans(Tween.TransitionType.Cubic)
            .SetEase(Tween.EaseType.In);
        compressTween.SetParallel(false);
        await ToSignal(compressTween, Tween.SignalName.Finished);

        if (card == null || !GodotObject.IsInstanceValid(card))
            return;

        Vector2 flyStartCenter = startCenter;
        PrepareCardDiscardTrail(card, out Line trail, out GpuParticles2D particles,
            enableTrailParticles && GetQueuedCardPlayVisualPressure() <= 1);
        Vector2 control = GetRandomCardDiscardControlPoint(flyStartCenter, endCenter);
        Vector2 initialVelocity = GetQuadraticBezierVelocity(
            flyStartCenter,
            control,
            endCenter,
            0.01f
        );
        card.Rotation = GetRotationWithTopFacingVelocity(initialVelocity);
        UpdateTrailParticlesRotation(particles, initialVelocity);
        card.PressEffectPartial(
            centerVanish: 0.9f,
            glowMultiplier: 1.18f,
            duration: CardPlayDiscardFlyDuration
        );

        Tween tween = card.CreateTween();
        tween.SetParallel(true);
        tween
            .TweenProperty(
                card,
                "scale",
                Vector2.One * CardPlayDiscardTargetScaleFactor,
                CardPlayDiscardFlyDuration
            )
            .SetTrans(Tween.TransitionType.Cubic)
            .SetEase(Tween.EaseType.In);
        tween
            .TweenMethod(
                Callable.From<float>(t =>
                {
                    if (card == null || !GodotObject.IsInstanceValid(card))
                        return;

                    Vector2 center = QuadraticBezier(flyStartCenter, control, endCenter, t);
                    Vector2 velocity = GetQuadraticBezierVelocity(
                        flyStartCenter,
                        control,
                        endCenter,
                        t
                    );
                    SetCardPivotCenterAt(card, center);
                    card.Rotation = GetRotationWithTopFacingVelocity(velocity);
                    UpdateTrailParticlesRotation(particles, velocity);
                }),
                0f,
                1f,
                CardPlayDiscardFlyDuration
            )
            .SetTrans(Tween.TransitionType.Cubic)
            .SetEase(Tween.EaseType.In);
        tween.SetParallel(false);

        await ToSignal(tween, Tween.SignalName.Finished);
        if (card != null && GodotObject.IsInstanceValid(card))
        {
            card.SetCardVisualVisible(false);
            card.Button.Disabled = true;
            card.HoverHint.Visible = false;
        }

        PulsePileButtonReceive(pileButton);
        await FadeAndHideCardDiscardTrailAsync(trail, particles);
    }

    private static void SetCardPivotCenterAt(SkillCard card, Vector2 center)
    {
        if (card == null || !GodotObject.IsInstanceValid(card))
            return;

        Vector2 currentPivotCenter = card.GetGlobalTransformWithCanvas() * card.PivotOffset;
        card.GlobalPosition += center - currentPivotCenter;
    }

    private static void PrepareCardDiscardTrail(
        SkillCard card,
        out Line trail,
        out GpuParticles2D particles,
        bool enableParticles = true
    )
    {
        trail = null;
        particles = null;
        if (card == null || !GodotObject.IsInstanceValid(card))
            return;

        Node2D target = card.DiscardTrailTarget;
        trail = card.DiscardTrail;
        if (
            target == null
            || !GodotObject.IsInstanceValid(target)
            || trail == null
            || !GodotObject.IsInstanceValid(trail)
        )
        {
            return;
        }

        target.Visible = true;
        target.Position = card.PivotOffset;
        trail.Target = target;
        trail.ManualPreviewMode = false;
        trail.Visible = true;
        trail.GlobalPosition = Vector2.Zero;
        trail.Modulate = Colors.White;
        trail.ClearPoints();

        if (!enableParticles)
            return;

        particles = card.DiscardTrailParticles;
        if (particles == null || !GodotObject.IsInstanceValid(particles))
            return;

        particles.Visible = true;
        particles.Modulate = Colors.White;
        particles.Emitting = false;
        particles.Restart();
        particles.Emitting = true;
    }

    private int GetQueuedCardPlayVisualPressure()
    {
        int count = 0;
        count += _retiringQueuedPlayVisualCount;
        if (_activeQueuedCardPlay?.IsHandCard == true)
            count++;

        foreach (QueuedCardPlay play in _queuedCardPlays)
        {
            if (play?.IsHandCard == true)
                count++;
        }

        foreach (QueuedCardPlay play in _queuedFollowUpCardPlays)
        {
            if (play?.IsHandCard == true)
                count++;
        }

        return count;
    }

    private static void UpdateTrailParticlesRotation(GpuParticles2D particles, Vector2 velocity)
    {
        if (
            particles == null
            || !GodotObject.IsInstanceValid(particles)
            || velocity.LengthSquared() < 0.001f
        )
        {
            return;
        }

        particles.GlobalRotation = velocity.Angle() + Mathf.Pi;
    }

    private async Task FadeAndHideCardDiscardTrailAsync(Line trail, GpuParticles2D particles)
    {
        if (particles != null && GodotObject.IsInstanceValid(particles))
            particles.Emitting = false;

        if (trail == null || !GodotObject.IsInstanceValid(trail))
        {
            HideCardTrailParticles(particles);
            return;
        }

        trail.ManualPreviewMode = true;
        float startWidth = trail.Width;
        Tween tween = trail.CreateTween();
        tween.TweenMethod(
            Callable.From<float>(fade =>
            {
                if (trail == null || !GodotObject.IsInstanceValid(trail))
                    return;

                trail.Modulate = new Color(1f, 1f, 1f, 1f - fade);
                trail.Width = Mathf.Lerp(startWidth, 0.5f, fade);
            }),
            0f,
            1f,
            CardPlayDiscardTrailFadeDuration
        );
        tween.TweenCallback(
            Callable.From(() =>
            {
                if (trail != null && GodotObject.IsInstanceValid(trail))
                {
                    trail.Visible = false;
                    trail.ClearPoints();
                    trail.Modulate = Colors.White;
                    trail.Width = startWidth;
                    if (trail.Target != null && GodotObject.IsInstanceValid(trail.Target))
                        trail.Target.Visible = false;
                }

                HideCardTrailParticles(particles);
            })
        );

        await ToSignal(tween, Tween.SignalName.Finished);
    }

    private static void HideCardTrailParticles(GpuParticles2D particles)
    {
        if (particles == null || !GodotObject.IsInstanceValid(particles))
            return;

        particles.Emitting = false;
        particles.Visible = false;
        particles.Modulate = Colors.White;
    }

    private static Vector2 GetRandomCardDiscardControlPoint(Vector2 start, Vector2 end)
    {
        Vector2 mid = (start + end) * 0.5f;
        float distance = start.DistanceTo(end);
        float lift =
            Math.Min(330f, Math.Max(120f, distance * 0.28f)) + (float)GD.RandRange(-28f, 52f);
        float side = end.X >= start.X ? 1f : -1f;
        float sideOffset = side * Math.Min(190f, distance * 0.16f) + (float)GD.RandRange(-90f, 90f);
        return mid + new Vector2(sideOffset, -lift);
    }

    private static Vector2 QuadraticBezier(Vector2 start, Vector2 control, Vector2 end, float t)
    {
        Vector2 a = start.Lerp(control, t);
        Vector2 b = control.Lerp(end, t);
        return a.Lerp(b, t);
    }

    private static Vector2 GetQuadraticBezierVelocity(
        Vector2 start,
        Vector2 control,
        Vector2 end,
        float t
    )
    {
        t = Mathf.Clamp(t, 0f, 1f);
        return 2f * ((1f - t) * (control - start) + t * (end - control));
    }

    private static float GetRotationWithTopFacingVelocity(Vector2 velocity)
    {
        if (velocity.LengthSquared() < 0.001f)
            return 0f;

        return velocity.Angle() + Mathf.Pi * 0.5f;
    }

    private SkillCard CreateTemporaryPlayCard(
        Character actor,
        Skill skill,
        string tag,
        string nodeName
    )
    {
        CanvasLayer overlay = EnsureCardPlayOverlay();
        if (overlay == null)
            return null;

        skill.OwnerCharater = actor;
        skill.UpdateDescription();

        SkillCard card = SkillCardScene.Instantiate<SkillCard>();
        card.Name = nodeName;
        card.AutoPressEffect = false;
        card.UseDefaultHoverEffect = false;
        card.ConfigureDisplayScale(PlayedCardScale);
        overlay.AddChild(card);
        card.Visible = false;
        card.MouseFilter = MouseFilterEnum.Ignore;
        card.Button.Disabled = true;
        card.SetSkill(skill);
        card.SetEnergyCostCostText("0");
        card.CharacterName.Text = GetCharacterEnergyDisplayName(actor, tag);
        card.SetHandIndexBadge(0, visible: false);
        return card;
    }

    private CanvasLayer EnsureCardPlayOverlay()
    {
        Node parent = BattleNode ?? FindBattleNode() ?? GetParent();
        return parent?.GetNode<CanvasLayer>("CardPlayOverlay");
    }

    private CanvasLayer EnsureLiftedCardOverlay()
    {
        Node parent = BattleNode ?? FindBattleNode() ?? GetParent();
        return parent?.GetNode<CanvasLayer>("LiftedCardOverlay");
    }

    private static float GetCanvasRotation(CanvasItem item)
    {
        if (item == null || !GodotObject.IsInstanceValid(item))
            return 0f;

        return item.GetGlobalTransformWithCanvas().X.Angle();
    }

    private async Task ShowTemporaryCardAtCenterAsync(QueuedCardPlay play, string tag)
    {
        SkillCard card = play?.Card;
        if (card == null || !GodotObject.IsInstanceValid(card))
            return;

        card.Visible = true;
        card.ResetState();
        card.SetSkill(play.Skill);
        string caption = GetCharacterEnergyDisplayName(play.Actor, tag);
        await AnimateTemporaryFaceAsync(card,caption);
    }

    private async Task AnimateTemporaryFaceAsync(SkillCard card,string caption) {
        card.SetEnergyCostCostText("0");
        card.CharacterName.Text = caption;
        card.Button.Disabled = true;
        card.HoverHint.Visible = false;
        card.ZIndex = TemporaryCardZIndex;
        card.Scale = PlayedCardScale * TemporaryCardSpawnScaleMultiplier;
        card.GlobalPosition = GetTemporaryPlayCardPosition(card.Scale);
        card.StartAnimation();
        card.PressEffectPartial(centerVanish: 0.22f, glowMultiplier: 1.18f, duration: 0.16f);

        Tween tween = card.CreateTween();
        tween.SetParallel(true);
        tween
            .TweenProperty(card, "scale", PlayedCardScale, CardPlayMoveDuration)
            .SetTrans(Tween.TransitionType.Cubic)
            .SetEase(Tween.EaseType.Out);
        tween
            .TweenProperty(
                card,
                "global_position",
                GetTemporaryPlayCardPosition(PlayedCardScale),
                CardPlayMoveDuration
            )
            .SetTrans(Tween.TransitionType.Cubic)
            .SetEase(Tween.EaseType.Out);
        await ToSignal(tween, Tween.SignalName.Finished);
    }

    private async Task MoveHandPlayCardToCenterAsync(QueuedCardPlay play)
    {
        await MoveHandPlayCardToLayerAsync(play, 0);
    }

    private void RefreshQueuedPlayCardLayers()
    {
        _queuedPlayLayerBuffer.Clear();
        if (_activeQueuedCardPlay?.IsHandCard == true)
            _queuedPlayLayerBuffer.Add(_activeQueuedCardPlay);

        foreach (QueuedCardPlay play in _queuedCardPlays)
        {
            if (play?.IsHandCard == true)
                _queuedPlayLayerBuffer.Add(play);
        }

        foreach (QueuedCardPlay play in _queuedFollowUpCardPlays)
        {
            if (play?.IsHandCard == true)
                _queuedPlayLayerBuffer.Add(play);
        }

        int layerIndex = 0;
        foreach (QueuedCardPlay play in _queuedPlayLayerBuffer)
        {
            if (
                play == null
                || play.Card == null
                || !GodotObject.IsInstanceValid(play.Card)
                // Replay may wait for another input while the previous visual is exiting.
                || play.PendingBattlePileResolution
                || play.ResolvedToBattlePile
                || play.AbilityActivationVisualInProgress
                || play.AbilityVisualConsumed
            )
            {
                continue;
            }

            RefreshQueuedPlayCardLayer(play, layerIndex++);
        }
        _queuedPlayLayerBuffer.Clear();
    }

    private void RefreshQueuedPlayCardLayer(QueuedCardPlay play, int layerIndex)
    {
        SkillCard card = play?.Card;
        if (card == null || !GodotObject.IsInstanceValid(card))
            return;

        layerIndex = Math.Max(0, layerIndex);
        Vector2 targetScale = GetQueuedPlayCardLayerScale(layerIndex);
        Vector2 targetPosition = GetQueuedPlayCardLayerPosition(targetScale, layerIndex);
        bool sameTarget =
            play.MoveToCenterLayerIndex == layerIndex
            && play.MoveToCenterTargetPosition.HasValue
            && play.MoveToCenterTargetScale.HasValue
            && play.MoveToCenterTargetPosition.Value.DistanceSquaredTo(targetPosition) < 0.25f
            && play.MoveToCenterTargetScale.Value.DistanceSquaredTo(targetScale) < 0.0001f;

        if (sameTarget)
        {
            if (play.MoveToCenterTask != null && !play.MoveToCenterTask.IsCompleted)
                return;

            if (
                card.GlobalPosition.DistanceSquaredTo(targetPosition) < 0.25f
                && card.Scale.DistanceSquaredTo(targetScale) < 0.0001f
            )
            {
                play.MoveToCenterTask = Task.CompletedTask;
                return;
            }
        }

        play.MoveToCenterTask = MoveHandPlayCardToLayerAsync(play, layerIndex);
    }

    private Task MoveHandPlayCardToLayerAsync(QueuedCardPlay play, int layerIndex)
    {
        SkillCard card = play?.Card;
        if (card == null || !GodotObject.IsInstanceValid(card))
            return Task.CompletedTask;

        layerIndex = Math.Max(0, layerIndex);
        Vector2 targetScale = GetQueuedPlayCardLayerScale(layerIndex);
        Vector2 targetPosition = GetQueuedPlayCardLayerPosition(targetScale, layerIndex);
        CancelQueuedPlayMoveTween(play);

        play.MoveToCenterLayerIndex = layerIndex;
        play.MoveToCenterTargetPosition = targetPosition;
        play.MoveToCenterTargetScale = targetScale;
        int motionSerial = ++play.MoveToCenterMotionSerial;
        var completion = new TaskCompletionSource<bool>(
            TaskCreationOptions.RunContinuationsAsynchronously
        );
        play.MoveToCenterCompletion = completion;

        card.Visible = true;
        card.Button.Disabled = true;
        card.HoverHint.Visible = false;
        card.ZIndex = GetQueuedPlayCardLayerZIndex(layerIndex);
        card.Modulate = GetQueuedPlayCardLayerModulate(layerIndex);
        card.StopBattleMotion();
        if (layerIndex == 0)
            card.PressEffectPartial(centerVanish: 0.28f, glowMultiplier: 1.22f, duration: 0.18f);

        Vector2 startPosition = card.GlobalPosition;
        Vector2 startScale = card.Scale;
        float startRotation = card.Rotation;
        float targetRotation = 0f;
        float moveDuration = GetQueuedPlayCardMoveDuration(startPosition, targetPosition);
        bool useArc = ShouldUseQueuedPlayCardArc(layerIndex, startPosition, targetPosition);
        Tween tween = card.CreateTween();
        tween
            .TweenMethod(
                Callable.From<float>(progress =>
                    ApplyQueuedPlayCardMoveProgress(
                        card,
                        startPosition,
                        targetPosition,
                        startScale,
                        targetScale,
                        startRotation,
                        targetRotation,
                        useArc,
                        progress
                    )
                ),
                0f,
                1f,
                moveDuration
            )
            .SetTrans(Tween.TransitionType.Linear)
            .SetEase(Tween.EaseType.Out);
        play.MoveToCenterTween = tween;
        tween.Finished += () =>
        {
            if (play.MoveToCenterMotionSerial != motionSerial)
                return;

            if (card != null && GodotObject.IsInstanceValid(card))
            {
                card.GlobalPosition = targetPosition;
                card.Scale = targetScale;
                card.Rotation = targetRotation;
            }

            play.MoveToCenterTween = null;
            play.MoveToCenterCompletion = null;
            completion.TrySetResult(true);
        };
        return completion.Task;
    }

    private static void ApplyQueuedPlayCardMoveProgress(
        SkillCard card,
        Vector2 startPosition,
        Vector2 targetPosition,
        Vector2 startScale,
        Vector2 targetScale,
        float startRotation,
        float targetRotation,
        bool useArc,
        float progress
    )
    {
        if (card == null || !GodotObject.IsInstanceValid(card))
            return;

        float easedProgress = EaseQueuedPlayCardMoveProgress(progress);
        card.GlobalPosition = useArc
            ? GetQueuedPlayCardArcPosition(startPosition, targetPosition, easedProgress)
            : startPosition.Lerp(targetPosition, easedProgress);
        card.Scale = startScale.Lerp(targetScale, easedProgress);
        card.Rotation = Mathf.LerpAngle(
            startRotation,
            targetRotation,
            EaseQueuedPlayCardRotationProgress(progress)
        );
    }

    private static bool ShouldUseQueuedPlayCardArc(
        int layerIndex,
        Vector2 startPosition,
        Vector2 targetPosition
    )
    {
        return layerIndex == 0 && startPosition.DistanceSquaredTo(targetPosition) > 80f * 80f;
    }

    private static Vector2 GetQueuedPlayCardArcPosition(
        Vector2 startPosition,
        Vector2 targetPosition,
        float progress
    )
    {
        GetQueuedPlayCardArcControls(
            startPosition,
            targetPosition,
            out Vector2 controlA,
            out Vector2 controlB
        );
        return CubicBezier(startPosition, controlA, controlB, targetPosition, progress);
    }

    private static void GetQueuedPlayCardArcControls(
        Vector2 startPosition,
        Vector2 targetPosition,
        out Vector2 controlA,
        out Vector2 controlB
    )
    {
        Vector2 delta = targetPosition - startPosition;
        float distance = delta.Length();
        float lift = Mathf.Clamp(distance * 0.18f, CardPlayArcLiftMin, CardPlayArcLiftMax);
        float sidePull = Mathf.Clamp(delta.X * 0.08f, -CardPlayArcSidePull, CardPlayArcSidePull);
        controlA = startPosition + new Vector2(delta.X * 0.34f + sidePull, delta.Y * 0.20f - lift);
        controlB = startPosition + new Vector2(delta.X * 0.74f + sidePull * 0.35f, delta.Y * 0.66f - lift * 0.38f);
    }

    private static float EaseQueuedPlayCardMoveProgress(float progress)
    {
        progress = Mathf.Clamp(progress, 0f, 1f);
        float inv = 1f - progress;
        return 1f - inv * inv * inv;
    }

    private static float EaseQueuedPlayCardRotationProgress(float progress)
    {
        progress = Mathf.Clamp(progress, 0f, 1f);
        return 1f - Mathf.Pow(1f - progress, 4f);
    }

    private static void CancelQueuedPlayMoveTween(QueuedCardPlay play)
    {
        if (play == null)
            return;

        play.MoveToCenterCompletion?.TrySetResult(false);
        play.MoveToCenterCompletion = null;
        if (play.MoveToCenterTween != null && GodotObject.IsInstanceValid(play.MoveToCenterTween))
            play.MoveToCenterTween.Kill();
        play.MoveToCenterTween = null;
    }

    private static float GetQueuedPlayCardMoveDuration(Vector2 startPosition, Vector2 targetPosition)
    {
        float distance = startPosition.DistanceTo(targetPosition);
        if (distance <= 1f)
            return QueuedCardLayerMinMoveDuration;

        return Mathf.Clamp(
            distance / QueuedCardLayerPixelsPerSecond,
            QueuedCardLayerMinMoveDuration,
            CardPlayMoveDuration
        );
    }

    private static Vector2 GetQueuedPlayCardLayerScale(int layerIndex)
    {
        int visibleLayerIndex = Math.Min(
            Math.Max(layerIndex, 0),
            QueuedPlayedCardVisibleLayers - 1
        );
        float scaleMultiplier = Math.Max(
            0.62f,
            1f - visibleLayerIndex * QueuedPlayedCardLayerScaleStep
        );
        return PlayedCardScale * scaleMultiplier;
    }

    private Vector2 GetQueuedPlayCardLayerPosition(Vector2 scale, int layerIndex)
    {
        int visibleLayerIndex = Math.Min(
            Math.Max(layerIndex, 0),
            QueuedPlayedCardVisibleLayers - 1
        );
        return GetScreenCenterCardPosition(scale)
            + new Vector2(0f, QueuedPlayedCardVerticalOffset)
            + QueuedPlayedCardLayerOffset * visibleLayerIndex;
    }

    private static int GetQueuedPlayCardLayerZIndex(int layerIndex)
    {
        int visibleLayerIndex = Math.Min(
            Math.Max(layerIndex, 0),
            QueuedPlayedCardVisibleLayers - 1
        );
        return PlayedCardZIndex + QueuedPlayedCardVisibleLayers - visibleLayerIndex;
    }

    private static Color GetQueuedPlayCardLayerModulate(int layerIndex)
    {
        int visibleLayerIndex = Math.Min(
            Math.Max(layerIndex, 0),
            QueuedPlayedCardVisibleLayers - 1
        );
        float alpha = Mathf.Clamp(1f - visibleLayerIndex * 0.1f, 0.68f, 1f);
        return new Color(1f, 1f, 1f, alpha);
    }

    private Vector2 GetScreenCenterCardPosition(Vector2 scale)
    {
        Vector2 viewportSize = GetViewport().GetVisibleRect().Size;
        Vector2 scaledSize = GetBattleCardScaledSize(scale);
        return viewportSize / 2f - scaledSize / 2f;
    }

    private Vector2 GetTemporaryPlayCardPosition(Vector2 scale)
    {
        return GetQueuedPlayCardLayerPosition(scale, 0);
    }

    private static Vector2 GetBattleCardScaledSize(Vector2 scale)
    {
        return new Vector2(BattleCardBaseSize.X * scale.X, BattleCardBaseSize.Y * scale.Y);
    }

    private static Vector2 GetBattleCardCenterOffset(Vector2 scale)
    {
        return GetBattleCardScaledSize(scale) * 0.5f;
    }

    private static Vector2 GetSkillCardCenterOffset(SkillCard card)
    {
        if (card == null || !GodotObject.IsInstanceValid(card))
            return Vector2.Zero;

        return GetBattleCardCenterOffset(card.Scale);
    }

    private static void QueueFreeTemporaryCard(SkillCard card)
    {
        if (card != null && GodotObject.IsInstanceValid(card))
            card.QueueFree();
    }

    private void QueueFreeQueuedPlayCard(QueuedCardPlay play)
    {
        if (play?.Card == null)
            return;

        // The queue can still hold the play for pile resolution after the visual retires.
        SkillCard card = play.Card;
        play.Card = null;
        CancelQueuedPlayMoveTween(play);
        if (play.IsHandCard)
            ReturnBattleCardToPool(card);
        else if (play.IsTemporaryCard)
            QueueFreeTemporaryCard(card);
    }


}
