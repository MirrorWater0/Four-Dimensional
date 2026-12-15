using System;
using System.Linq;
using System.Collections.Generic;
using Godot;

// The archive stays mounted underneath. Only the replay viewport and its Battle are disposed on exit.
public partial class BattleReplayViewer : CanvasLayer {
    private sealed record Encounter(string Id, string Title);
    private Encounter[] _playlist;
    private int _current;
    private Control _transport;
    private PanelContainer _bar;
    private ColorRect _end;
    private Label _location, _status, _heading, _detail;
    private Button _pause, _restart, _leave, _next, _back;
    private OptionButton _picker;
    private Button _autoPlay, _endAutoPlay;
    private Timer _advanceDelay;
    private bool _autoAdvance;
    private static readonly Texture2D PauseIcon = GD.Load<Texture2D>("res://battle/Replay/icons/pause.svg");
    private static readonly Texture2D ResumeIcon = GD.Load<Texture2D>("res://battle/Replay/icons/resume.svg");
    private SubViewport _stage;
    private Battle _battle;
    private Control _previousFocus;
    private bool _closing;

    private readonly List<CanvasItem> _archiveItems = new();
    private StartInterface _coveredTitle;
    private ProcessModeEnum _titleProcessMode;

    private void HideCoveredScreens() {
        // Leave the archive mounted (selection and scroll position survive the replay).
        if (GetParent() is GameStatistics archive) {
            foreach (Node child in archive.GetChildren()) {
                if (child is not CanvasItem { Visible: true } item) continue;
                _archiveItems.Add(item);
                item.Hide();
            }
        }
        var scene = GetTree().CurrentScene;
        var title = scene as StartInterface ?? scene?.GetNodeOrNull<StartInterface>("SceneHolder/StartInterface");
        if (title?.Visible != true) return;
        _coveredTitle = title;
        _titleProcessMode = title.ProcessMode;
        title.Hide();
        title.ProcessMode = ProcessModeEnum.Disabled;
    }

    private void RestoreCoveredScreens() {
        if (IsInstanceValid(_coveredTitle)) {
            _coveredTitle.ProcessMode = _titleProcessMode;
            _coveredTitle.Show();
            _coveredTitle = null;
        }
        foreach (var item in _archiveItems)
            if (IsInstanceValid(item)) item.Show();
        _archiveItems.Clear();
    }

    public static void Open(Node parent, RunHistoryRecord run, LevelNodeCompletionRecord selected, Func<LevelNode.LevelType,string> typeLabel) {
        if (run?.NodeRecords == null || selected?.BattleReplayIds?.Count is not > 0 || parent.GetNodeOrNull("BattleReplayViewer") != null) return;
        var entries = run.NodeRecords.Where(n => n?.BattleReplayIds?.Count > 0)
            .OrderBy(n => n.MapLevel).ThenBy(n => n.CompletionOrder)
            .SelectMany(n => n.BattleReplayIds.Select((id, i) => new Encounter(id,
                $"区域 {n.MapLevel + 1} · #{n.CompletionOrder} {typeLabel(n.NodeType)}" +
                (n.BattleReplayIds.Count > 1 ? $" · 第 {i + 1} 场" : ""))))
            .Where(e => !string.IsNullOrWhiteSpace(e.Id)).ToArray();
        int start = Array.FindIndex(entries, e => selected.BattleReplayIds.Contains(e.Id));
        if (start < 0) return;
        parent.AddChild(new BattleReplayViewer { Name = "BattleReplayViewer", _playlist = entries, _current = start,
            _previousFocus = parent.GetViewport().GuiGetFocusOwner() });
    }

