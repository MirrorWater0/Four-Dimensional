using System;
using System.Collections.Generic;
using Godot;

public partial class GameStatistics {
    private readonly List<Button> _archiveButtons = new();
    private Tween _archiveChromeTween;
    private const string ArchiveContentPath = "CenterPanel/Detail/Scroll/Content";

    private static string FormatArchiveDuration(long seconds) {
        seconds = Math.Max(0, seconds);
        return $"{seconds / 3600:00}:{seconds / 60 % 60:00}:{seconds % 60:00}";
    }

    private void LocalizeArchiveChrome() {
        GetNode<Label>("CenterPanel/Footer").Text = I18n.Tr("ui.archive.footer", "悬停查看详情 · 右键技能查看卡牌");
        GetNode<Label>(ArchiveContentPath + "/NodeSection/NodeMargin/NodeVBox/NodeTitle").Text = I18n.Tr("ui.archive.route", "01 / 行进路线");
        RelicTitleLabel.Text = I18n.Tr("ui.archive.relics", "02 / 遗物收藏");
        CharacterSelectHeaderLabel.Text = I18n.Tr("ui.archive.characters", "03 / 角色与技能");
        ExitButton.Text = I18n.Tr("ui.archive.back", "返回  ↗");
        PreviousHistoryButton.TooltipText = I18n.Tr("ui.archive.previous", "上一条记录");
        NextHistoryButton.TooltipText = I18n.Tr("ui.archive.next", "下一条记录");
    }

    private void BuildArchiveDirectory() {
        var list = GetNode<VBoxContainer>("CenterPanel/Sidebar/HistoryScroll/HistoryList");
        ClearChildren(list);
        GetNode<VoyageScroll>("CenterPanel/Sidebar/HistoryScroll").ResetScroll();
        _archiveButtons.Clear();
        var records = GetHistoryRecords();
        GetNode<Label>("CenterPanel/Sidebar/Count").Text = I18n.Format("ui.archive.count", "共 {count} 次航行 · 最近优先", ("count", records.Count));
        if (records.Count == 0) return;
        for (int index = records.Count - 1; index >= 0; index--) {
            var record = records[index];
            string run = I18n.Format("ui.archive.run", "航行 {number}", ("number", record.RunIndex.ToString("000")));
            var accent = OutcomeColor(record);
            var button = new Button {
                Name = "Run_" + index, ToggleMode = true, AccessibilityName = $"{run} · {OutcomeText(record)}",
                CustomMinimumSize = new Vector2(0f, 81f), MouseDefaultCursorShape = Control.CursorShape.PointingHand,
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            };
            var selected = new StyleBoxFlat {
                BgColor = accent with { A = 0.08f }, BorderColor = accent, BorderWidthLeft = 2,
            };
            button.AddThemeStyleboxOverride("pressed", selected);
            button.AddThemeStyleboxOverride("hover_pressed", selected);
            button.SetMeta("history_index", index);
            int captured = index;
            button.Pressed += () => SelectArchiveRecord(captured);
            ArchiveLabel(button, run, new Rect2(20, 8, 166, 32), 19, Ink);
            ArchiveLabel(button, OutcomeText(record), new Rect2(176, 8, 106, 32), 18, accent)
                .HorizontalAlignment = HorizontalAlignment.Right;
            ArchiveLabel(button, FormatArchiveDuration(record.SessionPlaySeconds), new Rect2(20, 43, 135, 28), 16, Silver, true);
            string level = I18n.Tr("ui.archive.difficulty", "难度") + "  " + record.Difficulty.ToString("00");
            ArchiveLabel(button, level, new Rect2(155, 42, 127, 28), 14, Silver)
                .HorizontalAlignment = HorizontalAlignment.Right;
            list.AddChild(button);
            _archiveButtons.Add(button);
        }
    }

