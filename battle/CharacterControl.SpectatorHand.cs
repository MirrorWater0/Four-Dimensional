using Godot;

public partial class CharacterControl {
    private int _spectatorHeldSlot = -1;
    private Character _aimAt, _spectatorHeldOwner;
    private Vector2 _pickupStart, _pickupScale;
    private bool _targetLocked;
    internal const float SpectatorAimDuration = ManualTargetCenteredCardMoveDuration + 0.23f;
    internal const float SpectatorPickupDuration = 0.26f;

    private bool BeginReplayLift(int slot, Character target) {
        if (slot < 0 || !IsInstanceValid(_cards[slot])) return false;
        var card = _cards[slot];
        DetachDrawEntryForInteraction(slot, card);
        _spectatorHeldSlot = slot;
        _aimAt = target;
        _spectatorHeldOwner = GetHandSkill(slot)?.OwnerCharater;
        _liftedCardIndex = slot; _liftedCardSkill = GetHandSkill(slot); _liftedCard = card;
        _targetLocked = false;
        card.Show();
        AudioManager.PlayCardPickup(card);
        BeginHandPickupVisual(slot, card);
        _pickupStart = card.Position;
        _pickupScale = card.Scale;
        LayoutActionCards();
        card.ZIndex = LiftedCardZIndex;
        if (IsInstanceValid(target)) {
            EnsureManualTargetArrowUi();
            _manualTargetArrowRoot.Hide();
            card.SetPlayableHighlight(true, instant: true);
        }
        return true;
    }

    internal void AdvanceSpectatorLift(float seconds, float delta) {
        if (_spectatorHeldSlot < 0 || !IsInstanceValid(_liftedCard)) return;
        var card = _liftedCard;
        RotateLiftedCardTowardNeutral(card, delta);
        if (!IsInstanceValid(_aimAt)) {
            // Simulate the second click above the hand, not a mouse event or a gameplay command.
            Vector2 release = GetViewport().GetVisibleRect().Size * new Vector2(0.5f, 0.63f);
            float progress = Mathf.SmoothStep(0, 1, Mathf.Min(seconds / (SpectatorPickupDuration * 0.8f), 1));
            MoveLiftedCardTowardTarget(card, _pickupStart.Lerp(release - GetSkillCardCenterOffset(card), progress), delta);
            return;
        }
        // Same lower-centre pose, scale, duration and easing as ApplyManualTargetArrowCardVisual.
        Vector2 scale = BattleCardScale * ManualTargetCenteredCardScaleMultiplier;
        card.ApplyBattleMotionProgress(_pickupStart, GetManualTargetLiftedCardPosition(scale), _pickupScale, scale,
            seconds / ManualTargetCenteredCardMoveDuration);
        if (seconds < ManualTargetCenteredCardMoveDuration * 0.75f) return;
        var start = GetManualTargetArrowStartPosition(null, card);
        float aim = Mathf.SmoothStep(0, 1, Mathf.Clamp((seconds - ManualTargetCenteredCardMoveDuration * 0.75f) / 0.21f, 0, 1));
        DrawAimTo(null, card, start.Lerp(GetManualTargetCandidateScreenCenter(_aimAt), aim));
        if (!_manualTargetArrowRoot.Visible) {
            _manualTargetArrowMask.Hide(); _manualTargetArrowHintLabel.Hide();
            _manualTargetArrowRoot.GetNode<Button>("CancelButton").Hide();
            _manualTargetArrowLayer.Show(); _manualTargetArrowRoot.Show();
            _aimAt.ShowTargetPreview(ManualTargetCandidateColor, animate: false);
        }
        if (aim >= 1 && !_targetLocked) {
            _targetLocked = true;
            _manualTargetArrowLayer.SetHeadHighlighted(true);
            _aimAt.ShowTargetPreview(ManualTargetHoveredColor, animate: false);
        }
    }

    internal void EndReplayPreview(bool submitting = false) {
        if (_spectatorHeldSlot < 0) {
            if (_targetRequest != null) _manualTargetArrowRoot?.Hide();
            return;
        }
        if (IsInstanceValid(_aimAt)) {
            if (submitting) _aimAt.PlayTargetLockPulse(ManualTargetHoveredColor, 1.1f);
            _aimAt.HideTargetPreview();
        }
        _liftedCard?.SetPlayableHighlight(false, instant: true);
        _manualTargetArrowRoot?.Hide(); _manualTargetArrowLayer?.SetHeadHighlighted(false);
        _aimAt = null; _spectatorHeldOwner = null; _spectatorHeldSlot = -1;
        if (!submitting) ClearLiftedCard(instant: true); // Otherwise the normal queue detaches this very card.
    }

}
