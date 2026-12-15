using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;

public enum HandCardEntryOrigin
{
    Default,
    DrawPile,
    PlayedCard,
    DiscardPile,
}

public partial class CharacterControl : Control
{
    private DebugConsole _debugConsole;

    public Battle BattleNode => field ??= FindBattleNode();
    public bool IsManualTargetArrowSelectionActive => _manualTargetArrowSelectionActive;
    internal Character SelectedCardIndicatorOwner => _manualTargetArrowSelectionActive
        ? _manualTargetArrowSkill?.OwnerCharater
        : _liftedCardIndex >= 0 ? _liftedCardSkill?.OwnerCharater : _spectatorHeldOwner;

    internal bool ShouldSuppressInstalledCardInteraction(Vector2 pointerPosition) =>
        _liftedCardIndex >= 0 || _manualTargetArrowSelectionActive || _isDiscardSelectionActive
        || _isPileCardSelectionActive || IsHandInputBlockedByOverlay()
        || (_uiBuilt && Visible && ResolveHandCardHoverIndex(pointerPosition) >= 0);
    public bool IsInspectingBattlePresentation =>
        BattleNode?.ActionCardsUi?.IsInspectingCards == true || _hoveredCardIndex >= 0 || _liftedCardIndex >= 0
        || _manualTargetArrowSelectionActive || _isDiscardSelectionActive
        || _isPileCardSelectionActive || IsPileOverlayVisible() || IsBlockingMenuOpen();
    public Frame CharaterFrame1 => field ??= GetNodeOrNull<Frame>("frame1");
    public Frame CharaterFrame2 => field ??= GetNodeOrNull<Frame>("frame2");
    public Frame CharaterFrame3 => field ??= GetNodeOrNull<Frame>("frame3");
    public Frame CharaterFrame4 => field ??= GetNodeOrNull<Frame>("frame4");
    public Frame[] CharactersControl =>
        new[] { CharaterFrame1, CharaterFrame2, CharaterFrame3, CharaterFrame4 };
    public Button EndTurnButton => _endTurnButton;
    internal bool CanShowTurnEndAttackPreview => _activePlayer != null && !_isResolvingCard
        && !_isResolvingEndTurn && !_endTurnQueued;
    public Control ActionCardContainer => _cardRow;

    private Battle FindBattleNode()
    {
        Node node = GetParent();
        while (node != null)
        {
            if (node is Battle battle)
                return battle;

            node = node.GetParent();
        }

        return null;
    }
    public override void _Ready()
    {
        TreeExiting += RestoreMouseAfterManualTargetArrowSelection;
        SkillCard.PrewarmExhaustEffect();
        BuildActionAreaUi();
        StartHandHoverValidationTimer();
        SetProcess(false);
        SetProcessInput(true);
        SetProcessUnhandledInput(true);
        Visible = false;
    }

    public override void _Process(double delta)
    {
        float frameDelta = (float)delta;
        UpdateHandLayoutFollowers(frameDelta);
        if (_spectatorHeldSlot < 0) UpdateLiftedCardPosition(frameDelta);
        UpdatePileOverlaySmoothScroll(frameDelta);
        if (_isDiscardSelectionActive)
            ValidateHandHoverUnderMouse(force: true);
        UpdateProcessState();
    }

