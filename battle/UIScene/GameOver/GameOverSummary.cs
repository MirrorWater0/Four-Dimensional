using System;
using System.Linq;
using Godot;

public partial class GameOverSummary : CanvasLayer {
    private enum Page { Party, Route, Loot }

    private static readonly PackedScene SummaryScene = GD.Load<PackedScene>(
        "res://battle/UIScene/GameOver/GameOverSummary.tscn");
    private static readonly Color Muted = VoyagePalette.Muted;
    private static readonly Color Silver = VoyagePalette.Silver;
    private TextureRect Artwork => field ??= GetNode<TextureRect>("%Artwork");
    private Button ReturnButton => field ??= GetNode<Button>("%ReturnButton");
    private Button Seed => field ??= GetNode<Button>("%Seed");
    private HBoxContainer Tabs => field ??= GetNode<HBoxContainer>("%Tabs");
    private HBoxContainer Stats => field ??= GetNode<HBoxContainer>("%Stats");
    private VBoxContainer Entries => field ??= GetNode<VBoxContainer>("%Entries");
    private VoyageScroll Scroll => field ??= GetNode<VoyageScroll>("%Scroll");
    private RunHistoryRecord _record;
    private bool _abandoned;
    private Color _accent;
    private Tween _intro;
    private Tween _artTween;
    private Tween _pageTween;

    public static GameOverSummary Show(Node caller, bool abandoned = false) {
        var root = caller?.GetTree()?.Root;
        if (root == null || SummaryScene == null)
            return null;

        var summary = root.GetNodeOrNull<GameOverSummary>("GameOverSummary");
        if (summary == null || summary.IsQueuedForDeletion()) {
            summary = SummaryScene.Instantiate<GameOverSummary>();
            summary.Name = "GameOverSummary";
            root.AddChild(summary);
        }
        // Abandonment only changes this report, not the saved win/loss record.
        summary._abandoned = abandoned;
        summary.CallDeferred(nameof(Open));
        return summary;
    }

    public override void _Ready() {
        Visible = false;
        GetNode<Label>("%Title").Text = I18n.Tr("ui.game_over.title", "航行结算");
        GetNode<Label>("%DurationCaption").Text = I18n.Tr("ui.archive.duration", "航行时长");
        ReturnButton.Text = I18n.Tr("ui.game_over.return_to_title", "返回标题") + "    ↗";
        ReturnButton.Pressed += ReturnToTitle;
        Seed.TooltipText = I18n.Tr("ui.game_over.copy", "复制种子");
        Seed.Pressed += CopySeed;
        Seed.MouseExited += RefreshSeed;
        Seed.FocusExited += RefreshSeed;
        AddTab(Page.Party, "pawns", I18n.Tr("ui.game_over.party", "队伍"));
        AddTab(Page.Route, "flag_triangle", I18n.Tr("ui.game_over.route", "路线"));
        AddTab(Page.Loot, "pouch", I18n.Tr("ui.game_over.loot", "战利品"));
    }

