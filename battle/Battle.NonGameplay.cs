using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;

public partial class Battle
{
    public event Action<Character, PropertyType, int, Character> PropertyIncreased;

    private sealed class EffectSourceContext
    {
        public EffectSourceContext(int contextId, Character sourceCharacter, string actionName, Skill card)
        {
            Card = card;
            ContextId = contextId;
            SourceCharacter = sourceCharacter;
            ActionName = actionName;
        }

        public Skill Card { get; }
        public int ContextId { get; }
        public Character SourceCharacter { get; }
        public string ActionName { get; }
    }

    private sealed class DamageRecordEntry
    {
        public DamageRecordEntry(
            int effectSourceContextId,
            Character sourceCharacter,
            Character targetCharacter,
            int actualDamage,
            int blockedDamage
        )
        {
            EffectSourceContextId = effectSourceContextId;
            SourceCharacter = sourceCharacter;
            TargetCharacter = targetCharacter;
            ActualDamage = actualDamage;
            BlockedDamage = blockedDamage;
        }

        public int EffectSourceContextId { get; }
        public Character SourceCharacter { get; }
        public Character TargetCharacter { get; }
        public int ActualDamage { get; }
        public int BlockedDamage { get; }
    }

    private sealed class EffectSourceScope : IDisposable
    {
        private readonly Battle _battle;
        private bool _disposed;

        public EffectSourceScope(Battle battle)
        {
            _battle = battle;
        }

        public void Dispose()
        {
            if (_disposed)
                return;

            _disposed = true;
            _battle.PopEffectSource();
        }
    }

    [Export]
    public bool HoverPerfLogEnabled { get; set; } = true;

    [Export]
    public double HoverPerfFrameSpikeMs { get; set; } = 28.0;

    [Export]
    public double HoverPerfWorkSpikeMs { get; set; } = 2.0;

    [Export]
    public bool PilePerfLogEnabled { get; set; } = true;

    [Export]
    public bool PilePerfAlwaysLogSummary { get; set; } = true;

    [Export]
    public double PilePerfWorkSpikeMs { get; set; } = 2.0;

    private ulong _lastHoverPerfTickMsec;
    private ulong _lastHoverFrameSpikeLogTickMsec;
    private string _lastHoverPerfLabel = string.Empty;
    private string _lastHoverPerfCharacter = string.Empty;

    public RichTextLabel BattleRecord => field ??= GetNodeOrNull<RichTextLabel>("UI/BattleRecord");
    public Control BattleRecordPlate =>
        field ??= GetNodeOrNull<Control>("UI/BattleRecordPlate");
    public Button RecordButton => field ??= GetNodeOrNull<Button>("UI/RecordButton");
    private Label RoundLabel => field ??= GetNodeOrNull<Label>("UI/RoundLabel");

    private void RefreshRoundLabel()
    {
        if (RoundLabel != null)
            RoundLabel.Text = I18n.Format("ui.battle.round_number", "第 {value} 回合", ("value", Math.Max(1, ElapsedTurnCount)));
    }

    private const float RecordSlideDuration = 0.2f;
    private const float RecordHideMargin = 18f;
    private const string RecordIndexColor = "#b0b6c2";
    private const string RecordSourceColor = "#ffd36b";
    private const string RecordTargetColor = "#8fd3ff";
    private const string RecordSkillColor = "#b56bff";
    private const string RecordDamageColor = "#ff7b7b";
    private const string RecordHealColor = "#6bff8f";
    private const string RecordNeutralColor = "#d9e2f2";
    private bool _recordInitialized;
    private bool _recordVisible;
    public bool IsBattleRecordOpen => _recordVisible;
    private float _recordVisibleLeft;
    private float _recordVisibleRight;
    private float _recordHiddenLeft;
    private float _recordHiddenRight;
    private Tween _recordTween;
    private int _recordIndex;
    private int _nextEffectSourceContextId;
    public int PlayerBattleHealCount { get; private set; }
    private readonly List<EffectSourceContext> _effectSourceStack = new();
    private readonly List<DamageRecordEntry> _damageRecords = new();
    private readonly Dictionary<Character, int> _playerDamageTotals = new();
    private readonly Dictionary<ulong, IncomingDamageReadout> _incomingDamageReadouts = new();
    private HashSet<Character> _enemyAttackTargets = new();
    internal event Action EnemyAttackTargetsChanged;
    internal bool IsEnemyAttackTarget(Character character) => _enemyAttackTargets.Contains(character);
    private bool _suppressIncomingDamagePreview;

    public bool HasEffectSourceContext => _effectSourceStack.Count > 0;

    private void InitializeNonGameplayUi()
    {
        UsedSkills.Clear();
        UsedSkills.ItemAdded -= OnSkillUsed;
        UsedSkills.ItemAdded += OnSkillUsed;
        _recordIndex = 0;
        _nextEffectSourceContextId = 0;
        PlayerBattleHealCount = 0;
        _damageRecords.Clear();
        _playerDamageTotals.Clear();
        if (BattleRecord != null)
        {
            BattleRecord.Text = string.Empty;
        }

        InitializeBattleAutomationLog();
        InitRecordButton();
        RefreshRoundLabel();
    }

    public void RefreshIncomingDamagePreviewFromSettings() => RefreshIncomingDamagePreview();

    public void SetIncomingDamagePreviewSuppressed(bool suppressed)
    {
        if (_suppressIncomingDamagePreview == suppressed)
            return;

        _suppressIncomingDamagePreview = suppressed;
        if (_suppressIncomingDamagePreview)
            HideIncomingDamagePreview();
        else
            RefreshIncomingDamagePreview();
    }