    private void RefreshArchiveSelection() {
        if (Overview.GetNodeOrNull<Label>("CurrentNodes") is { } currentNodes)
            currentNodes.Text = _selectedHistoryIndex >= _archiveButtons.Count - TrendLimit
                ? _currentRecord?.NodesVisited.ToString() ?? "" : "";
        foreach (var button in _archiveButtons) {
            int index = button.GetMeta("history_index").AsInt32();
            bool current = index == _selectedHistoryIndex;
            button.SetPressedNoSignal(current);
            button.SelfModulate = current ? Colors.White : Colors.White with { A = 0.5f };
            foreach (Control label in button.GetChildren())
                label.Modulate = Colors.White with { A = current ? 1f : 0.77f };
            if (_archiveButtons.Count - index > TrendLimit) continue;
            var item = Overview.GetNode<Button>("Trend_" + index);
            item.GetNode<Control>("Marker").Visible = current;
            item.GetNode<Control>("Bar").Modulate = Colors.White with { A = current ? 1f : 0.64f };
        }
    }

    private void RefreshArchiveChrome() {
        RefreshArchiveSelection();
        bool hasRecord = _currentRecord != null;
        var title = Detail.GetNode<Label>("RecordTitle");
        var outcome = Detail.GetNode<Label>("Outcome");
        var accent = hasRecord ? OutcomeColor(_currentRecord) : Silver;
        title.Text = hasRecord
            ? I18n.Format("ui.archive.record", "航行档案 / {number}", ("number", _currentRecord.RunIndex.ToString("000")))
            : I18n.Tr("ui.statistics.no_records", "暂无记录");
        if (_currentRecord?.EndedAtUtcTicks is long ticks && ticks > 0 && ticks <= DateTime.MaxValue.Ticks)
            title.Text += "      ·      " + new DateTime(ticks, DateTimeKind.Utc).ToLocalTime().ToString("yyyy.MM.dd");
        outcome.Text = hasRecord ? OutcomeText(_currentRecord) : I18n.Tr("ui.archive.empty_title", "旅程尚未写下");
        outcome.AddThemeFontSizeOverride("font_size", hasRecord ? 64 : 35);
        outcome.AddThemeColorOverride("font_color", Ink);
        Detail.GetNode<ColorRect>("OutcomeRule").Color = accent;
        Detail.GetNode<Control>("Scroll").Visible = hasRecord;
        GetNode<Label>("CenterPanel/Footer").Visible = hasRecord;
        RefreshPortraits(accent);
        GetNode<Label>("CenterPanel/Sidebar/PageIndex").Text = hasRecord
            ? $"{_selectedHistoryIndex + 1:00}  /  {GetHistoryRecords().Count:00}" : "— / —";
        foreach (string section in new[] { "NodeSection", "RelicSection", "SkillSection" })
            GetNode<Control>(ArchiveContentPath + "/" + section).Visible = hasRecord;
        Detail.GetNode<VoyageScroll>("Scroll").ResetScroll();
        NodeRows.GetParent<VoyageScroll>().ResetScroll();
        CallDeferred(nameof(RevealSelectedArchive));
    }

    private void RevealSelectedArchive() {
        foreach (var button in _archiveButtons) {
            if (GodotObject.IsInstanceValid(button) && button.ButtonPressed) {
                GetNode<ScrollContainer>("CenterPanel/Sidebar/HistoryScroll").EnsureControlVisible(button);
                break;
            }
        }
    }

    private static readonly Shader PortraitShader = GD.Load<Shader>("res://BeginGame/Statistics/ArchivePortrait.gdshader");

    private static (string File, Vector2 Focus) PortraitFor(string name) {
        return name?.ToLowerInvariant() switch {
            "回声" or "echo" => ("Echo", new Vector2(0.55f, 0.34f)),
            "卡西娅" or "kasiya" => ("Kasiya", new Vector2(0.55f, 0.28f)),
            "玛瑞娅" or "mariya" => ("Mariya", new Vector2(0.45f, 0.32f)),
            "夜莺" or "nightingale" => ("Nightingale", new Vector2(0.53f, 0.34f)),
            _ => (null, new Vector2(0.50f, 0.37f)),
        };
    }

