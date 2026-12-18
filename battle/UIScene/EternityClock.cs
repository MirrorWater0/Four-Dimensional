using System;
using Godot;

public partial class EternityClock : Node {
    private static readonly Color Gold = new("ffda85");
    private static readonly Color Ice = new("80e4ff");
    private Eternity _owner;
    private Node2D _halo;
    private Tween _sink;
    private float _fall;
    private int _ticks, _projected, _limit;
    private (int, int, int) _state;

    internal void Bind(Eternity owner) {
        _owner = owner;
        _owner.Midnight += OnMidnight;
        // Centre of the brass astrolabe in the 2500 px portrait, relative to its pivot.
        _halo = new Node2D { Position = new(-114, -795) };
        owner.Sprite.AddChild(_halo);
        _halo.Draw += DrawShips;
    }

    public override void _ExitTree() {
        if (_owner != null) _owner.Midnight -= OnMidnight;
        if (IsInstanceValid(_halo)) {
            _halo.Draw -= DrawShips;
            _halo.QueueFree();
        }
    }

    internal void UpdateClock(int cost) {
        var owner = _owner;
        int limit = Eternity.ClockLimit;
        var state = (owner.Ticks, cost, limit);
        if (_state == state) return;
        _state = state;
        _ticks = owner.Ticks;
        _limit = limit;
        _projected = (int)Math.Min((long)_ticks + cost, _limit);
        _halo.QueueRedraw();
    }

    private void OnMidnight() {
        _sink?.Kill();
        _sink = CreateTween();
        _sink.TweenMethod(Callable.From<float>(SetFall), 0.001f, 1f, .54);
        _sink.TweenCallback(Callable.From(() => SetFall(0)));
    }

    private void SetFall(float amount) {
        _fall = amount;
        if (IsInstanceValid(_halo)) _halo.QueueRedraw();
    }

    private void DrawShips() {
        // Keep the twelve hour positions legible even if the tuning limit changes.
        if (_limit == 0) return;
        for (int i = 0; i < 12; i++) {
            Vector2 point = Vector2.Up.Rotated((i + 1) * Mathf.Tau / 12) * 333;
            bool lit = _fall > 0 || (i + 1) * (long)_limit <= _ticks * 12L;
            bool pending = (i + 1) * (long)_limit <= _projected * 12L;
            Color ink = lit ? Gold : pending ? Ice : new Color("9491a0");
            ink.A = 1 - _fall;
            point.Y += _fall * _fall * 240;
            _halo.DrawSetTransform(point, _fall * .7f);
            if (lit || pending) _halo.DrawCircle(Vector2.Zero, 43, new Color(ink, .24f * ink.A));
            _halo.DrawCircle(Vector2.Zero, 33, new Color(.035f, .05f, .12f, .92f * ink.A));
            _halo.DrawColoredPolygon([new(-26, 9), new(26, 9), new(14, 22), new(-15, 22)], ink);
            _halo.DrawColoredPolygon([new(-4, -27), new(-4, 4), new(-23, 4)], ink);
            _halo.DrawColoredPolygon([new(2, -19), new(20, 4), new(2, 4)], ink);
        }
    }
}

public partial class CharacterControl {
    private EternityClock _clock;

    internal void UpdateEternityClock(Eternity boss) {
        if (!_uiBuilt) return;
        if (_clock == null) {
            _clock = new EternityClock();
            GetParent().AddChild(_clock);
            _clock.Bind(boss);
        }
        bool show = boss.State == Character.CharacterState.Normal && boss.CurrentIntentionSkill != null
            && !IsPileOverlayVisible() && !IsBlockingMenuOpen() && !IsBattleInputSuspended();
        if (!show) return;

        int cost = 0;
        if (CanShowTurnEndAttackPreview && !_isDiscardSelectionActive && !_isPileCardSelectionActive
            && !BattleNode.IsPreparingPlayerTeamHand && !IsCardQueueBusy()) {
            Skill card = _manualTargetArrowSelectionActive ? _manualTargetArrowSkill
                : _liftedCardIndex >= 0 ? _liftedCardSkill : _hoveredCardIndex >= 0 ? GetHandSkill(_hoveredCardIndex) : null;
            if (card != null && !HasActiveStun(card.OwnerCharater ?? _activePlayer) && card.CanUseCurrentEnergy(_activePlayer))
                cost = card.UsesXEnergyCost ? BattleNode.PlayerEnergy : card.CardEnergyCost;
        }
        _clock.UpdateClock(cost);
    }
}
