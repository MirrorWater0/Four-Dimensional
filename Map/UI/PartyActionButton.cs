using Godot;
using System;

public partial class PartyActionButton : Button {
    private ShaderMaterial _ink;
    private Tween _opening, _pressLightTween, _release;
    private float _reveal, _pressure, _engaged;
    private bool _panelOpen;
    private Tween _panelMorph;
    private bool _hovered, _held;
    private bool _committing, _focusCue;

    public override void _Ready() {
        // Each party row owns its material via resource_local_to_scene.
        _ink = (ShaderMaterial)GetNode<ColorRect>("Glyph").Material;
        MouseEntered += () => { _hovered = true; RefreshReveal(); };
        MouseExited += () => { _hovered = false; RefreshReveal(); };
        FocusEntered += () => { _focusCue = HasFocus(true); RefreshReveal(); };
        FocusExited += () => { _focusCue = false; RefreshReveal(); };
        ButtonDown += () => {
            if (_committing) return;
            _held = true;
            _opening?.Kill(); // Keep the current outline still under the pointer.
            SetPressLight(1f, .085f);
        };
        ButtonUp += () => {
            _held = false;
            SetPressLight(0f, .16f);
            RefreshReveal();
        };
        VisibilityChanged += () => { if (!IsVisibleInTree()) ResetInk(); };
    }

    public void SetPanelOpen(bool open) {
        if (_panelOpen == open) return;
        _panelOpen = open;
        _panelMorph?.Kill();
        if (!IsVisibleInTree()) { SetEngaged(open ? 1f : 0f); return; }
        _panelMorph = CreateTween().SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.InOut);
        _panelMorph.TweenMethod(Callable.From<float>(SetEngaged), _engaged, open ? 1f : 0f, open ? .27f : .21f);
    }

    private void SetEngaged(float value) { _engaged = value; _ink.SetShaderParameter("engaged", value); }

    private void RefreshReveal() {
        if (_committing || _held || !IsVisibleInTree()) return;
        bool active = _hovered || _focusCue;
        _opening?.Kill();
        _opening = CreateTween().SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.InOut);
        _opening.TweenMethod(Callable.From<float>(SetReveal), _reveal, active ? 1f : 0f, active ? .24f : .18f);
    }

    private void SetPressLight(float target, float seconds) {
        _pressLightTween?.Kill();
        _pressLightTween = CreateTween().SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
        _pressLightTween.TweenMethod(Callable.From<float>(SetPressure), _pressure, target, seconds);
    }

    // Show the bright crest before the modal covers the icon, even on a very short tap.
    public void PlayActivation(Action open) {
        if (_committing || !IsVisibleInTree()) return;
        _committing = true;
        // A click consumes the hover pose even if the pointer stays inside. Only a new
        // MouseEntered / keyboard focus event should unfold the glyph again.
        _hovered = _focusCue = _held = false;
        _opening?.Kill();
        SetPressLight(0f, .14f);
        _release?.Kill();
        _release = CreateTween();
        _release.TweenMethod(Callable.From<float>(SetStrike), 0f, .52f, .09f);
        _release.TweenCallback(Callable.From(() => {
            _committing = false; // An open panel can be toggled even while its icon is fading.
            RefreshReveal();
            if (IsVisibleInTree()) open();
        }));
        _release.TweenMethod(Callable.From<float>(SetStrike), .52f, 1f, .13f);
        _release.TweenCallback(Callable.From(() => { SetStrike(0f); }));
    }

    private void SetReveal(float value) { _reveal = value; _ink.SetShaderParameter("reveal", value); }
    private void SetPressure(float value) { _pressure = value; _ink.SetShaderParameter("pressure", value); }
    private void SetStrike(float value) => _ink.SetShaderParameter("strike", value);

    private void ResetInk() {
        _opening?.Kill(); _pressLightTween?.Kill(); _release?.Kill();
        _hovered = _focusCue = _held = _committing = false;
        _panelMorph?.Kill();
        SetEngaged(_panelOpen ? 1f : 0f);
        SetReveal(0f); SetPressure(0f); SetStrike(0f);
    }
}
