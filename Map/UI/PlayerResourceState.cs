using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;

public partial class PlayerResourceState : CanvasLayer
{
    private static readonly PackedScene MenuScene = GD.Load<PackedScene>("res://Menu/Menu.tscn");
    private const long MaxDisplayHours = 99;
    private const float AcquireFlightDuration = 0.42f;
    private const float AcquireTargetPulseDuration = 0.1f;
    private static readonly Dictionary<string, Texture2D> PortraitCache = new(StringComparer.Ordinal);
    private static readonly Dictionary<string, string> MapPortraitPaths = new(
        StringComparer.OrdinalIgnoreCase
    )
    {
        ["res://asset/PlayerCharater/Kasiya/KasiyaPortrait.png"] =
            "res://asset/PlayerCharater/Kasiya/KasiyaMapPortrait_v1.png",
        ["res://asset/PlayerCharater/Mariya/MariyaPortrait.png"] =
            "res://asset/PlayerCharater/Mariya/MariyaMapPortrait_v1.png",
        ["res://asset/PlayerCharater/Nightingale/NightingalePortrait.png"] =
            "res://asset/PlayerCharater/Nightingale/NightingaleMapPortrait_v1.png",
        ["res://asset/PlayerCharater/Echo/EchoPortrait.png"] =
            "res://asset/PlayerCharater/Echo/EchoMapPortrait_v1.png",
    };

    private readonly Dictionary<ulong, RelicAssemblyBurst> _relicBursts = new();
    private readonly List<PartyLifeSlot> _partyLifeSlots = new();
    private readonly List<ResourceVisibilitySnapshot> _mapPeekHiddenResources = new();
    private Tip _mapPeekTip;
    private bool _mapPeekButtonHovered;
    private Tween _mapPeekHoverTween;
    private int _activeBattleCount;
    private float? _mapRelicDockTop;
    private int _formationDragIndex = -1;
    private int _formationDropIndex = -1;
    private Vector2 _formationDragStart;
    private bool _formationSettling;
    private CanvasLayer _partyPanel;
    private int _partyPanelOwner = -1;
    private bool _partyPanelLeaving;
    private int _navigationRequest;
    private int _paperHandoff;
    private bool _paperWanted;
    private Tween _paperFade;

    internal float PartyPanelLeftInset => TransitionEnergyControl?.IsVisibleInTree() == true
        ? TransitionEnergyControl.GetGlobalRect().End.X + 24f : 24f;
    private Tween _formationSettleTween;

    [Export(PropertyHint.Range, "0,1080,1")]
    public float BattleRelicDockTop { get; set; } = 126f;

    private sealed class PartyLifeSlot
    {
        public Control Root;
        public TextureRect Portrait;
        public Control StatusPanel;
        public Control MovingRow;
        // The character and its button instances stay together; formation order only moves Root.
        public int CharacterIndex { get; init; }
        public Label FormationNumber;
        public Tween MoveTween;
        public ProgressBar LifeBar;
        public int DisplayLife;
        public float RevealFraction = 1f;
        public StyleBoxFlat LifeFill;
        public PartyActionButton TalentButton;
        public PartyActionButton DeckButton;
        public Label NameLabel;
        public Label ValueLabel;
    }

    private sealed class ResourceVisibilitySnapshot
    {
        public CanvasItem Item;
        public bool Visible;
    }

    public int ElectricityCoin
    {
        get => GameInfo.ElectricityCoin;
        set
        {
            CreateTween()
                .TweenMethod(
                    Callable.From<float>(value =>
                        ElectricityCoinIcon.GetChild<Label>(0).Text = value.ToString()
                    ),
                    GameInfo.ElectricityCoin,
                    value,
                    0.4f
                );
            GameInfo.ElectricityCoin = value;
        }
    }

    public int TransitionEnergy
    {
        get => GameInfo.GetPartyLife();
        set
        {
            GameInfo.SetPartyLifeTotal(value);
            RefreshPartyLifeResource();
        }
    }

    public int CoreEnergy
    {
        get => TransitionEnergy;
        set => TransitionEnergy = value;
    }

    public int TransistionEnergyMax => GameInfo.GetPartyMaxLife();
    public int CoreEnergyMax => GameInfo.GetPartyMaxLife();

    public Control TransitionEnergyControl => field is not null
        && GodotObject.IsInstanceValid(field)
        ? field
        : field = GetNodeOrNull<Control>("TransitionEnergyControl");

    private Label CoreEnergyNameLabel => field is not null
        && GodotObject.IsInstanceValid(field)
        ? field
        : field = TransitionEnergyControl?.GetNodeOrNull<Label>("Label");

    private Label DifficultyLabel => field is not null
        && GodotObject.IsInstanceValid(field)
        ? field
        : field = GetNodeOrNull<Label>("Difficulty");

    public ColorRect ElectricityCoinIcon => field is not null
        && GodotObject.IsInstanceValid(field)
        ? field
        : field = GetNodeOrNull<ColorRect>("ElectricityCoin");

    public List<Relic> RelicList = new();
    private Control RelicDock => field is not null
        && GodotObject.IsInstanceValid(field)
        ? field
        : field = GetNodeOrNull<Control>("RelicDock");
    public VFlowContainer RelicContainer => field is not null
        && GodotObject.IsInstanceValid(field)
        ? field
        : field = GetNodeOrNull<VFlowContainer>("RelicDock/RelicContainer");