    public override void _Ready() {
        HideCoveredScreens();
        Layer = 250;
        ProcessMode = ProcessModeEnum.Always;
        var surface = new ColorRect { Color = Colors.Black, MouseFilter = Control.MouseFilterEnum.Stop };
        AddChild(surface);
        surface.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        // A TextureRect does not forward input. All playback commands come from the recorded stream.
        _stage = new SubViewport { Size = new Vector2I(1920, 1080), Disable3D = true,
            World2D = new World2D(), GuiDisableInput = true, RenderTargetUpdateMode = SubViewport.UpdateMode.Always };
        surface.AddChild(_stage);
        var screen = new TextureRect { Texture = _stage.GetTexture(), MouseFilter = Control.MouseFilterEnum.Ignore,
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered };
        surface.AddChild(screen);
        screen.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        _transport = GD.Load<PackedScene>("res://battle/Replay/ReplayTransport.tscn").Instantiate<Control>();
        surface.AddChild(_transport);
        _bar = _transport.GetNode<PanelContainer>("Bar");
        _end = _transport.GetNode<ColorRect>("%End");
        _location = _transport.GetNode<Label>("%Location");
        _status = _transport.GetNode<Label>("%Status");
        _heading = _transport.GetNode<Label>("%Heading");
        _detail = _transport.GetNode<Label>("%Detail");
        _pause = _transport.GetNode<Button>("%Pause");
        _back = _transport.GetNode<Button>("%Back");
        _restart = _transport.GetNode<Button>("%Restart");
        _leave = _transport.GetNode<Button>("%Leave");
        _next = _transport.GetNode<Button>("%Next");
        _autoPlay = _transport.GetNode<Button>("%AutoPlay");
        _endAutoPlay = _transport.GetNode<Button>("%EndAutoPlay");
        _advanceDelay = _transport.GetNode<Timer>("%AdvanceDelay");
        _autoPlay.Toggled += SetAutoAdvance;
        _endAutoPlay.Toggled += SetAutoAdvance;
        _advanceDelay.Timeout += () => { if (CanAutoAdvance()) PlayEncounter(_current + 1); };
        BindPileInspector(screen);
        BindReplayTiming();
        _picker = _transport.GetNode<OptionButton>("%Picker");
        for (int i = 0; i < _playlist.Length; i++) _picker.AddItem(_playlist[i].Title);
        _picker.FitToLongestItem = false;
        _picker.Visible = _playlist.Length > 1;
        _picker.ItemSelected += index => PlayEncounter((int)index);
        _pause.Pressed += () => {
            if (_battle == null || _battle.ReplayStopped) return;
            _battle.ReplayInputPaused = !_battle.ReplayInputPaused;
            _pause.Icon = _battle.ReplayInputPaused ? ResumeIcon : PauseIcon;
            _pause.TooltipText = _battle.ReplayInputPaused ? "继续指令" : "暂停指令";
        };
        _back.Pressed += CloseViewer;
        _leave.Pressed += CloseViewer;
        _restart.Pressed += () => PlayEncounter(_current);
        _next.Pressed += () => PlayEncounter(_current + 1);
        PlayEncounter(_current);
    }

    private void BindReplayTiming() {
        UserSettings.EnsureLoaded();
        var operations = _transport.GetNode<Button>("%ShowOperations");
        operations.SetPressedNoSignal(UserSettings.ShowReplayOperations);
        void Label(bool enabled) => operations.Text = enabled ? "操作过程：开" : "操作过程：关";
        Label(UserSettings.ShowReplayOperations);
        operations.Toggled += enabled => {
            UserSettings.SetShowReplayOperations(enabled); Label(enabled);
            if (!enabled) _battle?.CharacterControl?.EndReplayPreview();
        };
        _transport.GetNode<SpinBox>("%ResultSpeed").ValueChanged += value => { if (_battle != null) _battle.ReplayPace = value; };
        var row = _transport.GetNode<HBoxContainer>("%TimingRow");
        _transport.GetNode<Button>("%TimingToggle").Toggled += visible => row.Visible = visible;
        var first = _transport.GetNode<SpinBox>("%FirstDelay");
        var interval = _transport.GetNode<SpinBox>("%CommandInterval");
        var pileDelay = _transport.GetNode<SpinBox>("%PileSelectionDelay");
        first.MaxValue = interval.MaxValue = pileDelay.MaxValue = UserSettings.MaxReplayCommandDelay;
        first.Value = UserSettings.ReplayFirstCommandDelay;
        interval.Value = UserSettings.ReplayCommandInterval;
        pileDelay.Value = UserSettings.ReplayPileSelectionDelay;
        first.ValueChanged += value => UserSettings.SetReplayTiming(value, interval.Value);
        interval.ValueChanged += value => UserSettings.SetReplayTiming(first.Value, value);
        pileDelay.ValueChanged += UserSettings.SetReplayPileSelectionDelay;
    }

    private bool CanAutoAdvance() => !_closing && !ViewingPile && _autoAdvance && _end.Visible && _battle?.ReplayVerified == true && _current + 1 < _playlist.Length;