    private void RefreshPortraits(Color accent) {
        var panel = Detail.GetNode<Control>("Portraits");
        ClearChildren(panel);
        var party = GetCharacterRecords();
        int count = Math.Clamp(party.Count, 1, 4);
        float width = (panel.Size.X - 56f) / count;
        for (int index = 0; index < count; index++) {
            string name = party.Count > 0 ? party[index].CharacterName : null;
            var (file, focus) = PortraitFor(name);
            string path = file != null ? $"res://asset/UI/CharacterSelect/{file}Select.png" : "res://asset/CardPicture/Status/DazeStatus.jpg";
            var material = new ShaderMaterial { Shader = PortraitShader };
            material.SetShaderParameter("focus", focus);
            material.SetShaderParameter("reveal", 0f);
            material.SetShaderParameter("emphasis", 0f);
            material.SetShaderParameter("accent", accent);
            material.SetShaderParameter("strip_width", width);
            material.SetShaderParameter("illustration", file == null);
            material.SetShaderParameter("phase", index * 1.4f);
            var portrait = new TextureRect {
                Name = "Portrait_" + index, Texture = GD.Load<Texture2D>(path), Material = material,
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, MouseFilter = Control.MouseFilterEnum.Ignore,
                Position = new Vector2(index * width, 0), Size = new Vector2(width + 56f, panel.Size.Y),
            };
            panel.AddChild(portrait);
            double delay = _isSwitchingHistoryPage ? 0.055 * index : 0.15 + 0.105 * index;
            var tween = portrait.CreateTween().SetParallel().SetEase(Tween.EaseType.Out).SetTrans(Tween.TransitionType.Cubic);
            tween.TweenProperty(material, "shader_parameter/reveal", 1f, 0.65).From(0f).SetDelay(delay);
            if (party.Count == 0) continue;

            int slot = index;
            var select = new Button {
                Name = "Member_" + index, Flat = true, Position = new Vector2(index * width + 28, 0),
                Size = new Vector2(width, panel.Size.Y), MouseDefaultCursorShape = Control.CursorShape.PointingHand,
                TooltipText = I18n.Format("ui.archive.party", "{name} · 角色与技能", ("name", name ?? string.Empty)),
            };
            foreach (string state in new[] { "normal", "hover", "pressed" })
                select.AddThemeStyleboxOverride(state, new StyleBoxEmpty());
            panel.AddChild(select);
            var caption = ArchiveLabel(select, name, new Rect2(0, 154, width, 38), 17, Colors.White);
            caption.HorizontalAlignment = HorizontalAlignment.Center;
            FadeArchiveItem(tween, caption, delay + 0.10, 0.28);
            Tween hover = null;
            void Highlight(float amount) {
                hover?.Kill();
                hover = select.CreateTween().SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
                hover.TweenProperty(material, "shader_parameter/emphasis", amount, 0.24);
            }
            select.MouseEntered += () => Highlight(1f);
            select.MouseExited += () => Highlight(0f);
            select.Pressed += () => {
                if (_isSwitchingHistoryPage) return;
                SelectCharacter(slot);
                var section = VisualContent.GetNode<Control>("SkillSection");
                Detail.GetNode<VoyageScroll>("Scroll").GlideTo(section.Position.Y);
            };
        }
    }

    private void AnimateArchiveChrome(bool opening) {
        _archiveChromeTween?.Kill();
        _archiveChromeTween = CreateTween().SetParallel(true).SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
        foreach (string path in new[] { "FlowCurves", "SeedCopyButton", "ExitButton", "PreviousHistoryButton", "NextHistoryButton" }) {
            var control = GetNode<Control>(path);
            float opacity = path == "FlowCurves" ? 0.13f : 1f;
            if (opening) control.Modulate = control.Modulate with { A = 0f };
            _archiveChromeTween.TweenProperty(control, "modulate:a", opening ? opacity : 0f, opening ? 0.35f : 0.14f);
        }
    }
}