    public List<ConsumeItem> Items = new();
    public HBoxContainer ItemContainer => field is not null
        && GodotObject.IsInstanceValid(field)
        ? field
        : field = GetNodeOrNull<HBoxContainer>("ItemsHContainer");
    private Button MenuButton => field is not null
        && GodotObject.IsInstanceValid(field)
        ? field
        : field = GetNodeOrNull<Button>("MenuButton");
    private Button MapPeekButton => field is not null
        && GodotObject.IsInstanceValid(field)
        ? field
        : field = GetNodeOrNull<Button>("MapPeekButton");
    private ColorRect MapPeekIcon => field is not null
        && GodotObject.IsInstanceValid(field)
        ? field
        : field = MapPeekButton?.GetNodeOrNull<ColorRect>("Icon");
    private Map MapNode => field is not null && GodotObject.IsInstanceValid(field)
        ? field
        : field = GetNodeOrNull<Map>("/root/Map");
    private Label TimerValueLabel => field is not null
        && GodotObject.IsInstanceValid(field)
        ? field
        : field = GetNodeOrNull<Label>("StatusPanel/StatusMargin/StatusRow/TimerBlock/Value");
    private Timer SessionTimer => field is not null
        && GodotObject.IsInstanceValid(field)
        ? field
        : field = GetNodeOrNull<Timer>("SessionTimer");
    private CanvasLayer MenuLayer => field is not null
        && GodotObject.IsInstanceValid(field)
        ? field
        : field = GetNodeOrNull<CanvasLayer>("/root/Map/MenuLayer");
    private CanvasLayer FrontUiLayer => field is not null
        && GodotObject.IsInstanceValid(field)
        ? field
        : field = GetNodeOrNull<CanvasLayer>("/root/Map/BattleReadyLayer");
    public Node FrontUiRoot
    {
        get
        {
            CanvasLayer frontLayer = FrontUiLayer;
            return frontLayer != null ? frontLayer : GetTree()?.Root;
        }
    }
    private Menu MenuOverlay => field is not null && GodotObject.IsInstanceValid(field)
        ? field
        : field = MenuLayer?.GetNodeOrNull<Menu>("Menu");
    private DebugConsole DebugConsoleNode =>
        field is not null && GodotObject.IsInstanceValid(field)
            ? field
            : field = GetNodeOrNull<DebugConsole>("/root/Map/DebugConsole");

    public override void _Ready()
    {
        SetProcessUnhandledInput(true);
        SetProcessInput(false);
        GetWindow().FocusExited += CancelFormationDrag;
        EnsureMenuOverlay();
        ElectricityCoin = GameInfo.ElectricityCoin;
        InitTransitionEnergyMax();
        RefreshPartyLifeResource();
        InitRelic();
        InitItems();
        RefreshStatusPanel();
        ApplyMobileTouchLayout();
        if (MenuButton != null)
            MenuButton.Pressed += OnMenuButtonPressed;
        if (MapPeekButton != null)
        {
            MapPeekButton.Pressed += OnMapPeekButtonPressed;
            MapPeekButton.MouseEntered += ShowMapPeekTip;
            MapPeekButton.MouseExited += HideMapPeekTip;
            MapPeekButton.TreeExiting += HideMapPeekTip;
            RefreshMapPeekButton();
        }
        if (SessionTimer != null)
        {
            SessionTimer.Timeout += OnSessionTimerTimeout;
            SessionTimer.Start();
        }
    }

    public override void _ExitTree()
    {
        _formationSettleTween?.Kill();
        foreach (var slot in _partyLifeSlots)
            slot.MoveTween?.Kill();
        GetWindow().FocusExited -= CancelFormationDrag;
        SetProcessUnhandledInput(false);
        HideMapPeekTip();
        base._ExitTree();
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (
            @event is not InputEventKey
            {
                Pressed: true,
                Echo: false,
                Keycode: Key.Escape,
            }
        )
            return;

        if (MapNode?.IsMapPeekModeActive == true)
        {
            CloseMapPeekMode();
            GetViewport().SetInputAsHandled();
            return;
        }

        if (MenuOverlay?.HandleBackRequest() == true)
        {
            GetViewport().SetInputAsHandled();
            return;
        }

        MenuOverlay?.Open();
        GetViewport().SetInputAsHandled();
    }

    private void ApplyMobileTouchLayout()
    {
        if (!MobilePlatform.IsMobile)
            return;

        if (MenuButton != null)
        {
            MobilePlatform.EnsureMinimumTouchTarget(MenuButton);
            Viewport viewport = GetViewport();
            float viewportWidth = viewport != null ? viewport.GetVisibleRect().Size.X : 1920f;
            MenuButton.Position = new Vector2(
                Mathf.Max(12f, viewportWidth - MenuButton.Size.X - 12f),
                Mathf.Max(4f, MenuButton.Position.Y)
            );

            if (MenuButton.GetNodeOrNull<Control>("ColorRect") is { } icon)
                icon.Position = (MenuButton.Size - icon.Size) * 0.5f;
        }

        MobilePlatform.EnsureMinimumTouchTarget(MapPeekButton);
    }

    public void InitRelic()
    {
        GameInfo.NormalizeRelics();
        foreach (RelicStack stack in GameInfo.Relics)
        {
            Relic relicInst = Relic.Create(stack.ID);
            relicInst.Num = stack.Count;
            relicInst.IconAdd(this);
            RelicList.Add(relicInst);
        }
    }

    public void InitItems()
    {
        Items.Clear();
        if (GameInfo.Items == null || GameInfo.Items.Count == 0)
            return;

        foreach (var item in GameInfo.Items)
            ConsumeItem.AddItem(this, item, syncGameInfo: false);
    }

    public void SetItemsEnabled(bool enabled)
    {
        var itemContainer = ItemContainer;
        if (
            itemContainer == null
            || !GodotObject.IsInstanceValid(itemContainer)
            || !itemContainer.IsInsideTree()
        )
            return;

        for (int i = itemContainer.GetChildCount() - 1; i >= 0; i--)
        {
            if (itemContainer.GetChild(i) is ItemContainer container)
                container.SetEnabled(enabled);
        }
    }

    public Task PlayRelicAcquireAnimationAsync(RelicID relicId, Vector2 sourcePosition) {
        if (!IsInsideTree() || !Visible || FindRelicIcon(relicId) is not { } target
            || !GodotObject.IsInstanceValid(target) || !target.IsVisibleInTree())
            return Task.CompletedTask;

        // Use the exact texture already bound to the dock, including its alpha mask.
        var art = target.GetNodeOrNull<TextureRect>("GeneratedTextureIcon");
        if (art?.Texture == null)
            return Task.CompletedTask;

        ulong id = target.GetInstanceId();
        if (_relicBursts.TryGetValue(id, out var previous))
            previous.Finish();

        var burst = new RelicAssemblyBurst();
        _relicBursts[id] = burst;
        AddChild(burst);
        return burst.Start(target, art, sourcePosition, () => _relicBursts.Remove(id));
    }

