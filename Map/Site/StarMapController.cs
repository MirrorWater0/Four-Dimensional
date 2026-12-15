using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

// The 3D frame and the original Control buttons share one projection and one draw order.
public partial class StarMapController : Control {
    private const int Count = GameInfo.RegionNodeCount;
    private const float MinZoom = .76f;
    private const float Perspective = StarMapGeometry.Perspective;
    internal Vector2 VertexPosition(int index) => _points[index];
    private const float CameraDistance = 1f / Perspective;
    private static readonly StringName SkyRotation = new("sky_rotation");
    private static readonly StringName SkyLens = new("sky_lens");
    private readonly Vector2[] _points = new Vector2[StarMapGeometry.VertexCount];
    private readonly float[] _depth = new float[StarMapGeometry.VertexCount];
    private readonly int[] _order = Enumerable.Range(0, Count).ToArray();
    private readonly List<(int Source, int Target)> _pulses = new();
    private IReadOnlyList<LevelNode> _nodes;
    private Rect2 _area;
    // Camera-to-world orientation; the eye always looks along local -Z at the origin.
    private Quaternion _camera, _turnFrom, _target;
    internal Vector3 CameraPosition => _camera * Vector3.Back * CameraDistance;
    private float _turnTime, _turnDuration, _turnSlope;
    private bool _turning;
    private ColorRect _sky;
    private Vector2 _dragDelta;
    private float _zoom, _targetZoom, _pulseAge;
    private Vector2 _velocity;
    private int _hover = -1;
    private LevelNode.LevelType? _legendType;
    private int[] _preview = [];
    private bool _dragging, _rotated;
    private int? _pendingFocusSlot, _completionSlot;
    private float CompletionProgress => Mathf.SmoothStep(.12f, .48f, _pulseAge);
    internal bool IsPreview { get; set; }
    internal bool InputEnabled { get; set; }
    internal bool IsDragging => _dragging;

    internal void Bind(IReadOnlyList<LevelNode> nodes, Rect2 area) {
        _nodes = nodes;
        _area = area;
        _sky = GetParent().GetNode<ColorRect>("Panel");
        _camera = _target = StarMapGeometry.Home.Inverse();
        _dragDelta = Vector2.Zero;
        _zoom = _targetZoom = 1f;
        _velocity = Vector2.Zero;
        _dragging = _turning = false;
        QueueReturnFocus();
        _completionSlot = null;
        _pulses.Clear();
        _legendType = null;
        _hover = -1;
        _preview = [];
        foreach (var node in nodes) {
            int slot = node.SelfCoordinate.X;
            node.MouseEntered += () => { if (!_dragging && InputEnabled) Hover(slot); };
            node.MouseExited += () => { if (_hover == slot) Hover(-1); };
        }
        Project();
    }

    public override bool _HasPoint(Vector2 point) => _area.Grow(82).HasPoint(point);

    internal void HighlightType(LevelNode.LevelType? type) {
        if (!InputEnabled || _dragging) type = null;
        if (_legendType == type) return;
        _legendType = type;
        QueueRedraw();
    }

    internal bool IsLegendMatch(int slot) => _legendType == _nodes[slot].Type &&
        _nodes[slot].State == LevelNode.LevelState.Unlocked;

    private void Hover(int slot) {
        _hover = slot;
        _preview = slot >= 0 && _nodes[slot].State == LevelNode.LevelState.Unlocked
            ? GameInfo.PreviewAdjacentReveals(slot) : [];
        QueueRedraw();
    }