    private void RefreshIncomingDamagePreview(TurnEndAttackPreview[] outcomes = null)
    {
        UserSettings.EnsureLoaded();
        if (!IsBattleAlive())
        {
            HideIncomingDamagePreview();
            return;
        }

        // An executing intention still describes every hit, including those already applied.
        // Keep tracking its targets, but only show the forecast while the player is planning.
        bool showNumbers = !_suppressIncomingDamagePreview && UserSettings.ShowIncomingDamagePreview
            && CanShowActionDamagePreview();
        outcomes ??= showNumbers ? BuildActionOutcomePreview() : [];
        var targets = new HashSet<Character>();
        var entries = BuildIncomingDamagePreviewEntries(outcomes, targets);
        if (!_enemyAttackTargets.SetEquals(targets))
        {
            _enemyAttackTargets = targets;
            EnemyAttackTargetsChanged?.Invoke();
        }
        if (!showNumbers)
        {
            HideIncomingDamagePreview();
            return;
        }

        var usedTargets = new HashSet<ulong>();
        foreach (var entry in entries)
        {
            Character target = entry.Target;
            if (target.Life <= 0)
                continue;
            ulong id = target.GetInstanceId();
            usedTargets.Add(id);
            if (!_incomingDamageReadouts.TryGetValue(id, out var readout) || !IsInstanceValid(readout))
            {
                readout = new IncomingDamageReadout();
                target.LifeBar.AddChild(readout);
                _incomingDamageReadouts[id] = readout;
            }
            readout.UpdateForecast(target, entry.Value, Math.Min(entry.Loss, target.Life), entry.BlockGained);
            if (!target.IsPlayer) readout.SetDamageTooltip(entry.Outcome, entry.Reflected, entry.Blocked);
        }

        foreach (var (id, readout) in _incomingDamageReadouts.ToArray())
        {
            if (!IsInstanceValid(readout))
                _incomingDamageReadouts.Remove(id);
            else if (!usedTargets.Contains(id))
                readout.Hide();
        }
    }

    private bool CanShowActionDamagePreview() => IsBattleAlive() && !HasBattleEnded()
        && IsResolvingPlayerTeamActionPhase && CharacterControl?.CanShowTurnEndAttackPreview == true;

    internal sealed class IncomingDamageForecast(Character target, TurnEndAttackPreview outcome = null)
    {
        public Character Target { get; } = target;
        public TurnEndAttackPreview Outcome { get; } = outcome;
        public int Value { get; private set; } = outcome?.IncomingDamage ?? 0;
        public int Loss { get; private set; } = outcome?.Damage ?? 0;
        public int Blocked { get; private set; } = outcome?.Blocked ?? 0;
        public int Reflected { get; private set; }
        public int BlockGained { get; } = outcome?.BlockGained ?? 0;
        private int _block = outcome?.RemainingBlock ?? target.Block;
        private int _immunity = outcome?.RemainingImmunity ?? 0;

        public void BeginEnemyTurn() {
            if (Target.ClearsBlockOnActionStart)
                _block -= StartActionBuff.TurnStartBlockLoss(Target, _block);
        }

        public void AddAttack(Skill.PreviewEffectEntry entry, int additionalHits, IncomingDamageForecast attacker) {
            int hits = entry.HitCount + additionalHits;
            int perHit = entry.Value / entry.HitCount;
            if (attacker == null || entry.IsDirectDamage) {
                Receive(entry.Value + perHit * additionalHits, hits);
                return;
            }

            // Reflect each blocked hit independently. An early kill stops the remaining hits.
            for (int i = 0; i < hits && Loss < Target.Life && attacker.Loss < attacker.Target.Life; i++) {
                int blocked = Receive(perHit + (i < entry.Value % entry.HitCount ? 1 : 0), 1);
                if (blocked <= 0) continue;
                attacker.Reflected += blocked;
                attacker.Receive(blocked, 1);
            }
        }

        private int Receive(int total, int hits) {
            Value += total;
            // A stack cancels one hit before block, not the whole skill. As in the action
            // simulation, any division remainder belongs to the first hits of this step.
            int immuneHits = Math.Min(_immunity, hits);
            _immunity -= immuneHits;
            int prevented = (total / hits) * immuneHits + Math.Min(total % hits, immuneHits);
            int damage = total - prevented;
            int blocked = Math.Min(_block, damage);
            _block -= blocked;
            Blocked += blocked;
            Loss += damage - blocked;
            return blocked;
        }
    }

    internal IncomingDamageForecast[] BuildIncomingDamagePreviewEntries(
        TurnEndAttackPreview[] outcomes = null, HashSet<Character> enemyTargets = null)
    {
        var totals = new Dictionary<Character, IncomingDamageForecast>();
        bool mirror = HasRunRelic(RelicID.MirrorReflection);
        bool preserveHitOrder = mirror;
        if (outcomes != null)
            foreach (var outcome in outcomes)
            {
                // Enemy hits have already been resolved by the installed-card simulation.
                totals[outcome.Target] = new IncomingDamageForecast(outcome.Target, outcome);
                preserveHitOrder |= outcome.RemainingImmunity > 0;
            }
        foreach (var source in GetIncomingDamagePreviewSources())
        {
            Character sourceCharacter = source?.SourceCharacter;
            if (source == null || sourceCharacter == null || source.HasActiveStun())
                continue;
            if (totals.TryGetValue(sourceCharacter, out var projected) && projected.Outcome?.CancelsIntention == true)
                continue;

            Skill skill = source.CurrentIntentionSkill;
            if (skill == null)
                continue;

            if (mirror && !sourceCharacter.IsPlayer) {
                projected ??= totals[sourceCharacter] = new IncomingDamageForecast(sourceCharacter);
                projected.BeginEnemyTurn();
            }

            skill.OwnerCharater = sourceCharacter;
            // The hover summary combines unequal damage steps and loses their order.
            var effects = preserveHitOrder ? skill.GetOrderedIntentionEffects() : skill.GetPreviewEffectEntries();
            foreach (Skill.PreviewEffectEntry entry in effects)
            {
                if (
                    entry.Kind != Skill.PreviewEffectKind.Damage
                    || entry.Target == null
                    || !GodotObject.IsInstanceValid(entry.Target)
                    || !entry.Target.IsPlayer
                    || entry.Target.State != Character.CharacterState.Normal
                    || !Skill.IsCurrentlyHostileTargetable(sourceCharacter, entry.Target)
                )
                {
                    continue;
                }

                // Targeting is independent of blocked damage and of friendly turn-end effects.
                if (!sourceCharacter.IsPlayer && entry.Target.Life > 0)
                    enemyTargets?.Add(entry.Target);
                if (entry.Value < 0)
                    continue;

                if (!totals.TryGetValue(entry.Target, out var forecast))
                    totals[entry.Target] = forecast = new IncomingDamageForecast(entry.Target);
                forecast.AddAttack(entry, projected?.Outcome?.AdditionalAttackHits ?? 0,
                    mirror && !sourceCharacter.IsPlayer ? projected : null);
            }
        }

        return totals.Values
            .Where(entry => entry.Value > 0)
            .OrderBy(entry => entry.Target.PositionIndex)
            .ToArray();
    }