    public Task PlayItemAcquireAnimationAsync(ItemID itemId, Vector2 sourcePosition)
    {
        return PlayResourceAcquireAnimationAsync(
            sourcePosition,
            () => FindItemIcon(itemId),
            () => CreateItemAcquireIcon(itemId),
            spin: 0.45f
        );
    }

    private async Task PlayResourceAcquireAnimationAsync(
        Vector2 sourcePosition,
        Func<Control> targetResolver,
        Func<Control> iconFactory,
        float spin
    )
    {
        if (!IsInsideTree() || targetResolver == null || iconFactory == null)
            return;

        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        if (!GodotObject.IsInstanceValid(this) || !IsInsideTree())
            return;

        Control target = targetResolver();
        if (
            target == null
            || !GodotObject.IsInstanceValid(target)
            || !target.IsInsideTree()
        )
        {
            return;
        }

        Control icon = iconFactory();
        if (icon == null)
        {
            icon?.QueueFree();
            return;
        }

        Vector2 iconSize = new(
            Mathf.Max(42f, icon.CustomMinimumSize.X),
            Mathf.Max(42f, icon.CustomMinimumSize.Y)
        );
        icon.SetAnchorsPreset(Control.LayoutPreset.TopLeft);
        icon.CustomMinimumSize = iconSize;
        icon.Size = iconSize;
        icon.PivotOffset = iconSize * 0.5f;
        icon.Scale = Vector2.One * 0.72f;
        icon.Modulate = Colors.White with { A = 0f };
        icon.MouseFilter = Control.MouseFilterEnum.Ignore;
        icon.ZIndex = 100;
        AddChild(icon);
        icon.TopLevel = true;
        icon.GlobalPosition = sourcePosition - iconSize * 0.5f;

        Vector2 startCenter = sourcePosition;
        Vector2 endCenter = target.GetGlobalRect().GetCenter();

        Tween flightTween = icon.CreateTween();
        flightTween.SetParallel(true);
        flightTween
            .TweenProperty(icon, "modulate:a", 1f, 0.06f)
            .SetTrans(Tween.TransitionType.Cubic)
            .SetEase(Tween.EaseType.Out);
        flightTween
            .TweenProperty(icon, "scale", Vector2.One * 0.84f, AcquireFlightDuration)
            .SetTrans(Tween.TransitionType.Cubic)
            .SetEase(Tween.EaseType.Out);
        flightTween
            .TweenProperty(icon, "rotation", spin, AcquireFlightDuration)
            .SetTrans(Tween.TransitionType.Quad)
            .SetEase(Tween.EaseType.Out);
        flightTween
            .TweenMethod(
                Callable.From<float>(progress =>
                {
                    if (!GodotObject.IsInstanceValid(icon))
                        return;

                    float eased = progress * progress * (3f - 2f * progress);
                    Vector2 center = startCenter.Lerp(endCenter, eased);
                    icon.GlobalPosition = center - iconSize * 0.5f;
                }),
                0f,
                1f,
                AcquireFlightDuration
            )
            .SetTrans(Tween.TransitionType.Linear);
        flightTween.SetParallel(false);
        await ToSignal(flightTween, Tween.SignalName.Finished);

        if (GodotObject.IsInstanceValid(icon))
            icon.QueueFree();

        if (GodotObject.IsInstanceValid(target) && target.IsInsideTree())
            await PulseAcquireTargetAsync(target);
    }

    private Control FindRelicIcon(RelicID relicId)
    {
        if (RelicList == null)
            return null;

        for (int i = RelicList.Count - 1; i >= 0; i--)
        {
            Relic relic = RelicList[i];
            if (relic?.ID == relicId && relic.IconNode != null)
                return relic.IconNode;
        }

        return null;
    }

    private Control FindItemIcon(ItemID itemId)
    {
        if (Items == null)
            return null;

        for (int i = Items.Count - 1; i >= 0; i--)
        {
            ConsumeItem item = Items[i];
            if (item?.ItemId == itemId && item.Icon != null)
                return item.Icon;
        }

        return null;
    }

    private static Control CreateItemAcquireIcon(ItemID itemId)
    {
        Control icon = ConsumeItem.IconSence?.Instantiate<Control>()
            ?? new ColorRect { Color = Colors.White };
        ConsumeItem.ConfigureIcon(icon as ColorRect, itemId);
        return icon;
    }

    private async Task PulseAcquireTargetAsync(Control target)
    {
        Vector2 baseScale = target.Scale == Vector2.Zero ? Vector2.One : target.Scale;
        target.PivotOffset = target.Size * 0.5f;

        Tween tween = target.CreateTween();
        tween
            .TweenProperty(target, "scale", baseScale * 1.16f, AcquireTargetPulseDuration)
            .SetTrans(Tween.TransitionType.Cubic)
            .SetEase(Tween.EaseType.Out);
        tween
            .TweenProperty(target, "scale", baseScale, AcquireTargetPulseDuration + 0.04f)
            .SetTrans(Tween.TransitionType.Cubic)
            .SetEase(Tween.EaseType.InOut);
        await ToSignal(tween, Tween.SignalName.Finished);
    }

    public void InitTransitionEnergyMax(bool resetPreviousValue = true)
    {
        if (TransitionEnergyControl == null || !GodotObject.IsInstanceValid(TransitionEnergyControl))
            return;

        if (CoreEnergyNameLabel != null)
            CoreEnergyNameLabel.Text = I18n.Tr("ui.common.party_life", "队伍生命");
        EnsurePartyLifeSlots();
    }

