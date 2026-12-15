using Godot;
using System;
using System.Collections.Generic;

public partial class TalentConsole : Panel {
    private const int SlotCount = 6;
    private static readonly Color PreviewInk = new("a6d8df");
    private static readonly Color ImprintInk = new("edca91");
    private readonly Button[] _slots = new Button[SlotCount];
    private readonly Tween[] _responses = new Tween[SlotCount];
    private IReadOnlyList<TalentNodeDefinition> _nodes;
    private PlayerInfoStructure _info;
    private Action<string> _purchase;
    private int _hover = -1, _focus = -1, _pinned = -1, _lastRead, _awaitIndex = -1, _awaitRank;
    private Tween _entry, _transfer, _textIn, _press;
    private bool _withdrawing;
    private Button CommitButton => field ??= GetNode<Button>("Commit");
    private TextureRect Portrait => field ??= GetNode<TextureRect>("Portrait");
    private Label Balance => field ??= GetNode<Label>("Balance");

    public override void _Ready() {
        for (int i = 0; i < SlotCount; i++) {
            int index = i;
            var button = _slots[i] = GetNode<Button>($"Socket{i + 1}");
            var mark = button.GetNode<TextureRect>("Mark");
            mark.Texture = new AtlasTexture { Atlas = mark.Texture, Region = new Rect2(40 * i, 0, 40, 40), FilterClip = true };
            button.MouseEntered += () => { _hover = index; Reflect(); };
            button.MouseExited += () => { if (_hover == index) _hover = -1; Reflect(); };
            button.FocusEntered += () => { _focus = index; Reflect(); };
            button.FocusExited += () => { if (_focus == index) _focus = -1; Reflect(); };
            button.Pressed += () => {
                if (_withdrawing || _nodes == null || index >= _nodes.Count) return;
                var node = _nodes[index];
                bool canBuy = _info.TalentPoints > 0 && TalentTree.Rank(_info, node.Id) < node.MaxRank;
                _pinned = canBuy && _pinned != index ? index : -1;
                Reflect();
            };
        }
        CommitButton.ButtonDown += () => Press(.96f);
        CommitButton.ButtonUp += () => Press(1f);
        CommitButton.Pressed += Commit;
        VisibilityChanged += () => { if (!IsVisibleInTree()) StopMotion(); };
    }

    private void Press(float scale) {
        _press?.Kill();
        _press = CreateTween().SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
        _press.TweenProperty(CommitButton, "scale", Vector2.One * scale, .11f);
    }

    public void Bind(PlayerInfoStructure info, Action<string> purchase, bool showClose = true) {
        var nodes = TalentTree.GetNodes(info);
        string key = TalentTree.ResolveCharacterKey(info);
        // Only acknowledge the purchase after the owner writes back an increased rank.
        int bought = _awaitIndex >= 0 && _awaitIndex < nodes.Count && TalentTree.ResolveCharacterKey(_info) == key &&
            TalentTree.Rank(info, nodes[_awaitIndex].Id) > _awaitRank ? _awaitIndex : -1;
        StopMotion();
        _withdrawing = false;
        _nodes = nodes;
        _info = info;
        _purchase = purchase;
        _awaitIndex = _hover = _focus = _pinned = -1;
        _lastRead = bought >= 0 ? bought : 0;
        GetNode<PartyPanelHeader>("Header").Bind(info, I18n.Tr("ui.imprint.title", "天赋刻印"), "", showClose);
        string path = $"res://asset/UI/CharacterSelect/{key}Select.png";
        Portrait.Texture = ResourceLoader.Exists(path) ? GD.Load<Texture2D>(path) : null;
        GetNode<Label>("BalanceLabel").Text = I18n.Tr("ui.core.balance", "可用天赋点");
        Balance.Text = info.TalentPoints.ToString();
        GetNode<Label>("Train").Text = I18n.Tr("ui.talent.training", "属性强化");
        GetNode<Label>("Special").Text = I18n.Tr("ui.talent.specialties", "角色天赋");
        GetNode<Label>("Warning").Text = I18n.Tr("ui.talent.allocation_hint", "每次投入 1 个本角色天赋点，确认后不可撤回。");
        for (int i = 0; i < SlotCount; i++) {
            var slot = _slots[i];
            slot.Visible = i < nodes.Count;
            if (!slot.Visible) continue;
            var node = nodes[i];
            int rank = TalentTree.Rank(info, node.Id);
            slot.GetNode<Label>("Name").Text = node.DisplayName;
            var level = slot.GetNode<Label>("Rank");
            level.Text = $"{rank}  /  {node.MaxRank}";
            level.AddThemeColorOverride("font_color", rank > 0 ? ImprintInk : new Color("a6b5c2"));
            slot.SetMeta("talent_id", node.Id);
            slot.AccessibilityName = $"{node.DisplayName} {level.Text}";
        }
        Reflect(false);
        if (bought >= 0) PlayTransfer(bought);
        else PlayEntry();
    }

    private void PlayEntry() {
        _entry = CreateTween().SetParallel().SetTrans(Tween.TransitionType.Quart).SetEase(Tween.EaseType.Out);
        _entry.TweenProperty(Portrait, "scale", Vector2.One, .55f).From(Vector2.One * 1.04f);
        _entry.TweenProperty(Portrait, "modulate:a", 1f, .32f).From(0f);
        for (int i = 0; i < SlotCount; i++) {
            var slot = _slots[i];
            slot.Modulate = Colors.White with { A = 0f };
            slot.Scale = Vector2.One * .93f;
            float delay = .025f + .026f * i;
            _entry.TweenProperty(slot, "modulate:a", 1f, .21f).SetDelay(delay);
            _entry.TweenProperty(slot, "scale", Vector2.One, .29f).SetDelay(delay);
        }
    }