    private IEnumerable<IIntentionPreviewSource> GetIncomingDamagePreviewSources()
    {
        if (_activeEnemyPhaseOrder.Count > 0)
        {
            int startIndex = Math.Max(_activeEnemyPhaseIndex + 1, 0);
            if (
                CurrentActionCharacter is IIntentionPreviewSource currentSource
                && IsCharacterAlive(currentSource.SourceCharacter)
            )
            {
                yield return currentSource;
                if (currentSource.SourceCharacter is EnemyCharacter currentEnemy)
                {
                    foreach (var summon in GetLivingEnemySummonIntentionSources(currentEnemy))
                        yield return summon;
                }
            }

            for (int i = startIndex; i < _activeEnemyPhaseOrder.Count; i++)
            {
                EnemyCharacter enemy = _activeEnemyPhaseOrder[i];
                if (enemy != null && GodotObject.IsInstanceValid(enemy) && IsCharacterAlive(enemy))
                {
                    yield return enemy;
                    foreach (var summon in GetLivingEnemySummonIntentionSources(enemy))
                        yield return summon;
                }
            }
            yield break;
        }

        foreach (EnemyCharacter enemy in GetEnemyPhaseActionOrder())
        {
            if (enemy != null && GodotObject.IsInstanceValid(enemy) && IsCharacterAlive(enemy))
            {
                yield return enemy;
                foreach (var summon in GetLivingEnemySummonIntentionSources(enemy))
                    yield return summon;
            }
        }
    }

    private static IEnumerable<IIntentionPreviewSource> GetLivingEnemySummonIntentionSources(
        Character summoner
    )
    {
        if (summoner?.Summons == null)
            yield break;

        foreach (var summon in summoner.Summons)
        {
            if (
                summon != null
                && GodotObject.IsInstanceValid(summon)
                && !summon.IsPlayer
                && IsCharacterAlive(summon)
            )
            {
                yield return summon;
            }
        }
    }

    private void HideIncomingDamagePreview()
    {
        foreach (var readout in _incomingDamageReadouts.Values)
            if (IsInstanceValid(readout)) readout.Hide();
    }

    private void FreeIncomingDamagePreviewLabels()
    {
        foreach (var readout in _incomingDamageReadouts.Values)
            if (IsInstanceValid(readout)) readout.QueueFree();
        _incomingDamageReadouts.Clear();
    }

    private static Vector2 GetTargetScreenPosition(Character target)
    {
        if (target == null || !GodotObject.IsInstanceValid(target))
            return Vector2.Zero;

        return target.GetGlobalTransformWithCanvas().Origin;
    }

    public override void _Process(double delta)
    {
        PollSkillTuningAutoReload(delta);
        if (!WarmupMode && EnemiesList is [ObsessionElite hunter])
            CharacterControl?.UpdateEliteDisplay(hunter);
        if (!WarmupMode && EnemiesList is [Eternity boss] && IsInstanceValid(boss))
            CharacterControl?.UpdateEternityClock(boss);
        if (IsHistoryPlayback) { DriveReplay(delta); return; }
        PollTurnEndAttackPreview(delta);

        if (!HoverPerfLogEnabled || WarmupMode)
            return;

        double frameMs = delta * 1000.0;
        if (frameMs < HoverPerfFrameSpikeMs)
            return;

        ulong now = Time.GetTicksMsec();
        ulong elapsedFromHover =
            _lastHoverPerfTickMsec == 0 ? ulong.MaxValue : now - _lastHoverPerfTickMsec;
        if (elapsedFromHover > 500)
            return;

        if (now - _lastHoverFrameSpikeLogTickMsec < 120)
            return;

        _lastHoverFrameSpikeLogTickMsec = now;
        LogHoverPerf(
            $"frame spike {frameMs:F1}ms, {elapsedFromHover}ms after {_lastHoverPerfLabel} on {_lastHoverPerfCharacter}"
        );
    }

    public void MarkHoverPerfEvent(Character character, string label)
    {
        if (!HoverPerfLogEnabled)
            return;

        _lastHoverPerfTickMsec = Time.GetTicksMsec();
        _lastHoverPerfLabel = label ?? "hover";
        _lastHoverPerfCharacter = GetCharacterLogName(character);
    }

    public void LogHoverPerfWork(Character character, string label, ulong startUsec)
    {
        if (!HoverPerfLogEnabled)
            return;

        double elapsedMs = (Time.GetTicksUsec() - startUsec) / 1000.0;
        MarkHoverPerfEvent(character, label);
        if (elapsedMs < HoverPerfWorkSpikeMs)
            return;

        LogHoverPerf($"{label} work {elapsedMs:F2}ms on {GetCharacterLogName(character)}");
    }

