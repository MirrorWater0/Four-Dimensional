using System.Linq;
using Godot;

public partial class CharacterControl {
    private Label _eliteReadout;
    private Line2D _redThread;
    private Skill _threadPreviewCard;
    private Skill _threadIntention;
    private Character _threadTarget;
    private int _eliteRevision = -1;

    internal void NotifyManualCardPaid(Skill card, int paidEnergy) {
        if (_activeQueuedCardPlay?.Skill != card || _activeQueuedCardPlay.FreeEnergyCost) return;
        _activeQueuedCardPlay.PaidEnergy = paidEnergy;
        foreach (var enemy in BattleNode.EnemiesList)
            if (enemy is ObsessionElite { State: Character.CharacterState.Normal } hunter)
                hunter.OnManualCard(card);
    }

    internal void UpdateEliteDisplay(ObsessionElite elite) {
        if (!_uiBuilt || !IsInstanceValid(elite)) return;
        bool show = elite.State == Character.CharacterState.Normal && elite.CurrentIntentionSkill != null
            && !IsPileOverlayVisible() && !IsBlockingMenuOpen() && !IsBattleInputSuspended();
        show &= Visible && BattleNode.IsResolvingPlayerTeamActionPhase && !elite.HasActiveStun()
            && !BattleNode.IsPreparingPlayerTeamHand && !_isResolvingEndTurn;
        if (!show) {
            _eliteReadout?.Hide();
            _redThread?.Hide();
            _eliteRevision = -1;
            return;
        }

        if (_eliteReadout == null) {
            _eliteReadout = new Label {
                HorizontalAlignment = HorizontalAlignment.Center, MouseFilter = MouseFilterEnum.Ignore,
                VerticalAlignment = VerticalAlignment.Center, Size = new(248, 66),
                Position = new Vector2(1656, 628), Theme = Theme,
            };
            _eliteReadout.AddThemeFontSizeOverride("font_size", 21);
            _eliteReadout.AddThemeColorOverride("font_color", new Color("ffb3ba"));
            _eliteReadout.AddThemeColorOverride("font_outline_color", new Color("101320"));
            _eliteReadout.AddThemeConstantOverride("outline_size", 6);
            GetParent().AddChild(_eliteReadout);
        }
        _eliteReadout.Show();
        UpdateRedThread(elite);
        _eliteRevision = BattleNode.HandPreviewContextRevision;
    }

    private void UpdateRedThread(ObsessionElite hunter) {
        if (_redThread == null) {
            _redThread = new Line2D {
                Width = 3, DefaultColor = new Color("ed3855db"), Antialiased = true,
                Points = new Vector2[17], ZIndex = -1,
            };
            AddChild(_redThread);
        }
        Skill hovered = _manualTargetArrowSelectionActive ? _manualTargetArrowSkill
            : _liftedCardIndex >= 0 ? _liftedCardSkill : _hoveredCardIndex >= 0 ? GetHandSkill(_hoveredCardIndex) : null;
        if (HasActiveStun(hovered?.OwnerCharater) || _isDiscardSelectionActive || _isPileCardSelectionActive)
            hovered = null;
        var intent = hunter.CurrentIntentionSkill;
        if (_eliteRevision != BattleNode.HandPreviewContextRevision || _threadPreviewCard != hovered
            || _threadIntention != intent || !IsInstanceValid(_threadTarget)) {
            _threadPreviewCard = hovered;
            _threadIntention = intent;
            var candidates = Skill.ChooseHostileTargetsByOrder(hunter, returnDummyWhenEmpty: false, applyTaunt: true);
            _threadTarget = hunter.SelectVictim(candidates, hovered);
            if (_threadTarget != null) {
                var hit = intent.GetPreviewHostileDamageEntries(includeTargetVulnerable: false).FirstOrDefault();
                int stacks = _threadTarget.HurtBuffs.FirstOrDefault(b => b.ThisBuffName == Buff.BuffName.Vulnerable)?.Stack ?? 0;
                int damage = (int)Buff.ApplyVulnerableDamage(hit.Damage / Mathf.Max(hit.HitCount, 1), _threadTarget, hunter, stacks);
                string hits = hit.HitCount > 1 ? $" × {hit.HitCount}" : "";
                string disaster = ObsessionElite.DisasterStacks > 0 ? $"   灾祸 +{ObsessionElite.DisasterStacks * hit.HitCount}" : "";
                _eliteReadout.Text = $"牵丝   {_threadTarget.CharacterName}\n{damage}{hits}{disaster}";
            }
        }
        _redThread.Visible = _eliteReadout.Visible = IsInstanceValid(_threadTarget);
        if (!_redThread.Visible) return;
        Vector2 start = hunter.Sprite.GetGlobalTransformWithCanvas() * new Vector2(-698, 546) - GlobalPosition;
        Vector2 end = GetManualTargetCandidateScreenCenter(_threadTarget) - GlobalPosition;
        for (int i = 0; i <= 16; i++) {
            float t = i / 16f;
            _redThread.SetPointPosition(i, start.Lerp(end, t) + Vector2.Down * (120 * t * (1 - t)));
        }
    }
}