    public void AppendExit(Tween transition) {
        _withdrawing = true;
        _entry?.Kill();
        _transfer?.Kill();
        transition.TweenProperty(Portrait, "scale", Vector2.One * .985f, .13f);
    }

    private void Reflect(bool animate = true) {
        if (_nodes == null || _withdrawing) return;
        int preview = _hover >= 0 ? _hover : _focus;
        // A pointer travelling across other sockets to the confirmation button must not retarget it.
        int index = _pinned >= 0 ? _pinned : preview >= 0 ? preview : _lastRead;
        if (index < 0 || index >= _nodes.Count) { CommitButton.Disabled = true; return; }
        var node = _nodes[index];
        int rank = TalentTree.Rank(_info, node.Id);
        bool full = rank >= node.MaxRank;
        bool canBuy = !full && _info.TalentPoints > 0;
        CommitButton.Disabled = !canBuy || _pinned < 0 || _awaitIndex >= 0;
        CommitButton.Text = full ? I18n.Tr("ui.talent.active_slot", "已满级")
            : !canBuy ? I18n.Tr("ui.talent.no_points", "无可用点数")
            : I18n.Tr("ui.imprint.commit", "确认刻印 · 1 点");
        GetNode<Label>("Warning").Visible = canBuy;
        var state = GetNode<Label>("State");
        state.Text = !canBuy ? "" : _pinned >= 0 ? $"{rank}  →  {rank + 1}"
            : I18n.Tr("ui.imprint.inspect", "预览");
        state.AddThemeColorOverride("font_color", _pinned >= 0 ? ImprintInk : PreviewInk);
        if (!animate || index != _lastRead) {
            _lastRead = index;
            var title = GetNode<Label>("Selection");
            var effect = GetNode<Label>("Effect");
            title.Text = node.DisplayName;
            effect.Text = node.EffectDescription;
            _textIn?.Kill();
            title.Modulate = effect.Modulate = Colors.White;
            if (animate) {
                _textIn = CreateTween().SetParallel();
                _textIn.TweenProperty(title, "modulate:a", 1f, .12f).From(.6f);
                _textIn.TweenProperty(effect, "modulate:a", 1f, .15f).From(.35f);
            }
        }
        for (int i = 0; i < SlotCount && i < _nodes.Count; i++) {
            bool pinned = i == _pinned;
            bool hot = i == index || i == preview;
            bool learned = TalentTree.Rank(_info, _nodes[i].Id) > 0;
            var slot = _slots[i];
            var orbit = slot.GetNode<Control>("Orbit");
            var mark = slot.GetNode<Control>("Mark");
            var wash = slot.GetNode<Control>("Wash");
            Color ink = pinned || learned ? ImprintInk : hot ? PreviewInk : new Color("d2dde0");
            mark.SelfModulate = ink;
            orbit.Modulate = ink with { A = hot ? .95f : learned ? .7f : .32f };
            var target = ink with { A = pinned ? 1f : i == preview ? .55f : hot ? .3f : 0f };
            float angle = hot ? Mathf.Pi / 4f : 0f;
            var scale = Vector2.One * (pinned || i == preview ? 1.12f : 1f);
            _responses[i]?.Kill();
            if (!animate) { orbit.Rotation = angle; mark.Scale = scale; wash.Modulate = target; continue; }
            var tween = _responses[i] = CreateTween().SetParallel().SetTrans(Tween.TransitionType.Quart).SetEase(Tween.EaseType.Out);
            tween.TweenProperty(orbit, "rotation", angle, .26f);
            tween.TweenProperty(mark, "scale", scale, .19f);
            tween.TweenProperty(wash, "modulate", target, .16f);
        }
    }

    private void Commit() {
        if (_withdrawing || _pinned < 0 || CommitButton.Disabled) return;
        var node = _nodes[_pinned];
        _awaitRank = TalentTree.Rank(_info, node.Id);
        _awaitIndex = _pinned;
        CommitButton.Disabled = true;
        _purchase?.Invoke(node.Id);
    }

    private void PlayTransfer(int i) {
        var slot = _slots[i];
        _transfer = CreateTween().SetTrans(Tween.TransitionType.Quart).SetEase(Tween.EaseType.Out);
        _transfer.TweenProperty(slot, "scale", Vector2.One * 1.06f, .12f);
        _transfer.Parallel().TweenProperty(Balance, "scale", Vector2.One * 1.18f, .12f);
        _transfer.TweenProperty(slot, "scale", Vector2.One, .28f);
        _transfer.Parallel().TweenProperty(Balance, "scale", Vector2.One, .28f);
    }

    private void StopMotion() {
        _entry?.Kill(); _transfer?.Kill(); _textIn?.Kill(); _press?.Kill();
        foreach (var tween in _responses) tween?.Kill();
        Portrait.Scale = Balance.Scale = CommitButton.Scale = Vector2.One;
        Portrait.Modulate = Colors.White;
        foreach (var slot in _slots) {
            slot.Scale = Vector2.One;
            slot.Modulate = Colors.White;
        }
    }
}