    public override void _GuiInput(InputEvent input) {
        if (!InputEnabled) return;
        if (input is InputEventMouseButton button) {
            if (button.ButtonIndex == MouseButton.Left) {
                if (button.Pressed) {
                    _dragging = true;
                    HighlightType(null);
                    _rotated = false;
                    if (_hover >= 0) _nodes[_hover].HideHoverTip();
                    _turning = false;
                    _velocity = _dragDelta = Vector2.Zero;
                    Hover(-1);
                } else if (_dragging) EndDrag();
                AcceptEvent();
            } else if (button.Pressed && button.ButtonIndex is MouseButton.WheelUp or MouseButton.WheelDown) {
                float step = button.ButtonIndex == MouseButton.WheelUp ? .065f : -.065f;
                _targetZoom = Mathf.Clamp(_targetZoom + step * button.Factor, MinZoom, 1.115f);
                AcceptEvent();
            } else if (button.Pressed && button.ButtonIndex == MouseButton.Right) {
                _dragging = false;
                _targetZoom = 1f;
                StartFocus(StarMapGeometry.Home);
                AcceptEvent();
            }
        } else if (_dragging && input is InputEventMouseMotion motion && !motion.Relative.IsZeroApprox()) {
            _rotated = true;
            Vector2 delta = motion.Relative * .0045f;
            _camera = OrbitBy(_camera, delta);
            _dragDelta += delta;
            Project();
            AcceptEvent();
        }
    }

    private static Quaternion OrbitBy(Quaternion camera, Vector2 angle) =>
        (camera * new Quaternion(Vector3.Right, angle.Y) * new Quaternion(Vector3.Up, -angle.X)).Normalized();

    private void SampleDrag(float dt) {
        // Sum motion per frame so mouse polling rate cannot change the throw.
        Vector2 sample = (_dragDelta / dt).LimitLength(3.8f);
        _dragDelta = Vector2.Zero;
        // A fresh flick may start and finish within one frame.
        if (_velocity.LengthSquared() < .0001f || sample.Dot(_velocity) < 0) _velocity = sample;
        float response = sample.IsZeroApprox() ? 30f : 22f;
        _velocity = _velocity.Lerp(sample, 1 - Mathf.Exp(-response * dt));
    }

    private void EndDrag() {
        _dragging = false;
        if (!_rotated) return;
        if (!_dragDelta.IsZeroApprox()) SampleDrag(Mathf.Max(.001f, (float)GetProcessDeltaTime()));
        Vector2 travel = _velocity * .085f;
        // The symmetric landing frames and the drag direction are expressed in view space.
        Quaternion view = _camera.Inverse();
        Quaternion coast = OrbitBy(_camera, travel).Inverse();
        Quaternion end = StarMapGeometry.RestView(view, coast, travel);
        float speed = Mathf.Max(0, _velocity.Dot(StarMapGeometry.ScreenTurn(view, end).Normalized()));
        StartTurn(end.Inverse(), Mathf.Clamp(.12f + .45f * view.AngleTo(end), .12f, .32f), speed);
    }

    private void StartFocus(Quaternion view) {
        Quaternion camera = view.Inverse();
        StartTurn(camera, .22f + .10f * _camera.AngleTo(camera), 0);
    }

    private void StartTurn(Quaternion camera, float duration, float speed) {
        _dragging = false;
        _turnFrom = _camera;
        _target = camera;
        _turnTime = 0;
        _turnDuration = duration;
        _velocity = _dragDelta = Vector2.Zero;
        float distance = _camera.AngleTo(camera);
        _turnSlope = Mathf.Min(3, speed * duration / Mathf.Max(.001f, distance));
        _turning = true;
    }

    private void AdvanceTurn(float dt) {
        _turnTime += dt;
        float t = Mathf.Min(_turnTime / _turnDuration, 1f);
        // Monotone cubic with the release speed at t=0 and zero speed at rest.
        float amount = t * t * (3 - 2 * t) + _turnSlope * t * (1 - t) * (1 - t);
        _turning = t < 1;
        _camera = _turning ? _turnFrom.Slerp(_target, amount).Normalized() : _target;
    }

    internal bool IsBehind(int slot) => _depth[slot] < 0f;

    internal bool FocusIfBehind(int slot) {
        if (!IsBehind(slot)) return false;
        if (InputEnabled) FocusSlot(slot);
        return true;
    }

    internal void FocusSlot(int slot, bool centered = false) {
        StartFocus(StarMapGeometry.FocusView(_camera.Inverse(), slot, centered));
    }

    internal void QueueReturnFocus(int? completedSlot = null) {
        bool exhausted = GameInfo.RegionVisitsUsed >= GameInfo.RegionVisitLimit && GameInfo.PendingVisitSlot < 0;
        _pendingFocusSlot = exhausted ? GameInfo.BossSlot : completedSlot;
    }

