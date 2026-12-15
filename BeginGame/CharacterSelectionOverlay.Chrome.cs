using Godot;

public partial class CharacterSelectionOverlay {
    private void RevealRoster() {
        for (int i = 0; i < _options.Count; i++)
            RevealItem(_options[i].CardButton, 0.06f + i * 0.055f);
    }

    // Animate opacity on the container-managed row, never its layout position.
    private static void RevealItem(Control item, float delay) {
        item.Modulate = Colors.White with { A = 0.12f };
        var tween = item.CreateTween().SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
        tween.TweenProperty(item, "modulate:a", 1f, 0.28f).SetDelay(delay);
    }

    private Vector2 _drift;

    private static Color AccentFor(CharacterOption option) => ResolveCharacterAssetKey(option.Info) switch {
        "Kasiya" => new Color("eed09e"),
        "Mariya" => new Color("92deca"),
        "Nightingale" => new Color("f3a8bd"),
        _ => new Color("b9b8fa"),
    };

    public override void _Process(double delta) {
        if (!IsVisibleInTree() || _isClosing)
            return;

        // Browsing the roster must not move the slot that a new recruit will occupy.
        if (_previewDelay > 0f && !_isAnimating) {
            _previewDelay -= (float)delta;
            var next = _hoverOption ?? _focusedOption;
            if (_previewDelay <= 0f && next != _previewOption)
                ShowPreview(next);
        }
        if (MobilePlatform.IsMobile || Size.X < 1 || Size.Y < 1)
            return;
        Vector2 cursor = (GetLocalMousePosition() / Size * 2f - Vector2.One).LimitLength();
        if (_drift.DistanceSquaredTo(cursor) < .000001f)
            return;
        _drift = _drift.Lerp(cursor, 1f - Mathf.Exp(-5f * (float)delta));
        ((ShaderMaterial)HeroImage.Material).SetShaderParameter("drift", _drift);
        Backlight.SetShaderParameter("drift", _drift);
    }

    private void AnimateDossier(bool animate, bool wipePortrait) {
        var material = (ShaderMaterial)HeroImage.Material;
        Color accent = AccentFor(_previewOption);
        Callsign.AddThemeColorOverride("font_color", accent);
        PassiveTitle.AddThemeColorOverride("font_color", accent);
        var radar = DossierText.GetNode<DossierRadar>("DossierScroll/DossierContent/Radar");
        radar.Accent = accent;
        Vector3 peak = Vector3.One;
        foreach (var option in _options)
            peak = peak.Max(new Vector3(option.Info.LifeMax, option.Info.Power, option.Info.Survivability));
        var info = _previewOption.Info;
        var target = new Vector3(info.LifeMax, info.Power, info.Survivability) / peak;
        bool changing = animate && wipePortrait;
        material.SetShaderParameter("reveal", changing ? 0f : 1f);
        Backlight.SetShaderParameter("reveal", changing ? 0f : 1f);
        DossierText.Modulate = Colors.White with { A = animate ? .4f : 1f };
        if (!changing)
            Backlight.SetShaderParameter("accent", accent);
        if (!animate) {
            radar.SetValues(target);
            return;
        }
        _previewTween = CreateTween().SetParallel().SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
        if (changing) {
            _previewTween.TweenProperty(material, "shader_parameter/reveal", 1f, .38f)
                .SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.InOut);
            _previewTween.TweenProperty(Backlight, "shader_parameter/reveal", 1f, .48f);
            _previewTween.TweenProperty(Backlight, "shader_parameter/accent", accent, .42f);
        }
        _previewTween.TweenProperty(DossierText, "modulate:a", 1f, .28f);
        _previewTween.TweenMethod(Callable.From<Vector3>(radar.SetValues), radar.Values, target, .42f);
    }
}