    public override void _Input(InputEvent @event)
    {
        if (BattleNode?.IsHistoryPlayback == true) return;
        if (IsBattleInputSuspended())
        {
            if (@event is InputEventMouseButton blockedMouseButton)
                TrackCardLeftMouseButtonState(blockedMouseButton);
            return;
        }

        if (IsDebugConsoleOpen())
        {
            if (@event is InputEventMouseButton blockedMouseButton)
                TrackCardLeftMouseButtonState(blockedMouseButton);
            return;
        }

        if (@event is InputEventMouseButton trackedMouseButton)
        {
            TrackCardLeftMouseButtonState(trackedMouseButton);
            if (
                _manualTargetArrowSelectionActive
                && trackedMouseButton.Pressed
                && trackedMouseButton.ButtonIndex == MouseButton.Left
            )
            {
                OnManualTargetArrowMaskGuiInput(trackedMouseButton);
                return;
            }

            if (TryHandleResponsiveHandCardPress(trackedMouseButton))
            {
                GetViewport().SetInputAsHandled();
                return;
            }

            if (
                !trackedMouseButton.Pressed
                && trackedMouseButton.ButtonIndex == MouseButton.Left
                && _suppressHandHoverUntilMouseMove
                && !_handHoverSuppressionRequiresMouseMove
            )
            {
                _suppressHandHoverUntilMouseMove = false;
                _handHoverSuppressionRequiresMouseMove = false;
            }
        }
        else if (@event is InputEventMouseMotion)
        {
            _handHoverValidationPointerInitialized = true;
            _lastHandHoverValidationPointerPosition = GetHandCardPointerPosition();
            if (_suppressHandHoverUntilMouseMove)
            {
                Vector2 mousePosition = GetHandCardPointerPosition();
                if (
                    !Input.IsMouseButtonPressed(MouseButton.Left)
                    && mousePosition.DistanceSquaredTo(_handHoverSuppressionMousePosition)
                        >= HandHoverResumeMouseMoveDistance * HandHoverResumeMouseMoveDistance
                )
                {
                    _suppressHandHoverUntilMouseMove = false;
                    _handHoverSuppressionRequiresMouseMove = false;
                    ScheduleCardHoverRefresh();
                }
            }
            else
            {
                ScheduleCardHoverRefresh();
            }
        }

        if (
            @event is InputEventKey key
            && key.Pressed
            && !key.Echo
            && !key.AltPressed
            && !key.CtrlPressed
            && !key.MetaPressed
            && (key.Keycode == Key.E || key.PhysicalKeycode == Key.E)
            && CanUseEndTurnShortcut()
        )
        {
            OnEndTurnPressed();
            GetViewport().SetInputAsHandled();
            return;
        }

        if (
            IsPileOverlayVisible()
            && @event is InputEventKey closeKey
            && closeKey.Pressed
            && !closeKey.Echo
            && closeKey.Keycode == Key.Escape
        )
        {
            HidePileOverlay();
            GetViewport().SetInputAsHandled();
            return;
        }

        if (
            _manualTargetArrowSelectionActive
            && @event is InputEventKey arrowCloseKey
            && arrowCloseKey.Pressed
            && !arrowCloseKey.Echo
            && arrowCloseKey.Keycode == Key.Escape
        )
        {
            HideManualTargetPicker();
            GetViewport().SetInputAsHandled();
            return;
        }

        if (
            _manualTargetArrowSelectionActive
            && @event is InputEventKey arrowNavigationKey
            && arrowNavigationKey.Pressed
            && !arrowNavigationKey.Echo
        )
        {
            if (TryHandleManualTargetArrowKeyInput(arrowNavigationKey))
            {
                GetViewport().SetInputAsHandled();
                return;
            }
        }

        if (
            @event is InputEventMouseButton mouseButton
            && mouseButton.Pressed
            && mouseButton.ButtonIndex == MouseButton.Right
        )
        {
            if (_manualTargetArrowSelectionActive)
            {
                HideManualTargetPicker();
            }
            else if (IsPileOverlayVisible())
            {
                if (_isPileCardSelectionActive)
                {
                    SetPileOverlayContentTemporarilyHidden(
                        !_pileOverlayContentTemporarilyHidden
                    );
                }
                else
                {
                    HidePileOverlay();
                }
            }
            else if (_liftedCardIndex != -1)
            {
                ClearLiftedCard(instant: false);
                HideManualTargetPicker();
            }
            else if (IsCardQueueBusy() || IsManualTargetSelectionPending()) { }
            else
            {
                return;
            }

            GetViewport().SetInputAsHandled();
        }
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (BattleNode?.IsHistoryPlayback == true) return;
        if (IsBattleInputSuspended())
            return;

        if (IsDebugConsoleOpen())
            return;

        if (
            @event is InputEventKey handCardKey
            && handCardKey.Pressed
            && !handCardKey.Echo
            && TryHandleHandCardIndexShortcut(handCardKey)
        )
        {
            GetViewport().SetInputAsHandled();
            return;
        }

        if (
            @event is InputEventMouseButton leftMouseButton
            && leftMouseButton.Pressed
            && leftMouseButton.ButtonIndex == MouseButton.Left
            && _liftedCardIndex != -1
            && !_manualTargetArrowSelectionActive
        )
        {
            if (!IsMouseOutsideHandArea())
            {
                GetViewport().SetInputAsHandled();
                return;
            }

            if (IsCardButtonPressSuppressed())
            {
                GetViewport().SetInputAsHandled();
                return;
            }

            int liftedIndex = _liftedCardIndex;
            SuppressCardButtonPressForCurrentLeftPress();
            TryStartHandCardPress(liftedIndex, allowSuppressedPress: true);
            GetViewport().SetInputAsHandled();
            return;
        }

        if (
            @event is InputEventMouseButton leftMouseRelease
            && !leftMouseRelease.Pressed
            && leftMouseRelease.ButtonIndex == MouseButton.Left
        )
        {
            if (_suppressHandHoverUntilMouseMove && !_handHoverSuppressionRequiresMouseMove)
            {
                _suppressHandHoverUntilMouseMove = false;
                _handHoverSuppressionRequiresMouseMove = false;
                ScheduleCardHoverRefresh();
            }
        }
    }