    internal void Reveal(int source, int[] targets, (int Source, int Target)? scan) {
        _pulses.Clear();
        foreach (int target in targets) _pulses.Add((source, target));
        if (scan.HasValue) _pulses.Add(scan.Value);
        if (_completionSlot is int previous) _nodes[previous].SetCompletionProgress(1f);
        _completionSlot = source;
        _nodes[source].SetCompletionProgress(0f);
        QueueReturnFocus(source);
        _pulseAge = 0;
        Hover(-1);
        Project();
    }

    public override void _Process(double delta) {
        if (_nodes == null) return;
        if (!InputEnabled || !IsVisibleInTree()) {
            _dragging = false;
            _velocity = _dragDelta = Vector2.Zero;
            if (_hover >= 0) Hover(-1);
            HighlightType(null);
            return;
        }
        // A preview can be rotated under rewards, but isn't the return to exploration.
        if (_pendingFocusSlot is int slot && !IsPreview) {
            _pendingFocusSlot = null;
            FocusSlot(slot, centered: true);
        }
        float dt = Mathf.Clamp((float)delta, .0001f, .05f);
        int frame = (int)(_clock * 30);
        _clock += dt;
        if (frame != (int)(_clock * 30)) QueueRedraw();
        if (_dragging) SampleDrag(dt);
        bool changed = _turning;
        if (_turning) AdvanceTurn(dt);
        if (_zoom != _targetZoom) {
            _zoom = Mathf.MoveToward(_zoom, _targetZoom, dt * 1.15f);
            changed = true;
        }
        if (_completionSlot is int completed && !_pendingFocusSlot.HasValue && !IsPreview) {
            _pulseAge += dt;
            _nodes[completed].SetCompletionProgress(CompletionProgress);
            if (_pulseAge >= 1.05f) {
                _completionSlot = null;
                _pulses.Clear();
            }
            QueueRedraw();
        }
        if (changed) Project();
    }

    private void Project() {
        Vector2 center = _area.GetCenter();
        float focal = Mathf.Min(_area.Size.X, _area.Size.Y) * .5f * _zoom * CameraDistance;
        Vector3 eye = CameraPosition;
        Basis view = new Basis(_camera).Transposed();
        // The original sky composition defines the environment's fixed world orientation.
        Quaternion sky = StarMapGeometry.Home * _camera;
        _sky.SetInstanceShaderParameter(SkyRotation, new Vector4(sky.X, sky.Y, sky.Z, sky.W));
        _sky.SetInstanceShaderParameter(SkyLens, new Vector3(center.X, center.Y, focal));
        for (int i = 0; i < StarMapGeometry.VertexCount; i++) {
            Vector3 v = view * (StarMapGeometry.Direction(i) - eye);
            _depth[i] = CameraDistance + v.Z;
            _points[i] = center + new Vector2(v.X, v.Y) * (focal / -v.Z);
        }
        Array.Sort(_order, (a, b) => _depth[a].CompareTo(_depth[b]));
        float zoomOpacity = Mathf.SmoothStep(MinZoom, 1f, _zoom);
        for (int rank = Count - 1; rank >= 0; rank--) {
            int i = _order[rank];
            var node = _nodes[i];
            // ZIndex alone does not change Godot Control hit testing.
            if (node.GetIndex() != rank) MoveChild(node, rank);
            float depth = _depth[i];
            float scale = .9f + .18f * depth;
            // Opacity follows depth alone; crossing another vertex must not blink the glyph.
            float alpha = Mathf.SmoothStep(-.84f, .38f, depth) * .75f + .25f;
            float labelOpacity = Mathf.SmoothStep(-.32f, .64f, depth) * zoomOpacity;
            node.Position = _points[i] - node.Size * .5f;
            node.Scale = Vector2.One * scale;
            node.Modulate = new Color(Colors.White, alpha);
            node.SetStarLabelOpacity(labelOpacity);
        }
        QueueRedraw();
    }