    private void RefreshTransitionEnergyUI(int value)
    {
        // Keep the current panel contents until the exchange animation has finished.
        if (_formationSettling)
            return;
        if (TransitionEnergyControl == null || !GodotObject.IsInstanceValid(TransitionEnergyControl))
            return;

        GameInfo.NormalizePlayerCharacters();
        EnsurePartyLifeSlots();

        int totalLife = GameInfo.GetPartyLife();
        int totalMaxLife = Math.Max(1, GameInfo.GetPartyMaxLife());
        GameInfo.TransitionEnergy = totalLife;
        GameInfo.TransitionEnergyMax = totalMaxLife;

        var players = GameInfo.PlayerCharacters ?? Array.Empty<PlayerInfoStructure>();
        if (_formationDragIndex < 0) ArrangePartyRows(players);
        for (int i = 0; i < _partyLifeSlots.Count; i++)
        {
            var slot = _partyLifeSlots[i];
            if (slot?.Root == null || !GodotObject.IsInstanceValid(slot.Root))
                continue;

            int characterIndex = slot.CharacterIndex;
            SyncPartyActionPose(slot);
            bool hasPlayer = (uint)characterIndex < (uint)players.Length;
            slot.Root.Visible = hasPlayer;
            if (!hasPlayer)
                continue;

            var info = players[characterIndex];
            slot.FormationNumber.Text = info.PositionIndex.ToString();
            slot.TalentButton.GetNode<ColorRect>("Available").Visible = info.TalentPoints > 0;
            slot.TalentButton.TooltipText = I18n.Format("ui.core.hud_hint", "天赋 · 可用点数 {value}", ("value", info.TalentPoints));
            int lifeMax = Math.Max(1, info.LifeMax);
            int life = Math.Clamp(info.Life, 0, lifeMax);
            slot.NameLabel.Text = BuildPartyLifeSlotName(info, characterIndex);
            slot.ValueLabel.Text = $"{life} / {lifeMax}";
            slot.LifeBar.MaxValue = lifeMax;
            slot.DisplayLife = life;
            slot.LifeBar.Value = life * slot.RevealFraction;
            RefreshPartyLifeAppearance(slot, life, lifeMax);
            slot.Portrait.Texture = ResolveHudPortrait(info);
            slot.StatusPanel.TooltipText = $"{slot.NameLabel.Text}  {life}/{lifeMax}\n拖动状态栏交换战斗站位";
        }
    }

    internal void RevealPartyLifeBars(Tween sequence, float delay) {
        for (int i = 0; i < _partyLifeSlots.Count; i++) {
            var slot = _partyLifeSlots[i];
            if (!GodotObject.IsInstanceValid(slot.LifeBar) || !slot.LifeBar.IsVisibleInTree())
                continue;
            SetPartyLifeReveal(slot, 0f);
            sequence.TweenMethod(Callable.From<float>(fraction => SetPartyLifeReveal(slot, fraction)),
                0f, 1f, 0.41f).SetDelay(delay + i * 0.045f);
        }
    }

    internal void FinishPartyLifeReveal() {
        foreach (var slot in _partyLifeSlots)
            if (slot.RevealFraction < 1f) SetPartyLifeReveal(slot, 1f);
    }

    private static void SetPartyLifeReveal(PartyLifeSlot slot, float fraction) {
        slot.RevealFraction = fraction;
        if (GodotObject.IsInstanceValid(slot.LifeBar))
            slot.LifeBar.Value = slot.DisplayLife * fraction;
    }

    private static void RefreshPartyLifeAppearance(PartyLifeSlot slot, int life, int lifeMax)
    {
        float ratio = (float)life / lifeMax;
        Color color = ratio <= 0.25f
            ? new Color(0.88f, 0.43f, 0.46f)
            : ratio <= 0.5f
                ? new Color(0.87f, 0.71f, 0.46f)
                : new Color(0.66f, 0.82f, 0.85f);

        // Each member owns its fill so a warning does not recolor the other bars.
        if (slot.LifeFill == null
            && slot.LifeBar.GetThemeStylebox("fill") is StyleBoxFlat fill)
        {
            slot.LifeFill = (StyleBoxFlat)fill.Duplicate();
            slot.LifeBar.AddThemeStyleboxOverride("fill", slot.LifeFill);
        }
        if (slot.LifeFill != null)
        {
            slot.LifeFill.BgColor = color;
            slot.LifeFill.BorderColor = color.Lightened(0.35f);
        }
        slot.ValueLabel.AddThemeColorOverride(
            "font_color",
            ratio <= 0.5f ? color.Lightened(0.15f) : new Color(0.9f, 0.95f, 0.96f)
        );
        slot.Portrait.SelfModulate = life == 0
            ? new Color(0.55f, 0.6f, 0.64f, 0.65f)
            : Colors.White;
    }

    public void RefreshDebugView()
    {
        ElectricityCoinIcon.GetChild<Label>(0).Text = GameInfo.ElectricityCoin.ToString();
        InitTransitionEnergyMax();
        RefreshPartyLifeResource();
        ClearRelicIcons();
        InitRelic();
        ClearItemIcons();
        InitItems();
        RefreshStatusPanel();
    }

    public void RefreshPartyLifeResource()
    {
        InitTransitionEnergyMax(resetPreviousValue: false);
        RefreshTransitionEnergyUI(GameInfo.GetPartyLife());
    }

    private void EnsurePartyLifeSlots()
    {
        var control = TransitionEnergyControl;
        if (control == null || !GodotObject.IsInstanceValid(control))
            return;

        GameInfo.NormalizePlayerCharacters();
        int requiredCount = GameInfo.PlayerCharacters?.Length ?? 0;
        if (_partyLifeSlots.Count == 0)
            BindPartyLifeSlots();

        for (int i = 0; i < _partyLifeSlots.Count; i++)
        {
            var slot = _partyLifeSlots[i];
            if (slot?.Root == null || !GodotObject.IsInstanceValid(slot.Root))
                continue;
            slot.Root.Visible = slot.CharacterIndex < requiredCount;
        }
    }

    private void ArrangePartyRows(PlayerInfoStructure[] players) {
        if (_partyLifeSlots.Count == 0) return;
        // Leave the other VBox children (resource labels, etc.) in place. MoveChild changes
        // layout order without removing nodes from the tree or resetting shader/tween state.
        int first = int.MaxValue;
        foreach (var row in _partyLifeSlots) first = Math.Min(first, row.Root.GetIndex());
        int next = first;
        for (int position = 1; position <= GameInfo.DefaultPlayerPartySize; position++) {
            foreach (var row in _partyLifeSlots) {
                if ((uint)row.CharacterIndex >= (uint)players.Length || players[row.CharacterIndex].PositionIndex != position) continue;
                if (row.Root.GetIndex() != next) TransitionEnergyControl.MoveChild(row.Root, next);
                next++;
                break;
            }
        }
    }