    private bool TryHandleHandCardIndexShortcut(InputEventKey key)
    {
        if (!CanUseHandCardIndexShortcut(key))
            return false;

        int shortcutNumber = GetHandCardShortcutNumber(key);
        if (shortcutNumber <= 0)
            return false;

        int visibleCount = FillVisibleHandSlotIndexes(
            _visibleHandSlotIndexesBuffer,
            excludeLiftedCard: false
        );
        int orderIndex = shortcutNumber - 1;
        if (orderIndex < 0 || orderIndex >= visibleCount)
            return false;

        int slotIndex = _visibleHandSlotIndexesBuffer[orderIndex];
        _ = HandleHandCardIndexShortcutAsync(slotIndex);
        return true;
    }

    private bool CanUseHandCardIndexShortcut(InputEventKey key)
    {
        UserSettings.EnsureLoaded();
        return UserSettings.ShowHandCardIndices
            && key != null
            && !key.AltPressed
            && !key.CtrlPressed
            && !key.MetaPressed
            && !key.ShiftPressed
            && Visible
            && _uiBuilt
            && !IsHandInputBlockedByOverlay();
    }

    private bool IsHandInputBlockedByOverlay()
    {
        bool pileOverlayBlocksInput =
            _pileOverlayRoot != null
            && GodotObject.IsInstanceValid(_pileOverlayRoot)
            && _pileOverlayRoot.Visible
            && !_pileOverlayContentTemporarilyHidden;
        return pileOverlayBlocksInput
            || BattleNode?.ActionCardsUi?.IsChoosingReplacement == true
            || IsBattleInputSuspended()
            || IsManualTargetSelectionPending()
            || IsBlockingMenuOpen()
            || IsDebugConsoleOpen();
    }

    private bool IsBattleInputSuspended()
    {
        return BattleNode?.MapNode?.IsMapPeekModeActive == true;
    }

    private bool IsDebugConsoleOpen()
    {
        if (_debugConsole != null && GodotObject.IsInstanceValid(_debugConsole))
            return _debugConsole.IsOpen;

        Battle battle = BattleNode;
        if (battle == null || !GodotObject.IsInstanceValid(battle))
            return false;

        _debugConsole = battle.GetNodeOrNull<DebugConsole>("DebugConsole");
        _debugConsole ??= battle.MapNode?.GetNodeOrNull<DebugConsole>("DebugConsole");
        return _debugConsole?.IsOpen == true;
    }

    private static int GetHandCardShortcutNumber(InputEventKey key)
    {
        int digit = GetHandCardShortcutDigit(key.Keycode);
        if (digit < 0)
            digit = GetHandCardShortcutDigit(key.PhysicalKeycode);

        if (digit < 0)
            return -1;

        return digit == 0 ? 10 : digit;
    }

    private static int GetHandCardShortcutDigit(Key keycode)
    {
        long value = (long)keycode;
        if (value >= '0' && value <= '9')
            return (int)(value - '0');

        return keycode switch
        {
            Key.Kp0 => 0,
            Key.Kp1 => 1,
            Key.Kp2 => 2,
            Key.Kp3 => 3,
            Key.Kp4 => 4,
            Key.Kp5 => 5,
            Key.Kp6 => 6,
            Key.Kp7 => 7,
            Key.Kp8 => 8,
            Key.Kp9 => 9,
            _ => -1,
        };
    }

