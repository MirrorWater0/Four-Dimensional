using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Godot;

public partial class RegionThreeRegression : Node {
    private Battle _battle;
    private PlayerCharacter[] _players;

    public override async void _Ready() {
        bool passed = false;
        try {
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            if (OS.GetCmdlineUserArgs().Contains("--undertow-only")) {
                Setup();
                await CheckUndertow();
            } else if (OS.GetCmdlineUserArgs().Contains("--midnight-only")) {
                Setup();
                await CheckMidnight();
            } else if (OS.GetCmdlineUserArgs().Contains("--star-only")) {
                Setup();
                await CheckStarExplosion();
            } else if (OS.GetCmdlineUserArgs().Contains("--obsession-only")) {
                Setup();
                await CheckObsession();
            } else if (OS.GetCmdlineUserArgs().Contains("--greed-only")) {
                Setup();
                var greed = (GreedElite)Spawn(new GreedEliteRegedit { PositionIndex = 2 });
                greed.IntentionIndex = Array.FindIndex(greed.Skills, s => s is GreedSeize);
                greed.DisplayIntention();
                var victim = Damage(greed).Single().Target;
                await greed.CurrentIntentionSkill.Effect();
                var taunt = victim.HurtBuffs.Single(b => b.ThisBuffName == Buff.BuffName.Taunt);
                taunt.ConsumeOpposingTeamTurnEndStack();
                greed.IntentionIndex = Array.FindIndex(greed.Skills, s => s is GreedCollect);
                greed.DisplayIntention();
                var hit = Damage(greed).Single();
                Require(taunt.Stack == 1 && hit.Target == victim && hit.HitCount == 2, "taunt carries into collect");
                int lifeBefore = victim.Life;
                await greed.CurrentIntentionSkill.Effect();
                Require(lifeBefore - victim.Life == 24 && greed.BattlePower == 0, "collect only deals two hits");
                taunt.ConsumeOpposingTeamTurnEndStack();
                Require(taunt.Stack == 0, "taunt expires after collect");
                greed.BeginPlayerTurn();
                var card = _battle.GetPlayerTeamBattleHand().OfType<GreedAdvance>().Single();
                Require(card.SkillType == Skill.SkillTypes.Special && card.ExhaustExecutionLimit == 1, "advance card");
                int power = greed.BattlePower;
                await _battle.DiscardPlayerTeamBattleHandAtTurnEndAsync(_players[0]);
                Require(greed.BattlePower == power + 4 && greed.Debt == 0, "unplayed advance");
                int originalCoins = GameInfo.ElectricityCoin;
                try {
                    GameInfo.ElectricityCoin = 55;
                    var draft = SkillTuning.GetCard(SkillID.GreedAdvance);
                    var original = SkillTuning.GetCard(SkillID.GreedAdvance);
                    draft.Values["DebtStacks"] = 2;
                    draft.Values["DrawCount"] = 0;
                    draft.Values["EnergyGain"] = 0;
                    draft.Values["EnergyCost"] = 1;
                    draft.Values["ExhaustAfterExecutions"] = 2;
                    draft.Values["TurnEndPower"] = 5;
                    Require(SkillTuning.Apply(draft, out var message), message);
                    try {
                        var advance = Skill.GetSkill(SkillID.GreedAdvance);
                        advance.OwnerCharater = _players[0];
                        Require(advance.EnergyCost == 1 && advance.ExhaustExecutionLimit == 2, "advance tuning");
                        _battle.UpdataEnergy(_players[0], 1, _players[0]);
                        await advance.Effect();
                        Require(greed.Debt == 0, "playing without exhaustion does not add debt");
                        Require(_battle.ExhaustPlayerTeamBattleSkills(new[] { advance }, _players[0]) == 1,
                            "exhaust advance through another effect");
                    } finally {
                        SkillTuning.Apply(original, out _);
                    }
                    Require(greed.Debt == 2 && GameInfo.ElectricityCoin == 55, "no charge until removal");
                    await greed.CurrentIntentionSkill.Effect();
                    Require(greed.Debt == 0 && GameInfo.ElectricityCoin == 15, "collect charges two debts");
                    var vigor = greed.AttackBuffs.Single(b => b.ThisBuffName == Buff.BuffName.Vigor);
                    Require(vigor.Stack == 16 && vigor.BuffIcon != null, "two debts grant 16 vigor");
                    var playedAdvance = Skill.GetSkill(SkillID.GreedAdvance);
                    playedAdvance.OwnerCharater = _players[0];
                    await playedAdvance.Effect();
                    Require(greed.Debt == 0, "advance waits for exhaustion");
                    _battle.DiscardBattleSkill(_players[0], playedAdvance);
                    Require(greed.Debt == 1, "normal exhaust adds one debt");
                    greed.IntentionIndex = Array.FindIndex(greed.Skills, s => s is GreedSettle);
                    greed.DisplayIntention();
                    var settle = SkillTuning.GetCard(SkillID.GreedSettle).Values;
                    int normalHit = settle["BaseDamage"] + greed.GetEffectivePowerForSkillScaling() * settle["Multiplier"];
                    int expected = (normalHit + vigor.Stack) * settle["HitCount"];
                    var preview = Damage(greed);
                    Require(preview.Length == _players.Length && preview.All(h => h.HitCount == settle["HitCount"] && h.Value == expected)
                        && vigor.Stack == 16, $"vigor preview {string.Join(",", preview.Select(h => h.Value))}");
                    var before = _players.ToDictionary(p => p, p => p.Life);
                    await greed.CurrentIntentionSkill.Effect();
                    Require(_players.All(p => before[p] - p.Life == expected), "both hits on every target receive vigor");
                    Require(greed.Debt == 1 && GameInfo.ElectricityCoin == 15 && vigor.Stack == 0,
                        "settle spends vigor and leaves new debt intact");
                    Require(Damage(greed).All(h => h.Value == normalHit * settle["HitCount"]),
                        "next attack returns to base damage");
                    greed.SpecialBuffs.Single(b => b.ThisBuffName == Buff.BuffName.Debt).Stack = 0;
                    Require(GameInfo.ElectricityCoin == 0, "direct removal capped at balance");
                } finally {
                    GameInfo.ElectricityCoin = originalCoins;
                }
            } else if (OS.GetCmdlineUserArgs().Contains("--moth-only")) {
                Setup();
                await CheckMoth();
            } else {
                await CheckRegion();
            }
            passed = true;
        } catch (Exception ex) {
            GD.PrintErr($"[RegionThreeRegression] {ex}");
        }
        GD.Print($"[RegionThreeRegression] {(passed ? "PASS" : "FAIL")}");
        _battle?.QueueFree();
        GetTree().Root.GetNodeOrNull<Map>("Map")?.QueueFree();
        for (int i = 0; i < 3; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        GetTree().Quit(passed ? 0 : 1);
    }

    private async Task CheckRegion() {
            CheckCatalog();
            await CheckPractice();
            Setup();
            if (!OS.GetCmdlineUserArgs().Contains("--boss-relics-only")) {
                await CheckReactions();
                await CheckTargeting();
                await CheckCycles();
            }
            await CheckBossRelics();
    }

    private static void CheckCatalog() {
        var opening = NormalBattleEncounter.BuildRunQueue(2);
        Require(opening.Take(2).Order().SequenceEqual(new[] { 0, 1 })
            && opening.Skip(2).Order().SequenceEqual(Enumerable.Range(2, 6)), "two weak, six strong");
        Require(NormalBattleEncounter.BuildRunQueue(2, 1).Order().SequenceEqual(Enumerable.Range(2, 6)), "no repeated openings");
        Require(NormalBattleEncounter.BuildFormation(0, 0)[0] is EvilRegedit
            && NormalBattleEncounter.BuildFormation(1, 0)[0] is RedHuskRegedit, "prior regions");
        var enemies = new HashSet<string>();
        var skills = new HashSet<SkillID>();
        foreach (int i in opening) {
            var group = NormalBattleEncounter.BuildFormation(2, i);
            Require(group.Select(x => x.PositionIndex).Distinct().Count() == group.Count, "distinct positions");
            foreach (var entry in group) {
                if (!enemies.Add(entry.TuningKey)) continue;
                var def = EnemyCatalog.Create(entry.TuningKey);
                Require(def.MaxLife > 0 && ResourceLoader.Exists(def.PortaitPath), def.CharacterName);
                foreach (var id in def.GetAllSkillIds()) {
                    var skill = Skill.GetSkill(id);
                    Require(skill?.SkillId == id && SkillTuning.GetCard(id).DisplayName == skill.SkillName, id.ToString());
                    skill.SetPreviewStats(0, 0, isPlayer: false);
                    skill.UpdateDescription();
                    Require(!string.IsNullOrWhiteSpace(skill.Description), $"description: {id}");
                    skills.Add(id);
                }
            }
        }
        Require(enemies.Count == 7 && skills.Count == 23, "catalog counts");
    }

    private async Task CheckPractice() {
        var originalParty = GameInfo.PlayerCharacters;
        int records = GameInfo.RunHistoryRecords.Count;
        var lab = GD.Load<PackedScene>("res://tools/RegionThreeDeckTest.tscn").Instantiate<RegionThreeDeckTest>();
        AddChild(lab);
        var history = lab.GetNode<OptionButton>("%History");
        Require(history.ItemCount == 21 && history.GetSelectedId() == 33, "historical clear selection");
        var start = lab.GetNode<Button>("%Start");
        Require(!start.Disabled, "all historical skills still playable");
        var originalRelics = GameInfo.Relics;
        bool pendingChoice = GameInfo.PendingBossRelicChoice;
        lab.GetNode<Button>("%BossRelic").EmitSignal(BaseButton.SignalName.Pressed);
        var picker = lab.GetNode<EventInterface>("UI/BossRelicChoice");
        var offered = picker.ThisEvent.Options.Select(option => option.RelicReward.Value).ToArray();
        Require(offered.Length == 3 && offered.ToHashSet().SetEquals(new[] {
            RelicID.FieldEquation, RelicID.InfiniteEngine, RelicID.MirrorReflection })
            && !offered.Intersect(Relic.GetBossRelicOfferPool(1)).Any()
            && !offered.Intersect(Relic.GetStandardOfferPool()).Any(), "exclusive second boss relics");
        foreach (var id in offered)
            Require(Relic.Create(id).ID == id && GD.Load<PackedScene>($"res://asset/UI/RelicModels/{id}.glb") != null,
                $"relic and model: {id}");
        await ToSignal(GetTree().CreateTimer(1.0), SceneTreeTimer.SignalName.Timeout);
        picker.GetNode<Button>("ChoiceShowcaseRoot/Stage/ShowcaseCardSlot_1/HitButton")
            .EmitSignal(BaseButton.SignalName.Pressed);
        await ToSignal(GetTree().CreateTimer(.75), SceneTreeTimer.SignalName.Timeout);
        Require(!GodotObject.IsInstanceValid(picker) && GameInfo.Relics == originalRelics
            && GameInfo.PendingBossRelicChoice == pendingChoice, "practice selection stays local");
        foreach (bool win in new[] { true, false }) {
            if (!win) lab.GetNode<Button>("%ClearRelic").EmitSignal(BaseButton.SignalName.Pressed);
            lab.GetNode<CheckButton>("%FullLife").ButtonPressed = !win;
            start.EmitSignal(BaseButton.SignalName.Pressed);
            var battle = lab.GetNode<Battle>("Battle");
            await battle.WhenPresentationReadyAsync();
            Require(!battle.IsRecordingActions && !battle.IsHistoryPlayback && battle.RunLevel == 2
                && battle.RunDifficulty == 5 && battle.RunSeed == 309584588, "isolated live practice");
            Require(battle.RunPlayers.Select(p => p.GainedSkills.Count).SequenceEqual(new[] { 9, 11, 9 })
                && battle.RunPlayers.Select(p => p.PositionIndex).SequenceEqual(new[] { 1, 3, 2 })
                && !battle.RunPlayers[2].GainedSkills.Contains(SkillID.BasicDefense), "removed cards and formation");
            Require(battle.RunPlayers[0].Life == (win ? 41 : 44) && battle.BattleRelics.Count == (win ? 11 : 10)
                && battle.HasRunRelic(offered[0]) == win
                && battle.ToolboxCount(1, SkillID.VulnerabilityConversion) == 1, "entry heal and relic state");
            battle.RunPlayers[0].GainedSkills.Clear(); // Must not mutate the next attempt.
            if (win) foreach (var enemy in battle.EnemiesList) enemy.State = Character.CharacterState.Dying;
            else foreach (var player in battle.PlayersList) player.State = Character.CharacterState.Dying;
            await battle.ResolveBattleOverAfterSkillAsync();
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            Require(lab.GetNode<Control>("%Selection").Visible
                && lab.GetNode<Label>("%Status").Text.Contains(win ? "胜利" : "战败"), "practice end returns to selection");
            Require(GameInfo.RunHistoryRecords.Count == records && GameInfo.PlayerCharacters == originalParty,
                "no campaign writes");
        }
        lab.QueueFree();
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
    }

    private void Setup() {
        var registry = new PlayerCharacterRegistry();
        GameInfo.PlayerCharacters = Enumerable.Range(0, 3).Select(index => {
            PlayerInfoStructure info = registry.Echo;
            info.PositionIndex = index + 1;
            info.Power = 0;
            info.GainedSkills = [SkillID.BasicAttack, SkillID.BasicDefense];
            info.TakenSkills = [SkillID.BasicAttack, SkillID.BasicDefense];
            info.AllSkills = Skill.GetPlayerSkillPool(PlayerCharacterKey.Echo);
            return info;
        }).ToArray();
        var map = GD.Load<PackedScene>("res://Map/Map.tscn").Instantiate<Map>();
        map.Name = "Map";
        map.WarmupMode = true;
        GetTree().Root.AddChild(map);
        _battle = GD.Load<PackedScene>("res://battle/Battle.tscn").Instantiate<Battle>();
        _battle.WarmupMode = true;
        _battle.ActionCardTriggerDelay = 0;
        AddChild(_battle);
        for (int i = 0; i < 3; i++) {
            var player = GD.Load<PackedScene>("res://character/PlayerCharacter/Echo/Echo.tscn").Instantiate<PlayerCharacter>();
            player.WarmupMode = true;
            player.CharacterIndex = i;
            player.BattleNode = _battle;
            _battle.Left.AddChild(player);
            _battle.PlayersList.Add(player);
            player.Initialize();
            player.ConfigureCombatStats(0, 0, 200);
            player.Life = 200;
        }
        _players = _battle.PlayersList.ToArray();
    }

    private EnemyCharacter Spawn(EnemyRegedit definition) {
        var enemy = definition.CharacterScene.Instantiate<EnemyCharacter>();
        var portrait = enemy.GetNode<Sprite2D>("Sprite").Texture;
        Require(portrait?.ResourcePath == definition.PortaitPath
            && portrait.ResourcePath == $"res://asset/EnemyCharater/{definition.TuningKey}.png"
            && portrait.GetWidth() == 2500 && portrait.GetHeight() == 2500, $"portrait: {definition.TuningKey}");
        enemy.WarmupMode = true;
        enemy.Registry = definition;
        enemy.PositionIndex = definition.PositionIndex;
        enemy.BattleNode = _battle;
        _battle.Right.AddChild(enemy);
        _battle.EnemiesList.Add(enemy);
        enemy.Initialize();
        enemy.IntentionIndex = enemy.RollIntentionIndex();
        enemy.DisplayIntention();
        return enemy;
    }

    private void ClearEnemies() {
        foreach (var enemy in _battle.EnemiesList) enemy.QueueFree();
        _battle.EnemiesList.Clear();
    }

    private async Task CheckReactions() {
        static int Frail(Character character) => character.EndActionBuffs
            .Where(buff => buff.ThisBuffName == Buff.BuffName.Frail).Sum(buff => buff.Stack);

        var group = NormalBattleEncounter.BuildFormation(2, 7).Select(Spawn).ToArray();
        Require(group is [BellLeviathan, LanternMedusa, LanternMedusa], "whale with two lanterns");
        var whale = (BellLeviathan)group[0];
        var lamp = (LanternMedusa)group[1];
        var secondLamp = (LanternMedusa)group[2];
        int glow = SkillTuning.GetRequiredInt(nameof(LanternMedusaGlow), "BaseBlock");
        int guidance = SkillTuning.GetRequiredInt(nameof(LanternMedusaGlow), "PowerGain");
        int block = LanternMedusa.DeathBlock, frail = LanternMedusa.DeathFrailStacks;
        int life = whale.Life, power = BellLeviathan.PassivePowerGain;
        await lamp.CurrentIntentionSkill.Effect();
        Require(whale.Block == glow && secondLamp.Block == glow && lamp.Block == 0, "lantern only protects allies");
        Require(whale.BattlePower == guidance && secondLamp.BattlePower == guidance && lamp.BattlePower == 0,
            "glow grants power only to the other allies");
        whale.OnTurnEnd();
        await whale.GetHurt(glow + 10, _players[0]);
        Require(whale.CurrentIntentionSkill is BellLeviathanToll && whale.Life == life - 10, "blocked damage excluded");
        Require(whale.GetNode<RichTextLabel>("Intention/Float/TargetSummary").GetParsedText().Contains("10/30"), "visible interrupt counter");
        lamp.Life = 10;
        Require(_battle.InstallActionCard(new TestWave { OwnerCharater = _players[0] }, 0), "install");
        var forecast = _battle.BuildTurnEndAttackPreview().Single(x => x.Target == whale);
        Require(forecast.CancelsIntention && forecast.Damage == 20 && whale.CurrentIntentionSkill is BellLeviathanToll
            && whale.BattlePower == guidance && _players.All(p => p.Block == 0 && Frail(p) == 0), "interrupt forecast is pure");
        await _battle.ResolveInstalledActionCardsAsync(CancellationToken.None);
        Require(whale.CurrentIntentionSkill is BellLeviathanSilence && whale.Life == life - 30 && whale.BattlePower == guidance + power,
            "interrupt grants power immediately at exactly 30");
        Require(_players.All(p => p.Block == block && Frail(p) == frail),
            "lantern grants team block before applying team-wide Frail");
        await secondLamp.GetHurt(secondLamp.Life + secondLamp.Block, _players[0]);
        Require(_players.All(p => p.Block == block + block * 3 / 4 && Frail(p) == frail * 2),
            "second lantern grants reduced block and stacks Frail for every player");
        whale.OnTurnEnd();
        Require(whale.CurrentIntentionSkill is BellLeviathanDive, "interrupt consumes just one step");
        whale.OnTurnEnd();
        whale.OnTurnEnd();
        Require(!whale.WillInterrupt(39) && whale.WillInterrupt(40), "second toll needs 40 life loss");
        await whale.GetHurt(19, _players[0]);
        Require(!_battle.BuildTurnEndAttackPreview().Single(x => x.Target == whale).CancelsIntention,
            "preview respects the raised threshold");
        await whale.GetHurt(21, _players[0]);
        await whale.GetHurt(1, _players[0]);
        Require(whale.CurrentIntentionSkill is BellLeviathanSilence && whale.BattlePower == guidance + power * 2, "one gain per interrupt");
        whale.OnTurnEnd();
        whale.OnTurnEnd();
        Require(!whale.WillInterrupt(49) && whale.WillInterrupt(50), "third toll needs 50 life loss");
        ClearEnemies();
        var star = Spawn(new StarEaterRegedit { PositionIndex = 2 });
        star.Life = 112;
        forecast = _battle.BuildTurnEndAttackPreview().Single();
        Require(forecast.Damage == 25 && forecast.CancelsIntention && star.Life == 112 && star.BattlePower == 0,
            $"collapse forecast: {forecast.Damage}");
        await _battle.ResolveInstalledActionCardsAsync(CancellationToken.None);
        Require(star.Life == 87 && star.CurrentIntentionSkill is StarEaterCollapse && star.BattlePower == 5,
            $"collapse execution: {star.Life}, {star.BattlePower}");
        star.OnTurnEnd();
        await star.GetHurt(1, _players[0]);
        Require(star.CurrentIntentionSkill is StarEaterDevour && star.BattlePower == 5, "collapse is one-shot");
        ClearEnemies();
    }

    private async Task CheckTargeting() {
        _battle.ReturnInstalledActionCardsToHand(_players[0]);
        _battle.InstallActionCard(new BasicDefense { OwnerCharater = _players[2] }, 0);
        _players[0].Life = 180;
        _players[1].Life = 160;
        _players[2].Life = 140;
        var hunter = Spawn(new LightseekerRegedit { PositionIndex = 2 });
        var shell = Spawn(new EchoNautilusRegedit { PositionIndex = 3 });
        Require(Damage(hunter).Single().Target == _players[0], "highest current life regardless of installed cards");
        _players[1].Life = 190;
        hunter.DisplayIntention();
        Require(Damage(hunter).Single().Target == _players[0], "lock survives changes in life");
        shell.OnTurnEnd();
        Require(shell.CurrentIntentionSkill is EchoNautilusWhisper, "previews do not record attacks");
        await hunter.CurrentIntentionSkill.Effect();
        hunter.OnTurnEnd();
        Require(Damage(hunter).Single().Target == _players[1], "next intent checks current life again");
        _players[2].Life = 190;
        Require(hunter.PreferredIntentionTargets(_players).SequenceEqual(_players.Skip(1)), "only highest-life ties qualify");
        shell.OnTurnEnd();
        Require(shell.CurrentIntentionSkill is EchoNautilusRepeat && Damage(shell).Single().Target == _players[0], "repeat selected target");
        shell.OnTurnStart();
        var moth = Spawn(new ChronomothRegedit { PositionIndex = 1 });
        await moth.CurrentIntentionSkill.Effect();
        shell.OnTurnEnd();
        Require(shell.CurrentIntentionSkill is EchoNautilusChorus && Damage(shell).Length == 3, "repeat area attack");
        shell.OnTurnStart();
        shell.OnTurnEnd();
        Require(shell.CurrentIntentionSkill is EchoNautilusWhisper, "record expires");
        ClearEnemies();
    }

    private async Task CheckCycles() {
        var rays = NormalBattleEncounter.BuildFormation(2, 0).Select(Spawn).ToArray();
        Require(rays[0].CurrentIntentionSkill is PhaseRayEclipse && rays[1].CurrentIntentionSkill is PhaseRayVeil, "opposite openings");
        foreach (var ray in rays) ray.OnTurnEnd();
        Require(rays[1].CurrentIntentionSkill is PhaseRayEclipse && rays[0].CurrentIntentionSkill is PhaseRayVeil, "phase exchange");
        var before = Damage(rays[1]).Single();
        rays[0].Life = 1;
        Require(_battle.InstallActionCard(new TestWave { OwnerCharater = _players[0] }, 0), "install ray preview");
        var projected = _battle.BuildTurnEndAttackPreview().Single(x => x.Target == rays[1]);
        Require(projected.AdditionalAttackHits == 1 && Damage(rays[1]).Single().HitCount == before.HitCount,
            "predicted ray death does not change live hit count");
        await rays[0].GetHurt(1, _players[0]);
        var after = Damage(rays[1]).Single();
        Require(after.Target == before.Target && after.HitCount == before.HitCount + 1
            && after.Value == before.Value + before.Value / before.HitCount, "immediate extra hit on locked target");
        rays[1].OnTurnEnd();
        rays[1].OnTurnEnd();
        Require(Damage(rays[1]).Single().HitCount == after.HitCount, "extra hit persists after veil");
        ClearEnemies();
        await CheckMoth();
    }

    private async Task CheckUndertow() {
        var boss = Spawn(new EternityRegedit { PositionIndex = 2 });
        boss.IntentionIndex = Array.FindIndex(boss.Skills, skill => skill is EternityUndertow);
        boss.DisplayIntention();
        var target = (PlayerCharacter)Damage(boss).Single().Target;
        var other = _players.First(p => p != target);
        Skill Install(PlayerCharacter owner, SkillID id) {
            var card = Skill.GetSkill(id);
            card.OwnerCharater = owner;
            Require(_battle.InstallActionCard(card, 0), $"install {id}");
            return card;
        }
        var weak = Install(target, SkillID.BasicDefense);
        var strong = Install(target, SkillID.DeflectionShield);
        var copy = Install(other, SkillID.DeflectionShield);
        _battle.AddBattleCardKeyword(strong, BattleCardKeyword.ExhaustAfterUse);
        _battle.AddBattleCardKeyword(strong, BattleCardKeyword.Retain);
        var undertow = boss.CurrentIntentionSkill;
        await undertow.Effect();
        Require(strong.IsLockedDown && !weak.IsLockedDown && !copy.IsLockedDown, "only strongest block on attack target");
        foreach (var skill in new[] { strong, undertow }) {
            string tooltip = Skill.BuildKeywordTooltipText(skill);
            Require(tooltip.Contains(BattleCardKeyword.Lockdown.GetEffectText().TrimEnd('。', '.')),
                $"lockdown definition on {skill.SkillName}");
        }
        var visual = GD.Load<PackedScene>("res://battle/UIScene/Reward/SkillCard.tscn").Instantiate<SkillCard>();
        AddChild(visual);
        visual.SetSkill(strong);
        await ToSignal(GetTree().CreateTimer(0.35), SceneTreeTimer.SignalName.Timeout);
        Require(visual.ArtFrame.GetNode<Node2D>("LockdownChains").Visible, "chains visible");
        await _battle.TriggerInstalledCardsAsync(target);
        await _battle.ResolveInstalledActionCardsAsync(CancellationToken.None);
        Require(strong.RemainingExecutions == 1 && _battle.IsActionCardInstalled(strong)
            && target.Block > 0 && other.Block > 0, "locked card skips all triggers while other cards work");
        _battle.ExpireCardLockdowns();
        visual.SetSkill(strong);
        Require(!visual.ArtFrame.GetNode<Node2D>("LockdownChains").Visible
            && !strong.IsLockedDown && strong.HasBattleCardKeyword(BattleCardKeyword.Retain), "only lockdown expires");
        visual.QueueFree();
        await _battle.ResolveInstalledActionCardsAsync(CancellationToken.None);
        Require(strong.RemainingExecutions == 0 && !_battle.IsActionCardInstalled(strong), "next turn resumes execution");
    }

    private async Task CheckMidnight() {
        var boss = (Eternity)Spawn(new EternityRegedit { PositionIndex = 2 });
        var clock = boss.SpecialBuffs.Single(buff => buff.ThisBuffName == Buff.BuffName.Midnight);
        Require(clock.Stack == 0 && IsInstanceValid(clock.BuffIcon) && clock.BuffIcon.IsInsideTree()
            && boss.GetBuffTooltipText().Contains("子夜"), "midnight visible at zero");
        var current = boss.CurrentIntentionSkill;
        var before = _players.Select(p => p.Life).ToArray();
        int power = boss.BattlePower;
        await boss.AdvanceClockAsync(Eternity.ClockLimit - 1);
        Require(clock.Stack == Eternity.ClockLimit - 1 && boss.BattlePower == power, "midnight counts paid energy");
        await boss.AdvanceClockAsync(1);
        Require(clock.Stack == 0 && boss.SpecialBuffs.Contains(clock) && boss.CurrentIntentionSkill == current
            && boss.BattlePower == power + Eternity.PassivePowerGain
            && _players.Select((p, i) => before[i] - p.Life == Eternity.MidnightDamage).All(ok => ok),
            "midnight deals damage, grants power and keeps the current intention");
        await boss.GetHurt(boss.Life - boss.BattleMaxLife / 2, _players[0]);
        await boss.AdvanceClockAsync(Eternity.ClockLimit);
        Require(clock.Stack == 0 && boss.CurrentIntentionSkill == current
            && boss.BattlePower == power + 2 * Eternity.PassivePowerGain
            && !boss.SpecialBuffs.Any(b => b.ThisBuffName == Buff.BuffName.ExtraPower),
            "midnight resets at half life and grants only the base power gain");
    }

    private async Task CheckStarExplosion() {
        var star = Spawn(new StarEaterRegedit { PositionIndex = 2 });
        int Stacks() => star.DyingBuffs.Where(b => b.ThisBuffName == Buff.BuffName.Explosion).Sum(b => b.Stack);
        HurtBuff.BuffAdd(Buff.BuffName.Taunt, _players[0], 2, _players[0]);
        StartActionBuff.BuffAdd(Buff.BuffName.Invisible, _players[1], 2, _players[1]);
        Require(Skill.HasTauntBuff(_players[0]) && _players[1].StartActionBuffs.Any(buff => buff.ThisBuffName == Buff.BuffName.Invisible && buff.Stack > 0), "target restrictions active");
        foreach (var id in new[] { SkillID.StarEaterGravity, SkillID.StarEaterDevour, SkillID.StarEaterFall }) {
            Require(star.CurrentIntentionSkill.SkillId == id, $"cycle at {id}");
            var targets = Damage(star).Select(h => h.Target).ToHashSet();
            Require(_players.All(p => targets.Contains(p) && Skill.IsCurrentlyHostileTargetable(star, p)),
                $"{id} preview includes taunting, invisible and ordinary targets");
            var prior = _players.Select(p => p.Life).ToArray();
            await star.CurrentIntentionSkill.Effect();
            Require(_players.Select((p, i) => p.Life < prior[i]).All(hit => hit), $"{id} hits all targets");
            star.OnTurnEnd();
        }
        Require(Stacks() == 5, "devour grants 5 explosion");
        var life = _players.Select(p => p.Life).ToArray();
        Require(_players.All(p => p.EndActionBuffs.Any(b => b.ThisBuffName == Buff.BuffName.Frail && b.Stack == SkillTuning.GetCard(SkillID.StarEaterFall).Values["FrailStacks"])),
            "fall applies frail to all targets");
        Require(star.CurrentIntentionSkill is StarEaterGravity, "three skill cycle");
        await star.GetHurt(star.Life - star.BattleMaxLife / 2, _players[0]);
        Require(star.CurrentIntentionSkill is StarEaterCollapse, "half life replaces intention");
        await star.CurrentIntentionSkill.Effect();
        Require(Stacks() == 15, "collapse adds 10 explosion");
        DyingBuff.BuffAdd(Buff.BuffName.RebirthI, star, 1, star);
        await star.GetHurt(999, _players[0]);
        Require(star.Life > 0 && Stacks() == 15 && _players.Select(p => p.Life).SequenceEqual(life),
            "rebirth prevents explosion");
        _players[0].Life = 1;
        _players[1].UpdataBlock(10);
        int shield = _players[1].Block;
        _battle.BeginDeferredDyingResolution();
        try {
            await star.GetHurt(999, _players[0]);
        } finally {
            await _battle.EndDeferredDyingResolutionAsync();
        }
        Require(Stacks() == 0 && _players[0].Life == 0 && _players[1].Life == life[1] - 15 + shield
            && _players[2].Life == life[2] - 15, "last enemy explodes on every target before victory");
    }

    private async Task CheckObsession() {
        var hunter = (ObsessionElite)Spawn(new ObsessionEliteRegedit { PositionIndex = 2 });
        static int Disaster(Character target) => target.EndActionBuffs
            .Where(b => b.ThisBuffName == Buff.BuffName.Disaster).Sum(b => b.Stack);
        int stacks = ObsessionElite.DisasterStacks;
        foreach (var (id, player) in new[] {
            (SkillID.ObsessionHook, _players[0]), (SkillID.ObsessionSnare, _players[1]),
            (SkillID.ObsessionSever, _players[1])
        }) {
            hunter.IntentionIndex = Array.FindIndex(hunter.Skills, skill => skill.SkillId == id);
            hunter.BeginPlayerTurn();
            var card = Skill.GetSkill(SkillID.BasicAttack);
            card.OwnerCharater = player;
            hunter.OnManualCard(card);
            hunter.DisplayIntention();
            var victim = Damage(hunter).Single().Target;
            Require(victim == player, $"red thread target for {id}");
            int before = Disaster(victim);
            victim.UpdataBlock(100);
            int life = victim.Life;
            await hunter.CurrentIntentionSkill.Effect();
            int expectedApplications = id == SkillID.ObsessionSnare ? 2 : 1;
            Require(victim.Life == life && Disaster(victim) == before + stacks * expectedApplications,
                $"{id} applies disaster per hit through full block");
        }
    }

    private async Task CheckMoth() {
        var moth = Spawn(new ChronomothRegedit { PositionIndex = 2 });
        var ally = Spawn(new LanternMedusaRegedit { PositionIndex = 3 });
        int gain = Chronomoth.PassivePowerGain;
        int playerPower = _players[0].BattlePower;
        moth.OnTurnEnd();
        await moth.GetHurt(1, _players[0], Character.DamageKind.Other);
        Require(moth.BattlePower == 0 && ally.BattlePower == 0, "no power on turn end or indirect damage");
        moth.UpdataBlock(2);
        await moth.GetHurt(2, _players[0], Character.DamageKind.Attack);
        Require(moth.BattlePower == gain && ally.BattlePower == gain, "blocked attack empowers the team");
        await moth.GetHurt(1, _players[0], Character.DamageKind.Attack);
        Require(moth.BattlePower == 2 * gain && ally.BattlePower == 2 * gain
            && _players[0].BattlePower == playerPower, "each hit empowers only the moth's team");
    }

    private async Task CheckBossRelics() {
        ClearEnemies();
        var enemy = Spawn(new ChronomothRegedit { PositionIndex = 2 });
        foreach (var player in _players) {
            _battle.UninstallAllActionCards(player);
            player.UpdataBlock(-999);
            player.EndActionBuffs.Clear();
            player.HurtBuffs.Clear();
        }
        var original = GameInfo.Relics;
        var roster = GameInfo.PlayerCharacters;
        try {
            GameInfo.Relics = [];
            GameInfo.PlayerCharacters = roster.ToArray();
            int slots = _battle.EffectiveActionCardSlotsPerCharacter;
            Relic.RelicAdd(null, RelicID.ArrayExpander);
            Require(_battle.EffectiveActionCardSlotsPerCharacter == slots + 1
                && GameInfo.PlayerCharacters.Select(p => p.Survivability).SequenceEqual(roster.Select(p => p.Survivability - 1)),
                "array expander grants a slot and costs each ally one survivability on pickup");
            await Relic.Create(RelicID.ArrayExpander).BattleEffect(_battle);
            Require(GameInfo.PlayerCharacters.Select(p => p.Survivability).SequenceEqual(roster.Select(p => p.Survivability - 1)),
                "array expander does not charge again at battle start");
            GameInfo.PlayerCharacters = roster;
            GameInfo.Relics = [new(RelicID.FieldEquation, -1)];
            _battle.Call("InitializeNonGameplayUi");
            _battle.Call("RegisterPlayerTurnStart");
            _battle.UpdataPlayerEnergySilently(20);
            int energy = _battle.PlayerEnergy;
            async Task Play(SkillID id, int owner) {
                var card = Skill.GetSkill(id);
                card.OwnerCharater = _players[owner];
                energy -= card.CardEnergyCost;
                await card.Effect();
            }
            await Play(SkillID.BasicDefense, 1);
            await Play(SkillID.BasicAttack, 0);
            await Play(SkillID.BasicAttack, 2);
            Require(_battle.PlayerEnergy == energy, "duplicate types do not complete the equation");
            await Play(SkillID.EchoBasicSpecial, 2);
            Require(_battle.PlayerEnergy == energy + 1, "reward on the third distinct type");
            await Play(SkillID.BasicDefense, 0);
            await Play(SkillID.BasicAttack, 0);
            await Play(SkillID.EchoBasicSpecial, 0);
            Require(_battle.PlayerEnergy == energy + 1, "one shared reward per team turn");
            _battle.Call("RegisterPlayerTurnStart");
            await Play(SkillID.EchoBasicSpecial, 0);
            await Play(SkillID.BasicAttack, 2);
            Require(_battle.PlayerEnergy == energy + 1, "previous turn does not carry over");
            await Play(SkillID.BasicDefense, 1);
            Require(_battle.PlayerEnergy == energy + 2, "reward resets at turn start");

            GameInfo.Relics = [new(RelicID.InfiniteEngine, -1)];
            foreach (var player in _players.Take(2)) {
                _battle.UninstallAllActionCards(player);
                _battle.InstallActionCard(new TestWave { OwnerCharater = player }, 0);
                _battle.InstallActionCard(new BasicDefense { OwnerCharater = player }, 0);
            }
            enemy.ConfigureCombatStats(0, 0, 500);
            enemy.Life = 500;
            var order = new List<int>();
            void Trigger(PlayerCharacter owner, int slot) => order.Add(slot);
            _battle.ActionCardTriggered += Trigger;
            int uses = _battle.UsedSkills.Count;
            foreach (int expected in new[] { 40, 80 }) {
                int before = enemy.Life;
                order.Clear();
                Require(_battle.BuildTurnEndAttackPreview().Single().Damage == expected && enemy.Life == before,
                    "odd/even engine preview");
                await _battle.ResolveInstalledActionCardsAsync(CancellationToken.None);
                Require(before - enemy.Life == expected && order.SequenceEqual(expected == 40
                    ? new[] { 1, 0, 1, 0 } : new[] { 1, 0, 0, 1, 0, 0 }), "each leftmost slot repeats on odd turns only");
                _battle.Call("RegisterPlayerTurnStart");
            }
            Require(_battle.UsedSkills.Count == uses && _battle.PlayerEnergy == energy + 2,
                "extra triggers neither replay nor charge for the card");
            _battle.ActionCardTriggered -= Trigger;

            foreach (var player in _players) _battle.UninstallAllActionCards(player);
            _battle.Call("RegisterPlayerTurnStart");
            var singleUse = new SingleUseWave { OwnerCharater = _players[0] };
            _battle.InstallActionCard(singleUse, 0);
            int beforeSingleUse = enemy.Life;
            Require(_battle.BuildTurnEndAttackPreview().Single().Damage == 20, "preview skips exhausted slot");
            await _battle.ResolveInstalledActionCardsAsync(CancellationToken.None);
            Require(!_battle.IsActionCardInstalled(singleUse) && beforeSingleUse - enemy.Life == 20,
                "engine does not repeat an exhausted card");

            GameInfo.Relics = [new(RelicID.MirrorReflection, -1)];
            var target = _players[0];
            target.UpdataBlock(12 - target.Block);
            int health = target.Life, attackerHealth = enemy.Life;
            var hits = Skill.PreviewEffectEntry.Damage(target, 16, 2, 1, enemy);
            var defender = new Battle.IncomingDamageForecast(target);
            var attacker = new Battle.IncomingDamageForecast(enemy);
            attacker.BeginEnemyTurn();
            defender.AddAttack(hits, 0, attacker);
            Require(defender.Loss == 4 && attacker.Reflected == 12 && attacker.Loss == 12
                && enemy.Life == attackerHealth && target.Block == 12 && target.Life == health,
                "multi-hit forecast reflects only blocked damage without changing combat state");
            attacker = new Battle.IncomingDamageForecast(enemy, new() { RemainingImmunity = 1, RemainingBlock = 3 });
            new Battle.IncomingDamageForecast(target).AddAttack(hits, 0, attacker);
            Require(attacker.Reflected == 12 && attacker.Blocked == 3 && attacker.Loss == 1,
                "attacker immunity and block resolve per reflected hit");
            await target.GetHurt(3, enemy);
            await target.GetHurt(2, enemy, Character.DamageKind.Attack, ignoreBlock: true);
            Require(enemy.Life == attackerHealth && target.Block == 9, "no reflection for non-attacks or bypass");
            await target.GetHurt(4, enemy, Character.DamageKind.Attack);
            Require(enemy.Life == attackerHealth - 4 && target.Block == 5, "fully blocked hit");
            await target.GetHurt(8, enemy, Character.DamageKind.Attack);
            Require(enemy.Life == attackerHealth - 9 && target.Life == health - 5 && target.Block == 0,
                "partial block reflects only consumed block");
            await target.GetHurt(2, enemy, Character.DamageKind.Attack);
            Require(enemy.Life == attackerHealth - 9 && target.Life == health - 7, "unblocked attacks do not reflect");
            foreach (var player in _players) player.UpdataBlock(4 - player.Block);
            enemy.AttackBuffs.Clear();
            int beforeGroupAttack = enemy.Life;
            var reflected = _battle.BuildIncomingDamagePreviewEntries().Single(entry => entry.Target == enemy);
            Require(reflected.Reflected == 12 && reflected.Loss == 12, "group attack preview sums all three allies");
            await enemy.CurrentIntentionSkill.Effect();
            Require(beforeGroupAttack - enemy.Life == reflected.Loss, "group attack reflects the previewed amount");
            GD.Print("[RegionThreeRegression] boss relics PASS");
        } finally {
            GameInfo.PlayerCharacters = roster;
            GameInfo.Relics = original;
        }
    }

    private static Skill.PreviewEffectEntry[] Damage(EnemyCharacter enemy) => enemy.CurrentIntentionSkill
        .GetOrderedIntentionEffects().Where(x => x.Kind == Skill.PreviewEffectKind.Damage).ToArray();

    private static void Require(bool ok, string message) {
        if (!ok) throw new InvalidOperationException(message);
    }

    private partial class SingleUseWave : TestWave {
        public override int ExhaustAfterExecutions => 1;
    }

    private partial class TestWave : Skill {
        public override SkillTypes SkillType => SkillTypes.Permanent;
        public override int EnergyCost => 0;
        public override int ExhaustAfterExecutions => 0;
        protected override SkillPlan BuildPlan() => new(this, AttackStep(10, multiplier: 0, target: HostileTargetReference.All, times: 2));
    }
}
