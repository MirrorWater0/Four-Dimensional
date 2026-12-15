using Godot;

public partial class PartyActionButton : Button {
    private ShaderMaterial _ink;
    private Tween _opening, _pressLightTween, _release;
    private float _reveal, _pressure, _engaged;
    private bool _panelOpen;
    private Tween _panelMorph;
    private bool _hovered, _held;
    private bool _focusCue;

    public override void _Ready() {
        // Each party row owns its material via resource_local_to_scene.
        _ink = (ShaderMaterial)GetNode<ColorRect>("Glyph").Material;
        MouseEntered += () => { _hovered = true; RefreshReveal(); };
        MouseExited += () => { _hovered = false; RefreshReveal(); };
        FocusEntered += () => { _focusCue = HasFocus(true); RefreshReveal(); };
        FocusExited += () => { _focusCue = false; RefreshReveal(); };
        ButtonDown += () => {
            _held = true;
            SetPressLight(1f, .055f);
        };
        ButtonUp += () => {
            _held = false;
            SetPressLight(0f, .13f);
            RefreshReveal();
        };
        VisibilityChanged += () => { if (!IsVisibleInTree()) ResetInk(); };
    }

    public void SetPanelOpen(bool open) {
        if (_panelOpen == open) return;
        _panelOpen = open;
        _panelMorph?.Kill();
        if (!IsVisibleInTree()) { SetEngaged(open ? 1f : 0f); return; }
        _panelMorph = CreateTween().SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
        _panelMorph.TweenMethod(Callable.From<float>(SetEngaged), _engaged, open ? 1f : 0f, open ? .19f : .14f);
    }

    private void SetEngaged(float value) { _engaged = value; _ink.SetShaderParameter("engaged", value); }

    private void RefreshReveal() {
        if (_held || !IsVisibleInTree()) return;
        bool active = _hovered || _focusCue;
        _opening?.Kill();
        _opening = CreateTween().SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
        _opening.TweenMethod(Callable.From<float>(SetReveal), _reveal, active ? 1f : 0f, active ? .145f : .12f);
    }

    private void SetPressLight(float target, float seconds) {
        _pressLightTween?.Kill();
        _pressLightTween = CreateTween().SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
        _pressLightTween.TweenMethod(Callable.From<float>(SetPressure), _pressure, target, seconds);
    }

    public void PlayActivation() {
        _release?.Kill();
        SetStrike(0f);
        _release = CreateTween();
        _release.TweenMethod(Callable.From<float>(SetStrike), 0f, 1f, .22f);
        _release.TweenCallback(Callable.From(() => SetStrike(0f)));
    }

    private void SetReveal(float value) { _reveal = value; _ink.SetShaderParameter("reveal", value); }
    private void SetPressure(float value) { _pressure = value; _ink.SetShaderParameter("pressure", value); }
    private void SetStrike(float value) => _ink.SetShaderParameter("strike", value);

    private void ResetInk() {
        _opening?.Kill(); _pressLightTween?.Kill(); _release?.Kill();
        _hovered = _focusCue = _held = false;
        _panelMorph?.Kill();
        SetEngaged(_panelOpen ? 1f : 0f);
        SetReveal(0f); SetPressure(0f); SetStrike(0f);
    }
}