    public override void _Draw() {
        if (_nodes == null) return;
        DrawJumpCounter();
        DrawPrism();
        DrawEmptyVertices();
        foreach (int a in _order) {
            foreach (int b in StarMapGeometry.PlayableNeighbors(a)) {
                if (a >= b) continue;
                bool hot = _hover == a || _hover == b;
                bool reveal = hot && Array.IndexOf(_preview, _hover == a ? b : a) >= 0;
                bool known = _nodes[a].State != LevelNode.LevelState.Locked && _nodes[b].State != LevelNode.LevelState.Locked;
                float light = .43f + .23f * (_depth[a] + _depth[b]);
                float alpha = hot ? 1f : Mathf.Max(.09f, light * (known ? 1.10f : .86f));
                if (!hot && _hover >= 0) alpha *= .68f;
                var tint = reveal ? Dawn : new Color(Frost, alpha);
                Vector2 dir = _points[a].DirectionTo(_points[b]);
                Vector2 start = _points[a] + dir * EndpointRadius(a), end = _points[b] - dir * EndpointRadius(b);
                if ((end - start).Dot(dir) <= 0) continue;
                if (known || hot) {
                    DrawLine(start, end, new Color(tint, alpha * .10f), 5, true);
                    DrawLine(start, end, tint, hot ? 2f : 1.28f, true);
                    if (known && !hot) {
                        float phase = Mathf.PosMod(_clock * .31f + a * .21f + b * .74f, 1f);
                        Vector2 spark = start.Lerp(end, phase);
                        DrawStarlight(spark, 4.7f, new Color(Colors.White, alpha * Mathf.Sin(phase * Mathf.Pi)));
                    }
                } else {
                    DrawLine(start, end, tint, 1.05f, true);
                }
            }
        }
        foreach (int i in _order) DrawMount(i);
        if (_legendType.HasValue) {
            Color tint = ((LevelProgress)GetParent()).GetNodeTypeRingColor(_legendType.Value);
            foreach (int i in _order)
                if (IsLegendMatch(i)) DrawLegendMarker(i, tint);
        }
        if (_pendingFocusSlot.HasValue || IsPreview) return;
        if (_completionSlot is int completed) DrawCompletion(completed);
        foreach (var (source, target) in _pulses) {
            float t = Mathf.Clamp((_pulseAge - .12f) / .5f, 0, 1);
            Vector2 direction = _points[source].DirectionTo(_points[target]);
            Vector2 from = _points[source] + direction * EndpointRadius(source);
            Vector2 to = _points[target] - direction * EndpointRadius(target);
            Vector2 tip = from.Lerp(to, t);
            float fade = Mathf.Clamp((1.05f - _pulseAge) / .43f, 0, 1);
            DrawLine(from, tip, new Color(.48f, .9f, 1f, fade), 2.6f, true);
            if (t < 1) {
                DrawCircle(tip, 10, new Color(.47f, .86f, 1f, .25f));
                DrawCircle(tip, 4, Colors.White);
            } else DrawArc(_points[target], 32 + (1 - fade) * 32, 0, Mathf.Tau, 56, new Color(.75f, .95f, 1f, fade), 2, true);
        }
    }

    private void DrawCompletion(int slot) {
        var node = _nodes[slot];
        float t = Mathf.Clamp((_pulseAge - .12f) / .85f, 0, 1);
        float alpha = node.Modulate.A * node.Color.A * Mathf.SmoothStep(0, .18f, t) * (1 - Mathf.SmoothStep(.32f, 1, t));
        if (alpha <= 0) return;

        Vector2 center = _points[slot];
        float scale = node.Scale.X;
        float radius = scale * (24 + 40 * (1 - (1 - t) * (1 - t)));
        Color tint = new(.5f, .92f, 1f, alpha);
        DrawArc(center, radius, 0, Mathf.Tau, 64, new Color(tint, alpha * .16f), 6 * scale, true);
        DrawArc(center, radius, 0, Mathf.Tau, 64, new Color(tint, alpha * .72f), 1.25f, true);
        for (int i = 0; i < 6; i++) {
            Vector2 ray = Vector2.FromAngle(i * Mathf.Tau / 6 + .35f);
            Vector2 tip = center + ray * (radius + 5 * scale);
            DrawLine(tip, tip + ray * ((1 - t) * 13 * scale), tint, 1.8f, true);
        }
    }

    private float EndpointRadius(int slot) => _nodes[slot].Scale.X *
        (_nodes[slot].State == LevelNode.LevelState.Locked ? 19 : 31);
}
