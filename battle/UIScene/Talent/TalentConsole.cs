using Godot;
using System;
using System.Collections.Generic;

public partial class TalentConsole : Panel {
    private const int SlotCount = 6;
    private static readonly Color PreviewInk = new("96c8d1");
    private static readonly Color ImprintInk = new("e9c68e");
    private readonly Button[] _slots = new Button[SlotCount];
    private readonly Tween[] _responses = new Tween[SlotCount];
    private IReadOnlyList<TalentNodeDefinition> _nodes;
    private PlayerInfoStructure _info;
    private Action<string> _purchase;
    private int _hover = -1, _focus = -1, _pinned = -1, _lastRead, _awaitIndex = -1, _awaitRank;
    private Tween _entry, _pointer, _transfer, _textIn;
    private string _readerKey;

    private readonly Line2D[] _traces = new Line2D[SlotCount];
    private readonly Vector2[][] _routes = new Vector2[SlotCount][];
    private readonly Label[] _names = new Label[SlotCount], _metadata = new Label[SlotCount];
    private readonly float[] _lengths = new float[SlotCount];
    private float _reveal = 1f;
    private bool _withdrawing;

    public override void _Ready() {
        for (int i = 0; i < SlotCount; i++) {
            _traces[i] = GetNode<Line2D>($"Trace{i + 1}");
            _routes[i] = _traces[i].Points;
            for (int j = 1; j < _routes[i].Length; j++)
                _lengths[i] += _routes[i][j - 1].DistanceTo(_routes[i][j]);
            _names[i] = GetNode<Label>($"Name{i + 1}");
            _metadata[i] = GetNode<Label>($"Meta{i + 1}");
            int index = i;
            var button = _slots[i] = GetNode<Button>($"Socket{i + 1}");
            button.MouseEntered += () => { _hover = index; Reflect(); };
            button.MouseExited += () => { if (_hover == index) _hover = -1; Reflect(); };
            button.FocusEntered += () => { _focus = index; Reflect(); };
            button.FocusExited += () => { if (_focus == index) _focus = -1; Reflect(); };
            button.Pressed += () => Pin(index);
        }
        GetNode<Button>("Commit").Pressed += Commit;
        VisibilityChanged += () => { if (!IsVisibleInTree()) StopMotion(); };
    }

    public void Bind(PlayerInfoStructure info, Action<string> purchase, bool showClose = true) {
        // The purchase owner writes state, then binds us again. Animate a purchase only on a verified rank increase.
        var nodes = TalentTree.GetNodes(info);
        int bought = _awaitIndex >= 0 && _awaitIndex < nodes.Count &&
            TalentTree.ResolveCharacterKey(_info) == TalentTree.ResolveCharacterKey(info) &&
            TalentTree.Rank(info, nodes[_awaitIndex].Id) > _awaitRank ? _awaitIndex : -1;
        StopMotion();
        _withdrawing = false;
        _nodes = nodes;
        _info = info;
        _purchase = purchase;
        _awaitIndex = _hover = _focus = _pinned = -1;
        _lastRead = bought >= 0 ? bought : 0;
        _readerKey = null;
        string key = TalentTree.ResolveCharacterKey(info);
        GetNode<Label>("Heading").Text = I18n.Tr("ui.imprint.title", "天赋刻印");
        GetNode<Label>("Pilot").Text = I18n.Tr($"character.{key.ToLowerInvariant()}.name", info.CharacterName);
        GetNode<Label>("Callsign").Text = "NO.   /   " + key.ToUpperInvariant();
        GetNode<TextureRect>("Portrait").Texture = PlayerResourceState.ResolveHudPortrait(info);
        GetNode<Label>("BalanceLabel").Text = I18n.Tr("ui.core.balance", "可用天赋点");
        GetNode<Label>("Balance").Text = info.TalentPoints.ToString("D2");
        GetNode<Label>("Train").Text = "Ⅰ    " + I18n.Tr("ui.talent.training", "属性强化");
        GetNode<Label>("Special").Text = "Ⅱ    " + I18n.Tr("ui.talent.specialties", "角色天赋");
        GetNode<Label>("Warning").Text = I18n.Tr("ui.talent.allocation_hint", "每次投入 1 个本角色天赋点，确认后不可撤回。");
        GetNode<Button>("Commit").Text = I18n.Tr("ui.imprint.commit", "确认刻印 · 1 点   →");
        var close = GetNode<Button>("Close");
        close.Visible = showClose;
        close.TooltipText = I18n.Tr("ui.party.close", "关闭");
        GetNode<Control>("Locator").Hide();
        for (int i = 0; i < SlotCount; i++) {
            var slot = _slots[i];
            var name = GetNode<Label>($"Name{i + 1}");
            var meta = GetNode<Label>($"Meta{i + 1}");
            slot.Visible = name.Visible = meta.Visible = i < nodes.Count;
            if (!slot.Visible) continue;
            var talent = nodes[i];
            int rank = TalentTree.Rank(info, talent.Id);
            name.Text = talent.DisplayName;
            meta.Text = $"{i + 1:D2}     /     {rank} : {talent.MaxRank}";
            slot.SetMeta("talent_id", talent.Id);
            slot.AccessibilityName = talent.DisplayName;
            for (int j = 0; j < 2; j++) {
                var pip = slot.GetNode<Line2D>($"Rank{j + 1}");
                pip.Visible = j < talent.MaxRank;
                pip.DefaultColor = j < rank ? ImprintInk : new Color("696c70");
            }
            slot.GetNode<Control>("Orbit").Rotation = 0f;
            slot.GetNode<Control>("Mark").Scale = Vector2.One;
            slot.Modulate = Colors.White;
        }
        Reflect(false);
        if (bought >= 0) { SetReveal(1f); PlayTransfer(bought); }
        else PlayEntry();
    }

