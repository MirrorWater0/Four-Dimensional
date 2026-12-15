using System;
using Godot;

public partial class Battle {
    internal bool InspectingReplayPile { get; set; }
    internal bool ReplayDeckInitialized => _playerTeamBattleCardPiles != null;
}

public partial class CharacterControl {
    private Action _replayPileClosed;
    internal bool OwnsReplayPile => _replayPileClosed != null;

    // Hit-test the real HUD buttons, not three duplicate buttons at hardcoded positions.
    internal Button ReplayPileButtonAt(Vector2 point) {
        var battle = BattleNode;
        if (battle?.IsHistoryPlayback != true || !battle.ReplayDeckInitialized || OwnsReplayPile ||
            _targetRequest != null || _spectatorHeldSlot >= 0 || _isPileCardSelectionActive || _isDiscardSelectionActive || IsManualTargetSelectionPending() ||
            (_pileOverlayRoot?.Visible == true)) return null;
        if (!battle.ReplayStopped && (IsCardQueueBusy() || _isResolvingEndTurn ||
            battle.IsPreparingPlayerTeamHand || battle.IsExecutingBattleEffects)) return null;
        bool Hit(Button b) => b != null && GodotObject.IsInstanceValid(b) && b.IsVisibleInTree() &&
            new Rect2(Vector2.Zero, b.Size).HasPoint(b.GetGlobalTransformWithCanvas().AffineInverse() * point);
        if (Hit(_drawPileButton)) return _drawPileButton;
        if (Hit(_discardPileButton)) return _discardPileButton;
        return Hit(_exhaustedPileButton) ? _exhaustedPileButton : null;
    }

    internal void BrowseReplayPile(Button button, Control inputHost, Action closed) {
        EnsurePileOverlayUi();
        // The simulation viewport deliberately has GUI input disabled. Temporarily mount only
        // its existing manual-view panel in the viewer's input tree, never the selection buttons or hand.
        _replayPileClosed = closed;
        BattleNode.InspectingReplayPile = true;
        _pileOverlayRoot.Reparent(inputHost, false);
        button.EmitSignal(BaseButton.SignalName.Pressed);
        if (!_pileOverlayRoot.Visible) ReturnReplayPile();
    }

    internal void CloseViewedReplayPile() {
        if (OwnsReplayPile && !_isPileCardSelectionActive) HidePileOverlay();
    }

    internal void ReturnReplayPile() {
        if (!OwnsReplayPile) return;
        var callback = _replayPileClosed;
        _replayPileClosed = null;
        BattleNode.InspectingReplayPile = false;
        if (_pileOverlayRoot.IsInsideTree() && _pileOverlayLayer.IsInsideTree())
            _pileOverlayRoot.Reparent(_pileOverlayLayer, false);
        callback();
    }

    // After the final state the simulation is disabled; only tick the native browser's scroll.
    internal void TickStoppedPileScroll(double delta) {
        if (OwnsReplayPile && BattleNode.ReplayStopped) UpdatePileOverlaySmoothScroll((float)delta);
    }
}

public partial class BattleReplayViewer {
    private TextureRect _battleScreen;
    private Control _pileHost;
    private bool ViewingPile => _battle?.InspectingReplayPile == true;

    private void BindPileInspector(TextureRect screen) {
        _battleScreen = screen;
        _pileHost = new Control { Name = "NativePileInputHost", Size = (Vector2)_stage.Size,
            MouseFilter = Control.MouseFilterEnum.Stop, Visible = false };
        _transport.AddChild(_pileHost);
        screen.Resized += AlignPileHost;
        AlignPileHost();
        screen.MouseFilter = Control.MouseFilterEnum.Stop;
        screen.GuiInput += input => InspectPileInput(screen, input);
        _end.GuiInput += input => InspectPileInput(_end, input);
    }

    private void AlignPileHost() {
        var size = (Vector2)_stage.Size;
        float scale = Math.Min(_battleScreen.Size.X / size.X, _battleScreen.Size.Y / size.Y);
        _pileHost.Scale = Vector2.One * scale;
        _pileHost.Position = (_battleScreen.Size - size * scale) / 2;
    }

    private void InspectPileInput(Control source, InputEvent input) {
        if (_closing || _battle == null || ViewingPile || _pileHost.Scale.X <= 0) return;
        if (input is not InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true } &&
            input is not InputEventScreenTouch { Pressed: true } && input is not InputEventMouseMotion) return;
        var local = input is InputEventMouse m ? m.Position : ((InputEventScreenTouch)input).Position;
        var point = _pileHost.GetGlobalTransformWithCanvas().AffineInverse() * (source.GetGlobalTransformWithCanvas() * local);
        var button = _battle.CharacterControl?.ReplayPileButtonAt(point);
        source.MouseDefaultCursorShape = button == null ? Control.CursorShape.Arrow : Control.CursorShape.PointingHand;
        if (button == null || input is InputEventMouseMotion) return;
        source.AcceptEvent();
        _advanceDelay.Stop();
        _bar.Hide(); _end.Hide();
        _pileHost.Show();
        _battle.CharacterControl.BrowseReplayPile(button, _pileHost, () => {
            _pileHost.Hide();
            if (_closing || _battle == null) return;
            _bar.Visible = !_battle.ReplayStopped;
            _end.Visible = _battle.ReplayStopped;
            if (_end.Visible) _restart.GrabFocus(); else _back.GrabFocus();
            UpdateAdvanceDelay();
        });
    }

    public override void _Process(double delta) {
        if (ViewingPile) _battle.CharacterControl.TickStoppedPileScroll(delta);
    }
}
