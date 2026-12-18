using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Godot;

/// F6-only practice. The fixtures are loadouts, not replay commands or a live save.
public partial class RegionThreeDeckTest : Node {
    private const string FixturePath = "res://tools/RegionTwoClears.json";
    private static readonly string[] Encounters = Battle.RegionThreeEncounters.Split(',');
    private readonly Dictionary<SkillID, string> _cardNames = new();

    private sealed record Clear(int RunIndex, int Seed, int Difficulty, PlayerInfoStructure[] Players, List<RelicStack> Relics) {
        public int CardCount => Players.Sum(p => p.GainedSkills.Count);

        // Preserve removed basics, duplicates, deck order and Toolbox targets. In particular,
        // normalizing a new-game roster would add starter cards that were removed during the run.
        public ReplayRunState CreateRun(int formation, bool fullLife) {
            var roster = Players.ToArray();
            float heal = fullLife ? 1f : GameInfo.RegionRecoveryFraction(Difficulty);
            for (int i = 0; i < roster.Length; i++) {
                ref var player = ref roster[i];
                int missing = player.LifeMax - player.Life;
                int amount = GameInfo.ApplyTalentMapHealingBonus((int)MathF.Ceiling(missing * heal), roster);
                player.Life += Math.Min(missing, amount);
                player.LifeInitialized = true;
                player.GainedSkills = [.. player.GainedSkills];
                player.TakenSkills = [.. player.TakenSkills];
                player.UnlockedTalents = [.. player.UnlockedTalents];
                player.AllSkills = [.. player.AllSkills];
            }
            var relics = Relics.Select(r => new RelicStack(r.ID, r.Count) {
                SkillFeatureRecords = [.. r.SkillFeatureRecords ?? []],
            }).ToList();
            return new(roster, relics, [], Seed, 2, Difficulty, formation);
        }
    }

    private Clear[] _clears;
    private Battle _battle;
    private RelicID? _bossRelic;
    private Button BossRelicButton => GetNode<Button>("%BossRelic");
    private Button ClearRelicButton => GetNode<Button>("%ClearRelic");
    private int _formation = Encounters.Length - 1;
    private OptionButton History => GetNode<OptionButton>("%History");
    private CheckButton FullLife => GetNode<CheckButton>("%FullLife");
    private Control Menu => GetNode<Control>("%Selection");
    private Control Toolbar => GetNode<Control>("%Toolbar");
    private Label Status => GetNode<Label>("%Status");
    private Clear Selected => _clears[History.Selected];
    private static readonly JsonSerializerOptions JsonOptions = new() { IncludeFields = true };