    private bool IsBlockingMenuOpen()
    {
        if (_blockingMenu != null && GodotObject.IsInstanceValid(_blockingMenu))
            return _blockingMenu.Visible;

        if (_blockingMenuLookupCompleted)
            return false;

        _blockingMenuLookupCompleted = true;
        _blockingMenu = GetNodeOrNull<Menu>(BlockingMenuNodePath);
        return _blockingMenu != null
            && GodotObject.IsInstanceValid(_blockingMenu)
            && _blockingMenu.Visible;
    }

    public void Connect()
    {
        BuildActionAreaUi();
        PrewarmPileOverlayCardPool();
        for (int i = 0; i < BattleNode.PlayersList.Count; i++)
        {
            RefreshSkillOwners(BattleNode.PlayersList[i]);
        }
    }

    public void ShowPlayerTurn(PlayerCharacter player)
    {
        if (player == null)
            return;

        BuildActionAreaUi();
        // Enemy effects can add cards before a surviving teammate takes over the shared hand.
        bool preserveHandDisplay = HasAnySkill(
            _activePlayer == player ? GetActiveHandSkills() : BattleNode?.GetPlayerTeamBattleHand()
        );
        _activePlayer = player;
        _isResolvingCard = false;
        _isProcessingCardQueue = false;
        _handLayoutSyncPending = false;
        _endTurnQueued = false;
        _isResolvingEndTurn = false;
        _freezeHandLayout = false;
        CancelDiscardSelection();
        CancelPileCardSelection();
        HidePileOverlay();
        HideManualTargetPicker();
        ClearCardQueue(resetCards: true);
        ClearLiftedCard(instant: true);
        if (!preserveHandDisplay)
            ResetCardDisplayTracking();
        RefreshSkillOwners(player);
        Visible = true;
        RefreshTurnUi();
    }

    public void DisablePlayerActions(PlayerCharacter player = null)
    {
        BuildActionAreaUi();
        if (player != null && _activePlayer != player)
            return;

        bool keepPanelVisible = player != null && _activePlayer == player;

        _isResolvingCard = keepPanelVisible;
        _isProcessingCardQueue = false;
        _handLayoutSyncPending = false;
        _endTurnQueued = false;
        _isResolvingEndTurn = keepPanelVisible;
        _freezeHandLayout = false;
        CancelDiscardSelection();
        CancelPileCardSelection();
        HidePileOverlay();
        ClearCardQueue(resetCards: true);
        ClearLiftedCard(instant: true);
        _activePlayer = keepPanelVisible ? player : null;
        Visible = keepPanelVisible;
        if (!keepPanelVisible)
            ResetCardDisplayTracking();
        RefreshTurnUi();
    }

    public void DisableAll()
    {
        DisablePlayerActions();
        BattleNode?.MapNode?.PlayerResourceState?.SetItemsEnabled(false);
    }

    public void RefreshDisplayedSkillDescriptions()
    {
        if (!_uiBuilt)
            return;

        if (_activePlayer != null)
            RefreshTurnUi();
    }

    public void InvalidateHandCardHoverPreviewCaches()
    {
        if (!_uiBuilt)
            return;

        for (int i = 0; i < _cards.Length; i++)
        {
            SkillCard card = _cards[i];
            if (card == null || !GodotObject.IsInstanceValid(card))
                continue;

            card.InvalidateHoverPreviewCache();
        }
    }

    public void RefreshActiveHandSkillPreviews()
    {
        if (!_uiBuilt)
            return;

        for (int i = 0; i < _cards.Length; i++)
        {
            if (!_cardHoverPreviewActive[i])
                continue;

            SkillCard card = _cards[i];
            if (card == null || !GodotObject.IsInstanceValid(card))
                continue;

            card.RefreshSkillPreviewIfStale();
            UpdateCardPreviewTriggeredBuffHighlights(i, GetHandSkill(i));
        }
    }

