using System;
using Godot;
using static CardPileOverlayUi;

// Embedded reports use the same spring as the card pile, but keep their viewport fixed.
public partial class VoyageScroll : ScrollContainer {
    private ScrollBar _bar;
    private VoyageScroll _outer;
    private Control _content;
    private bool _horizontal;
    private double _position, _target, _velocity;
    private bool _writing;
    private Tween _bounce;
    private float _offset;
    private double Limit => Math.Max(_bar.MinValue, _bar.MaxValue - _bar.Page);

    public override void _Ready() {
        _horizontal = VerticalScrollMode == ScrollMode.Disabled;
        _bar = _horizontal ? GetHScrollBar() : GetVScrollBar();
        _content = GetChild<Control>(0);
        for (Node node = GetParent(); node != null; node = node.GetParent()) {
            if (node is not VoyageScroll outer) continue;
            _outer = outer;
            break;
        }
        ClipContents = true;
        SetProcess(false);
        GuiInput += HandleScroll;
        _bar.GuiInput += HandleScroll;
        _bar.ValueChanged += _ => {
            if (!_writing) StopMotion();
        };
        VisibilityChanged += StopMotion;
    }

    public void StopMotion() {
        SetProcess(false);
        _velocity = 0;
        _bounce?.Kill();
        _bounce = null;
        if (_offset != 0f && IsInstanceValid(_content)) SetOffset(0f);
    }

    public void ResetScroll() {
        StopMotion();
        _bar.Value = _bar.MinValue;
    }

    public void GlideTo(double target) {
        if (!IsProcessing()) _position = _bar.Value;
        _target = Math.Clamp(target, _bar.MinValue, Limit);
        SetProcess(true);
    }

    private void HandleScroll(InputEvent input) {
        if (input is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left }) {
            StopMotion();
            return;
        }
        float delta;
        bool horizontal;
        if (input is InputEventMouseButton { Pressed: true } wheel) {
            horizontal = (wheel.ButtonIndex is MouseButton.WheelLeft or MouseButton.WheelRight) ^ wheel.ShiftPressed;
            int sign = wheel.ButtonIndex switch {
                MouseButton.WheelDown or MouseButton.WheelRight => 1,
                MouseButton.WheelUp or MouseButton.WheelLeft => -1,
                _ => 0,
            };
            delta = sign * SmoothWheelStep * Math.Max(0.35f, Math.Abs(wheel.Factor));
        } else if (input is InputEventPanGesture pan) {
            horizontal = Math.Abs(pan.Delta.X) > Math.Abs(pan.Delta.Y);
            delta = (horizontal ? pan.Delta.X : pan.Delta.Y) * PanGestureMultiplier;
        } else if (input is InputEventScreenDrag drag) {
            horizontal = Math.Abs(drag.Relative.X) > Math.Abs(drag.Relative.Y);
            delta = -(horizontal ? drag.Relative.X : drag.Relative.Y) * 1.15f;
        } else return;
        if (Math.Abs(delta) < 0.01f) return;
        // A nested route can consume vertical wheel events before Godot bubbles them.
        if (horizontal != _horizontal) {
            _outer?.HandleScroll(input);
            return;
        }
        if (Limit <= _bar.MinValue) return;
        AcceptEvent();
        double target = (IsProcessing() ? _target : _bar.Value) + delta;
        if ((delta < 0 && _bar.Value <= _bar.MinValue) || (delta > 0 && _bar.Value >= Limit)) {
            Bounce(delta);
            return;
        }
        if (_bounce != null) StopMotion();
        GlideTo(target);
    }

    public override void _Process(double delta) {
        double dt = Math.Min(delta, 0.05);
        _target = Math.Clamp(_target, _bar.MinValue, Limit);
        double distance = _target - _position;
        _velocity = Math.Clamp((_velocity + distance * SmoothScrollSpring * dt) * Math.Exp(-SmoothScrollDamping * dt),
            -SmoothScrollMaxVelocity, SmoothScrollMaxVelocity);
        bool settled = Math.Abs(distance) <= SmoothScrollSnapDistance && Math.Abs(_velocity) <= SmoothScrollStopSpeed;
        _position = settled ? _target : Math.Clamp(_position + _velocity * dt, _bar.MinValue, Limit);
        _writing = true;
        _bar.Value = Math.Round(_position);
        _writing = false;
        if (settled) StopMotion();
    }

    private void Bounce(float delta) {
        float strength = Mathf.Clamp(Math.Abs(delta) / SmoothWheelStep, 0.5f, 2f);
        float peak = Mathf.Clamp(_offset - Math.Sign(delta) * ScrollBounceStep * strength,
            -ScrollBounceMaxOffset, ScrollBounceMaxOffset);
        _bounce?.Kill();
        _bounce = CreateTween().SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
        _bounce.TweenMethod(Callable.From<float>(SetOffset), _offset, peak, ScrollBounceOutDuration);
        _bounce.TweenMethod(Callable.From<float>(SetOffset), peak, 0f, ScrollBounceBackDuration);
        _bounce.Finished += () => _bounce = null;
    }

    private void SetOffset(float value) {
        _offset = value;
        Vector2 position = _content.Position;
        float axis = -(float)_bar.Value + value;
        _content.Position = _horizontal ? position with { X = axis } : position with { Y = axis };
    }
}