    private void SetAutoAdvance(bool enabled) {
        _autoAdvance = enabled;
        foreach (var button in new[] { _autoPlay, _endAutoPlay }) {
            button.SetPressedNoSignal(enabled);
            button.Text = enabled ? "自动连播：开" : "自动连播：关";
        }
        UpdateAdvanceDelay();
    }

    private void UpdateAdvanceDelay() {
        _advanceDelay.Stop();
        if (CanAutoAdvance()) _advanceDelay.Start();
    }

    private void PlayEncounter(int index) {
        if (_closing || index < 0 || index >= _playlist.Length) return;
        ReleaseBattle();
        _current = index;
        var entry = _playlist[index];
        _end.Hide(); _bar.Show();
        _location.Text = entry.Title;
        _location.Visible = !_picker.Visible;
        _picker.Select(index);
        _pause.Icon = PauseIcon;
        _pause.TooltipText = "暂停指令";
        _back.GrabFocus();
        try {
            var data = BattleReplayStore.Load(entry.Id);
            var battle = LevelNode.BattleScene.Instantiate<Battle>();
            _battle = battle;
            battle.OpenBattleReplay(data);
            battle.ReplayPace = _transport.GetNode<SpinBox>("%ResultSpeed").Value;
            battle.AddChild(GD.Load<PackedScene>("res://ScreenEffectOverlay.tscn").Instantiate<ScreenEffectOverlay>());
            battle.AddChild(GD.Load<PackedScene>("res://battle/Replay/ReplayInventoryHud.tscn").Instantiate<ReplayInventoryHud>());
            battle.ReplayNotice = text => {
                if (_closing || _battle != battle) return;
                if (battle.ReplayStopped) ShowEndActions(battle.ReplayVerified ? "回放结束" : "回放中止",
                    battle.ReplayVerified ? entry.Title + " · 结算一致" : text);
                else _status.Text = text;
            };
            _status.Text = $"战斗回放 · 共 {data.Actions.Count} 个战斗动作";
            _stage.AddChild(battle);
        } catch (Exception ex) {
            ReleaseBattle();
            ShowEndActions("无法播放本场", ex.Message);
        }
    }

    private void ShowEndActions(string heading, string detail) {
        _bar.Hide();
        _heading.Text = heading;
        _detail.Text = detail;
        _restart.TooltipText = "从开局重新播放本场战斗";
        _next.Disabled = _current + 1 >= _playlist.Length;
        _next.TooltipText = _next.Disabled ? "已是本局最后一场战斗" : "播放：" + _playlist[_current + 1].Title;
        _next.MouseDefaultCursorShape = _next.Disabled ? Control.CursorShape.Arrow : Control.CursorShape.PointingHand;
        _endAutoPlay.Visible = !_next.Disabled && _battle?.ReplayVerified == true;
        _end.Visible = !ViewingPile;
        if (!ViewingPile) _restart.GrabFocus();
        UpdateAdvanceDelay();
    }

    public override void _Input(InputEvent e) {
        if (ViewingPile && e is InputEventMouseButton { ButtonIndex: MouseButton.Right, Pressed: true }) {
            GetViewport().SetInputAsHandled(); _battle.CharacterControl.CloseViewedReplayPile(); return;
        }
        if (e is InputEventKey { Keycode: Key.Escape, Pressed: true, Echo: false }) {
            GetViewport().SetInputAsHandled();
            if (ViewingPile) _battle.CharacterControl.CloseViewedReplayPile(); else CloseViewer();
        }
    }
    private void ReleaseBattle() {
        if (ViewingPile) _battle.CharacterControl.ReturnReplayPile();
        if (GodotObject.IsInstanceValid(_advanceDelay)) _advanceDelay.Stop();
        if (_battle != null && GodotObject.IsInstanceValid(_battle)) {
            _battle.CloseHistoryPlayback();
            if (_battle.IsInsideTree()) { _battle.GetParent().RemoveChild(_battle); _battle.QueueFree(); }
            else _battle.Free();
        }
        _battle = null;
    }
    private void CloseViewer() {
        if (_closing) return;
        _closing = true; ReleaseBattle(); RestoreCoveredScreens(); QueueFree();
        if (_previousFocus != null && GodotObject.IsInstanceValid(_previousFocus) && _previousFocus.IsVisibleInTree()) _previousFocus.GrabFocus();
    }
    public override void _ExitTree() { _closing = true; ReleaseBattle(); RestoreCoveredScreens(); }
}