    public void LogHoverPerfDuration(Character character, string label, double elapsedMs)
    {
        if (!HoverPerfLogEnabled)
            return;

        MarkHoverPerfEvent(character, label);
        if (elapsedMs < HoverPerfWorkSpikeMs)
            return;

        LogHoverPerf($"{label} work {elapsedMs:F2}ms on {GetCharacterLogName(character)}");
    }

    private void LogHoverPerf(string text)
    {
        string line = $"[HoverPerf] {text}";
        GD.Print(line);
    }

    public void MarkPilePerfEvent(string label)
    {
        MarkHoverPerfEvent(null, label ?? "pile");
    }

    public void LogPilePerf(string text)
    {
        if (!PilePerfLogEnabled)
            return;

        GD.Print($"[PilePerf] {text}");
    }

    public void LogPilePerfSummary(string text)
    {
        if (!PilePerfLogEnabled || !PilePerfAlwaysLogSummary)
            return;

        LogPilePerf(text);
    }

    public void LogPilePerfWork(string label, ulong startUsec)
    {
        if (!PilePerfLogEnabled)
            return;

        double elapsedMs = (Time.GetTicksUsec() - startUsec) / 1000.0;
        MarkPilePerfEvent(label);
        if (elapsedMs < PilePerfWorkSpikeMs)
            return;

        LogPilePerf($"{label} work {elapsedMs:F2}ms");
    }

    private static string GetCharacterLogName(Character character)
    {
        if (character == null)
            return "<null>";

        return string.IsNullOrWhiteSpace(character.CharacterName)
            ? character.Name
            : character.CharacterName;
    }

    public IDisposable PushEffectSource(Character sourceCharacter, string actionName = null, Skill card = null)
    {
        _effectSourceStack.Add(
            new EffectSourceContext(++_nextEffectSourceContextId, sourceCharacter, actionName, card)
        );
        return new EffectSourceScope(this);
    }

    private void PopEffectSource()
    {
        if (_effectSourceStack.Count == 0)
            return;

        _effectSourceStack.RemoveAt(_effectSourceStack.Count - 1);
        if (_effectSourceStack.Count == 0 && _battleOverCheckPendingAfterEffect)
        {
            _battleOverCheckPendingAfterEffect = false;
            QueueBattleOverCheck();
        }
    }

    private EffectSourceContext GetCurrentEffectSourceContext() =>
        _effectSourceStack.Count > 0 ? _effectSourceStack[^1] : null;

    private string GetRecordCharacterName(Character character)
    {
        if (character == null)
            return "系统";

        string baseName = GetRecordBaseCharacterName(character);
        if (ShouldNumberEnemyInRecord(character, baseName))
            return $"{baseName} {GetEnemyRecordNumber(character, baseName)}";

        return baseName;
    }

    private static string GetRecordBaseCharacterName(Character character)
    {
        if (character == null)
            return "系统";

        if (!string.IsNullOrWhiteSpace(character.CharacterName))
            return character.CharacterName;
        if (!string.IsNullOrWhiteSpace(character.Name))
            return character.Name;

        return character.GetType().Name;
    }

    private bool ShouldNumberEnemyInRecord(Character character, string baseName)
    {
        if (character == null || character.IsPlayer || string.IsNullOrWhiteSpace(baseName))
            return false;

        return GetEnemyRecordNameGroup(baseName).Skip(1).Any();
    }

    private int GetEnemyRecordNumber(Character character, string baseName)
    {
        Character[] group = GetEnemyRecordNameGroup(baseName);
        for (int i = 0; i < group.Length; i++)
        {
            if (group[i] == character)
                return i + 1;
        }

        return Math.Max(1, group.Length + 1);
    }

    private Character[] GetEnemyRecordNameGroup(string baseName)
    {
        return GetTeamCharacters(isPlayer: false, includeSummons: true)
            .Where(character =>
                character != null
                && GodotObject.IsInstanceValid(character)
                && string.Equals(
                    GetRecordBaseCharacterName(character),
                    baseName,
                    StringComparison.Ordinal
                )
            )
            .OrderBy(character => character.PositionIndex)
            .ThenBy(character => character.GetInstanceId())
            .ToArray();
    }

    private string FormatRecordActor(Character character, string color, string fallback = "系统")
    {
        string name = character == null ? fallback : GetRecordCharacterName(character);
        return $"[color={color}]{name}[/color]";
    }

    private string FormatRecordSource(Character explicitSource = null)
    {
        EffectSourceContext context = GetCurrentEffectSourceContext();
        Character sourceCharacter =
            explicitSource ?? context?.SourceCharacter ?? CurrentActionCharacter;
        string actor = FormatRecordActor(sourceCharacter, RecordSourceColor);
        bool sameSourceAsContext =
            explicitSource == null
            || context?.SourceCharacter == null
            || context.SourceCharacter == explicitSource;
        if (!string.IsNullOrWhiteSpace(context?.ActionName) && sameSourceAsContext)
            return $"{actor}[color={RecordIndexColor}][{context.ActionName}][/color]";

        return actor;
    }

    private void AppendRecordLine(string line, bool indent = false, string kind = "effect", Character source = null, Character target = null, int amount = 0, int blocked = 0)
    {
        if (kind != "effect" && kind != "damage" && (IsRecordingActions || IsHistoryPlayback)) {
            var context = GetCurrentEffectSourceContext();
            NoteCardSettlement(kind, context?.Card, source ?? context?.SourceCharacter, target, amount, blocked);
        }
        var record = BattleRecord;
        if (record == null || string.IsNullOrWhiteSpace(line))
            return;

        record.AppendText(indent ? $"    {line}\n" : $"{line}\n");
        RecordAutomationEvent(
            "record_line",
            new Dictionary<string, object>
            {
                ["line"] = line,
                ["indent"] = indent,
            }
        );
    }