    public void Open() {
        _record = GameInfo.GetLatestRunHistoryRecord();
        bool victory = _record?.Victory == true;
        bool completed = _record != null && !_abandoned;
        _accent = !completed ? Silver : victory ? VoyagePalette.Victory : VoyagePalette.Defeat;
        GetNode<ColorRect>("Screen/Field").Color = completed
            ? new Color("a4adb5") : new Color(0.36f, 0.38f, 0.41f);
        GetNode<Control>("Screen/Orbit").Visible = completed;
        GetNode<Control>("Screen/Prism").Visible = completed;
        var mark = GetNode<Label>("%Mark");
        mark.Text = _record == null ? "NO RECORD" : _abandoned ? "WITHDRAWN" : victory ? "VICTORY" : "DEFEAT";
        mark.Modulate = _accent;
        GetNode<ColorRect>("%Accent").Color = _accent;
        GetNode<Label>("%Result").Text = _record == null ? I18n.Tr("ui.statistics.no_records", "暂无记录")
            : _abandoned ? I18n.Tr("ui.game_over.withdrawn", "中止航行")
            : victory ? I18n.Tr("ui.common.victory", "胜利") : I18n.Tr("ui.common.defeat", "战败");
        GetNode<Label>("%Voyage").Text = _record == null ? string.Empty
            : I18n.Format("ui.archive.run", "航行 {number}", ("number", _record.RunIndex.ToString("D3")))
                + "     /     " + I18n.Format("ui.common.difficulty_value", "难度 {value}", ("value", _record.Difficulty.ToString()));
        GetNode<Label>("%Time").Text = _record == null ? "--:--" : FormatDuration(_record.SessionPlaySeconds);
        Seed.Visible = _record != null;
        RefreshSeed();
        _intro?.Kill();
        _intro = Motion(this);
        ClearRows(Stats);
        AddStat(I18n.Tr("ui.archive.nodes", "经过节点"), _record?.NodesVisited);
        AddStat(I18n.Tr("ui.archive.enemies", "击败敌人"), _record?.EnemiesDefeated);
        AddStat(I18n.Tr("ui.archive.elites", "击败精英"), _record?.EliteDefeated);
        AddStat(I18n.Tr("ui.game_over.bosses", "击败首领"), _record?.BossDefeated);
        AddStat(I18n.Tr("ui.archive.coins", "获得电力币"), _record?.ElectricityCoinGained);
        ShowPortrait(_record?.CharacterSkillRecords?.FirstOrDefault(c => c != null)?.CharacterName, opening: true);
        ShowPage(Page.Party, opening: true);
        Visible = true;
        PlayIntro();
    }

