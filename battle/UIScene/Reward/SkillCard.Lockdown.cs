using Godot;

public partial class SkillCard {
    private Node2D _chains;
    private Tween _chainTween;
    private float _tightness;

    private void RefreshLockdownChains() {
        bool locked = CurrentSkill?.IsLockedDown == true;
        if (!locked) {
            _chainTween?.Kill();
            _chainTween = null;
            if (_chains != null) _chains.Visible = false;
            return;
        }
        if (_chains == null) {
            _chains = new Node2D { Name = "LockdownChains" };
            ArtFrame.AddChild(_chains);
            _chains.Draw += DrawLockdownChains;
        } else if (_chains.Visible) {
            return;
        }
        _chains.Visible = true;
        _tightness = 0;
        _chains.QueueRedraw();
        _chainTween = _chains.CreateTween();
        _chainTween.TweenMethod(Callable.From<float>(t => {
            _tightness = t;
            _chains.QueueRedraw();
        }), 0f, 1f, 0.28).SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
    }

    private void DrawLockdownChains() {
        var size = ArtFrame.Size;
        var center = size / 2;
        var ink = new Color("160f20");
        var steel = new Color("938698");
        var light = new Color("ffe5cb");
        _chains.DrawRect(new Rect2(Vector2.Zero, size), new Color(0.04f, 0.015f, 0.08f, 0.48f * _tightness));
        for (int side = -1; side <= 1; side += 2) {
            var end = new Vector2(center.X - 10, side * (center.Y - 10));
            float angle = end.Angle();
            // Broad links alternate with edge-on connectors. Both ends meet at the clasp.
            for (int i = -6; i <= 6; i++) {
                if (Mathf.Abs(i) < (1 - _tightness) * 7) continue;
                var p = center + end * (i / 6f);
                _chains.DrawSetTransform(p, angle);
                if ((i & 1) == 0) {
                    Vector2[] link = [new(-13, 0), new(-11, -5), new(-7, -7), new(7, -7),
                        new(11, -5), new(13, 0), new(11, 5), new(7, 7), new(-7, 7), new(-11, 5), new(-13, 0)];
                    _chains.DrawPolyline(link, ink, 8, true);
                    _chains.DrawPolyline(link, steel, 4, true);
                    _chains.DrawLine(new(-8, -8), new(7, -8), light, 2, true);
                } else {
                    _chains.DrawLine(new(-11, 0), new(11, 0), ink, 10, true);
                    _chains.DrawLine(new(-11, 0), new(11, 0), steel, 6, true);
                    _chains.DrawLine(new(-10, -2), new(9, -2), light, 2, true);
                }
            }
        }
        _chains.DrawSetTransform(center, 0);
        if (_tightness < 0.9f) return;
        _chains.DrawCircle(Vector2.Zero, 24, ink);
        _chains.DrawCircle(Vector2.Zero, 21, new Color("ffab82"));
        _chains.DrawCircle(Vector2.Zero, 18, new Color("821e39"));
        _chains.DrawArc(new(0, -4), 7, Mathf.Pi, Mathf.Tau, 16, light, 4, true);
        _chains.DrawRect(new Rect2(-10, -4, 20, 15), light);
        _chains.DrawCircle(new(0, 2), 3, ink);
        _chains.DrawLine(new(0, 3), new(0, 8), ink, 3);
    }
}