    internal Control GetDeckEntryForCharacter(int playerIndex) =>
        _partyLifeSlots.Find(row => row.CharacterIndex == playerIndex)?.DeckButton;

    private void BindPartyLifeSlots()
    {
        _partyLifeSlots.Clear();
        for (int i = 1; i <= GameInfo.DefaultPlayerPartySize; i++)
        {
            var root = TransitionEnergyControl.GetNodeOrNull<Control>($"PartyLifeSlot{i}");
            if (root == null)
                continue;

            var row = root.GetNode<Control>("MovingRow");
            _partyLifeSlots.Add(
                new PartyLifeSlot
                {
                    CharacterIndex = i - 1,
                    FormationNumber = root.GetNode<Label>("FormationNumber"),
                    Root = root,
                    MovingRow = row,
                    TalentButton = row.GetNode<PartyActionButton>("Actions/Talents"),
                    DeckButton = row.GetNode<PartyActionButton>("Actions/Deck"),
                    Portrait = row.GetNodeOrNull<TextureRect>(
                        "Panel/Margin/Content/PortraitSlot/Portrait"
                    ),
                    StatusPanel = row.GetNode<Control>("Panel"),
                    LifeBar = row.GetNodeOrNull<ProgressBar>(
                        "Panel/Margin/Content/Body/LifeBar"
                    ),
                    NameLabel = row.GetNodeOrNull<Label>(
                        "Panel/Margin/Content/Body/BottomRow/Name"
                    ),
                    ValueLabel = row.GetNodeOrNull<Label>(
                        "Panel/Margin/Content/Body/BottomRow/Value"
                    ),
                }
            );
            var slot = _partyLifeSlots[^1];
            var deck = slot.DeckButton;
            deck.TooltipText = I18n.Tr("ui.party.deck", "牌堆");
            void Activate(PartyActionButton button, bool talents) {
                int owner = slot.CharacterIndex;
                button.PlayActivation(() => { if (slot.CharacterIndex == owner) OpenPartyPanel(slot, talents); });
            }
            deck.Pressed += () => Activate(deck, false);
            slot.TalentButton.Pressed += () => Activate(slot.TalentButton, true);
            BindPartyStatusDrag(slot, i - 1);
        }
    }

    private bool CanNavigatePartyPanel(int owner, CanvasLayer current) =>
        !_formationSettling && _formationDragIndex < 0 && _activeBattleCount == 0 && MapNode != null
        && GameInfo.PlayerCharacters != null && (uint)owner < (uint)GameInfo.PlayerCharacters.Length
        && MapNode.CanNavigatePartyPanel(current);

    private async void OpenPartyPanel(PartyLifeSlot slot, bool talents) {
        int owner = slot.CharacterIndex;
        var current = IsInstanceValid(_partyPanel) && !_partyPanel.IsQueuedForDeletion() ? _partyPanel : null;
        if (!CanNavigatePartyPanel(owner, current)) return;
        bool closeOnly = current != null && owner == _partyPanelOwner && (current is Reward) == talents;
        int request = ++_navigationRequest;
        // Keep the backdrop alive across the await, even if the old panel exits before
        // the replacement is attached. Only the latest request releases the handoff.
        _paperHandoff = closeOnly ? 0 : request;
        UpdatePartyPaper();
        try {
            if (current is PartyDeckView oldDeck) await oldDeck.CloseAsync();
            else if (current is Reward oldTalents) await oldTalents.CloseTalentRewardTreeAsync();
            if (closeOnly || !IsInstanceValid(this) || !IsInsideTree() || request != _navigationRequest
                || slot.CharacterIndex != owner || !CanNavigatePartyPanel(owner, null)) return;

            CanvasLayer next;
            if (talents) {
                next = Reward.ShowStandaloneTalentTree(this, GameInfo.PlayerCharacters[owner].CharacterName, RefreshPartyLifeResource);
            } else {
                if (FrontUiLayer == null) return;
                var deck = GD.Load<PackedScene>("res://Map/UI/PartyDeckView.tscn").Instantiate<PartyDeckView>();
                deck.Layer = FrontUiLayer.Layer;
                FrontUiLayer.AddChild(deck);
                deck.ShowCharacter(owner);
                next = deck;
            }
            if (next == null) return;
            _partyPanel = next;
            _partyPanelOwner = owner;
            _partyPanelLeaving = false;
            SyncPartyActionPoses();
            void StartClosing() {
                if (_partyPanel != next) return;
                _partyPanelLeaving = true;
                SyncPartyActionPoses();
            }
            if (next is Reward reward) reward.TalentPanelClosing += StartClosing;
            else if (next is PartyDeckView deckView) deckView.PanelClosing += StartClosing;
            next.TreeExiting += () => {
                if (_partyPanel != next) return;
                _partyPanel = null;
                _partyPanelOwner = -1;
                SyncPartyActionPoses();
                UpdatePartyPaper();
            };
        } finally {
            if (IsInstanceValid(this) && IsInsideTree() && request == _navigationRequest) {
                _paperHandoff = 0;
                UpdatePartyPaper();
            }
        }
    }

    private void SyncPartyActionPoses() {
        foreach (var slot in _partyLifeSlots) SyncPartyActionPose(slot);
    }

    private void SyncPartyActionPose(PartyLifeSlot slot) {
        bool owner = !_partyPanelLeaving && slot.CharacterIndex >= 0 && slot.CharacterIndex == _partyPanelOwner;
        slot.DeckButton.SetPanelOpen(owner && _partyPanel is PartyDeckView);
        slot.TalentButton.SetPanelOpen(owner && _partyPanel is Reward);
    }