    internal IEnumerable<PlayerCharacter> ShadowFormOwnersForPlay(Skill skill) {
        if (skill?.SkillType != Skill.SkillTypes.Attack || skill.OwnerCharater is not PlayerCharacter attacker
            || !attacker.TriggersSkillUseEvents || attacker.BattleNode != this || HasBattleEnded() || !IsBattleAlive())
            yield break;

        foreach (var owner in GetTeamCharacters(true, includeSummons: false).OfType<PlayerCharacter>()) {
            if (owner != attacker && GodotObject.IsInstanceValid(owner) && IsCharacterAlive(owner)
                && owner.HasActiveStartActionBuff(Buff.BuffName.Invisible)
                && owner.AttackBuffs.Any(buff => buff?.ThisBuffName == Buff.BuffName.Shadow && buff.Stack > 0))
                yield return owner;
        }
    }

    public void RecordDamage(
        Character target,
        int actualDamage,
        int blockedDamage = 0,
        Character source = null
    )
    {
        if (target == null)
            return;

        EffectSourceContext context = GetCurrentEffectSourceContext();
        Character resolvedSource = source ?? context?.SourceCharacter ?? CurrentActionCharacter;
        _damageRecords.Add(
            new DamageRecordEntry(
                context?.ContextId ?? 0,
                resolvedSource,
                target,
                actualDamage,
                blockedDamage
            )
        );
        NoteCardSettlement("damage", context?.Card, resolvedSource, target, actualDamage, blockedDamage);
        RecordPlayerDamageTotal(target, actualDamage);
        RecordAutomationEvent(
            "damage",
            new Dictionary<string, object>
            {
                ["source"] = CharacterAutomationId(resolvedSource),
                ["target"] = CharacterAutomationId(target),
                ["actualDamage"] = actualDamage,
                ["blockedDamage"] = blockedDamage,
            }
        );

        string sourceText = FormatRecordSource(source);
        string targetText = FormatRecordActor(target, RecordTargetColor, "未知目标");
        string line =
            actualDamage > 0
                ? $"{sourceText} -> {targetText}  造成  [color={RecordDamageColor}]{actualDamage}[/color] 点伤害"
                : $"{sourceText} -> {targetText}  未造成伤害";

        if (blockedDamage > 0)
            line += $"(格挡吸收 [color={RecordNeutralColor}]{blockedDamage}[/color])";

        AppendRecordLine(line, true, "damage", resolvedSource, target, actualDamage, blockedDamage);
        if (actualDamage > 0)
            QueueBattleEffect(() => TriggerSanctuaryOnLifeChangedAsync(target), "圣域：生命变化");
    }

    private void RecordPlayerDamageTotal(Character target, int totalDamage)
    {
        if (totalDamage <= 0 || target is not PlayerCharacter player)
        {
            return;
        }

        _playerDamageTotals[player] = _playerDamageTotals.TryGetValue(player, out int current)
            ? current + totalDamage
            : totalDamage;
    }

    public List<string> BuildPlayerDamageSummaryLines()
    {
        var lines = new List<string>();
        var players = PlayersList?
            .Where(player => player != null && GodotObject.IsInstanceValid(player))
            .ToArray();

        if (players != null && players.Length > 0)
        {
            foreach (var player in players)
            {
                string name = GetRecordBaseCharacterName(player);
                int damage = _playerDamageTotals.TryGetValue(player, out int total) ? total : 0;
                lines.Add($"{name} {damage}");
            }

            return lines;
        }

        foreach (var entry in _playerDamageTotals.OrderBy(entry => GetRecordBaseCharacterName(entry.Key)))
        {
            if (entry.Key == null)
                continue;

            lines.Add($"{GetRecordBaseCharacterName(entry.Key)} {entry.Value}");
        }

        return lines;
    }

    internal int GetSkillLifeLoss(Skill skill, Character target, bool countHits = false)
    {
        EffectSourceContext context = GetCurrentEffectSourceContext();
        if (context == null || context.Card != skill || target == null)
            return 0;

        int total = 0;
        for (int i = _damageRecords.Count - 1; i >= 0; i--)
        {
            var entry = _damageRecords[i];
            if (entry.EffectSourceContextId < context.ContextId)
                break;
            if (entry.EffectSourceContextId == context.ContextId && entry.SourceCharacter == skill.OwnerCharater
                && entry.TargetCharacter == target && entry.ActualDamage > 0)
                total += countHits ? 1 : entry.ActualDamage;
        }
        return total;
    }

    public int GetLastRecordedDamageFromCurrentEffectSource(
        Character source = null,
        Character target = null,
        bool includeBlockedDamage = false
    )
    {
        EffectSourceContext context = GetCurrentEffectSourceContext();
        if (context == null)
            return 0;

        Character resolvedSource = source ?? context.SourceCharacter ?? CurrentActionCharacter;
        for (int i = _damageRecords.Count - 1; i >= 0; i--)
        {
            DamageRecordEntry entry = _damageRecords[i];
            if (entry.EffectSourceContextId != context.ContextId)
                continue;
            if (resolvedSource != null && entry.SourceCharacter != resolvedSource)
                continue;
            if (target != null && entry.TargetCharacter != target)
                continue;

            return includeBlockedDamage ? entry.ActualDamage + entry.BlockedDamage : entry.ActualDamage;
        }

        return 0;
    }

