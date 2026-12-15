using System;
using Godot;

public partial class MouseTrailVisual : Node2D {
    [Export(PropertyHint.Range, "0.08,0.5,0.01")]
    public float TrailLifetime = 0.32f;

    [Export(PropertyHint.Range, "3,20,0.5")]
    public float PointSpacing = 6f;

    [Export]
    public Color TrailColor = new(0.58f, 0.82f, 0.94f);

    [Export]
    public Color HighlightColor = new(0.93f, 0.97f, 1f);

    [Export]
    public Color ClickColor = new(0.93f, 0.82f, 0.59f);

    private struct Fleck {
        public Vector2 Origin, Drift;
        public float Age, Lifetime, Angle, Spin, Radius;
        public Color Tint;
    }

    private const float ClickLifetime = 0.62f;
    private const int ClickSlots = 6;
    private const int MaxFlecksPerSecond = 96;
    private readonly Fleck[] _flecks = new Fleck[MaxFlecksPerSecond / 2];
    private readonly Random _cosmeticRandom = new();
    private readonly Vector2[] _clickPositions = new Vector2[ClickSlots];
    private readonly float[] _clickAges = new float[ClickSlots];
    private readonly Vector2[] _shardVertices = new Vector2[4];
    private readonly Color[] _shardColors = new Color[4];
    private int _fleckCount;
    private int _clickSlot;
    private bool _tracking;
    private Vector2 _previousPosition;
    private float _emissionProgress;

    public override void _Ready() {
        Array.Fill(_clickAges, ClickLifetime);
    }

    public void ResetTrail() {
        bool hadVisual = _fleckCount > 0 || HasClicks();
        _fleckCount = 0;
        _tracking = false;
        _emissionProgress = 0f;
        Array.Fill(_clickAges, ClickLifetime);
        if (hadVisual)
            QueueRedraw();
    }

    public void EmitClick(Vector2 position) {
        _clickPositions[_clickSlot] = position;
        _clickAges[_clickSlot] = 0f;
        _clickSlot = (_clickSlot + 1) % _clickAges.Length;
        QueueRedraw();
    }

    public void Advance(float delta, Vector2 position) {
        if (delta <= 0f)
            return;

        bool hadVisual = _fleckCount > 0 || HasClicks();
        for (int i = 0; i < _clickAges.Length; i++)
            _clickAges[i] = Math.Min(ClickLifetime, _clickAges[i] + delta);

        for (int i = _fleckCount - 1; i >= 0; i--) {
            _flecks[i].Age += delta;
            if (_flecks[i].Age >= _flecks[i].Lifetime)
                _flecks[i] = _flecks[--_fleckCount];
        }

        Vector2 movement = position - _previousPosition;
        float distance = movement.Length();
        if (!_tracking || distance > 360f || delta > 0.15f) {
            _tracking = true;
            _emissionProgress = 0f;
            _fleckCount = 0;
        } else if (distance > 0f) {
            // Sample the tip path by distance, with a rate cap for fast flicks.
            float amount = Math.Min(distance / Math.Max(1f, PointSpacing), delta * MaxFlecksPerSecond);
            _emissionProgress += amount;
            while (_emissionProgress >= 1f) {
                _emissionProgress -= 1f;
                float fraction = 1f - _emissionProgress / amount;
                EmitFleck(_previousPosition.Lerp(position, fraction), movement / distance, delta * (1f - fraction));
            }
        }
        _previousPosition = position;
        if (hadVisual || _fleckCount > 0)
            QueueRedraw();
    }