    private void UpdatePartyPaper() {
        if (!IsInsideTree()) return;
        bool wanted = _paperHandoff != 0 || (IsInstanceValid(_partyPanel) && !_partyPanel.IsQueuedForDeletion());
        if (wanted == _paperWanted) return;
        _paperWanted = wanted;
        var paper = GetNodeOrNull<TextureRect>("../PartyBackdropLayer/Paper");
        if (paper == null || !paper.IsInsideTree()) return;
        _paperFade?.Kill();
        paper.Show();
        _paperFade = paper.CreateTween().SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.InOut);
        _paperFade.TweenProperty(paper, "modulate:a", wanted ? 1f : 0f, wanted ? 0.20f : 0.16f);
        if (!wanted) _paperFade.TweenCallback(Callable.From(paper.Hide));
    }

    private void BindPartyStatusDrag(PartyLifeSlot slot, int slotIndex)
    {
        slot.StatusPanel.GuiInput += inputEvent =>
        {
            if (inputEvent is not InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true }
                || _formationSettling || _formationDragIndex >= 0
                || _activeBattleCount > 0 || MapNode?.IsMapPeekModeActive == true
                || slot.CharacterIndex < 0)
                return;

            foreach (var entry in _partyLifeSlots)
                entry.MoveTween?.Kill();
            _formationDragIndex = slotIndex;
            _formationDropIndex = -1;
            _formationDragStart = slot.StatusPanel.GetGlobalMousePosition();
            slot.MovingRow.ZIndex = 30;
            slot.MovingRow.Modulate = new Color(0.8f, 0.95f, 1f, 0.9f);
            SetProcessInput(true);
            slot.StatusPanel.AcceptEvent();
        };
        slot.StatusPanel.VisibilityChanged += () =>
        {
            if (_formationDragIndex == slotIndex && !slot.StatusPanel.IsVisibleInTree())
                CancelFormationDrag();
        };
    }

    private void AnimateFormationPanel(PartyLifeSlot slot, Vector2 position, float duration)
    {
        slot.MoveTween?.Kill();
        slot.MoveTween = CreateTween();
        slot.MoveTween.TweenProperty(slot.MovingRow, "position", position, duration)
            .SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
    }

    private void UpdateFormationDrag()
    {
        var source = _partyLifeSlots[_formationDragIndex];
        Vector2 mouse = source.StatusPanel.GetGlobalMousePosition();
        // Slot roots never move, so the hit areas stay fixed while the panels preview a swap.
        AnimateFormationPanel(source, mouse - _formationDragStart, 0.06f);
        int targetIndex = -1;
        if (mouse.DistanceTo(_formationDragStart) >= 6f)
        {
            for (int i = 0; i < _partyLifeSlots.Count; i++)
            {
                var slot = _partyLifeSlots[i];
                if (i != _formationDragIndex && slot.CharacterIndex >= 0
                    && slot.Root.IsVisibleInTree() && slot.Root.GetGlobalRect().HasPoint(mouse))
                {
                    targetIndex = i;
                    break;
                }
            }
        }
        if (targetIndex == _formationDropIndex)
            return;

        _formationDropIndex = targetIndex;
        for (int i = 0; i < _partyLifeSlots.Count; i++)
        {
            if (i == _formationDragIndex)
                continue;
            var slot = _partyLifeSlots[i];
            Vector2 destination = i == targetIndex
                ? source.Root.GlobalPosition - slot.Root.GlobalPosition
                : Vector2.Zero;
            AnimateFormationPanel(slot, destination, 0.18f);
        }
    }

    public override void _Input(InputEvent inputEvent)
    {
        if (_formationDragIndex < 0)
            return;

        if (inputEvent is InputEventMouseMotion)
        {
            UpdateFormationDrag();
            GetViewport().SetInputAsHandled();
        }
        else if (inputEvent is InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: false })
        {
            UpdateFormationDrag();
            FinishFormationDrag(confirm: _formationDropIndex >= 0);
            GetViewport().SetInputAsHandled();
        }
        else if (inputEvent is InputEventKey { Pressed: true, Keycode: Key.Escape })
        {
            CancelFormationDrag();
            GetViewport().SetInputAsHandled();
        }
    }

    private void CancelFormationDrag()
    {
        if (_formationDragIndex >= 0)
            FinishFormationDrag(confirm: false);
    }

    private void FinishFormationDrag(bool confirm)
    {
        int sourceIndex = _formationDragIndex;
        int targetIndex = confirm ? _formationDropIndex : -1;
        _formationDragIndex = -1;
        _formationDropIndex = -1;
        SetProcessInput(false);
        if (sourceIndex < 0)
            return;

        _formationSettling = true;
        if (targetIndex >= 0) {
            var players = GameInfo.PlayerCharacters;
            int targetOwner = _partyLifeSlots[targetIndex].CharacterIndex;
            if (players == null || (uint)targetOwner >= (uint)players.Length ||
                !SetPartyFormationPosition(_partyLifeSlots[sourceIndex].CharacterIndex, players[targetOwner].PositionIndex))
                targetIndex = -1;
        }
        _formationSettleTween?.Kill();
        _formationSettleTween = CreateTween().SetParallel(true);
        _formationSettleTween.SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
        for (int i = 0; i < _partyLifeSlots.Count; i++)
        {
            var slot = _partyLifeSlots[i];
            slot.MoveTween?.Kill();
            int destinationIndex = targetIndex < 0 ? i
                : i == sourceIndex ? targetIndex : i == targetIndex ? sourceIndex : i;
            Vector2 destination = _partyLifeSlots[destinationIndex].Root.GlobalPosition - slot.Root.GlobalPosition;
            _formationSettleTween.TweenProperty(slot.MovingRow, "position", destination, 0.2f);
            _formationSettleTween.TweenProperty(slot.MovingRow, "modulate", Colors.White, 0.2f);
        }
        _formationSettleTween.Chain().TweenCallback(Callable.From(() =>
        {
            // Commit the two root positions in this frame, before clearing the child offsets.
            // The VBox will lay out these same instances in formation order on its next sort.
            if (targetIndex >= 0) {
                var source = _partyLifeSlots[sourceIndex].Root;
                var target = _partyLifeSlots[targetIndex].Root;
                var oldPosition = source.Position;
                source.Position = target.Position;
                target.Position = oldPosition;
            }
            foreach (var slot in _partyLifeSlots)
            {
                slot.MovingRow.Position = Vector2.Zero;
                slot.MovingRow.ZIndex = 0;
            }
            _formationSettling = false;
            _formationSettleTween = null;
            RefreshPartyLifeResource();
        }));
    }

    private bool SetPartyFormationPosition(int characterIndex, int positionIndex)
    {
        var players = GameInfo.PlayerCharacters;
        if (_activeBattleCount > 0 || MapNode?.IsMapPeekModeActive == true
            || players == null || characterIndex < 0 || characterIndex >= players.Length
            || positionIndex < 1 || positionIndex > GameInfo.DefaultPlayerPartySize)
            return false;

        int previousPosition = players[characterIndex].PositionIndex;
        int occupant = Array.FindIndex(players, info => info.PositionIndex == positionIndex);
        if (occupant >= 0 && occupant != characterIndex)
            players[occupant].PositionIndex = previousPosition;
        players[characterIndex].PositionIndex = positionIndex;

        GetNodeOrNull<BattlePreview>("/root/Map/SiteUI/BattlePreview")?.SetPortraitPostion();
        return true;
    }

    private static string BuildPartyLifeSlotName(PlayerInfoStructure info, int index)
    {
        if (!string.IsNullOrWhiteSpace(info.CharacterName))
            return info.CharacterName;

        return $"P{index + 1}";
    }

    private static Texture2D LoadPortraitTexture(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
            return null;

        if (PortraitCache.TryGetValue(path, out Texture2D cached))
            return cached;

        Texture2D texture = null;
        if (PreloadeScene.PreloadedTextures.TryGetValue(path, out Texture2D preloaded))
            texture = preloaded;
        else if (ResourceLoader.Exists(path))
            texture = GD.Load<Texture2D>(path);

        PortraitCache[path] = texture;
        return texture;
    }

    internal static Texture2D ResolveHudPortrait(PlayerInfoStructure info) => LoadPortraitTexture(GetMapPortraitPath(info));

    private static string GetMapPortraitPath(PlayerInfoStructure info)
    {
        string portraitPath = info.PortaitPath;
        if (
            !string.IsNullOrWhiteSpace(portraitPath)
            && MapPortraitPaths.TryGetValue(portraitPath, out string mapPortraitPath)
            && ResourceLoader.Exists(mapPortraitPath)
        )
        {
            return mapPortraitPath;
        }

        return portraitPath;
    }

    private void OnMenuButtonPressed()
    {
        CancelFormationDrag();
        MenuOverlay?.Toggle();
    }

    private void OnMapPeekButtonPressed()
    {
        var map = MapNode;
        if (map == null || !GodotObject.IsInstanceValid(map))
            return;

        if (map.IsMapPeekModeActive)
            CloseMapPeekMode();
        else
            OpenMapPeekMode();
    }

    private void OpenMapPeekMode()
    {
        MapNode?.EnterMapPeekMode();
        SetResourceChromeVisibleForMapPeek(false);
        RefreshMapPeekButton();
    }

    public void CloseMapPeekMode()
    {
        MapNode?.ExitMapPeekMode();
        SetResourceChromeVisibleForMapPeek(true);
        RefreshPartyStatusVisibility();
        RefreshMapPeekButton();
    }

    public void SetMapPeekInputActive(bool active)
    {
        SetProcessUnhandledInput(active || MobilePlatform.IsMobile);
    }

    public void SetBattleActive(bool active)
    {
        int previousBattleCount = _activeBattleCount;
        _activeBattleCount = active
            ? _activeBattleCount + 1
            : Math.Max(0, _activeBattleCount - 1);
        bool hasActiveBattle = _activeBattleCount > 0;
        Map map = MapNode;
        map?.SetBattleWorldSuspended(hasActiveBattle);
        if (
            previousBattleCount > 0
            && !hasActiveBattle
            && map?.IsMapPeekModeActive == true
        )
        {
            CloseMapPeekMode();
        }
        RefreshPartyStatusVisibility();
    }

    private void RefreshPartyStatusVisibility()
    {
        RefreshRelicDockLayout();
        Control partyStatus = TransitionEnergyControl;
        if (partyStatus == null || !GodotObject.IsInstanceValid(partyStatus))
            return;

        partyStatus.Visible = _activeBattleCount == 0 && MapNode?.IsMapPeekModeActive != true;
        if (!partyStatus.Visible)
            CancelFormationDrag();
    }

    private void RefreshRelicDockLayout()
    {
        Control dock = RelicDock;
        if (dock == null)
            return;

        _mapRelicDockTop ??= dock.OffsetTop;
        dock.OffsetTop = _activeBattleCount > 0 ? BattleRelicDockTop : _mapRelicDockTop.Value;
    }

    private void RefreshMapPeekButton()
    {
        if (MapPeekButton == null)
            return;

        bool active = MapNode?.IsMapPeekModeActive == true;
        MapPeekButton.Text = string.Empty;
        MapPeekButton.TooltipText = string.Empty;

        if (MapPeekIcon?.Material is ShaderMaterial material)
        {
            material.SetShaderParameter("active", active ? 1.0f : 0.0f);
            material.SetShaderParameter("hover_amount", _mapPeekButtonHovered ? 1.0f : 0.0f);
        }

        if (_mapPeekButtonHovered)
            ShowMapPeekTip();
    }

    private string GetMapPeekTipText()
    {
        bool active = MapNode?.IsMapPeekModeActive == true;
        return active
            ? I18n.Tr("ui.map.peek_close_tip", "返回当前界面")
            : I18n.Tr("ui.map.peek_open_tip", "查看地图");
    }

    private void ShowMapPeekTip()
    {
        _mapPeekButtonHovered = true;
        SetMapPeekHoverVisual(true);
        if (MapPeekButton == null || !MapPeekButton.Visible)
            return;

        var tip = EnsureMapPeekTip();
        if (tip == null)
            return;

        tip.FollowMouse = true;
        tip.SetText(GetMapPeekTipText());
    }

    private void HideMapPeekTip()
    {
        _mapPeekButtonHovered = false;
        SetMapPeekHoverVisual(false);
        if (_mapPeekTip != null && GodotObject.IsInstanceValid(_mapPeekTip))
            _mapPeekTip.HideTooltip();
    }

    private void SetMapPeekHoverVisual(bool hovered)
    {
        if (MapPeekIcon?.Material is not ShaderMaterial material)
            return;

        _mapPeekHoverTween?.Kill();
        _mapPeekHoverTween = CreateTween();
        float target = hovered ? 1.0f : 0.0f;
        _mapPeekHoverTween
            .TweenMethod(
                Callable.From<float>(value => material.SetShaderParameter("hover_amount", value)),
                GetShaderFloat(material, "hover_amount"),
                target,
                hovered ? 0.18f : 0.14f
            )
            .SetTrans(Tween.TransitionType.Cubic)
            .SetEase(hovered ? Tween.EaseType.Out : Tween.EaseType.InOut);
    }

    private static float GetShaderFloat(ShaderMaterial material, string parameterName)
    {
        if (material == null)
            return 0.0f;

        Variant value = material.GetShaderParameter(parameterName);
        return value.VariantType == Variant.Type.Float ? value.AsSingle() : 0.0f;
    }

    private Tip EnsureMapPeekTip()
    {
        if (_mapPeekTip != null && GodotObject.IsInstanceValid(_mapPeekTip))
            return _mapPeekTip;

        var root = GetTree()?.Root;
        if (root == null)
            return null;

        var layer = root.GetNodeOrNull<CanvasLayer>("TipLayer");
        if (layer == null)
        {
            layer = new CanvasLayer { Layer = 6, Name = "TipLayer" };
            root.AddChild(layer);
        }

        var existing = layer.GetNodeOrNull<Tip>("MapPeekTip");
        if (existing != null)
        {
            _mapPeekTip = existing;
            return _mapPeekTip;
        }

        var tipScene = GD.Load<PackedScene>("res://battle/UIScene/Tip.tscn");
        var tip = tipScene?.Instantiate<Tip>();
        if (tip == null)
            return null;

        tip.Name = "MapPeekTip";
        tip.FollowMouse = true;
        tip.AnchorOffset = new Vector2(20f, 20f);
        layer.AddChild(tip);
        _mapPeekTip = tip;
        return _mapPeekTip;
    }

    private void SetResourceChromeVisibleForMapPeek(bool visible)
    {
        if (visible)
        {
            RestoreMapPeekResourceVisibility();
            return;
        }

        CancelFormationDrag();
        HideResourceForMapPeek(GetNodeOrNull<CanvasItem>("TopPartyBackplate"));
        HideResourceForMapPeek(GetNodeOrNull<CanvasItem>("RegionLabel"));
        HideResourceForMapPeek(GetNodeOrNull<CanvasItem>("StatusPanel"));
        HideResourceForMapPeek(DifficultyLabel);
        HideResourceForMapPeek(TransitionEnergyControl);
        HideResourceForMapPeek(ElectricityCoinIcon);
        HideResourceForMapPeek(GetNodeOrNull<CanvasItem>("RelicDock"));
        HideResourceForMapPeek(ItemContainer);
        HideResourceForMapPeek(MenuButton);
    }

    private void HideResourceForMapPeek(CanvasItem item)
    {
        if (
            item == null
            || !GodotObject.IsInstanceValid(item)
            || item.IsQueuedForDeletion()
            || item == MapPeekButton
            || !item.Visible
        )
        {
            return;
        }

        _mapPeekHiddenResources.Add(
            new ResourceVisibilitySnapshot { Item = item, Visible = item.Visible }
        );
        item.Visible = false;
    }

    private void RestoreMapPeekResourceVisibility()
    {
        for (int i = _mapPeekHiddenResources.Count - 1; i >= 0; i--)
        {
            var snapshot = _mapPeekHiddenResources[i];
            if (
                snapshot?.Item == null
                || !GodotObject.IsInstanceValid(snapshot.Item)
                || snapshot.Item.IsQueuedForDeletion()
            )
            {
                continue;
            }

            snapshot.Item.Visible = snapshot.Visible;
        }

        _mapPeekHiddenResources.Clear();
    }

    private void EnsureMenuOverlay()
    {
        if (MenuLayer == null || MenuOverlay != null)
            return;

        var menu = MenuScene?.Instantiate<Menu>();
        if (menu == null)
            return;

        menu.Name = "Menu";
        MenuLayer.AddChild(menu);
    }

    private void ClearRelicIcons()
    {
        RelicList.Clear();
        var relicContainer = RelicContainer;
        if (
            relicContainer == null
            || !GodotObject.IsInstanceValid(relicContainer)
            || !relicContainer.IsInsideTree()
        )
            return;

        for (int i = relicContainer.GetChildCount() - 1; i >= 0; i--)
        {
            Node child = relicContainer.GetChild(i);
            if (child is Label)
                continue;
            relicContainer.RemoveChild(child);
            child.QueueFree();
        }
    }

    private void ClearItemIcons()
    {
        Items.Clear();
        var itemContainer = ItemContainer;
        if (
            itemContainer == null
            || !GodotObject.IsInstanceValid(itemContainer)
            || !itemContainer.IsInsideTree()
        )
            return;

        for (int i = 0; i < itemContainer.GetChildCount(); i++)
        {
            if (itemContainer.GetChild(i) is not ItemContainer container)
                continue;

            container.ClearItemIcon();
        }
    }

    private void OnSessionTimerTimeout()
    {
        GameInfo.SessionPlaySeconds += 1;
        RefreshTimerDisplay();
    }

    private void RefreshStatusPanel()
    {
        RefreshTimerDisplay();
    }

    private void RefreshTimerDisplay()
    {
        if (TimerValueLabel == null)
            return;

        long totalSeconds = Math.Max(0, GameInfo.SessionPlaySeconds);
        long hours = Math.Min(MaxDisplayHours, totalSeconds / 3600);
        long minutes = (totalSeconds % 3600) / 60;
        long seconds = totalSeconds % 60;

        TimerValueLabel.Text = $"{hours:00}:{minutes:00}:{seconds:00}";
        TimerValueLabel.Modulate = new Color(0.92f, 0.96f, 1f, 1f);
    }

}