    private static Tween Motion(Node owner) => owner.CreateTween().SetParallel().SetIgnoreTimeScale(true)
        .SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);

    private static void FadeIn(Tween tween, CanvasItem item, double delay, double duration = 0.32) {
        item.Modulate = item.Modulate with { A = 0f };
        tween.TweenProperty(item, "modulate:a", 1f, duration).SetDelay(delay);
    }

    private void PlayIntro() {
        var outcome = GetNode<Control>("Screen/Outcome");
        var report = GetNode<Control>("Screen/Report");
        var rule = report.GetNode<Control>("TopRule");
        var accent = GetNode<Control>("%Accent");
        FadeIn(_intro, GetNode<Control>("Screen"), 0, 0.22);
        FadeIn(_intro, outcome, 0.17, 0.44);
        _intro.TweenProperty(outcome, "offset_left", 72f, 0.64).From(-46f).SetDelay(0.17);
        _intro.TweenProperty(outcome, "offset_right", 0f, 0.64).From(-118f).SetDelay(0.17);
        FadeIn(_intro, GetNode<Label>("%Voyage"), 0.55);
        FadeIn(_intro, accent, 0.43, 0.12);
        _intro.TweenProperty(accent, "scale:x", 1f, 0.51).From(0f).SetDelay(0.43);
        FadeIn(_intro, report, 0.25, 0.44);
        _intro.TweenProperty(report, "offset_left", 0f, 0.58).From(80f).SetDelay(0.25);
        _intro.TweenProperty(report, "offset_right", -72f, 0.58).From(8f).SetDelay(0.25);
        FadeIn(_intro, rule, 0.31, 0.12);
        _intro.TweenProperty(rule, "scale:x", 1f, 0.65).From(0f).SetDelay(0.31);
        FadeIn(_intro, Tabs, 0.52);
        FadeIn(_intro, report.GetNode<Control>("Footer"), 0.56);
    }

    private static PlayerCharacterKey? ResolveCharacter(string name) {
        if (Enum.TryParse<PlayerCharacterKey>(name, true, out var key) && Enum.IsDefined(key))
            return key;
        return name switch {
            "回声" => PlayerCharacterKey.Echo,
            "卡西娅" => PlayerCharacterKey.Kasiya,
            "玛瑞娅" => PlayerCharacterKey.Mariya,
            "夜莺" => PlayerCharacterKey.Nightingale,
            _ => null,
        };
    }

    private void ShowPortrait(string name, bool opening = false) {
        string image = ResolveCharacter(name) switch {
            PlayerCharacterKey.Echo => "Echo/FinalResonance.png",
            PlayerCharacterKey.Kasiya => "Kasiya/Purification.jpg",
            PlayerCharacterKey.Mariya => "Mariya/HolyOfHolies.jpg",
            PlayerCharacterKey.Nightingale => "Nightingale/WardGift.jpg",
            _ => "Status/DazeStatus.jpg",
        };
        string path = "res://asset/CardPicture/" + image;
        var previous = GetNode<TextureRect>("%PreviousArtwork");
        if (!opening && Artwork.Texture?.ResourcePath == path)
            return;
        _artTween?.Kill();
        previous.Visible = !opening && Artwork.Texture != null;
        previous.Texture = previous.Visible ? Artwork.Texture : null;
        Artwork.Texture = GD.Load<Texture2D>(path);
        var material = (ShaderMaterial)Artwork.Material;
        material.SetShaderParameter("accent", _accent);
        material.SetShaderParameter("drift", _abandoned ? 0.45f : _record?.Victory == true ? 1f : -0.78f);
        material.SetShaderParameter("reveal", 0f);
        material.SetShaderParameter("zoom", opening ? 0.18f : 0.08f);
        _artTween = Motion(Artwork);
        _artTween.TweenProperty(material, "shader_parameter/reveal", 1f, opening ? 0.93 : 0.52)
            .SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.InOut);
        _artTween.TweenProperty(material, "shader_parameter/zoom", 0f, opening ? 1.7 : 0.82);
        _artTween.Finished += () => {
            previous.Visible = false;
            previous.Texture = null;
        };
    }

    private void AddStat(string caption, int? value) {
        var column = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        var number = Text(value?.ToString() ?? "–", 46, _accent);
        number.AddThemeFontOverride("font", GetNode<Label>("%Time").GetThemeFont("font"));
        column.AddChild(number);
        var label = Text(caption, 17, Muted);
        label.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        column.AddChild(label);
        Stats.AddChild(column);
        double delay = 0.38 + column.GetIndex() * 0.07;
        FadeIn(_intro, column, delay);
        if (value is int target && target != 0) {
            number.Text = "0";
            _intro.TweenMethod(Callable.From<double>(progress => {
                string text = ((int)Math.Round(target * progress)).ToString();
                if (number.Text != text) number.Text = text;
            }), 0.0, 1.0, 0.86).SetDelay(delay).SetTrans(Tween.TransitionType.Quad);
        }
    }

    private static Texture2D Icon(string id) => GD.Load<Texture2D>(
        $"res://asset/third_party/kenney_board_game_icons/Vector/Icons/{id}.svg");

    private void AddTab(Page page, string icon, string caption) {
        var button = new Button {
            Name = page.ToString(), Text = caption, Icon = Icon(icon), ExpandIcon = true,
            Alignment = HorizontalAlignment.Left, MouseDefaultCursorShape = Control.CursorShape.PointingHand,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
        };
        button.AddThemeConstantOverride("icon_max_width", 26);
        button.AddThemeConstantOverride("h_separation", 16);
        button.AddThemeColorOverride("icon_normal_color", Muted);
        button.Pressed += () => ShowPage(page);
        Tabs.AddChild(button);
    }

    private void ShowPage(Page page, bool opening = false) {
        _pageTween?.Kill();
        foreach (Button tab in Tabs.GetChildren()) {
            tab.Disabled = tab.GetIndex() == (int)page;
            tab.AddThemeColorOverride("font_disabled_color", _accent);
            tab.AddThemeColorOverride("icon_disabled_color", _accent);
            tab.AddThemeStyleboxOverride("disabled", new StyleBoxFlat {
                BgColor = Colors.Transparent, BorderWidthBottom = 2, BorderColor = _accent,
            });
        }
        ClearRows(Entries);
        Scroll.ResetScroll();
        if (_record == null) {
            Entries.AddChild(Text(I18n.Tr("ui.statistics.no_records", "暂无记录"), 20, Muted));
            return;
        }
        switch (page) {
            case Page.Party: BuildParty(); break;
            case Page.Route: BuildRoute(); break;
            case Page.Loot: BuildLoot(); break;
        }
        _pageTween = Motion(Entries);
        int index = 0;
        foreach (Control item in Entries.GetChildren()) {
            if (!item.Visible) continue;
            if (index >= 8) break;
            double delay = (opening ? 0.60 : 0) + index++ * (opening ? 0.079 : 0.038);
            FadeIn(_pageTween, item, delay, 0.27);
            // Slide the contents, keeping the container-managed hit area in place.
            if (item is Button button && button.GetChild(0) is HBoxContainer row)
                _pageTween.TweenProperty(row, "position:x", row.Position.X, 0.39)
                    .From(row.Position.X + 72f).SetDelay(delay);
        }
    }

    private void BuildParty() {
        var members = (_record.CharacterSkillRecords ?? []).Where(c => c != null).ToArray();
        if (members.Length == 0) {
            Entries.AddChild(Text(I18n.Tr("ui.statistics.no_characters", "暂无角色"), 20, Muted));
            return;
        }
        int total = 0;
        foreach (var member in members) {
            var skills = (member.SkillTypeRecords ?? []).Where(group => group != null)
                .SelectMany(group => group.SkillNames ?? []).Where(s => !string.IsNullOrWhiteSpace(s)).ToList();
            total += skills.Count;
            string title = string.IsNullOrWhiteSpace(member.CharacterName)
                ? I18n.Tr("ui.common.unknown_character", "未知角色") : member.CharacterName;
            string attributes = I18n.Format("ui.common.character_stats_inline", "生命 {life}  力量 {power}  生存 {survivability}",
                ("life", member.MaxLife.ToString()), ("power", member.Power.ToString()), ("survivability", member.Survivability.ToString()));
            string talents = I18n.Format("ui.statistics.talent_line", "天赋 {count} / 未分配 {remaining}",
                ("count", Math.Max(member.UnlockedTalentIds?.Count ?? 0, member.UnlockedTalentNames?.Count ?? 0).ToString()),
                ("remaining", member.TalentPoints.ToString()));
            string detail = talents;
            if (member.UnlockedTalentNames?.Count > 0)
                detail += "\n" + string.Join("   ·   ", member.UnlockedTalentNames);
            detail += "\n\n" + (skills.Count == 0 ? I18n.Tr("ui.statistics.no_skill_records", "没有技能记录")
                : string.Join("   ·   ", skills));
            var key = ResolveCharacter(member.CharacterName);
            Texture2D face = key.HasValue ? GD.Load<Texture2D>($"res://asset/UI/CharacterSelect/{key}Select.png") : Icon("pawn");
            var row = AddRow(title, attributes, I18n.Tr("ui.statistics.skills", "技能") + "  " + skills.Count,
                detail, face, portrait: true);
            row.Pressed += () => ShowPortrait(member.CharacterName);
        }
        Entries.AddChild(Text($"{I18n.Tr("ui.statistics.skills", "技能")}   {total}      /      "
            + $"{I18n.Tr("ui.statistics.relics", "遗物")}   {CountRelics()}      /      "
            + $"{I18n.Tr("ui.statistics.equipment", "装备")}   {CountEquipment()}", 17, Muted));
    }

    private static string NodeName(LevelNode.LevelType type) => I18n.Tr(
        $"ui.statistics.node_type.{type.ToString().ToLowerInvariant()}", LevelProgress.GetNodeTypeDisplayName(type));

    private void BuildRoute() {
        var nodes = (_record.NodeRecords ?? []).Where(n => n != null).OrderBy(n => n.CompletionOrder).ToArray();
        if (nodes.Length == 0) {
            Entries.AddChild(Text(I18n.Tr("ui.statistics.no_node_records", "没有节点记录"), 20, Muted));
            return;
        }
        Entries.AddChild(Wrapped(string.Join("     ", nodes.GroupBy(n => n.NodeType)
            .Select(group => $"{NodeName(group.Key)}  {group.Count()}"))));
        for (int i = 0; i < nodes.Length; i++) {
            var node = nodes[i];
            string title = $"{i + 1:00}   /   {NodeName(node.NodeType)}";
            if (node.Notes?.Any(note => note?.Contains("本节点未完成") == true) == true)
                title += I18n.Tr("ui.statistics.node_incomplete_suffix", "（未完成）");
            string region = I18n.Format("ui.statistics.region", "区域 {index}", ("index", (node.MapLevel + 1).ToString()));
            string enemies = string.Join(" · ", node.EnemyNames ?? []);
            string detail = string.IsNullOrWhiteSpace(node.Summary) ? string.Join("\n", node.Notes ?? []) : node.Summary;
            AddRow(title, enemies, region, detail, Icon(node.NodeType switch {
                LevelNode.LevelType.Boss => "crown_b", LevelNode.LevelType.Elite => "skull",
                LevelNode.LevelType.Normal => "sword", LevelNode.LevelType.Shop => "pouch",
                LevelNode.LevelType.Treasure => "tokens_stack", LevelNode.LevelType.Rest => "suit_hearts",
                _ => "pentagon_question",
            }));
        }
    }

    private int CountRelics() => (_record.RelicRecords ?? []).Where(x => x != null).Sum(x => Math.Max(1, x.Count));
    private int CountEquipment() => (_record.EquipmentRecords ?? []).Where(x => x != null).Sum(x => Math.Max(1, x.Count));

    private void BuildLoot() {
        Entries.AddChild(Wrapped(I18n.Format("ui.game_over.relics", "获得遗物 {gained}    /    最终持有 {held}",
            ("gained", _record.RelicGained.ToString()), ("held", CountRelics().ToString()))));
        foreach (var relic in _record.RelicRecords ?? []) {
            if (relic == null) continue;
            var definition = Relic.Create(relic.RelicID);
            string title = string.IsNullOrWhiteSpace(relic.RelicName) ? definition?.RelicName ?? relic.RelicID.ToString() : relic.RelicName;
            AddRow(title, null, $"× {Math.Max(1, relic.Count)}", definition?.RelicDescription, null, relic: relic.RelicID);
        }
        Entries.AddChild(Text($"{I18n.Tr("ui.statistics.equipment", "装备")}   {CountEquipment()}", 18, Muted));
        foreach (var item in _record.EquipmentRecords ?? []) {
            if (item == null) continue;
            AddRow(item.DisplayName ?? item.EquipmentName.ToString(), item.TypeLabel,
                $"× {Math.Max(1, item.Count)}", item.Description, Icon("shield"));
        }
    }

    private Button AddRow(string title, string subtitle, string value, string detail, Texture2D texture,
        bool portrait = false, RelicID? relic = null) {
        var button = new Button {
            CustomMinimumSize = new Vector2(0, portrait ? 106 : 72),
            AccessibilityName = title, ToggleMode = true, ClipContents = true,
            MouseDefaultCursorShape = Control.CursorShape.PointingHand,
        };
        button.AddThemeStyleboxOverride("normal", new StyleBoxFlat { BgColor = new Color(1, 1, 1, 0.035f) });
        var row = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        button.AddChild(row);
        row.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        row.OffsetRight = -20;
        row.AddThemeConstantOverride("separation", 22);
        var picture = new TextureRect {
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = portrait ? TextureRect.StretchModeEnum.KeepAspectCovered : TextureRect.StretchModeEnum.KeepAspectCentered,
            CustomMinimumSize = new Vector2(portrait ? 164 : 72, 0), MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        picture.Texture = relic.HasValue ? Relic.CreateIconTexture(picture, relic.Value) : texture;
        if (!portrait && !relic.HasValue) {
            picture.Modulate = Silver;
            picture.CustomMinimumSize = new Vector2(38, 0);
            row.OffsetLeft = 16;
        }
        row.AddChild(picture);
        var names = new VBoxContainer {
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, SizeFlagsVertical = Control.SizeFlags.ShrinkCenter,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        var heading = Text(title, portrait ? 26 : 21, Colors.White);
        heading.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
        names.AddChild(heading);
        if (!string.IsNullOrWhiteSpace(subtitle)) {
            var description = Text(subtitle, 17, Muted);
            description.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
            names.AddChild(description);
        }
        row.AddChild(names);
        row.AddChild(Text(value, 19, _accent));
        Entries.AddChild(button);
        if (string.IsNullOrWhiteSpace(detail)) {
            button.Disabled = !portrait;
            button.MouseDefaultCursorShape = portrait ? Control.CursorShape.PointingHand : Control.CursorShape.Arrow;
            return button;
        }
        var indicator = Text("＋", 21, _accent);
        row.AddChild(indicator);
        var info = Wrapped(detail);
        info.Visible = false;
        Entries.AddChild(info);
        Tween toggle = null;
        button.Toggled += expanded => {
            toggle?.Kill();
            toggle = Motion(button);
            indicator.PivotOffset = indicator.Size * 0.5f;
            toggle.TweenProperty(indicator, "rotation", expanded ? Mathf.Pi : 0f, 0.28);
            indicator.Text = expanded ? "−" : "＋";
            if (expanded) {
                info.Visible = true;
                FadeIn(toggle, info, 0, 0.24);
                RevealDetail(button, info);
            } else {
                toggle.TweenProperty(info, "modulate:a", 0f, 0.13);
                toggle.TweenCallback(Callable.From(() => info.Visible = false)).SetDelay(0.13);
            }
        };
        return button;
    }

    private async void RevealDetail(Button button, Label info) {
        // Let wrapped text settle before measuring the newly expanded row.
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        if (!IsInsideTree() || !IsInstanceValid(info) || !info.IsVisibleInTree() || !IsInstanceValid(button))
            return;
        float overflow = info.GetGlobalRect().End.Y - Scroll.GetGlobalRect().End.Y;
        float room = button.GlobalPosition.Y - Scroll.GlobalPosition.Y;
        if (overflow > 0 && room > 0)
            Scroll.ScrollVertical += Mathf.CeilToInt(Mathf.Min(overflow, room));
    }

    private static Label Text(string text, int size, Color color) {
        var label = new Label {
            Text = text, MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        label.AddThemeColorOverride("font_color", color);
        label.AddThemeFontSizeOverride("font_size", size);
        return label;
    }

    private static Label Wrapped(string text) {
        var label = Text(text, 18, Silver);
        label.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        label.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        label.AddThemeConstantOverride("line_spacing", 6);
        return label;
    }

    private static void ClearRows(Container container) {
        foreach (Node child in container.GetChildren()) {
            container.RemoveChild(child);
            child.QueueFree();
        }
    }

    private void RefreshSeed() {
        if (_record != null) Seed.Text = $"SEED    /    {_record.Seed}";
    }

    private void CopySeed() {
        if (_record == null) return;
        string value = _record.Seed.ToString();
        DisplayServer.ClipboardSet(value);
        Seed.Text = I18n.Format("ui.statistics.seed_copied", "已复制: {value}", ("value", value));
    }

    private void ReturnToTitle() {
        if (ReturnButton.Disabled) return;
        ReturnButton.Disabled = true;
        SceneTransitionLayer.Ensure(this)?.SwitchScene("res://BeginGame/StartInterface.tscn");
        QueueFree();
    }

    private static string FormatDuration(long totalSeconds) {
        var duration = TimeSpan.FromSeconds(Math.Max(0, totalSeconds));
        return duration.TotalHours >= 1
            ? $"{(int)duration.TotalHours:00}:{duration.Minutes:00}:{duration.Seconds:00}"
            : $"{duration.Minutes:00}:{duration.Seconds:00}";
    }
}