    public override void _Ready() {
        try {
            _clears = JsonSerializer.Deserialize<Clear[]>(FileAccess.GetFileAsString(FixturePath), JsonOptions);
            if (_clears == null || _clears.Length == 0) throw new InvalidOperationException("找不到区域 2 通关卡组");
            var registry = new PlayerCharacterRegistry();
            foreach (var clear in _clears) {
                foreach (ref var player in clear.Players.AsSpan()) {
                    var key = Enum.Parse<PlayerCharacterKey>(player.CharacterName);
                    var template = Battle.GetStandaloneTestPlayerInfo(registry, key);
                    player.CharacterName = template.CharacterName;
                    player.CharacterScenePath = template.CharacterScenePath;
                    player.PortaitPath = template.PortaitPath;
                    player.PassiveName = template.PassiveName;
                    player.PassiveDescription = template.PassiveDescription;
                    player.PassiveDescription = TalentTree.GetPassiveDescription(player);
                    player.AllSkills = Skill.GetPlayerSkillPool(key);
                    foreach (var id in player.GainedSkills) {
                        if (_cardNames.ContainsKey(id)) continue;
                        var skill = Skill.GetSkill(id);
                        if (skill == null || skill.IsStatusCard || skill.SkillType == Skill.SkillTypes.none)
                            throw new InvalidOperationException($"第 {clear.RunIndex} 局包含不可用的卡牌：{id}");
                        _cardNames[id] = skill.SkillName;
                    }
                }
                string party = string.Join(" · ", clear.Players.Select(p => p.CharacterName));
                History.AddItem($"第 {clear.RunIndex:00} 局     {party}      {clear.CardCount} 张牌    /    {clear.Relics.Count} 件遗物", clear.RunIndex);
            }
            History.Select(0);
            History.GetPopup().MaxSize = new Vector2I(0, 660);
            History.ItemSelected += _ => RefreshDeck();
            FullLife.Toggled += _ => RefreshDeck();
            BossRelicButton.Pressed += ShowBossRelics;
            ClearRelicButton.Pressed += () => SelectBossRelic(null);
            GetNode<Button>("%Previous").Pressed += () => CycleDeck(-1);
            GetNode<Button>("%Next").Pressed += () => CycleDeck(1);
            GetNode<Button>("%Start").Pressed += StartBattle;
            GetNode<Button>("%Return").Pressed += () => _battle?.Retreat();
            GetNode<Button>("%Restart").Pressed += RestartBattle;
            var choices = GetNode<GridContainer>("%Encounters");
            var group = new ButtonGroup();
            for (int i = 0; i < Encounters.Length; i++) {
                int index = i;
                var button = new Button {
                    Name = $"Encounter{i + 1}", Text = $"{i + 1:00}    {Encounters[i]}", ToggleMode = true,
                    ButtonGroup = group, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
                    CustomMinimumSize = new Vector2(0, 44), ButtonPressed = i == _formation,
                };
                button.Pressed += () => SelectEncounter(index);
                if (i == Encounters.Length - 1) {
                    // The boss has its own full-width row below the ten regular and elite encounters.
                    button.CustomMinimumSize = Vector2.Zero;
                    GetNode<Control>("%BossSlot").AddChild(button);
                } else {
                    choices.AddChild(button);
                }
            }
            RefreshDeck();
            SelectEncounter(_formation);
            GD.Print($"[RegionThreeDeckTest] {_clears.Length} 通关队伍 / {_clears.Sum(c => c.CardCount)} 张卡 / {Encounters.Length} 组敌人");
        } catch (Exception ex) {
            GetNode<Button>("%Start").Disabled = true;
            Status.Text = "卡组加载失败：" + ex.Message;
            GD.PushError(ex.ToString());
        }
    }

    private void CycleDeck(int step) {
        History.Select((History.Selected + step + _clears.Length) % _clears.Length);
        RefreshDeck();
    }

    private void ShowBossRelics() {
        var reward = GameEvent.BuildBossRelicChoice(2, Selected.Seed, id => Selected.Relics.Any(r => r.ID == id));
        if (reward == null) return;
        var choice = LevelNode.EventScene.Instantiate<EventInterface>();
        choice.Name = "BossRelicChoice";
        choice.ThisEvent = reward;
        choice.PracticeRelicSelected = id => SelectBossRelic(id);
        Menu.Hide();
        choice.TreeExited += () => Menu.Show();
        GetNode<CanvasLayer>("UI").AddChild(choice);
    }

    private void SelectBossRelic(RelicID? id) {
        _bossRelic = id;
        var relic = id.HasValue ? Relic.Create(id.Value) : null;
        BossRelicButton.Text = relic == null ? "选择区域二首领遗物" : $"首领遗物    /    {relic.RelicName}";
        BossRelicButton.TooltipText = relic?.RelicDescription ?? "";
        ClearRelicButton.Disabled = relic == null;
        RefreshDeck();
    }

    private ReplayRunState CreatePracticeRun() {
        var run = Selected.CreateRun(_formation, FullLife.ButtonPressed);
        if (_bossRelic is RelicID id && !run.Relics.Any(r => r.ID == id))
            run.Relics.Add(new RelicStack(id, Relic.GetAcquireAmount(id)));
        return run;
    }