    private void PlayEntry() {
        SetReveal(0f);
        _entry = CreateTween().SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.Out);
        _entry.TweenMethod(Callable.From<float>(SetReveal), 0f, 1f, 0.47f);
    }

    public void AppendExit(Tween transition) {
        _withdrawing = true;
        StopMotion();
        GetNode<Control>("Locator").Hide();
        transition.TweenMethod(Callable.From<float>(SetReveal), _reveal, 0f, 0.27f)
            .SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.InOut);
    }

    private void SetReveal(float value) {
        _reveal = value;
        for (int i = 0; i < SlotCount; i++) {
            float local = Mathf.Clamp((value - 0.035f * i) / 0.82f, 0f, 1f);
            var path = _routes[i];
            if (local >= 1f) _traces[i].Points = path;
            else {
                // The tip travels at constant distance along the polyline, not by vertex count.
                float remaining = local * _lengths[i];
                _traces[i].ClearPoints();
                _traces[i].AddPoint(path[0]);
                for (int j = 1; j < path.Length && remaining > 0f; j++) {
                    float length = path[j - 1].DistanceTo(path[j]);
                    if (length <= 0f) continue;
                    _traces[i].AddPoint(path[j - 1].Lerp(path[j], Mathf.Min(remaining / length, 1f)));
                    remaining -= length;
                }
            }
            float t = Mathf.Clamp((local - 0.56f) / 0.44f, 0f, 1f);
            float ink = t * t * (3f - 2f * t);
            var tint = Colors.White with { A = ink };
            _slots[i].Modulate = _names[i].Modulate = _metadata[i].Modulate = tint;
            _slots[i].Scale = Vector2.One * Mathf.Lerp(0.82f, 1f, ink);
        }
    }

    private void Pin(int index) {
        if (_withdrawing || _nodes == null || index >= _nodes.Count) return;
        _pinned = _lastRead = index;
        _hover = -1;
        var locator = GetNode<Control>("Locator");
        var target = _slots[index].Position;
        _pointer?.Kill();
        if (!locator.Visible) locator.Position = target + new Vector2(-8, 5);
        locator.Show();
        _pointer = CreateTween().SetTrans(Tween.TransitionType.Quart).SetEase(Tween.EaseType.Out);
        _pointer.TweenProperty(locator, "position", target, 0.22f);
        Reflect();
    }

    private void Reflect(bool animate = true) {
        if (_nodes == null) return;
        int index = _hover >= 0 ? _hover : _focus >= 0 ? _focus : _pinned >= 0 ? _pinned : _lastRead;
        var commit = GetNode<Button>("Commit");
        if (index < 0 || index >= _nodes.Count) { commit.Disabled = true; return; }
        var node = _nodes[index];
        int rank = TalentTree.Rank(_info, node.Id);
        commit.Disabled = index != _pinned || rank >= node.MaxRank || _info.TalentPoints < 1;
        GetNode<Line2D>("CommitLine").Modulate = Colors.White with { A = commit.Disabled ? 0.28f : 1f };
        var title = GetNode<Label>("Selection");
        var effect = GetNode<Label>("Effect");
        if (_readerKey != node.Id) {
            _readerKey = node.Id;
            title.Text = node.DisplayName;
            effect.Text = node.EffectDescription;
            _textIn?.Kill();
            effect.Modulate = Colors.White with { A = animate ? 0.45f : 1f };
            if (animate) {
                _textIn = CreateTween();
                _textIn.TweenProperty(effect, "modulate:a", 1f, 0.16f);
            }
        }
        string state = rank >= node.MaxRank ? I18n.Tr("ui.talent.active_slot", "已满级")
            : _info.TalentPoints == 0 ? I18n.Tr("ui.talent.no_points", "无可用点数")
            : index == _pinned ? I18n.Tr("ui.imprint.pinned", "待确认") : I18n.Tr("ui.imprint.inspect", "点选符号以定位");
        GetNode<Label>("Folio").Text = $"{index + 1:D2}   /   {_nodes.Count:D2}      ·      {state}";
        for (int i = 0; i < SlotCount && i < _nodes.Count; i++) {
            bool hot = (i == index && (_hover >= 0 || _focus >= 0)) || i == _pinned;
            var orbit = _slots[i].GetNode<Control>("Orbit");
            var mark = _slots[i].GetNode<Control>("Mark");
            mark.PivotOffset = mark.Size / 2f;
            float angle = hot ? Mathf.Pi / 4f : 0f;
            var scale = Vector2.One * (hot ? 1.13f : 1f);
            _responses[i]?.Kill();
            if (!animate) { orbit.Rotation = angle; mark.Scale = scale; }
            else {
                var tween = _responses[i] = CreateTween().SetParallel(true).SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.Out);
                tween.TweenProperty(orbit, "rotation", angle, 0.22f);
                tween.TweenProperty(mark, "scale", scale, 0.17f);
            }
            var accent = i == _pinned ? ImprintInk : PreviewInk;
            mark.SelfModulate = hot ? accent : Colors.White;
            GetNode<Line2D>($"Trace{i + 1}").DefaultColor = hot ? accent with { A = 0.75f } : Colors.White with { A = 0.19f };
        }
    }

    private void Commit() {
        if (_withdrawing || _pinned < 0 || GetNode<Button>("Commit").Disabled) return;
        int i = _pinned;
        _awaitRank = TalentTree.Rank(_info, _nodes[i].Id);
        _awaitIndex = i;
        GetNode<Button>("Commit").Disabled = true;
        _purchase?.Invoke(_nodes[i].Id);
    }

    private void PlayTransfer(int i) {
        var spark = GetNode<Polygon2D>("Spark");
        var path = _routes[i];
        spark.Position = path[0];
        spark.Modulate = Colors.White;
        spark.Show();
        _transfer = CreateTween();
        for (int j = 1; j < path.Length; j++)
            _transfer.TweenProperty(spark, "position", path[j], path[j - 1].DistanceTo(path[j]) / 720f);
        _transfer.TweenProperty(spark, "modulate:a", 0f, 0.23f);
        _transfer.Parallel().TweenProperty(_slots[i], "scale", Vector2.One * 1.16f, 0.12f);
        _transfer.TweenProperty(_slots[i], "scale", Vector2.One, 0.18f);
        _transfer.TweenCallback(Callable.From(spark.Hide));
    }

    private void StopMotion() {
        _entry?.Kill(); _pointer?.Kill(); _transfer?.Kill(); _textIn?.Kill();
        foreach (var tween in _responses) tween?.Kill();
        GetNode<Polygon2D>("Spark").Hide();
        foreach (var slot in _slots) if (IsInstanceValid(slot)) slot.Scale = Vector2.One;
    }
}