    public void RecordHeal(Character target, int healAmount, int actualHeal, Character source = null)
    {
        if (target == null || healAmount <= 0)
            return;

        if (target.IsPlayer)
        {
            PlayerBattleHealCount++;
            NotifyHandPreviewContextChanged();
        }

        string sourceText = FormatRecordSource(source);
        string targetText = FormatRecordActor(target, RecordTargetColor, "未知目标");
        string line = actualHeal > 0
            ? $"{sourceText} -> {targetText}  回复  [color={RecordHealColor}]{actualHeal}[/color] 点生命"
            : $"{sourceText} -> {targetText}  受到治疗（生命已满）";
        AppendRecordLine(line, true, "heal", source, target, actualHeal);
        RecordAutomationEvent(
            "heal",
            new Dictionary<string, object>
            {
                ["source"] = CharacterAutomationId(source),
                ["target"] = CharacterAutomationId(target),
                ["actualHeal"] = actualHeal,
            }
        );
        if (actualHeal > 0)
            QueueBattleEffect(() => TriggerSanctuaryOnLifeChangedAsync(target), "圣域：生命变化");
    }

    public void RecordBlockGain(Character target, int blockGain, Character source = null)
    {
        if (target == null || blockGain <= 0)
            return;

        string sourceText = FormatRecordSource(source);
        string targetText = FormatRecordActor(target, RecordTargetColor, "未知目标");
        AppendRecordLine(
            $"{sourceText} -> {targetText}  获得  [color={RecordNeutralColor}]{blockGain}[/color] 点格挡",
            true, "block", source, target, blockGain
        );
        RecordAutomationEvent(
            "block_gain",
            new Dictionary<string, object>
            {
                ["source"] = CharacterAutomationId(source),
                ["target"] = CharacterAutomationId(target),
                ["blockGain"] = blockGain,
            }
        );
    }

    public void RecordEnergyChange(Character target, int delta, Character source = null)
    {
        if (target == null || delta == 0)
            return;

        string sourceText = FormatRecordSource(source);
        string targetText = FormatRecordActor(target, RecordTargetColor, "未知目标");
        string action = delta > 0 ? "获得" : "失去";
        AppendRecordLine(
            $"{sourceText} -> {targetText}  {action}  [color={RecordNeutralColor}]{Math.Abs(delta)}[/color] 点能量",
            true, "energy", source, target, delta
        );
        RecordAutomationEvent(
            "character_energy_change",
            new Dictionary<string, object>
            {
                ["source"] = CharacterAutomationId(source),
                ["target"] = CharacterAutomationId(target),
                ["delta"] = delta,
            }
        );
    }

    public void RecordPlayerEnergyChange(int delta, Character source = null)
    {
        if (delta == 0)
            return;

        string sourceText = FormatRecordSource(source);
        string action = delta > 0 ? "获得" : "失去";
        AppendRecordLine(
            $"{sourceText} -> [color={RecordTargetColor}]玩家能量[/color]  {action}  [color={RecordNeutralColor}]{Math.Abs(delta)}[/color] 点能量",
            true, "energy", source, null, delta
        );
        RecordAutomationEvent(
            "player_energy_change",
            new Dictionary<string, object>
            {
                ["source"] = CharacterAutomationId(source),
                ["delta"] = delta,
            }
        );
    }

    public void RecordPropertyChange(
        Character target,
        PropertyType type,
        int delta,
        Character source = null
    )
    {
        if (target == null || delta == 0)
            return;

        string sourceText = FormatRecordSource(source);
        string targetText = FormatRecordActor(target, RecordTargetColor, "未知目标");
        string action = delta > 0 ? "获得" : "失去";
        int amount = Math.Abs(delta);
        AppendRecordLine(
            $"{sourceText} -> {targetText}  {action}  [color={RecordNeutralColor}]{amount}[/color] 点{Skill.GetColoredPropertyLabel(type)}",
            true, "stat", source, target, delta
        );

        if (delta > 0)
            PropertyIncreased?.Invoke(target, type, delta, source);
        RecordAutomationEvent(
            "property_change",
            new Dictionary<string, object>
            {
                ["source"] = CharacterAutomationId(source),
                ["target"] = CharacterAutomationId(target),
                ["property"] = type.ToString(),
                ["delta"] = delta,
            }
        );
    }

    public void RecordBuffGain(
        Character target,
        Buff.BuffName buffName,
        int stacks,
        Character source = null
    )
    {
        if (target == null || stacks == 0)
            return;

        string sourceText = FormatRecordSource(source);
        string targetText = FormatRecordActor(target, RecordTargetColor, "未知目标");
        AppendRecordLine(
            $"{sourceText} -> {targetText}  获得  [color={RecordNeutralColor}]{stacks}[/color] 层{buffName.GetDescription()}",
            true, "buff", source, target, stacks
        );
        RecordAutomationEvent(
            "buff_gain",
            new Dictionary<string, object>
            {
                ["source"] = CharacterAutomationId(source),
                ["target"] = CharacterAutomationId(target),
                ["buff"] = buffName.ToString(),
                ["stacks"] = stacks,
            }
        );
    }

    public void RecordDebuffImmunityConsume(
        Character target,
        Buff.BuffName? blockedBuffName = null,
        Character source = null
    )
    {
        if (target == null)
            return;

        string sourceText = FormatRecordSource(source);
        string targetText = FormatRecordActor(target, RecordTargetColor, "未知目标");
        string blockedText = blockedBuffName.HasValue
            ? blockedBuffName.Value.GetDescription()
            : "负面状态";
        AppendRecordLine(
            $"{sourceText} -> {targetText}  被{Buff.BuffName.DebuffImmunity.GetDescription()} [color={RecordNeutralColor}]抵消[/color] {blockedText}",
            indent: true
        );
    }