    private void RefreshDeck() {
        var run = CreatePracticeRun();
        GetNode<Label>("%DeckInfo").Text = $"区域 2 通关记录    {History.Selected + 1:00} / {_clears.Length:00}                  难度 {run.Difficulty}    ·    种子 {run.Seed}";
        for (int i = 0; i < run.Players.Length; i++) {
            var p = run.Players[i];
            var talents = TalentTree.GetNodes(p).Where(t => p.UnlockedTalents.Contains(t.Id)).Select(t => t.DisplayName);
            GetNode<TextureRect>($"%Art{i}").Texture = GD.Load<Texture2D>(p.PortaitPath);
            GetNode<Label>($"%Name{i}").Text = $"{p.CharacterName}    ·    {p.GainedSkills.Count} 张";
            GetNode<Label>($"%Stats{i}").Text = $"站位 {p.PositionIndex}     生命 {p.Life}/{p.LifeMax}     力量 {p.Power}     生存 {p.Survivability}";
            var cards = p.GainedSkills.GroupBy(id => id).Select(g =>
                _cardNames[g.Key] + (g.Count() > 1 ? $" ×{g.Count()}" : ""));
            ShowList(GetNode<Label>($"%Cards{i}"), cards);
            GetNode<Label>($"%Talent{i}").Text = "天赋    " + string.Join("  /  ", talents.DefaultIfEmpty("无"));
        }
        ShowList(GetNode<Label>("%Relics"), run.Relics.Select(r => Relic.GetRelicName(r.ID)));
    }

    // Wrap between names rather than splitting a card name across two lines.
    private static void ShowList(Label label, IEnumerable<string> entries) {
        var font = label.GetThemeFont("font");
        int size = label.GetThemeFontSize("font_size");
        var rows = new List<string>();
        string line = "";
        foreach (string entry in entries) {
            string next = line.Length == 0 ? entry : $"{line}、{entry}";
            if (line.Length > 0 && font.GetStringSize(next, fontSize: size).X > label.Size.X - 5) {
                rows.Add(line);
                line = entry;
            } else line = next;
        }
        rows.Add(line);
        label.Text = string.Join("\n", rows);
    }

    private void SelectEncounter(int index) {
        _formation = index;
        var level = Battle.BuildRegionThreePracticeLevel(index);
        var enemies = level.EnemiesRegeditList;
        var preview = GetNode<HBoxContainer>("%Preview");
        foreach (Node child in preview.GetChildren()) {
            preview.RemoveChild(child);
            child.QueueFree();
        }
        foreach (var enemy in enemies) {
            preview.AddChild(new TextureRect {
                Texture = GD.Load<Texture2D>(enemy.PortaitPath),
                StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            });
        }
        string kind = level.Type switch {
            LevelNode.LevelType.Boss => "首领战",
            LevelNode.LevelType.Elite => "精英遭遇",
            _ => index < 2 ? "弱遭遇" : "强遭遇",
        };
        GetNode<Label>("%EnemyTitle").Text = kind + "     " + string.Join("   /   ", enemies.Select(e => $"{e.CharacterName}  {e.MaxLife} HP"));
        GetNode<Label>("%Passives").Text = string.Join("\n", enemies.DistinctBy(e => e.TuningKey)
            .Select(e => $"{e.PassiveName}    {e.PassiveDescription}"));
        GetNode<Button>("%Start").Text = $"开始战斗    /    {Encounters[index]}";
        level.Free();
    }

    private void StartBattle() {
        if (_battle != null || !IsInsideTree()) return;
        var run = CreatePracticeRun();
        var level = Battle.BuildRegionThreePracticeLevel(_formation);
        var battle = LevelNode.BattleScene.Instantiate<Battle>();
        battle.Name = "Battle";
        battle.ConfigurePractice(run, level, result => FinishBattle(battle, result));
        battle.AddChild(GD.Load<PackedScene>("res://battle/Replay/ReplayInventoryHud.tscn").Instantiate());
        _battle = battle;
        Menu.Hide();
        Toolbar.Show();
        GetNode<Label>("%Match").Text = $"第 {Selected.RunIndex:00} 局   /   {Encounters[_formation]}";
        AddChild(battle);
    }

    private void FinishBattle(Battle battle, string result) {
        if (_battle != battle || !IsInsideTree()) return;
        int life = battle.PlayersList.Sum(p => Math.Max(0, p.Life));
        Status.Text = $"第 {Selected.RunIndex:00} 局   /   {Encounters[_formation]}     {result}    ·    {battle.ElapsedTurnCount} 回合    ·    队伍剩余 {life} HP";
        _battle = null;
        battle.QueueFree();
        Toolbar.Hide();
        Menu.Show();
    }

    private async void RestartBattle() {
        if (_battle == null) return;
        var previous = _battle;
        previous.Retreat();
        await ToSignal(previous, Node.SignalName.TreeExited);
        if (IsInsideTree()) Callable.From(StartBattle).CallDeferred();
    }
}