    private void EmitFleck(Vector2 origin, Vector2 direction, float age) {
        float lifetime = TrailLifetime * (0.72f + 0.28f * _cosmeticRandom.NextSingle());
        if (_fleckCount == _flecks.Length || age >= lifetime)
            return;

        float sideways = _cosmeticRandom.NextSingle() * 2f - 1f;
        _flecks[_fleckCount++] = new Fleck {
            Origin = origin,
            Drift = direction.Orthogonal() * (sideways * 6f) - direction * 3f
                + Vector2.Up * (1f + _cosmeticRandom.NextSingle() * 4f),
            Age = age,
            Lifetime = lifetime,
            Angle = _cosmeticRandom.NextSingle() * Mathf.Pi,
            Spin = sideways * 2.1f,
            Radius = 1.55f + _cosmeticRandom.NextSingle() * 1.15f,
            Tint = _cosmeticRandom.Next(4) == 0 ? ClickColor : HighlightColor,
        };
    }

    private bool HasClicks() {
        foreach (float age in _clickAges)
            if (age < ClickLifetime)
                return true;
        return false;
    }

    public override void _Draw() {
        for (int i = 0; i < _fleckCount; i++) {
            ref readonly Fleck fleck = ref _flecks[i];
            float t = fleck.Age / fleck.Lifetime;
            float drift = t * (2f - t);
            Vector2 axis = Vector2.FromAngle(fleck.Angle + fleck.Spin * drift);
            DrawShard(fleck.Origin + fleck.Drift * drift, axis, fleck.Radius * (1f - 0.42f * t),
                fleck.Tint, 0.95f * (1f - Mathf.SmoothStep(0.12f, 1f, t)));
        }

        for (int i = 0; i < _clickAges.Length; i++) {
            if (_clickAges[i] < ClickLifetime)
                DrawBurst(_clickPositions[i], _clickAges[i] / ClickLifetime, i);
        }
    }

    private void DrawBurst(Vector2 center, float progress, int slot) {
        const int count = 6;
        for (int i = 0; i < count; i++) {
            bool large = i % 2 == 0;
            float t = Mathf.Min(1f, progress * (large ? 1f : 1.2f));
            if (t >= 1f)
                continue;

            // Translation and spin coast to a stop together. Fade only after the initial flight.
            float remaining = 1f - t;
            float travel = 1f - remaining * remaining * remaining;
            float fade = 1f - Mathf.SmoothStep(0.32f, 1f, t);
            float angle = i * Mathf.Tau / count - 1.23f + slot * 0.39f + (large ? 0f : 0.14f);
            Vector2 radial = Vector2.FromAngle(angle);
            float reach = (large ? 40f : 26f) + (i * 5 + slot) % 9;
            Vector2 position = center + radial * (4f + reach * travel);
            float size = (large ? 4.9f : 3f) * (1f - 0.48f * travel) * Mathf.Sqrt(fade);
            Vector2 axis = radial.Rotated((large ? 0.9f : -1.4f) * travel);
            Color tint = i % 3 == 0 ? ClickColor : HighlightColor;
            DrawShard(position, axis, size, tint, fade);
            if (large && t < 0.35f)
                DrawLine(position - radial * (size + 8f * remaining), position - radial * size,
                    Alpha(tint, 0.48f * (1f - t / 0.35f)), 1f, true);
        }
    }

    private void DrawShard(Vector2 center, Vector2 axis, float size, Color tint, float opacity) {
        if (size < 0.45f || opacity < 0.02f)
            return;
        Vector2 along = axis * size;
        Vector2 across = along.Orthogonal() * 0.46f;
        _shardVertices[0] = center + along;
        _shardVertices[1] = center + across;
        _shardVertices[2] = center - along;
        _shardVertices[3] = center - across;
        _shardColors[0] = Alpha(TrailColor, opacity);
        _shardColors[1] = Alpha(tint.Lightened(0.32f), opacity);
        _shardColors[2] = Alpha(tint, opacity);
        _shardColors[3] = Alpha(tint.Darkened(0.32f), opacity);
        DrawPolygon(_shardVertices, _shardColors);
    }

    private static Color Alpha(Color color, float alpha) => new(color.R, color.G, color.B, color.A * alpha);
}