    public void RecordStatusCardInsert(
        Character target,
        SkillID skillId,
        int count,
        bool toHand = false,
        BattleCardPileTarget pileTarget = BattleCardPileTarget.DrawPileCards,
        Character source = null
    )
    {
        if (count <= 0)
            return;

        string sourceText = FormatRecordSource(source);
        string targetText =
            target != null
                ? FormatRecordActor(target, RecordTargetColor, "未知目标")
                : I18n.Tr("battle.record.team_pile", "全队牌堆");
        Skill skill = Skill.GetSkill(skillId);
        string skillName = string.IsNullOrWhiteSpace(skill?.SkillName)
            ? skillId.ToString()
            : skill.SkillName;
        string destination = toHand
            ? "手牌"
            : pileTarget switch
            {
                BattleCardPileTarget.HandCards => "手牌",
                BattleCardPileTarget.DiscardPileCards => "弃牌堆",
                _ => "抽牌堆",
            };
        AppendRecordLine(
            $"{sourceText} -> {targetText}  向{destination}塞入  [color={RecordNeutralColor}]{count}[/color] 张[color={RecordSkillColor}]{skillName}[/color]",
            true, "insert", source, target, count
        );
        RecordAutomationEvent(
            "status_card_insert",
            new Dictionary<string, object>
            {
                ["source"] = CharacterAutomationId(source),
                ["target"] = CharacterAutomationId(target),
                ["skillId"] = skillId.ToString(),
                ["skillName"] = skillName,
                ["count"] = count,
                ["destination"] = destination,
            }
        );
    }

    public void RecordSummon(Character summon, Character source = null)
    {
        if (summon == null)
            return;

        string sourceText = FormatRecordSource(source);
        string targetText = FormatRecordActor(summon, RecordTargetColor, "召唤物");
        AppendRecordLine($"{sourceText} -> {targetText}  召唤登场", true, "summon", source, summon);
        RecordAutomationEvent(
            "summon",
            new Dictionary<string, object>
            {
                ["source"] = CharacterAutomationId(source),
                ["summon"] = CharacterAutomationId(summon),
            }
        );
    }

    public void RecordDying(Character target, Character source = null)
    {
        if (target == null)
            return;

        string targetText = FormatRecordActor(target, RecordTargetColor, "未知目标");
        Character resolvedSource =
            source ?? GetCurrentEffectSourceContext()?.SourceCharacter ?? CurrentActionCharacter;
        if (resolvedSource == null)
        {
            AppendRecordLine($"{targetText}  进入濒死", true, "dying", target: target);
            return;
        }

        string sourceText = FormatRecordSource(source);
        AppendRecordLine($"{sourceText} -> {targetText}  使其进入濒死", true, "dying", resolvedSource, target);
        RecordAutomationEvent(
            "dying",
            new Dictionary<string, object>
            {
                ["source"] = CharacterAutomationId(resolvedSource),
                ["target"] = CharacterAutomationId(target),
            }
        );
    }

    private void OnSkillUsed(Skill skill)
    {
        QueueBattleEffect(() => {
            if (skill?.OwnerCharater != null && GodotObject.IsInstanceValid(skill.OwnerCharater))
                Relic.ApplySkillUsedRelicEffects(skill);
            return Task.CompletedTask;
        }, "出牌触发遗物");

        var record = BattleRecord;
        if (skill == null || record == null)
        {
            return;
        }

        string characterName = skill.OwnerCharater == null
            ? "Unknown"
            : GetRecordCharacterName(skill.OwnerCharater);
        string skillName = string.IsNullOrWhiteSpace(skill.SkillName)
            ? skill.GetType().Name
            : skill.SkillName;
        record.AppendText(
            $"[color={RecordIndexColor}]{++_recordIndex:00}[/color]  [color={RecordSourceColor}]{characterName}[/color]  释放  [color={RecordSkillColor}]{skillName}[/color]\n"
        );
        RecordAutomationEvent(
            "skill_used",
            new Dictionary<string, object>
            {
                ["source"] = CharacterAutomationId(skill.OwnerCharater),
                ["skillId"] = skill.SkillId?.ToString(),
                ["skillName"] = skillName,
                ["skillType"] = skill.SkillType.ToString(),
            }
        );
    }

    private void TriggerVoidOnEnergyGained(int gainedEnergy)
    {
        if (gainedEnergy <= 0 || HasBattleEnded() || !IsBattleAlive())
            return;

        foreach (Character formOwner in GetTeamCharacters(isPlayer: true, includeSummons: true)
            .Where(character => GodotObject.IsInstanceValid(character) && IsCharacterAlive(character)).ToArray())
        {
            foreach (EndActionBuff buff in formOwner.EndActionBuffs?.Where(activeBuff =>
                activeBuff != null && activeBuff.ThisBuffName == Buff.BuffName.Void && activeBuff.Stack > 0)
                .ToArray() ?? Array.Empty<EndActionBuff>())
            {
                int triggers = buff.AccumulateVoidEnergy(gainedEnergy);
                int powerGain = buff.Stack;
                if (triggers > 0)
                    QueueBattleEffect(() => TriggerVoidPowerAsync(formOwner, triggers, powerGain),
                        "虚空：获得能量增力");
            }
        }
    }

    private async Task TriggerVoidPowerAsync(Character formOwner, int triggers, int powerGain)
    {
        for (int i = 0; i < triggers; i++)
        {
            if (!GodotObject.IsInstanceValid(formOwner) || !IsCharacterAlive(formOwner)
                || HasBattleEnded() || !IsBattleAlive())
                return;

            Buff.FlashTriggersOnOwner(formOwner, Buff.BuffName.Void);
            using var _ = formOwner.BeginEffectSource(Buff.GetBuffDisplayName(Buff.BuffName.Void));
            foreach (Character ally in GetTeamCharacters(isPlayer: true, includeSummons: true)
                .Where(character => GodotObject.IsInstanceValid(character) && IsCharacterAlive(character)).ToArray())
            {
                if (!GodotObject.IsInstanceValid(ally) || !IsCharacterAlive(ally))
                    continue;

                await ally.IncreaseProperties(PropertyType.Power, powerGain, formOwner);
            }

            if (HasBattleEnded() || !IsBattleAlive())
                return;
        }
    }