    public Dictionary<string, object> GetDebugHandPreviewState()
    {
        var cards = new List<Dictionary<string, object>>();
        for (int i = 0; i < _cards.Length; i++)
        {
            SkillCard card = _cards[i];
            var cardState = new Dictionary<string, object>
            {
                ["index"] = i,
                ["valid"] = card != null && GodotObject.IsInstanceValid(card),
                ["hoverPreviewActive"] =
                    i >= 0 && i < _cardHoverPreviewActive.Length && _cardHoverPreviewActive[i],
                ["committed"] = IsCardCommitted(i),
                ["drawEntryInputBlocked"] = IsCardDrawEntryInputBlocked(i),
            };

            if (card != null && GodotObject.IsInstanceValid(card))
            {
                cardState["visible"] = card.Visible;
                cardState["buttonDisabled"] = card.Button.Disabled;
                cardState["hoverHintVisible"] = card.HoverHint.Visible;
                cardState["skillPreview"] = card.GetDebugSkillPreviewState();
            }

            cards.Add(cardState);
        }

        return new Dictionary<string, object>
        {
            ["hoveredCardIndex"] = _hoveredCardIndex,
            ["liftedCardIndex"] = _liftedCardIndex,
            ["pendingPreviewIndex"] = _pendingCardHoverPreviewIndex,
            ["previewHighlightedBuffCount"] = _cardPreviewHighlightedBuffs.Count,
            ["manualTargetArrowSelectionActive"] = _manualTargetArrowSelectionActive,
            ["manualTargetArrowCardIndex"] = _manualTargetArrowCardIndex,
            ["suppressHandHoverUntilMouseMove"] = _suppressHandHoverUntilMouseMove,
            ["cards"] = cards,
        };
    }

    public void RefreshTextSizeFromSettings()
    {
        if (!_uiBuilt)
            return;

        foreach (SkillCard card in _cards)
            card?.RefreshTextSizeFromSettings();

        Node pileOverlayCardRoot =
            _pileOverlaySections != null ? _pileOverlaySections : _pileOverlayGrid;
        if (pileOverlayCardRoot != null && GodotObject.IsInstanceValid(pileOverlayCardRoot))
        {
            foreach (SkillCard card in EnumerateSkillCards(pileOverlayCardRoot))
                card.RefreshTextSizeFromSettings();
        }

        RefreshTurnUi();
    }

    public void QueueHandReorderAnimation(Skill[] oldHand, Skill[] newHand)
    {
        if (oldHand == null || newHand == null || _cardSlots == null)
            return;

        int max = Math.Min(Math.Min(oldHand.Length, newHand.Length), _cardSlots.Length);
        for (int newIndex = 0; newIndex < max; newIndex++)
        {
            Skill skill = newHand[newIndex];
            if (skill == null)
                continue;

            int oldIndex = Array.FindIndex(oldHand, oldSkill => ReferenceEquals(oldSkill, skill));
            if (oldIndex < 0 || oldIndex == newIndex || oldIndex >= _cardSlots.Length)
                continue;

            Control oldSlot = _cardSlots[oldIndex];
            if (oldSlot == null || !GodotObject.IsInstanceValid(oldSlot))
                continue;

            // An entering card already follows its own slot. Only its landing point changes.
            if (IsCardDrawEntryBusy(oldIndex))
                continue;

            _pendingHandReorderStarts[skill] = (
                NormalizeHandReorderStartPosition(oldSlot.Position),
                oldSlot.Rotation,
                0f
            );
        }
    }

    public void QueueBatchDrawMakeRoomAnimation(Skill[] oldHand, Skill[] newHand)
    {
        if (oldHand == null || newHand == null)
            return;

        SyncHandSlotIdentities(newHand);
        int length = Math.Min(oldHand.Length, newHand.Length);
        for (int i = 0; i < length; i++)
        {
            if (newHand[i] != null && !ContainsSkillReference(oldHand, newHand[i]))
                MarkHandDrawEntryFromDrawPile(i);
        }
    }

    private static bool ContainsSkillReference(Skill[] hand, Skill skill)
    {
        if (hand == null || skill == null)
            return false;

        for (int i = 0; i < hand.Length; i++)
        {
            if (ReferenceEquals(hand[i], skill))
                return true;
        }

        return false;
    }

    private Skill[] GetActiveHandSkills()
    {
        if (_activePlayer == null || !GodotObject.IsInstanceValid(_activePlayer))
            return null;

        Skill[] teamHand = BattleNode?.GetPlayerTeamBattleHand();
        if (
            BattleNode?.IsResolvingPlayerTeamActionPhase == true
            || HasAnySkill(teamHand)
        )
            return teamHand;

        return _activePlayer.Skills;
    }

    private static bool HasAnySkill(Skill[] hand)
    {
        if (hand == null)
            return false;

        for (int i = 0; i < hand.Length; i++)
        {
            if (hand[i] != null)
                return true;
        }

        return false;
    }

}