    internal async Task TriggerShadowOnCardPlayedAsync(Skill skill) {
        foreach (var owner in ShadowFormOwnersForPlay(skill).ToArray()) {
            Buff.FlashTriggersOnOwner(owner, Buff.BuffName.Shadow);
            using var source = owner.BeginEffectSource(Buff.GetBuffDisplayName(Buff.BuffName.Shadow));
            foreach (Character ally in GetTeamCharacters(isPlayer: true, includeSummons: true).ToArray()) {
                if (HasBattleEnded() || !IsBattleAlive())
                    return;
                if (GodotObject.IsInstanceValid(ally) && IsCharacterAlive(ally))
                    await ally.IncreaseProperties(PropertyType.Power, 1, owner);
            }
        }
    }

    private async Task TriggerSanctuaryOnLifeChangedAsync(Character affectedCharacter)
    {
        if (
            affectedCharacter == null
            || !GodotObject.IsInstanceValid(affectedCharacter)
            || affectedCharacter.BattleNode != this
            || HasBattleEnded()
            || !IsBattleAlive()
        )
        {
            return;
        }

        Character[] team = GetTeamCharacters(affectedCharacter.IsPlayer, includeSummons: true)
            .Where(character =>
                character != null
                && GodotObject.IsInstanceValid(character)
                && character.State != Character.CharacterState.Dying
            )
            .ToArray();
        Character[] formOwners = team
            .Where(character =>
                character.EndActionBuffs?.Any(buff =>
                    buff != null
                    && buff.ThisBuffName == Buff.BuffName.Sanctuary
                    && buff.Stack > 0
                ) == true
            )
            .ToArray();

        for (int i = 0; i < formOwners.Length; i++)
        {
            Character formOwner = formOwners[i];
            if (formOwner == null || !GodotObject.IsInstanceValid(formOwner))
                continue;

            int sanctuaryStacks =
                formOwner
                    .EndActionBuffs?.Where(buff =>
                        buff != null
                        && buff.ThisBuffName == Buff.BuffName.Sanctuary
                        && buff.Stack > 0
                    )
                    .Sum(buff => buff.Stack) ?? 0;
            if (sanctuaryStacks <= 0)
                continue;

            Buff.FlashTriggersOnOwner(formOwner, Buff.BuffName.Sanctuary);
            using var _ = formOwner.BeginEffectSource(
                Buff.GetBuffDisplayName(Buff.BuffName.Sanctuary)
            );
            for (int j = 0; j < team.Length; j++)
            {
                Character ally = team[j];
                if (ally == null || !GodotObject.IsInstanceValid(ally))
                    continue;

                await ally.IncreaseProperties(
                    PropertyType.Power,
                    sanctuaryStacks,
                    formOwner
                );
            }

            if (HasBattleEnded() || !IsBattleAlive())
                return;
        }
    }

    private void InitRecordButton()
    {
        if (_recordInitialized)
        {
            return;
        }

        var record = BattleRecord;
        var button = RecordButton;
        if (record == null || button == null)
        {
            return;
        }

        _recordVisibleLeft = record.OffsetLeft;
        _recordVisibleRight = record.OffsetRight;

        float width = _recordVisibleRight - _recordVisibleLeft;
        float shift = width + RecordHideMargin;
        _recordHiddenLeft = _recordVisibleLeft + shift;
        _recordHiddenRight = _recordVisibleRight + shift;

        button.Pressed += ToggleRecord;
        _recordVisible = false;
        button.Text = "战报";
        button.TooltipText = "展开战斗记录";
        SetRecordOffsets(_recordHiddenLeft, _recordHiddenRight);
        _recordInitialized = true;
    }

    private void ToggleRecord()
    {
        if (!_recordInitialized)
            InitRecordButton();
        ShowBattleRecord(!_recordVisible);
    }

    private void ShowBattleRecord(bool show)
    {
        var record = BattleRecord;
        if (record == null)
        {
            return;
        }

        _recordVisible = show;
        var button = RecordButton;
        if (button != null)
        {
            button.Text = show ? "收起" : "战报";
            button.TooltipText = show ? "收起战斗记录" : "展开战斗记录";
        }
        _recordTween?.Kill();
        _recordTween = CreateTween();
        _recordTween.SetParallel();
        _recordTween
            .TweenProperty(
                record,
                "offset_left",
                show ? _recordVisibleLeft : _recordHiddenLeft,
                RecordSlideDuration
            )
            .SetTrans(Tween.TransitionType.Sine)
            .SetEase(Tween.EaseType.Out);
        _recordTween
            .TweenProperty(
                record,
                "offset_right",
                show ? _recordVisibleRight : _recordHiddenRight,
                RecordSlideDuration
            )
            .SetTrans(Tween.TransitionType.Sine)
            .SetEase(Tween.EaseType.Out);

        var plate = BattleRecordPlate;
        if (plate == null)
            return;

        _recordTween
            .TweenProperty(
                plate,
                "offset_left",
                show ? _recordVisibleLeft : _recordHiddenLeft,
                RecordSlideDuration
            )
            .SetTrans(Tween.TransitionType.Sine)
            .SetEase(Tween.EaseType.Out);
        _recordTween
            .TweenProperty(
                plate,
                "offset_right",
                show ? _recordVisibleRight : _recordHiddenRight,
                RecordSlideDuration
            )
            .SetTrans(Tween.TransitionType.Sine)
            .SetEase(Tween.EaseType.Out);
    }

    private void SetRecordOffsets(float left, float right)
    {
        var record = BattleRecord;
        if (record == null)
            return;
        record.OffsetLeft = left;
        record.OffsetRight = right;

        var plate = BattleRecordPlate;
        if (plate != null)
        {
            plate.OffsetLeft = left;
            plate.OffsetRight = right;
        }
    }
}
