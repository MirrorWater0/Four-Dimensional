using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;

public partial class SpaceStationShop : Control
{
    private const int SkillOffersPerCharacter = 3;
    private const int CommonSkillOfferBasePrice = 40;
    private const int UncommonSkillOfferBasePrice = 90;
    private const int RareSkillOfferBasePrice = 160;
    private const int SkillOfferPriceVariance = 10;
    private const int StatOfferBasePrice = 20;
    private const int MaxLifeOfferPriceBonus = 10;
    private const int StatOfferPriceVariance = 8;
    private const int PotionOfferBasePrice = 25;
    private const int PotionOfferPriceVariance = 5;
    private const int PotionOfferPriceBonus = 15;
    private const int PotionOfferCount = 3;
    private const int RelicOfferCount = 3;
    private static readonly bool SinglePageLayoutEnabled = true;
    private const int RelicOfferBasePrice = 170;
    private const int RelicOfferPriceVariance = 20;
    private const int CardRemovalServiceBasePrice = 80;
    private const int CardRemovalServicePriceVariance = 15;
    private const float ModuleSelectorTweenDuration = 0.06f;
    private const float ModuleContentFadeOutDuration = 0.10f;
    private const float ModuleContentFadeInDuration = 0.14f;
    private const float ModuleItemTweenDuration = 0.10f;
    private const float ModuleItemStagger = 0.006f;
    private const float ModuleItemEnterOffsetX = 64f;
    private const float ModuleItemEnterOffsetY = 10f;
    private const float ModuleItemExitOffsetX = 28f;
    private const float ModuleItemExitOffsetY = 8f;
    private const float StatPanelHoverDuration = 0.14f;
    private const float PriceFeedbackPulseScale = 1.06f;
    private const float PriceFeedbackPulseDuration = 0.12f;
    private const float OfferPurchasePulseDuration = 0.18f;
    private const float OfferRejectPulseDuration = 0.16f;
    private static readonly PackedScene CatalogRowScene = GD.Load<PackedScene>("res://Shop/CatalogOffer.tscn");
    private static readonly Vector2 CardRemovalServiceTileSize = new(296f, 72f);
    private static readonly Vector2 SkillCardBaseDisplaySize = new(240f, 370f);
    private static readonly Color PriceFeedbackColor = new(1f, 0.16f, 0.12f, 1f);
    private static readonly Color OfferPurchasePulseColor = new(0.72f, 1.24f, 0.92f, 1f);
    private static readonly Color OfferRejectPulseColor = new(1.35f, 0.62f, 0.58f, 1f);
    private static readonly Color CatalogPriceAvailableColor = new("ffdb91");
    private static readonly Color CatalogPriceUnavailableColor = new("cd9190");
    private static readonly ItemID[] PotionCatalog =
    [
        ItemID.Health,
        ItemID.Guard,
        ItemID.Fury,
        ItemID.Vitality,
        ItemID.Health,
        ItemID.Guard,
        ItemID.ElectromagneticInterference,
        ItemID.SpaceOscillation,
        ItemID.StreamingTransmission,
        ItemID.Battery,
    ];

    [Export(PropertyHint.Range, "0.35,0.80,0.01")]
    public float ShopSkillCardScale { get; set; } = 0.70f;

    [Export]
    public bool EnableBackgroundOfferWarmup { get; set; } = false;

    [Export(PropertyHint.Range, "0.1,8,0.1")]
    public float OfferWarmupDelaySeconds { get; set; } = 0.8f;

    [Export(PropertyHint.Range, "1,8,1")]
    public int OfferBuildYieldFrames { get; set; } = 1;

    private static readonly PackedScene ShopScene = GD.Load<PackedScene>(
        "res://Shop/SpaceStationShop.tscn"
    );
    private static readonly PackedScene StatCharacterPanelScene = GD.Load<PackedScene>(
        "res://Shop/StatCharacterPanel.tscn"
    );
    private static readonly PackedScene SkillCardScene = GD.Load<PackedScene>(
        "res://battle/UIScene/Reward/SkillCard.tscn"
    );

    private enum OfferKind
    {
        Relic,
        Skill,
        Item,
        CardRemovalService,
    }

    private enum ShopModule
    {
        Stat,
        Skill,
        Relic,
        Potion,
    }

    private readonly struct AssemblyItem(Control control, Vector2 offset, float delay)
    {
        public Control Control { get; } = control;
        public Vector2 Offset { get; } = offset;
        public float Delay { get; } = delay;
    }

    private sealed class CatalogOffer
    {
        public OfferKind Kind;
        public string Title;
        public string Detail;
        public int Price;
        public bool Sold;
        public RelicID RelicId;
        public ItemID ItemId;
        public Control View;
        public ColorRect IconRect;
        public Label PriceLabel;
    }

    private sealed class StatOffer
    {
        public int PlayerIndex;
        public string CharacterName;
        public PropertyType PropertyType;
        public int PropertyValue;
        public int Price;
        public bool Sold;
        public PanelContainer View;
        public Label PriceLabel;
    }

    private sealed class SkillOffer
    {
        public int PlayerIndex;
        public SkillID? SkillId;
        public int Price;
        public bool Sold;
        public Control View;
        public SkillCard Card;
        public Label PriceLabel;
        public Label SoldLabel;
    }

    private Button CloseButton => field ??= GetNode<Button>("Mount/Panel/Decor/CloseButton");
    private Control BG => field ??= GetNode<Control>("BG");
    private Control PanelNode => field ??= GetNode<Control>("Mount/Panel");
    private Control ModulePanelNode => field ??= GetNode<Control>("Mount/Panel/MainLayout/ModulePanel");
    private Control MainLayoutNode => field ??= GetNode<Control>("Mount/Panel/MainLayout");
    private Control DecorNode => field ??= GetNode<Control>("Mount/Panel/Decor");
    private Control ContentAreaNode => field ??= GetNode<Control>("Mount/Panel/MainLayout/ContentArea");
    private Control HeaderNode => field ??= GetNode<Control>("Mount/Panel/Decor/Header");
    private Button StatModuleButton =>
        field ??= GetNode<Button>(
            "Mount/Panel/MainLayout/ModulePanel/ModuleBar/ModuleSelector/ButtonsMargin/Buttons/StatButton"
        );
    private Button SkillModuleButton =>
        field ??= GetNode<Button>(
            "Mount/Panel/MainLayout/ModulePanel/ModuleBar/ModuleSelector/ButtonsMargin/Buttons/SkillButton"
        );
    private Button RelicModuleButton =>
        field ??= GetNode<Button>(
            "Mount/Panel/MainLayout/ModulePanel/ModuleBar/ModuleSelector/ButtonsMargin/Buttons/RelicButton"
        );
    private Button PotionModuleButton =>
        field ??= GetNode<Button>(
            "Mount/Panel/MainLayout/ModulePanel/ModuleBar/ModuleSelector/ButtonsMargin/Buttons/PotionButton"
        );
    private Control ModuleSelector =>
        field ??= GetNode<Control>("Mount/Panel/MainLayout/ModulePanel/ModuleBar/ModuleSelector");
    private PanelContainer ModuleSelectorThumb =>
        field ??= GetNode<PanelContainer>(
            "Mount/Panel/MainLayout/ModulePanel/ModuleBar/ModuleSelector/Thumb"
        );
    private Label StatusLabel => field ??= GetNode<Label>("Mount/Panel/Decor/FooterHint");
    private Label CatalogTitle => field ??= GetNode<Label>("Mount/Panel/Decor/CatalogTitle");
    private Label CatalogHint => field ??= GetNode<Label>("Mount/Panel/Decor/CatalogHint");
    private Control TopLine => field ??= GetNode<Control>("Mount/Panel/Decor/TopLine");
    private Control TopRow =>
        field ??= GetNode<Control>("Mount/Panel/MainLayout/ContentArea/Sections/TopRow");
    private Control StatPanel =>
        field ??= GetNode<Control>(
            "Mount/Panel/MainLayout/ContentArea/Sections/TopRow/StatColumn/StatPanel"
        );
    private GridContainer StatOffersContainer =>
        field ??= GetNode<GridContainer>(
            "Mount/Panel/MainLayout/ContentArea/Sections/TopRow/StatColumn/StatPanel/StatMargin/StatOffers"
        );
    private GridContainer RelicGrid =>
        field ??= GetNode<GridContainer>(
            "Mount/Panel/MainLayout/ContentArea/Sections/TopRow/ItemColumn/RelicViewport/RelicMargin/RelicGrid"
        );
    private GridContainer PotionGrid =>
        field ??= GetNode<GridContainer>(
            "Mount/Panel/MainLayout/ContentArea/Sections/TopRow/ItemColumn/PotionViewport/PotionMargin/PotionGrid"
        );
    private GridContainer SkillOffersContainer =>
        field ??= GetNode<GridContainer>(
            "Mount/Panel/MainLayout/ContentArea/Sections/SkillColumn/SkillPanel/Margin/VBox/SkillOffers"
        );
    private GridContainer BottomSkillOffersContainer =>
        field ??= GetNode<GridContainer>(
            "Mount/Panel/MainLayout/ContentArea/Sections/SkillColumn/SkillPanel/Margin/VBox/BottomRow/BottomSkillOffers"
        );
    private GridContainer InlineCatalogGrid =>
        field ??= GetNode<GridContainer>(
            "Mount/Panel/MainLayout/ContentArea/CatalogScroll/InlineCatalogPanel/InlineCatalogMargin/InlineCatalogVBox/InlineCatalogContent/InlineCatalogGrid"
        );
    private GridContainer InlinePotionGrid =>
        field ??= GetNode<GridContainer>(
            "Mount/Panel/MainLayout/ContentArea/CatalogScroll/InlineCatalogPanel/InlineCatalogMargin/InlineCatalogVBox/InlineCatalogContent/InlinePotionGrid"
        );
    private Control InlineCardRemovalServiceSlot =>
        field ??= GetNode<Control>(
            "Mount/Panel/MainLayout/ContentArea/CatalogScroll/InlineCatalogPanel/InlineCatalogMargin/InlineCatalogVBox/InlineCatalogContent/CardRemovalServiceSlot"
        );
    private Control CatalogViewport => RelicViewport;
    private Control RelicViewport =>
        field ??= GetNode<Control>(
            "Mount/Panel/MainLayout/ContentArea/Sections/TopRow/ItemColumn/RelicViewport"
        );
    private Control PotionViewport =>
        field ??= GetNode<Control>(
            "Mount/Panel/MainLayout/ContentArea/Sections/TopRow/ItemColumn/PotionViewport"
        );
    private Control SkillPanel =>
        field ??= GetNode<Control>("Mount/Panel/MainLayout/ContentArea/Sections/SkillColumn/SkillPanel");
    private Label Balance => field ??= HeaderNode.GetNode<Label>("Balance/Amount");
    private Tween _statusTween;
    private int _displayedBalance;
    private bool _itemSlotsAvailable;
    private Map MapNode => field ??= GetNodeOrNull<Map>("/root/Map");
    private PlayerResourceState ResourceState =>
        field ??= GetNodeOrNull<PlayerResourceState>("/root/Map/PlayerResourceState");

    private readonly List<StatOffer> _statOffers = new();
    private readonly List<CatalogOffer> _catalogOffers = new();
    private readonly List<SkillOffer> _skillOffers = new();
    public LevelNode WhichNode { get; set; }
    private ShopModule _currentModule = ShopModule.Skill;
    private Tween _moduleSelectorTween;
    private Tween _moduleContentTween;
    private Tween _transitionTween;
    private bool _moduleSelectorPositioned;
    private bool _isClosing;
    private bool _isTransitioning;
    private Tip _shopRelicTip;
    private EventCardSelectOverlay _cardSelectOverlay;
    private Control _inputBlocker;
    private Control _moduleTransitionBlocker;
    private readonly Dictionary<Control, Vector2> _assemblyBasePositions = new();
    private readonly Dictionary<Control, Tween> _statPanelHoverTweens = new();
    private readonly Dictionary<Control, Tween> _catalogOfferHoverTweens = new();
    private readonly Dictionary<Label, Tween> _priceFeedbackTweens = new();
    private readonly Dictionary<Label, Vector2> _priceFeedbackBasePositions = new();
    private readonly Dictionary<Label, Vector2> _priceFeedbackBaseScales = new();
    private readonly Dictionary<Label, Color> _priceFeedbackBaseColors = new();
    private readonly Dictionary<Control, Tween> _offerFeedbackTweens = new();
    private Vector2 _panelBasePosition;
    private bool _catalogOffersBuilt;
    private bool _skillOffersBuilt;
    private bool _statOffersBuilt;
    private bool _offerWarmupQueued;
    private Task _catalogBuildTask;
    private Task _skillBuildTask;
    private Task _statBuildTask;
    private Task _singlePageRevealTask;

    public static SpaceStationShop Show(Node caller, LevelNode whichNode = null)
    {
        var root = caller.GetTree().Root;
        var existing =
            root.GetNodeOrNull<SpaceStationShop>("Map/SiteUI/SpaceStationShop")
            ?? root.GetNodeOrNull<SpaceStationShop>("SpaceStationShop");
        if (existing != null)
        {
            existing.WhichNode = whichNode ?? existing.WhichNode;
            if (existing._isHidden || !existing.Visible)
                existing.ReopenFromHidden();
            return existing;
        }

        var shop = ShopScene.Instantiate<SpaceStationShop>();
        shop.Name = "SpaceStationShop";
        shop.WhichNode = whichNode;
        var siteUi = root.GetNodeOrNull<Node>("Map/SiteUI");
        if (siteUi != null)
            siteUi.AddChild(shop);
        else
            root.AddChild(shop);
        return shop;
    }

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Stop;
        SetProcessUnhandledInput(true);
        Resized += FitShop;
        FitShop();
        BindShopLabels();
        ApplyMobileTouchLayout();
        CloseButton.Pressed += Close;
        WireModuleButtons();
        BindModuleSelector();
        HideSinglePageContentBeforeLayout();
        BuildShop();
        PanelNode.ItemRectChanged += UpdatePanelPivot;
        MainLayoutNode.ItemRectChanged += UpdateModuleTransitionBlockerLayout;
        ContentAreaNode.ItemRectChanged += NormalizeModuleContentLayouts;
        SkillPanel.Resized += UpdateSkillOfferColumns;
        NormalizeModuleContentLayouts();
        UpdateModuleTransitionBlockerLayout();
        UpdatePanelPivot();
        EnsureInputBlocker();
        ConfigureSinglePageLayout();

        if (SinglePageLayoutEnabled)
        {
            CaptureTransitionBases();
            ApplyPreIntroVisualState();
            SetUiInteractive(false);
            StartSinglePageReveal();
            return;
        }

        ApplyPreIntroVisualState();
        SetUiInteractive(false);
        CallDeferred(nameof(BeginIntroAnimation));
    }

    private void FitShop() => PartyPanelHeader.Fit(this, PanelNode);

    private void BindShopLabels() {
        HeaderNode.GetNode<Label>("HeaderTitle").Text = I18n.Tr("ui.shop.title", "空间站补给");
        CloseButton.Text = I18n.Tr("ui.shop.leave", "离开");
        SkillPanel.GetNode<Label>("../SkillTitle").Text = I18n.Tr("ui.shop.skills", "技能卡");
        InlineCatalogGrid.GetNode<Label>("../../InlineCatalogTitle").Text = I18n.Tr("ui.shop.relics", "遗物");
        InlinePotionGrid.GetNode<Label>("../PotionTitle").Text = I18n.Tr("ui.shop.items", "道具");
        InlinePotionGrid.GetNode<Label>("../ServiceTitle").Text = I18n.Tr("ui.shop.service", "服务");
    }

    public override void _Process(double delta) {
        if (!_skillOffersBuilt || _isClosing) return;
        if (_displayedBalance == GetCurrentCurrency() && _itemSlotsAvailable == CanStoreItem()) return;

        // The party HUD can change resources while the shop is open.
        RefreshPrices();
    }

    public override void _UnhandledInput(InputEvent inputEvent)
    {
        if (!Visible || _cardSelectOverlay?.Visible == true || !MobilePlatform.IsCancelPress(inputEvent))
            return;

        GetViewport()?.SetInputAsHandled();
        Close();
    }

    private void ApplyMobileTouchLayout()
    {
        if (!MobilePlatform.IsMobile)
            return;

        MobilePlatform.EnsureContainerTouchTarget(StatModuleButton, minimumHeight: 68f);
        MobilePlatform.EnsureContainerTouchTarget(SkillModuleButton, minimumHeight: 68f);
        MobilePlatform.EnsureContainerTouchTarget(RelicModuleButton, minimumHeight: 68f);
        MobilePlatform.EnsureContainerTouchTarget(PotionModuleButton, minimumHeight: 68f);
        MobilePlatform.EnsureMinimumTouchTarget(CloseButton, 88f, 76f);
    }

    public override void _ExitTree()
    {
        _moduleSelectorTween?.Kill();
        _moduleContentTween?.Kill();
        _transitionTween?.Kill();
        foreach (var tween in _statPanelHoverTweens.Values)
            tween?.Kill();
        _statPanelHoverTweens.Clear();
        KillCatalogOfferHoverTweens();
        KillPriceFeedbackTweens();
        KillOfferFeedbackTweens();
        HideRelicTip();
    }

    private void BuildShop()
    {
        KillCatalogOfferHoverTweens();
        KillOfferFeedbackTweens();
        ClearStatOffers();
        ClearCatalogCards();
        ClearSkillCards();
        _statOffers.Clear();
        _catalogOffers.Clear();
        _skillOffers.Clear();
        _catalogOffersBuilt = false;
        _skillOffersBuilt = false;
        _statOffersBuilt = false;
        _offerWarmupQueued = false;
        _catalogBuildTask = null;
        _skillBuildTask = null;
        _statBuildTask = null;
        _singlePageRevealTask = null;

        NormalizeModuleContentLayouts();
        SetModule(ShopModule.Skill, animateSelector: false);
        SnapModuleContentVisualState();
        SetStatus(string.Empty);
        RefreshShopState();
        if (EnableBackgroundOfferWarmup)
            CallDeferred(nameof(BeginOfferWarmup));
    }

    private void BeginOfferWarmup()
    {
        if (_offerWarmupQueued || !IsInsideTree() || _isClosing)
            return;

        _offerWarmupQueued = true;
        _ = WarmupRemainingOffersAsync();
    }

    private async Task WarmupRemainingOffersAsync()
    {
        float delay = Mathf.Max(0.05f, OfferWarmupDelaySeconds);
        await ToSignal(GetTree().CreateTimer(delay), "timeout");
        if (!IsInsideTree() || _isClosing)
            return;

        await EnsureCatalogOffersBuiltAsync();
        if (!IsInsideTree() || _isClosing)
            return;

        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        if (!IsInsideTree() || _isClosing)
            return;

        await EnsureSkillOffersBuiltAsync();
    }

    private async Task WarmupSinglePageOffersAsync()
    {
        HideSinglePageContentBeforeLayout();
        SetUiInteractive(false);

        await EnsureCatalogOffersBuiltAsync();
        if (!IsInsideTree() || _isClosing)
            return;

        await EnsureSkillOffersBuiltAsync();
        if (!IsInsideTree() || _isClosing)
            return;

        await AwaitSinglePageLayoutSettledAsync();
        if (!IsInsideTree() || _isClosing)
            return;

        CaptureTransitionBases();
        PlayIntroAnimation();
        _singlePageRevealTask = null;
    }

    private void StartSinglePageReveal()
    {
        if (!SinglePageLayoutEnabled)
            return;

        _singlePageRevealTask ??= WarmupSinglePageOffersAsync();
    }

    private async Task AwaitSinglePageLayoutSettledAsync()
    {
        StatOffersContainer.QueueSort();
        RelicGrid.QueueSort();
        PotionGrid.QueueSort();
        SkillOffersContainer.QueueSort();
        BottomSkillOffersContainer.QueueSort();
        InlineCatalogGrid.QueueSort();
        InlinePotionGrid.QueueSort();

        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
    }

    private void HideSinglePageContentBeforeLayout()
    {
        if (!SinglePageLayoutEnabled)
            return;

        SetControlAlpha(ContentAreaNode, 0.0f);
    }

    private async Task EnsureModuleOffersBuiltAsync(ShopModule module)
    {
        switch (module)
        {
            case ShopModule.Stat:
                await EnsureStatOffersBuiltAsync();
                break;
            case ShopModule.Skill:
                await EnsureSkillOffersBuiltAsync();
                break;
            case ShopModule.Relic:
            case ShopModule.Potion:
                await EnsureCatalogOffersBuiltAsync();
                break;
        }
    }

    private Task EnsureCatalogOffersBuiltAsync()
    {
        if (_catalogOffersBuilt)
            return Task.CompletedTask;

        _catalogBuildTask ??= BuildCatalogOffersAsync();
        return _catalogBuildTask;
    }

    private async Task BuildCatalogOffersAsync()
    {
        try
        {
            if (_catalogOffersBuilt || !IsInsideTree() || _isClosing)
                return;

            await BuildRelicOffersAsync();
            if (!IsInsideTree() || _isClosing)
                return;

            await BuildPotionOffersAsync();
            if (!IsInsideTree() || _isClosing)
                return;

            AddCardRemovalServiceOffer(
                ComputeShopPrice(
                    CreateShopRandom(0x5A1E),
                    CardRemovalServiceBasePrice,
                    CardRemovalServicePriceVariance
                )
            );
            _catalogOffersBuilt = true;
            ArrangeSinglePageOffers();

            NormalizeModuleContentLayouts();
            ApplyModuleVisibility();
            SnapModuleContentVisualState();
            if (SinglePageLayoutEnabled)
                RefreshShopState();
            else if (_currentModule is ShopModule.Relic or ShopModule.Potion)
                RefreshCurrentModuleState();
        }
        finally
        {
            _catalogBuildTask = null;
        }
    }

    private Task EnsureSkillOffersBuiltAsync()
    {
        if (_skillOffersBuilt)
            return Task.CompletedTask;

        _skillBuildTask ??= BuildSkillOffersAsync();
        return _skillBuildTask;
    }

    private void NormalizeModuleContentLayouts()
    {
        if (SinglePageLayoutEnabled)
            return;

        if (
            CatalogViewport == null
            || !GodotObject.IsInstanceValid(CatalogViewport)
            || StatPanel == null
            || !GodotObject.IsInstanceValid(StatPanel)
            || SkillPanel == null
            || !GodotObject.IsInstanceValid(SkillPanel)
        )
        {
            return;
        }

        CopyModuleRootLayout(CatalogViewport, StatPanel);
        CopyModuleRootLayout(CatalogViewport, SkillPanel);
    }

    private void ConfigureSinglePageLayout()
    {
        if (!SinglePageLayoutEnabled || !IsInsideTree())
            return;

        ModulePanelNode.Visible = false;
        ModulePanelNode.MouseFilter = MouseFilterEnum.Ignore;
        ModulePanelNode.CustomMinimumSize = Vector2.Zero;
        ContentAreaNode.ClipContents = false;
        CatalogTitle.Text = "空间站补给";
        CatalogHint.Text = string.Empty;
        UpdateSkillOfferColumns();
    }

    private void UpdateSkillOfferColumns()
    {
        if (!SinglePageLayoutEnabled || !IsInsideTree())
            return;

        // Match the scene's 14 px gutters and leave room for the scrollbar.
        float width = SkillPanel.Size.X - 32f;
        if (width <= 0f)
            return;
        float cardWidth = GetShopSkillCardDisplaySize().X;
        int gap = SkillOffersContainer.GetThemeConstant("h_separation");
        int columns = Mathf.Clamp(Mathf.FloorToInt((width + gap) / (cardWidth + gap)), 1, 5);
        if (SkillOffersContainer.Columns != columns)
            SkillOffersContainer.Columns = columns;
    }

    private void ArrangeSinglePageOffers()
    {
        if (
            !SinglePageLayoutEnabled
            || !_skillOffersBuilt
            || SkillOffersContainer == null
            || !GodotObject.IsInstanceValid(SkillOffersContainer)
            || BottomSkillOffersContainer == null
            || !GodotObject.IsInstanceValid(BottomSkillOffersContainer)
            || InlineCatalogGrid == null
            || !GodotObject.IsInstanceValid(InlineCatalogGrid)
            || InlinePotionGrid == null
            || !GodotObject.IsInstanceValid(InlinePotionGrid)
            || InlineCardRemovalServiceSlot == null
            || !GodotObject.IsInstanceValid(InlineCardRemovalServiceSlot)
        )
        {
            return;
        }

        int topCount = GetTopRowCount(_skillOffers.Count);
        int bottomCount = _skillOffers.Count - topCount;
        BottomSkillOffersContainer.GetParent<Control>().Visible = bottomCount > 0;
        BottomSkillOffersContainer.Columns = Math.Max(1, bottomCount);
        for (int i = 0; i < _skillOffers.Count; i++)
        {
            var offer = _skillOffers[i];
            if (offer?.View == null || !GodotObject.IsInstanceValid(offer.View))
                continue;

            var target = i < topCount ? SkillOffersContainer : BottomSkillOffersContainer;
            if (offer.View.GetParent() == target)
                continue;

            offer.View.GetParent()?.RemoveChild(offer.View);
            target.AddChild(offer.View);
        }

        foreach (var offer in _catalogOffers)
        {
            if (offer?.View == null || !GodotObject.IsInstanceValid(offer.View))
                continue;

            Control target = offer.Kind == OfferKind.CardRemovalService
                ? InlineCardRemovalServiceSlot
                : offer.Kind == OfferKind.Item ? InlinePotionGrid : InlineCatalogGrid;
            if (offer.View.GetParent() == target)
                continue;

            offer.View.GetParent()?.RemoveChild(offer.View);
            target.AddChild(offer.View);

            if (offer.Kind == OfferKind.CardRemovalService)
                ConfigureCardRemovalServiceSlot(offer.View);
        }

        InlineCardRemovalServiceSlot.Visible = _catalogOffers.Any(offer =>
            offer?.Kind == OfferKind.CardRemovalService
            && offer.View != null
            && GodotObject.IsInstanceValid(offer.View)
        );
    }

    private int GetTopRowCount(int total) {
        int columns = SkillOffersContainer.Columns;
        // Keep short rows centered, without limiting taller inventories to two rows.
        return total > columns && total <= 2 * columns ? (total + 1) / 2 : total;
    }

    private static void CopyModuleRootLayout(Control source, Control target)
    {
        if (source == null || target == null || source == target)
            return;

        target.AnchorLeft = source.AnchorLeft;
        target.AnchorTop = source.AnchorTop;
        target.AnchorRight = source.AnchorRight;
        target.AnchorBottom = source.AnchorBottom;
        target.OffsetLeft = source.OffsetLeft;
        target.OffsetTop = source.OffsetTop;
        target.OffsetRight = source.OffsetRight;
        target.OffsetBottom = source.OffsetBottom;
        target.GrowHorizontal = source.GrowHorizontal;
        target.GrowVertical = source.GrowVertical;
    }

    private void StartStatOfferBuild()
    {
        _statBuildTask ??= BuildStatOffersAsync();
    }

    private Task EnsureStatOffersBuiltAsync()
    {
        if (_statOffersBuilt)
            return Task.CompletedTask;

        StartStatOfferBuild();
        return _statBuildTask ?? Task.CompletedTask;
    }

    private async Task BuildStatOffersAsync()
    {
        try
        {
            if (_statOffersBuilt || !IsInsideTree() || _isClosing)
                return;

            var players = GameInfo.PlayerCharacters ?? Array.Empty<PlayerInfoStructure>();
            var priceRng = CreateShopRandom(0x57A7);

            int characterCount = GetShopCharacterCount(players);
            StatOffersContainer.Columns = Math.Max(1, characterCount);

            for (int i = 0; i < characterCount; i++)
            {
                string characterName =
                    i < players.Length && !string.IsNullOrWhiteSpace(players[i].CharacterName)
                        ? players[i].CharacterName
                        : $"角色 {i + 1}";

                var panel = CreateStatCharacterPanel(characterName);
                StatOffersContainer.AddChild(panel);

                var optionGrid = panel.GetNode<GridContainer>("Margin/VBox/Options");
                AddStatOffer(
                    optionGrid.GetNode<PanelContainer>("Power"),
                    i,
                    characterName,
                    PropertyType.Power,
                    1,
                    ComputeShopPrice(priceRng, StatOfferBasePrice, StatOfferPriceVariance)
                );
                AddStatOffer(
                    optionGrid.GetNode<PanelContainer>("Survivability"),
                    i,
                    characterName,
                    PropertyType.Survivability,
                    1,
                    ComputeShopPrice(priceRng, StatOfferBasePrice, StatOfferPriceVariance)
                );
                AddStatOffer(
                    optionGrid.GetNode<PanelContainer>("MaxLife"),
                    i,
                    characterName,
                    PropertyType.MaxLife,
                    3,
                    ComputeShopPrice(priceRng, StatOfferBasePrice, StatOfferPriceVariance)
                        + MaxLifeOfferPriceBonus
                );

                if (i + 1 < characterCount)
                    await YieldOfferBuildFramesAsync();
                if (!IsInsideTree() || _isClosing)
                    return;
            }

            _statOffersBuilt = true;
            NormalizeModuleContentLayouts();
            ApplyModuleVisibility();
            SnapModuleContentVisualState();
            if (_currentModule == ShopModule.Stat)
                RefreshCurrentModuleState();
        }
        finally
        {
            _statBuildTask = null;
        }
    }

    private async Task BuildRelicOffersAsync()
    {
        if (WhichNode == null && IsInsideTree() && !_isClosing)
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);

        if (WhichNode == null)
            return;

        RelicID[] relicPool = GameInfo.GetShopRelicOffers(WhichNode);
        var rng = CreateShopRandom(0x6E11);
        for (int i = 0; i < relicPool.Length; i++)
        {
            AddRelicOffer(
                relicPool[i],
                ComputeShopPrice(rng, RelicOfferBasePrice, RelicOfferPriceVariance)
            );
            if (i + 1 < relicPool.Length)
                await YieldOfferBuildFramesAsync();
        }
    }

    private async Task BuildPotionOffersAsync()
    {
        var rng = CreateShopRandom(0x7091);
        ItemID[] potionPool = PotionCatalog.OrderBy(_ => rng.Next()).Take(PotionOfferCount).ToArray();
        for (int i = 0; i < potionPool.Length; i++)
        {
            AddPotionOffer(
                potionPool[i],
                ComputeShopPrice(rng, PotionOfferBasePrice, PotionOfferPriceVariance)
                    + PotionOfferPriceBonus
            );
            if (i + 1 < potionPool.Length)
                await YieldOfferBuildFramesAsync();
        }
    }

    private async Task YieldOfferBuildFramesAsync()
    {
        if (!IsInsideTree() || _isClosing)
            return;

        int frames = Mathf.Clamp(OfferBuildYieldFrames, 1, 8);
        for (int i = 0; i < frames; i++)
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
    }

    private async Task BuildSkillOffersAsync()
    {
        try
        {
            if (_skillOffersBuilt || !IsInsideTree() || _isClosing)
                return;

            var players = GameInfo.PlayerCharacters ?? Array.Empty<PlayerInfoStructure>();
            var rng = CreateShopRandom(0x7E11);
            Vector2 scale = GetShopSkillCardScaleVector();
            Vector2 cardSize = GetShopSkillCardDisplaySize();
            int characterCount = GetShopCharacterCount(players);
            if (SinglePageLayoutEnabled)
                UpdateSkillOfferColumns();
            else
                SkillOffersContainer.Columns = GetSinglePageTopSkillOfferCount(characterCount);
            int topCount = SinglePageLayoutEnabled
                ? GetTopRowCount(characterCount * SkillOffersPerCharacter)
                : GetSinglePageTopSkillOfferCount(characterCount);
            BottomSkillOffersContainer.Columns = SkillOffersPerCharacter;

            for (int playerIndex = 0; playerIndex < characterCount; playerIndex++)
            {
                int offerPlayerIndex = playerIndex < players.Length ? playerIndex : -1;
                var pickedSkills = PickSkillOffersForPlayer(players, playerIndex, rng);

                for (int slotIndex = 0; slotIndex < SkillOffersPerCharacter; slotIndex++)
                {
                    var card = SkillCardScene.Instantiate<SkillCard>();
                    card.Name = $"SkillOffer{_skillOffers.Count + 1}";
                    // Shop purchases decide their result after the click. Keep the generic
                    // card press-vanish effect off so an unaffordable card only shakes.
                    card.AutoPressEffect = false;
                    card.PointerHoverScaleMultiplier = 1.04f;
                    card.ConfigureDisplayScale(scale);

                    var cardHolder = CreateSkillOfferCardHolder(card, cardSize, scale, out var soldLabel);

                    var priceLabel = CreateSkillOfferPriceLabel();
                    var tile = CreateSkillOfferTile(cardHolder, priceLabel, cardSize);
                    var targetContainer = _skillOffers.Count < topCount
                        ? SkillOffersContainer
                        : BottomSkillOffersContainer;
                    targetContainer.AddChild(tile);

                    var offer = new SkillOffer
                    {
                        PlayerIndex = offerPlayerIndex,
                        SkillId = pickedSkills[slotIndex],
                        Price = ComputeSkillOfferPrice(rng, pickedSkills[slotIndex]),
                        View = tile,
                        Card = card,
                        PriceLabel = priceLabel,
                        SoldLabel = soldLabel,
                    };
                    _skillOffers.Add(offer);
                    card.Button.Pressed += () => OnSkillOfferPressed(offer);
                    RefreshSkillOfferCard(offer);
                    await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                    if (!IsInsideTree() || _isClosing)
                        return;
                }
            }

            _skillOffersBuilt = true;
            ArrangeSinglePageOffers();
            NormalizeModuleContentLayouts();
            ApplyModuleVisibility();
            SnapModuleContentVisualState();
            if (_currentModule == ShopModule.Skill)
                RefreshCurrentModuleState();
        }
        finally
        {
            _skillBuildTask = null;
        }
    }

    private static SkillID?[] PickSkillOffersForPlayer(
        PlayerInfoStructure[] players,
        int playerIndex,
        Random rng
    )
    {
        SkillID?[] result = new SkillID?[SkillOffersPerCharacter];
        if (players == null || playerIndex < 0 || playerIndex >= players.Length)
            return result;

        var info = players[playerIndex];
        var pool = info.AllSkills?.Distinct().ToList() ?? new List<SkillID>();
        if (pool.Count == 0)
            return result;

        var gained = info.GainedSkills ?? new List<SkillID>();
        var available = pool.Where(id => !gained.Contains(id)).ToList();
        if (available.Count == 0)
            return result;

        ShuffleInPlace(available, rng);
        for (int i = 0; i < Math.Min(SkillOffersPerCharacter, available.Count); i++)
            result[i] = available[i];

        return result;
    }

    private void AddRelicOffer(RelicID relicId, int price)
    {
        var relic = new Relic(relicId);
        var offer = new CatalogOffer
        {
            Kind = OfferKind.Relic,
            Title = relic.RelicName,
            Detail = relic.RelicDescription,
            RelicId = relicId,
            Price = price,
        };
        _catalogOffers.Add(offer);
        SetupRelicCard(offer);
    }

    private void AddPotionOffer(ItemID itemId, int price)
    {
        var offer = new CatalogOffer
        {
            Kind = OfferKind.Item,
            Title = ConsumeItem.GetItemName(itemId),
            Detail = ConsumeItem.GetItemDescription(itemId),
            ItemId = itemId,
            Price = price,
        };
        _catalogOffers.Add(offer);
        SetupPotionCard(offer);
    }

    private void AddCardRemovalServiceOffer(int price)
    {
        var offer = new CatalogOffer
        {
            Kind = OfferKind.CardRemovalService,
            Title = I18n.Tr("ui.shop.remove", "移除卡牌"),
            Detail = I18n.Tr("ui.shop.remove_detail", "从牌组中永久移除一张牌。"),
            Price = price,
        };
        _catalogOffers.Add(offer);
        SetupCardRemovalServiceCard(offer);
    }

    private void AddStatOffer(
        PanelContainer tile,
        int playerIndex,
        string characterName,
        PropertyType propertyType,
        int value,
        int price
    )
    {
        if (tile == null)
            return;

        var offer = new StatOffer
        {
            PlayerIndex = playerIndex,
            CharacterName = characterName,
            PropertyType = propertyType,
            PropertyValue = value,
            Price = price,
        };
        SetupStatOfferTile(tile, offer);
        _statOffers.Add(offer);
    }

    private void SetupRelicCard(CatalogOffer offer) {
        var icon = Relic.IconScene.Instantiate<ColorRect>();
        icon.Name = "RelicIcon";
        if (icon.GetNodeOrNull<Label>("Label") is { } label)
            label.Text = Relic.FormatCountLabel(GetRelicAddAmount(offer.RelicId));
        icon.GetNodeOrNull<Panel>("Panel")?.Hide();
        SetupCatalogRow(offer, icon, SinglePageLayoutEnabled ? InlineCatalogGrid : RelicGrid);
        ApplyRelicIconShader(icon, offer.RelicId);
    }

    private void SetupPotionCard(CatalogOffer offer) {
        var icon = new ColorRect { Name = "PotionIcon" };
        ConsumeItem.ConfigureIcon(icon, offer.ItemId);
        SetupCatalogRow(offer, icon, SinglePageLayoutEnabled ? InlinePotionGrid : PotionGrid);
    }

    private void SetupCatalogRow(CatalogOffer offer, ColorRect icon, GridContainer grid) {
        var row = CatalogRowScene.Instantiate<Control>();
        row.Name = $"{offer.Kind}Offer{_catalogOffers.Count}";
        row.GetNode<Label>("Name").Text = offer.Title;
        row.AccessibilityName = offer.Title;
        icon.MouseFilter = MouseFilterEnum.Ignore;
        icon.CustomMinimumSize = Vector2.Zero;
        row.GetNode<Control>("Icon").AddChild(icon);
        icon.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        offer.View = row;
        offer.IconRect = icon;
        offer.PriceLabel = BindPriceIcon(row.GetNode<Label>("PriceBox/Price"));
        grid.AddChild(row);
        row.GuiInput += input => {
            if (input is InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true })
                OnCatalogOfferPressed(offer);
        };
        row.MouseEntered += () => {
            if (offer.Sold || _isClosing || _isTransitioning) return;
            ShowCatalogTip(BuildOfferTooltip(offer));
            AnimateCatalogOfferHover(row, true);
        };
        row.MouseExited += () => {
            HideRelicTip();
            AnimateCatalogOfferHover(row, false);
        };
    }

    private void SetupCardRemovalServiceCard(CatalogOffer offer)
    {
        if (offer == null)
            return;

        var frame = GD.Load<PackedScene>("res://Shop/CardRemovalOffer.tscn").Instantiate<Button>();
        frame.Name = $"CardRemovalServiceOffer{_catalogOffers.Count}";
        frame.Text = offer.Title;
        var priceLabel = BindPriceIcon(frame.GetNode<Label>("PriceBox/Price"));
        frame.Pressed += () => OnCatalogOfferPressed(offer);
        frame.MouseEntered += () => {
            if (!offer.Sold && !_isClosing && !_isTransitioning) ShowCatalogTip(BuildOfferTooltip(offer));
        };
        frame.MouseExited += HideRelicTip;

        Control target = SinglePageLayoutEnabled ? InlineCardRemovalServiceSlot : RelicGrid;
        target.AddChild(frame);
        offer.View = frame;
        offer.PriceLabel = priceLabel;
    }

    private static void ConfigureCardRemovalServiceSlot(Control view)
    {
        if (view == null || !GodotObject.IsInstanceValid(view))
            return;

        view.CustomMinimumSize = CardRemovalServiceTileSize;
        view.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        view.SizeFlagsVertical = SizeFlags.ShrinkBegin;
    }

    private PanelContainer CreateStatCharacterPanel(string characterName)
    {
        var panel = StatCharacterPanelScene.Instantiate<PanelContainer>();
        panel.GetNode<Label>("Margin/VBox/Title").Text = characterName;
        return panel;
    }

    private void SetupStatOfferTile(PanelContainer tile, StatOffer offer)
    {
        tile.MouseFilter = MouseFilterEnum.Stop;
        offer.View = tile;

        var label = tile.GetNode<Label>("Margin/VBox/ValueLabel");
        label.Text = $"{offer.PropertyType.GetDescription()} +{offer.PropertyValue}";

        var price = tile.GetNode<Label>("Margin/VBox/PriceLabel");
        offer.PriceLabel = price;
        SetupStatOfferHover(tile);

        tile.GuiInput += @event =>
        {
            if (
                @event is not InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true }
            )
                return;
            OnStatOfferPressed(offer);
        };
    }

    private void SetupStatOfferHover(PanelContainer tile)
    {
        if (tile == null)
            return;

        var hoverFrame = EnsureStatOfferHoverFrame(tile);
        if (hoverFrame == null)
            return;

        hoverFrame.MouseFilter = MouseFilterEnum.Ignore;
        hoverFrame.Visible = true;
        SetControlAlpha(hoverFrame, 0.0f);

        tile.MouseEntered += () => AnimateStatOfferHover(tile, true);
        tile.MouseExited += () => AnimateStatOfferHover(tile, false);
    }

    private PanelContainer EnsureStatOfferHoverFrame(PanelContainer tile)
    {
        var existing = tile.GetNodeOrNull<PanelContainer>("HoverFrame");
        if (existing != null)
            return existing;

        var hoverFrame = new PanelContainer
        {
            Name = "HoverFrame",
            MouseFilter = MouseFilterEnum.Ignore,
            ZIndex = 1,
        };
        hoverFrame.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        hoverFrame.AddThemeStyleboxOverride("panel", CreateStatOfferHoverStyle());
        tile.AddChild(hoverFrame);
        tile.MoveChild(hoverFrame, tile.GetChildCount() - 1);
        return hoverFrame;
    }

    private void AnimateStatOfferHover(PanelContainer tile, bool hovered)
    {
        if (tile == null || !GodotObject.IsInstanceValid(tile))
            return;

        var hoverFrame = tile.GetNodeOrNull<Control>("HoverFrame");
        if (hoverFrame == null || !GodotObject.IsInstanceValid(hoverFrame))
            return;

        if (_statPanelHoverTweens.TryGetValue(tile, out var previousTween))
        {
            previousTween?.Kill();
            _statPanelHoverTweens.Remove(tile);
        }

        var tween = CreateTween();
        _statPanelHoverTweens[tile] = tween;
        tween.SetParallel(true);
        tween.SetEase(Tween.EaseType.Out);
        tween.SetTrans(Tween.TransitionType.Cubic);
        tween.TweenProperty(
            hoverFrame,
            "modulate:a",
            hovered ? 1.0f : 0.0f,
            StatPanelHoverDuration
        );
        tween.Finished += () =>
        {
            if (
                _statPanelHoverTweens.TryGetValue(tile, out var activeTween)
                && activeTween == tween
            )
                _statPanelHoverTweens.Remove(tile);
        };
    }

    private void AnimateCatalogOfferHover(Control view, bool hovered) {
        KillCatalogOfferHoverTween(view);
        var tween = view.CreateTween().SetParallel().SetEase(Tween.EaseType.Out).SetTrans(Tween.TransitionType.Cubic);
        _catalogOfferHoverTweens[view] = tween;
        tween.TweenProperty(view.GetNode<Control>("Wash"), "modulate:a", hovered ? 1f : 0f, .14f);
        var icon = view.GetNode<Control>("Icon");
        icon.PivotOffset = icon.Size * .5f;
        tween.TweenProperty(icon, "scale", Vector2.One * (hovered ? 1.09f : 1f), .16f);
    }

    private static void UpdateCatalogOfferPivot(Control view)
    {
        if (view == null || !GodotObject.IsInstanceValid(view))
            return;

        view.PivotOffset = view.Size * 0.5f;
    }

    private void KillCatalogOfferHoverTweens()
    {
        foreach (var tween in _catalogOfferHoverTweens.Values)
            tween?.Kill();
        _catalogOfferHoverTweens.Clear();
    }

    private void KillCatalogOfferHoverTween(Control view)
    {
        if (view == null)
            return;
        if (!_catalogOfferHoverTweens.TryGetValue(view, out var tween))
            return;

        tween?.Kill();
        _catalogOfferHoverTweens.Remove(view);
    }

    private void KillPriceFeedbackTweens()
    {
        foreach (var label in _priceFeedbackTweens.Keys.ToList())
            KillPriceFeedbackTween(label);

        _priceFeedbackTweens.Clear();
        _priceFeedbackBasePositions.Clear();
        _priceFeedbackBaseScales.Clear();
        _priceFeedbackBaseColors.Clear();
    }

    private void KillOfferFeedbackTweens()
    {
        foreach (var pair in _offerFeedbackTweens.ToArray())
        {
            pair.Value?.Kill();
            if (pair.Key != null && GodotObject.IsInstanceValid(pair.Key))
            {
                pair.Key.Scale = Vector2.One;
                pair.Key.Modulate = Colors.White;
            }
        }

        _offerFeedbackTweens.Clear();
    }

    private async Task PlayOfferPurchaseSuccessAsync(Control view, Label priceLabel)
    {
        if (priceLabel != null && GodotObject.IsInstanceValid(priceLabel))
        {
            priceLabel.AddThemeColorOverride("font_color", OfferPurchasePulseColor);
            priceLabel.Text = "已购入";
        }

        await PlayOfferFeedbackAsync(
            view,
            OfferPurchasePulseColor,
            new Vector2(1.08f, 1.08f),
            OfferPurchasePulseDuration,
            restoreToCurrent: true
        );
    }

    private void PlayOfferRejectFeedback(Control view, Label priceLabel)
    {
        if (priceLabel != null && GodotObject.IsInstanceValid(priceLabel))
            PlayPriceInsufficientFeedback(priceLabel);

        _ = PlayOfferFeedbackAsync(
            view,
            OfferRejectPulseColor,
            new Vector2(0.96f, 0.96f),
            OfferRejectPulseDuration,
            restoreToCurrent: true
        );
    }

    private async Task PlayOfferFeedbackAsync(
        Control view,
        Color pulseColor,
        Vector2 pulseScale,
        float duration,
        bool restoreToCurrent
    )
    {
        if (view == null || !GodotObject.IsInstanceValid(view) || !view.IsInsideTree())
            return;

        if (_offerFeedbackTweens.TryGetValue(view, out Tween running))
        {
            running?.Kill();
            _offerFeedbackTweens.Remove(view);
        }

        UpdateCatalogOfferPivot(view);
        Vector2 baseScale = view.Scale == Vector2.Zero ? Vector2.One : view.Scale;
        Color baseModulate = view.Modulate;
        int baseZIndex = view.ZIndex;
        view.Modulate = pulseColor;
        view.Scale = pulseScale;
        view.ZIndex = Math.Max(view.ZIndex, 30);

        Tween tween = CreateTween();
        _offerFeedbackTweens[view] = tween;
        tween.SetParallel(true);
        tween
            .TweenProperty(view, "scale", baseScale, duration)
            .SetTrans(Tween.TransitionType.Cubic)
            .SetEase(Tween.EaseType.Out);
        tween
            .TweenProperty(view, "modulate", restoreToCurrent ? baseModulate : Colors.White, duration)
            .SetTrans(Tween.TransitionType.Cubic)
            .SetEase(Tween.EaseType.Out);

        await ToSignal(tween, Tween.SignalName.Finished);
        if (!GodotObject.IsInstanceValid(this))
            return;

        if (_offerFeedbackTweens.TryGetValue(view, out Tween activeTween) && activeTween == tween)
            _offerFeedbackTweens.Remove(view);
        if (GodotObject.IsInstanceValid(view))
            view.ZIndex = baseZIndex;
    }

    private void RestorePriceFeedbackLabel(Label label)
    {
        if (label == null || !GodotObject.IsInstanceValid(label))
            return;

        if (_priceFeedbackBasePositions.TryGetValue(label, out var basePosition))
            label.Position = basePosition;
        if (_priceFeedbackBaseScales.TryGetValue(label, out var baseScale))
            label.Scale = baseScale;
        if (_priceFeedbackBaseColors.TryGetValue(label, out var baseColor))
            label.AddThemeColorOverride("font_color", baseColor);
    }

    private void KillPriceFeedbackTween(Label label)
    {
        if (label == null)
            return;
        if (!_priceFeedbackTweens.TryGetValue(label, out var tween))
            return;

        tween?.Kill();
        _priceFeedbackTweens.Remove(label);
        RestorePriceFeedbackLabel(label);
        _priceFeedbackBasePositions.Remove(label);
        _priceFeedbackBaseScales.Remove(label);
        _priceFeedbackBaseColors.Remove(label);
    }

    private void ClearFinishedPriceFeedback(Label label, Tween tween)
    {
        if (
            label == null
            || !_priceFeedbackTweens.TryGetValue(label, out var activeTween)
            || activeTween != tween
        )
            return;

        RestorePriceFeedbackLabel(label);
        _priceFeedbackTweens.Remove(label);
        _priceFeedbackBasePositions.Remove(label);
        _priceFeedbackBaseScales.Remove(label);
        _priceFeedbackBaseColors.Remove(label);
    }

    private static Control CreateSkillOfferCardHolder(
        SkillCard card,
        Vector2 cardSize,
        Vector2 scale,
        out Label soldLabel
    )
    {
        var holder = new Control
        {
            CustomMinimumSize = cardSize,
            SizeFlagsHorizontal = SizeFlags.ShrinkCenter,
            SizeFlagsVertical = SizeFlags.ShrinkCenter,
            MouseFilter = MouseFilterEnum.Ignore,
        };

        // The purchased card leaves this holder and flies into the deck.
        soldLabel = new Label {
            Name = "Sold", Visible = false, MouseFilter = MouseFilterEnum.Ignore,
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
            ClipText = true, TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis,
        };
        soldLabel.AddThemeFontSizeOverride("font_size", 18);
        soldLabel.AddThemeColorOverride("font_color", new Color("85939f"));
        soldLabel.AddThemeStyleboxOverride("normal", new StyleBoxFlat { BgColor = new Color(0.65f, .84f, .9f, .035f) });
        holder.AddChild(soldLabel);
        soldLabel.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        card.Position = -0.5f * (Vector2.One - scale) * SkillCardBaseDisplaySize;
        holder.AddChild(card);
        return holder;
    }

    private VBoxContainer CreateSkillOfferTile(
        Control cardHolder,
        Label priceLabel,
        Vector2 cardSize
    )
    {
        var tile = new VBoxContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ShrinkCenter,
            CustomMinimumSize = new Vector2(0f, cardSize.Y + 34f),
            MouseFilter = MouseFilterEnum.Ignore,
        };
        tile.AddThemeConstantOverride("separation", 9);

        var cardCenter = new CenterContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ShrinkCenter,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        cardCenter.AddChild(cardHolder);
        tile.AddChild(cardCenter);
        var priceBox = new HBoxContainer {
            Name = "PriceBox", SizeFlagsHorizontal = SizeFlags.ShrinkCenter,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        priceBox.AddThemeConstantOverride("separation", 5);
        priceBox.AddChild(priceLabel);
        BindPriceIcon(priceLabel);
        tile.AddChild(priceBox);

        return tile;
    }

    private static Label CreateSkillOfferPriceLabel() {
        var label = new Label { Name = "Price", MouseFilter = MouseFilterEnum.Ignore };
        label.AddThemeFontSizeOverride("font_size", 19);
        return label;
    }

    private Label BindPriceIcon(Label label) {
        var box = label.GetParent<HBoxContainer>();
        var coin = new ColorRect {
            Name = "Coin", CustomMinimumSize = new Vector2(18, 18),
            Material = HeaderNode.GetNode<ColorRect>("Balance/Coin").Material,
            SizeFlagsVertical = SizeFlags.ShrinkCenter, MouseFilter = MouseFilterEnum.Ignore,
        };
        box.AddChild(coin);
        box.MoveChild(coin, 0);
        return label;
    }

    private static void SetPrice(Label label, string text, Color color, bool showCoin = false) {
        label.Text = text;
        label.AddThemeColorOverride("font_color", color);
        label.GetNode<Control>("../Coin").Visible = showCoin;
    }

    private void ShowOfferPrice(Label label, int basePrice) {
        int price = GetShopOfferPrice(basePrice);
        var color = GetCurrentCurrency() >= price ? CatalogPriceAvailableColor : CatalogPriceUnavailableColor;
        SetPrice(label, price.ToString(), color, showCoin: true);
    }

    private async void OnStatOfferPressed(StatOffer offer)
    {
        if (offer == null || offer.Sold)
            return;
        if (!CanApplyStatOffer(offer))
        {
            SetStatus($"{offer.CharacterName} 当前不可进行属性提升。");
            PlayOfferRejectFeedback(offer.View, offer.PriceLabel);
            RefreshShopState();
            return;
        }
        int price = GetShopOfferPrice(offer.Price);
        if (!TrySpendCurrency(price, offer.PriceLabel))
        {
            PlayOfferRejectFeedback(offer.View, offer.PriceLabel);
            return;
        }
        if (!ApplyPropertyToPlayer(offer.PlayerIndex, offer.PropertyType, offer.PropertyValue))
        {
            PlayOfferRejectFeedback(offer.View, offer.PriceLabel);
            return;
        }

        ResourceState?.RefreshPartyLifeResource();
        offer.Sold = true;
        SetStatus(
            $"已为 {offer.CharacterName} 提升 {offer.PropertyType.GetDescription()} +{offer.PropertyValue}"
        );
        await PlayOfferPurchaseSuccessAsync(offer.View, offer.PriceLabel);
        RefreshShopState();
    }

    private bool CanInteract => !_isClosing && !_isTransitioning && _cardSelectOverlay?.Visible != true;

    private async void OnCatalogOfferPressed(CatalogOffer offer)
    {
        if (!CanInteract || offer == null || offer.Sold)
            return;

        if (offer.Kind == OfferKind.CardRemovalService)
        {
            await PurchaseCardRemovalServiceAsync(offer);
            return;
        }

        Vector2 clickPosition = GetViewport()?.GetMousePosition()
            ?? offer.View?.GetGlobalRect().GetCenter()
            ?? Vector2.Zero;
        int price = GetShopOfferPrice(offer.Price);
        if (GetCurrentCurrency() < price)
        {
            TrySpendCurrency(price, offer.PriceLabel);
            PlayOfferRejectFeedback(offer.View, offer.PriceLabel);
            return;
        }
        if (!CanPurchaseCatalogOffer(offer))
        {
            PlayOfferRejectFeedback(offer.View, offer.PriceLabel);
            return;
        }
        if (!TrySpendCurrency(price, offer.PriceLabel))
        {
            PlayOfferRejectFeedback(offer.View, offer.PriceLabel);
            return;
        }
        if (!ApplyCatalogOffer(offer))
        {
            SetCurrentCurrency(GetCurrentCurrency() + price);
            PlayOfferRejectFeedback(offer.View, offer.PriceLabel);
            return;
        }

        offer.Sold = true;
        HideRelicTip();
        SetStatus(string.Format(I18n.Tr("ui.shop.bought", "已购入：{0}"), offer.Title));
        _ = PlayCatalogOfferAcquireAnimationAsync(offer, clickPosition);
        RefreshShopState();
    }

    private async Task PurchaseCardRemovalServiceAsync(CatalogOffer offer)
    {
        if (offer == null || offer.Sold)
            return;

        int price = GetShopOfferPrice(offer.Price);
        if (GetCurrentCurrency() < price)
        {
            TrySpendCurrency(price, offer.PriceLabel);
            PlayOfferRejectFeedback(offer.View, offer.PriceLabel);
            return;
        }

        var entries = GameInfo.BuildSelectableDeckCardEntries();
        if (entries.Count == 0)
        {
            SetStatus(I18n.Tr("ui.shop.no_cards", "无可删牌"));
            PlayOfferRejectFeedback(offer.View, offer.PriceLabel);
            RefreshShopState();
            return;
        }

        HideRelicTip();
        SetStatus(string.Empty);
        EventCardSelection? selection = await SelectDeckCardForRemovalAsync(entries);
        if (!GodotObject.IsInstanceValid(this) || _isClosing) return;
        if (!selection.HasValue)
        {
            RefreshShopState();
            return;
        }

        if (!TrySpendCurrency(price, offer.PriceLabel))
        {
            HideCardSelection();
            PlayOfferRejectFeedback(offer.View, offer.PriceLabel);
            return;
        }

        BattleReadyDeckOperationResult result = await BattleReady.RemoveDeckCardAsync(
            this,
            selection.Value.PlayerIndex,
            selection.Value.SkillId,
            selection.Value.SourceCard
        );
        if (!GodotObject.IsInstanceValid(this) || _isClosing) return;
        HideCardSelection();

        if (!result.Changed)
        {
            SetCurrentCurrency(GetCurrentCurrency() + price);
            SetStatus(I18n.Tr("ui.shop.remove_failed", "移除失败"));
            PlayOfferRejectFeedback(offer.View, offer.PriceLabel);
            RefreshShopState();
            return;
        }

        offer.Sold = true;
        SetStatus(I18n.Tr("ui.shop.removed", "已移除卡牌"));
        RefreshShopState();
    }

    private async Task<EventCardSelection?> SelectDeckCardForRemovalAsync(
        IReadOnlyList<EventCardSelectionEntry> entries
    )
    {
        var overlay = EnsureCardSelectOverlay();
        MoveChild(overlay, GetChildCount() - 1);
        return await overlay.SelectOneAsync(entries, I18n.Tr("ui.shop.remove_select", "选择要移除的卡牌"));
    }

    private void HideCardSelection()
    {
        _cardSelectOverlay?.HideSelection();
    }

    private EventCardSelectOverlay EnsureCardSelectOverlay()
    {
        if (_cardSelectOverlay != null && GodotObject.IsInstanceValid(_cardSelectOverlay))
            return _cardSelectOverlay;

        _cardSelectOverlay = GetNodeOrNull<EventCardSelectOverlay>("CardSelectOverlay");
        if (_cardSelectOverlay == null)
        {
            _cardSelectOverlay = new EventCardSelectOverlay { Name = "CardSelectOverlay" };
            AddChild(_cardSelectOverlay);
        }

        return _cardSelectOverlay;
    }

    private async void OnSkillOfferPressed(SkillOffer offer)
    {
        if (!CanInteract || offer == null || offer.Sold || offer.SkillId == null)
            return;

        var players = GameInfo.PlayerCharacters;
        if (players == null || offer.PlayerIndex < 0 || offer.PlayerIndex >= players.Length)
            return;
        int price = GetShopOfferPrice(offer.Price);
        if (!TrySpendCurrency(price, offer.PriceLabel))
        {
            offer.Card?.PlayRejectShake();
            return;
        }

        SkillID skillId = offer.SkillId.Value;
        offer.Sold = true;
        offer.Card.Button.Disabled = true;
        RefreshSkillOfferCard(offer);

        var result = await BattleReady.AcquireDeckCardAsync(
            this,
            offer.PlayerIndex,
            skillId,
            offer.Card
        );
        if (!GodotObject.IsInstanceValid(this) || _isClosing) return;
        if (!result.Changed)
        {
            SetCurrentCurrency(GetCurrentCurrency() + price);
            offer.Sold = false;
            SetStatus(I18n.Tr("ui.shop.failed", "购买失败"));
            RefreshShopState();
            return;
        }

        SetStatus(string.Format(I18n.Tr("ui.shop.bought", "已购入：{0}"), offer.SoldLabel.Text));
        RefreshShopState();
    }

    private bool ApplyCatalogOffer(CatalogOffer offer)
    {
        switch (offer.Kind)
        {
            case OfferKind.Relic:
                GrantRelic(offer.RelicId);
                return true;
            case OfferKind.Item:
                return GrantItemOffer(offer.ItemId);
            case OfferKind.CardRemovalService:
                return false;
            default:
                return false;
        }
    }

    private Task PlayCatalogOfferAcquireAnimationAsync(CatalogOffer offer, Vector2 sourcePosition)
    {
        if (offer == null || ResourceState == null)
            return Task.CompletedTask;

        return offer.Kind switch
        {
            OfferKind.Relic => ResourceState.PlayRelicAcquireAnimationAsync(
                offer.RelicId,
                sourcePosition
            ),
            OfferKind.Item => ResourceState.PlayItemAcquireAnimationAsync(
                offer.ItemId,
                offer.IconRect?.GetGlobalRect().GetCenter() ?? sourcePosition
            ),
            _ => Task.CompletedTask,
        };
    }

    private bool ApplyPropertyToPlayer(int playerIndex, PropertyType type, int value)
    {
        var players = GameInfo.PlayerCharacters;
        if (players == null || playerIndex < 0 || playerIndex >= players.Length)
            return false;

        var info = players[playerIndex];
        switch (type)
        {
            case PropertyType.Power:
                info.Power += value;
                break;
            case PropertyType.Survivability:
                info.Survivability += value;
                break;
            case PropertyType.MaxLife:
                info.LifeMax += value;
                info.LifeMax = Math.Max(1, info.LifeMax);
                info.Life = Math.Clamp(info.Life, 0, info.LifeMax);
                info.LifeInitialized = true;
                break;
        }
        players[playerIndex] = info;

        GameInfo.PlayerCharacters = players;
        return true;
    }

    private void GrantRelic(RelicID relicId)
    {
        if (ResourceState == null)
        {
            int addedAmount = GetRelicAddAmount(relicId);
            GameInfo.AddRelicCount(relicId, addedAmount);
            return;
        }

        var existing = ResourceState.RelicList?.FirstOrDefault(relic => relic.ID == relicId);
        if (existing == null)
        {
            Relic.RelicAdd(ResourceState, relicId);
            return;
        }

        int addNum = GetRelicAddAmount(relicId);
        existing.Num += addNum;
        GameInfo.SetRelicCount(relicId, existing.Num);
        existing.UpdateIconLabel();
    }

    private bool CanPurchaseCatalogOffer(CatalogOffer offer)
    {
        if (offer == null)
            return false;

        if (offer.Kind == OfferKind.CardRemovalService)
        {
            bool hasSelectableCards = GameInfo.BuildSelectableDeckCardEntries().Count > 0;
            if (!hasSelectableCards)
                SetStatus(I18n.Tr("ui.shop.no_cards", "无可删牌"));
            return hasSelectableCards;
        }

        if (offer.Kind != OfferKind.Item)
            return true;

        if (CanStoreItem())
            return true;

        SetStatus(I18n.Tr("ui.shop.full_detail", "道具栏已满"));
        RefreshShopState();
        return false;
    }

    private bool CanStoreItem()
    {
        int itemCount = ResourceState?.Items?.Count ?? GameInfo.Items?.Count ?? 0;
        return itemCount < GameInfo.ItemsMaxCount;
    }

    private bool GrantItemOffer(ItemID itemId)
    {
        if (!CanStoreItem())
            return false;

        if (ResourceState != null)
            return ConsumeItem.TryAddItem(ResourceState, itemId, syncGameInfo: true);

        GameInfo.Items ??= new List<ItemID>();
        GameInfo.Items.Add(itemId);
        return true;
    }

    private static int GetShopOfferPrice(int basePrice) => Relic.CalculateShopPrice(basePrice);

    private bool TrySpendCurrency(int price, Label priceLabel = null)
    {
        int currency = GetCurrentCurrency();
        if (currency < price)
        {
            SetStatus(string.Format(I18n.Tr("ui.shop.short", "还差 {0} 电力币"), price - currency));
            if (priceLabel != null)
                PlayPriceInsufficientFeedback(priceLabel);
            else
                RefreshShopState();
            return false;
        }

        SetCurrentCurrency(currency - price);
        return true;
    }

    private void PlayPriceInsufficientFeedback(Label label)
    {
        if (label == null || !GodotObject.IsInstanceValid(label))
            return;

        KillPriceFeedbackTween(label);

        Vector2 basePosition = label.Position;
        Vector2 baseScale = label.Scale == Vector2.Zero ? Vector2.One : label.Scale;
        Color restoreColor = label.GetThemeColor("font_color");
        _priceFeedbackBasePositions[label] = basePosition;
        _priceFeedbackBaseScales[label] = baseScale;
        _priceFeedbackBaseColors[label] = restoreColor;
        label.AddThemeColorOverride("font_color", PriceFeedbackColor);
        label.PivotOffset = label.Size * 0.5f;
        label.Scale = baseScale * PriceFeedbackPulseScale;

        var tween = CreateTween();
        _priceFeedbackTweens[label] = tween;
        tween.SetParallel(true);
        tween
            .TweenProperty(label, "scale", baseScale, PriceFeedbackPulseDuration)
            .SetTrans(Tween.TransitionType.Cubic)
            .SetEase(Tween.EaseType.Out);
        tween
            .TweenMethod(
                Callable.From<Color>(value => label.AddThemeColorOverride("font_color", value)),
                PriceFeedbackColor,
                restoreColor,
                PriceFeedbackPulseDuration * 1.8f
            )
            .SetTrans(Tween.TransitionType.Cubic)
            .SetEase(Tween.EaseType.Out);
        tween.Finished += () => ClearFinishedPriceFeedback(label, tween);
    }

    private int GetCurrentCurrency()
    {
        return ResourceState?.ElectricityCoin ?? GameInfo.ElectricityCoin;
    }

    private void SetCurrentCurrency(int value)
    {
        if (ResourceState != null)
            ResourceState.ElectricityCoin = value;
        else
            GameInfo.ElectricityCoin = value;
    }

    private void RefreshBalance() {
        _displayedBalance = GetCurrentCurrency();
        _itemSlotsAvailable = CanStoreItem();
        Balance.Text = _displayedBalance.ToString();
    }

    private void RefreshPrices() {
        RefreshBalance();
        foreach (var offer in _catalogOffers)
            RefreshCatalogOfferCard(offer);
        foreach (var offer in _skillOffers) {
            if (!offer.Sold && offer.SkillId.HasValue && !offer.Card.Button.Disabled)
                ShowOfferPrice(offer.PriceLabel, offer.Price);
        }
    }

    private void RefreshShopState()
    {
        RefreshBalance();
        for (int i = 0; i < _statOffers.Count; i++)
            RefreshStatOfferCard(_statOffers[i]);

        for (int i = 0; i < _catalogOffers.Count; i++)
            RefreshCatalogOfferCard(_catalogOffers[i]);

        for (int i = 0; i < _skillOffers.Count; i++)
            RefreshSkillOfferCard(_skillOffers[i]);
    }

    private void RefreshCurrentModuleState()
    {
        if (SinglePageLayoutEnabled)
        {
            RefreshShopState();
            return;
        }

        if (_currentModule == ShopModule.Relic)
            ApplyCombinedItemModuleText();

        switch (_currentModule)
        {
            case ShopModule.Stat:
                for (int i = 0; i < _statOffers.Count; i++)
                    RefreshStatOfferCard(_statOffers[i]);
                break;
            case ShopModule.Skill:
                for (int i = 0; i < _skillOffers.Count; i++)
                    RefreshSkillOfferCard(_skillOffers[i]);
                break;
            default:
                for (int i = 0; i < _catalogOffers.Count; i++)
                {
                    var offer = _catalogOffers[i];
                    if (offer == null || !ModuleMatchesOffer(_currentModule, offer.Kind))
                        continue;
                    RefreshCatalogOfferCard(offer);
                }
                break;
        }
    }

    private void RefreshStatOfferCard(StatOffer offer)
    {
        if (offer?.View == null || !GodotObject.IsInstanceValid(offer.View))
            return;

        int price = GetShopOfferPrice(offer.Price);
        bool canBuy = !offer.Sold && CanApplyStatOffer(offer) && GetCurrentCurrency() >= price;
        offer.View.MouseFilter = offer.Sold ? MouseFilterEnum.Ignore : MouseFilterEnum.Stop;
        offer.View.Modulate = offer.Sold
            ? new Color(0.58f, 0.6f, 0.66f, 0.52f)
            : (canBuy ? Colors.White : new Color(0.76f, 0.78f, 0.84f, 0.76f));

        if (offer.PriceLabel != null)
        {
            offer.PriceLabel.Text =
                offer.Sold ? "已购"
                : canBuy ? $"{price} 电力币"
                : $"需 {price}";
            offer.PriceLabel.AddThemeColorOverride(
                "font_color",
                offer.Sold
                    ? new Color(0.6f, 0.62f, 0.68f, 0.72f)
                    : (canBuy
                        ? CatalogPriceAvailableColor
                        : CatalogPriceUnavailableColor)
            );
        }
    }

    private void RefreshCatalogOfferCard(CatalogOffer offer) {
        if (offer?.View == null || !GodotObject.IsInstanceValid(offer.View)) return;
        if (offer.Sold) {
            ApplyCatalogOfferSoldPlaceholder(offer);
            return;
        }

        if (offer.Kind == OfferKind.Item && !CanStoreItem())
            SetPrice(offer.PriceLabel, I18n.Tr("ui.shop.full", "已满"), CatalogPriceUnavailableColor);
        else if (offer.Kind == OfferKind.CardRemovalService && GameInfo.BuildSelectableDeckCardEntries().Count == 0)
            SetPrice(offer.PriceLabel, I18n.Tr("ui.shop.no_cards", "无可删牌"), CatalogPriceUnavailableColor);
        else
            ShowOfferPrice(offer.PriceLabel, offer.Price);
    }

    private void ApplyCatalogOfferSoldPlaceholder(CatalogOffer offer) {
        var view = offer.View;
        view.MouseFilter = MouseFilterEnum.Ignore;
        KillCatalogOfferHoverTween(view);
        if (view is Button button) button.Disabled = true;
        else {
            SetControlAlpha(view.GetNode<Control>("Wash"), 0f);
            view.GetNode<Control>("Icon").Scale = Vector2.One;
        }
        SetControlAlpha(view, .55f);
        SetPrice(offer.PriceLabel, I18n.Tr("ui.shop.sold", "已售"), new Color("bdc9d3"));
    }

    private void RefreshSkillOfferCard(SkillOffer offer) {
        if (offer.Sold) {
            offer.SoldLabel.Visible = true;
            SetPrice(offer.PriceLabel, I18n.Tr("ui.shop.sold", "已售"), new Color("85939f"));
            return;
        }
        offer.SoldLabel.Visible = false;
        if (offer?.Card == null || !GodotObject.IsInstanceValid(offer.Card))
            return;

        var card = offer.Card;
        var tileView = offer.View;
        string characterName = GetPlayerDisplayName(offer.PlayerIndex);
        card.PreviewCharacterName = characterName;
        card.PreviewCharacterKey = string.Empty;

        if (offer.SkillId == null)
        {
            card.SetSkill(null);
            card.NameLabel.Text = offer.PlayerIndex >= 0 ? "暂无技能" : "空位";
            card.Description.Text =
                offer.PlayerIndex >= 0 ? "该角色当前没有可售技能。" : "当前没有角色入驻此栏位。";
            card.CharacterName.Text = offer.PlayerIndex >= 0 ? characterName : "空位";
            card.Button.Disabled = true;
            card.Modulate = new Color(0.7f, 0.74f, 0.8f, 0.7f);
            if (tileView != null && GodotObject.IsInstanceValid(tileView))
                tileView.Modulate = card.Modulate;
            SetPrice(
                offer.PriceLabel,
                offer.PlayerIndex >= 0 ? "未上架" : "--",
                new Color(0.6f, 0.62f, 0.68f, 0.76f)
            );
            return;
        }

        var skill = Skill.GetSkill(offer.SkillId.Value);
        if (skill == null)
        {
            card.SetSkill(null);
            card.NameLabel.Text = "技能异常";
            card.Description.Text = "技能资源加载失败。";
            card.CharacterName.Text = characterName;
            card.Button.Disabled = true;
            card.Modulate = new Color(0.7f, 0.74f, 0.8f, 0.7f);
            if (tileView != null && GodotObject.IsInstanceValid(tileView))
                tileView.Modulate = card.Modulate;
            SetPrice(offer.PriceLabel, "不可用", new Color(0.62f, 0.64f, 0.7f, 0.74f));
            return;
        }

        if (
            GameInfo.PlayerCharacters != null
            && offer.PlayerIndex >= 0
            && offer.PlayerIndex < GameInfo.PlayerCharacters.Length
        )
        {
            var info = GameInfo.PlayerCharacters[offer.PlayerIndex];
            card.PreviewCharacterName = info.CharacterName ?? characterName;
            if (
                Skill.TryResolvePlayerCharacterKey(
                    info.CharacterName,
                    info.CharacterScenePath,
                    out PlayerCharacterKey characterKey
                )
            )
            {
                card.PreviewCharacterKey = characterKey.ToString();
            }
            skill.SetPreviewStats(info.Power, info.Survivability, 1);
        }
        card.SetSkill(skill);

        card.Button.Disabled = false;
        card.Modulate = Colors.White;
        tileView.Modulate = Colors.White;
        card.CharacterName.Text = characterName;
        offer.SoldLabel.Text = skill.SkillName;
        ShowOfferPrice(offer.PriceLabel, offer.Price);
    }

    private static StyleBoxFlat CreateStatOfferHoverStyle()
    {
        return new StyleBoxFlat
        {
            DrawCenter = false,
            BorderWidthLeft = 2,
            BorderWidthTop = 1,
            BorderWidthRight = 1,
            BorderWidthBottom = 1,
            BorderColor = new Color(0.9f, 0.91f, 0.95f, 0.86f),
        };
    }

    private static void ApplyRelicIconShader(ColorRect icon, RelicID relicId)
    {
        Relic.ApplyIconVisual(icon, relicId);
    }

    private void ShowCatalogTip(string text)
    {
        var tip = EnsureShopRelicTip();
        if (tip == null)
            return;

        tip.FollowMouse = true;
        tip.SetText(text ?? string.Empty);
    }

    private void HideRelicTip()
    {
        _shopRelicTip?.HideTooltip();
    }

    private Tip EnsureShopRelicTip()
    {
        if (_shopRelicTip != null && GodotObject.IsInstanceValid(_shopRelicTip))
            return _shopRelicTip;

        var root = GetTree()?.Root;
        if (root == null)
            return null;

        var layer = root.GetNodeOrNull<CanvasLayer>("TipLayer");
        if (layer == null)
        {
            layer = new CanvasLayer { Layer = Tip.TipLayerOrder, Name = "TipLayer" };
            root.AddChild(layer);
        }

        _shopRelicTip = layer.GetNodeOrNull<Tip>("ShopRelicTip");
        if (_shopRelicTip != null && GodotObject.IsInstanceValid(_shopRelicTip))
        {
            _shopRelicTip.FollowMouse = true;
            _shopRelicTip.AnchorOffset = new Vector2(20f, 20f);
            return _shopRelicTip;
        }

        var tipScene = GD.Load<PackedScene>("res://battle/UIScene/Tip.tscn");
        if (tipScene == null)
            return null;

        _shopRelicTip = tipScene.Instantiate<Tip>();
        _shopRelicTip.Name = "ShopRelicTip";
        _shopRelicTip.FollowMouse = true;
        _shopRelicTip.AnchorOffset = new Vector2(20f, 20f);
        layer.AddChild(_shopRelicTip);
        return _shopRelicTip;
    }

    private static string BuildOfferTooltip(CatalogOffer offer) =>
        $"[b]{offer.Title}[/b]\n{GlobalFunction.ColorizeNumbers(offer.Detail)}";

    private static int GetRelicAddAmount(RelicID relicId)
    {
        return Relic.GetAcquireAmount(relicId);
    }

    private void ClearStatOffers()
    {
        foreach (var child in StatOffersContainer.GetChildren())
            child.QueueFree();
    }

    private void ClearCatalogCards()
    {
        foreach (var child in RelicGrid.GetChildren())
            child.QueueFree();

        foreach (var child in PotionGrid.GetChildren())
            child.QueueFree();

        foreach (var child in InlineCatalogGrid.GetChildren())
            child.QueueFree();

        foreach (var child in InlinePotionGrid.GetChildren())
            child.QueueFree();

        foreach (var child in InlineCardRemovalServiceSlot.GetChildren())
            child.QueueFree();
    }

    private void ClearSkillCards()
    {
        foreach (var child in SkillOffersContainer.GetChildren())
            child.QueueFree();

        foreach (var child in BottomSkillOffersContainer.GetChildren())
            child.QueueFree();
    }

    private static string GetPlayerDisplayName(int playerIndex)
    {
        if (
            GameInfo.PlayerCharacters != null
            && playerIndex >= 0
            && playerIndex < GameInfo.PlayerCharacters.Length
        )
        {
            string name = GameInfo.PlayerCharacters[playerIndex].CharacterName;
            if (!string.IsNullOrWhiteSpace(name))
                return name;
        }

        return playerIndex >= 0 ? $"角色 {playerIndex + 1}" : "角色";
    }

    private static int GetShopCharacterCount(PlayerInfoStructure[] players = null)
    {
        players ??= GameInfo.PlayerCharacters;
        return Math.Max(1, players?.Length ?? GameInfo.DefaultPlayerPartySize);
    }

    private static int GetSkillOfferColumnCount(int characterCount = -1)
    {
        if (characterCount <= 0)
            characterCount = GetShopCharacterCount();

        int visibleCharactersPerRow = Math.Min(2, Math.Max(1, characterCount));
        return visibleCharactersPerRow * SkillOffersPerCharacter;
    }

    private static int GetSinglePageTopSkillOfferCount(int characterCount = -1)
    {
        return GetSkillOfferColumnCount(characterCount);
    }

    private static void ShuffleInPlace<T>(IList<T> items, Random rng)
    {
        if (items == null || rng == null)
            return;

        for (int i = items.Count - 1; i > 0; i--)
        {
            int swapIndex = rng.Next(i + 1);
            (items[i], items[swapIndex]) = (items[swapIndex], items[i]);
        }
    }

    private Vector2 GetShopSkillCardDisplaySize()
    {
        return SkillCardBaseDisplaySize * GetShopSkillCardScaleVector();
    }

    private Vector2 GetShopSkillCardScaleVector()
    {
        float scale = Mathf.Clamp(ShopSkillCardScale, 0.35f, 0.80f);
        return new Vector2(scale, scale);
    }

    private void SetStatus(string text) {
        _statusTween?.Kill();
        StatusLabel.Text = text ?? string.Empty;
        SetControlAlpha(StatusLabel, 0f);
        if (string.IsNullOrEmpty(text)) return;
        _statusTween = CreateTween();
        _statusTween.TweenProperty(StatusLabel, "modulate:a", 1f, .1f);
        _statusTween.TweenInterval(1.35f);
        _statusTween.TweenProperty(StatusLabel, "modulate:a", 0f, .2f);
    }

    private void WireModuleButtons()
    {
        if (SinglePageLayoutEnabled)
        {
            ModulePanelNode.Visible = false;
            ModulePanelNode.MouseFilter = MouseFilterEnum.Ignore;
            return;
        }

        StatModuleButton.Pressed += () => RequestModuleChange(ShopModule.Stat);
        SkillModuleButton.Pressed += () => RequestModuleChange(ShopModule.Skill);
        RelicModuleButton.Text = "物品";
        RelicModuleButton.Pressed += () => RequestModuleChange(ShopModule.Relic);
        PotionModuleButton.Visible = false;
        PotionModuleButton.Disabled = true;
    }

    private void BindModuleSelector()
    {
        if (SinglePageLayoutEnabled)
            return;

        ModuleSelector.Resized += OnModuleSelectorLayoutChanged;
        StatModuleButton.Resized += OnModuleSelectorLayoutChanged;
        SkillModuleButton.Resized += OnModuleSelectorLayoutChanged;
        RelicModuleButton.Resized += OnModuleSelectorLayoutChanged;
        PotionModuleButton.Resized += OnModuleSelectorLayoutChanged;
    }

    private void OnModuleSelectorLayoutChanged()
    {
        CallDeferred(nameof(SnapModuleSelectorToCurrentButton));
    }

    private void SnapModuleSelectorToCurrentButton()
    {
        UpdateModuleSelectorPosition(false);
    }

    private async void BeginIntroAnimation()
    {
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);

        if (!IsInsideTree() || _isClosing)
            return;

        SnapModuleSelectorToCurrentButton();
        CaptureTransitionBases();
        PlayIntroAnimation();
    }

    private void RequestModuleChange(ShopModule module)
    {
        if (SinglePageLayoutEnabled)
            return;

        if (_isClosing || _isTransitioning || _currentModule == module)
            return;

        _ = PlayModuleChangeAnimationAsync(module);
    }

    private async Task PlayModuleChangeAnimationAsync(ShopModule module)
    {
        if (!IsInsideTree() || _isClosing || _currentModule == module)
            return;

        _isTransitioning = true;
        SetModuleTransitionInteractive(false);
        HideRelicTip();
        UpdateModuleSelectorPosition(module, animate: true);
        try
        {
            await EnsureModuleOffersBuiltAsync(module);
            if (!IsInsideTree() || _isClosing || _currentModule == module)
                return;

            await PlayModuleBattleReadyTransitionAsync(module);
        }
        finally
        {
            _isTransitioning = false;
            if (IsInsideTree() && !_isClosing)
                SetModuleTransitionInteractive(true);
        }
    }

    private async Task PlayModuleBattleReadyTransitionAsync(ShopModule module)
    {
        ShopModule outgoingModule = _currentModule;
        int transitionDirection = GetModuleTransitionDirection(outgoingModule, module);
        Control outgoingRoot = GetModuleContentRoot(outgoingModule);

        await AnimateSequentialModuleTransitionAsync(
            outgoingModule,
            module,
            outgoingRoot,
            transitionDirection
        );
    }

    private async Task AwaitModuleContentLayoutStabilizedAsync()
    {
        StatOffersContainer.QueueSort();
        RelicGrid.QueueSort();
        PotionGrid.QueueSort();
        SkillOffersContainer.QueueSort();
        BottomSkillOffersContainer.QueueSort();
        InlineCatalogGrid.QueueSort();
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
    }

    private async Task AnimateSequentialModuleTransitionAsync(
        ShopModule outgoingModule,
        ShopModule targetModule,
        Control outgoingRoot,
        int transitionDirection
    )
    {
        if (outgoingRoot != null && GodotObject.IsInstanceValid(outgoingRoot))
        {
            await RunModuleFadeAsync(
                outgoingRoot,
                GetModuleTransitionItems(outgoingModule),
                entering: false,
                horizontalDirection: -transitionDirection,
                duration: ModuleContentFadeOutDuration,
                animateRootPosition: true
            );
        }

        if (!IsInsideTree() || _isClosing)
            return;

        SetModule(targetModule, animateSelector: false, snapVisualState: false);
        RestoreModuleTransitionVisualState(_currentModule);
        await AwaitModuleContentLayoutStabilizedAsync();

        if (!IsInsideTree() || _isClosing)
            return;

        var incomingRoot = GetModuleContentRoot(_currentModule);
        await RunModuleFadeAsync(
            incomingRoot,
            GetModuleTransitionItems(_currentModule),
            entering: true,
            horizontalDirection: transitionDirection,
            duration: ModuleContentFadeInDuration,
            animateRootPosition: true
        );
    }

    private async Task AnimateModuleRootTransitionAsync(
        Control outgoingVisual,
        Control incomingRoot,
        int transitionDirection,
        bool disposeOutgoingVisual
    )
    {
        KillModuleContentTween();

        Vector2 outgoingBasePosition =
            outgoingVisual != null && GodotObject.IsInstanceValid(outgoingVisual)
                ? outgoingVisual.Position
                : Vector2.Zero;

        Vector2 incomingBasePosition =
            incomingRoot != null && GodotObject.IsInstanceValid(incomingRoot)
                ? incomingRoot.Position
                : Vector2.Zero;

        if (incomingRoot != null && GodotObject.IsInstanceValid(incomingRoot))
        {
            incomingRoot.Visible = true;
            incomingRoot.Position =
                incomingBasePosition + GetModuleEnterOffset(transitionDirection);
            SetControlAlpha(incomingRoot, 0.0f);
        }

        var tween = CreateTween();
        _moduleContentTween = tween;
        tween.SetParallel(true);
        tween.SetTrans(Tween.TransitionType.Cubic);
        tween.SetEase(Tween.EaseType.Out);
        bool hasTweener = false;

        if (incomingRoot != null && GodotObject.IsInstanceValid(incomingRoot))
        {
            tween.TweenProperty(
                incomingRoot,
                "position",
                incomingBasePosition,
                ModuleContentFadeInDuration
            );
            tween.TweenProperty(incomingRoot, "modulate:a", 1.0f, ModuleContentFadeInDuration);
            hasTweener = true;
        }

        if (outgoingVisual != null && GodotObject.IsInstanceValid(outgoingVisual))
        {
            tween.TweenProperty(
                outgoingVisual,
                "position",
                outgoingBasePosition + GetModuleExitOffset(-transitionDirection),
                ModuleContentFadeOutDuration
            );
            tween.TweenProperty(outgoingVisual, "modulate:a", 0.0f, ModuleContentFadeOutDuration);
            hasTweener = true;
        }

        if (!hasTweener)
        {
            tween.Kill();
            if (_moduleContentTween == tween)
                _moduleContentTween = null;
            return;
        }

        await ToSignal(tween, Tween.SignalName.Finished);

        if (incomingRoot != null && GodotObject.IsInstanceValid(incomingRoot))
        {
            incomingRoot.Position = incomingBasePosition;
            SetControlAlpha(incomingRoot, 1.0f);
        }

        if (outgoingVisual != null && GodotObject.IsInstanceValid(outgoingVisual))
        {
            outgoingVisual.Position = outgoingBasePosition;
            SetControlAlpha(outgoingVisual, 1.0f);
            if (disposeOutgoingVisual)
                outgoingVisual.QueueFree();
            else if (outgoingVisual != incomingRoot)
                outgoingVisual.Visible = false;
        }

        if (_moduleContentTween == tween)
            _moduleContentTween = null;
    }

    private async Task RunModuleFadeAsync(
        Control root,
        Control[] items,
        bool entering,
        int horizontalDirection,
        float duration,
        bool animateRootPosition = true
    )
    {
        KillModuleContentTween();
        items ??= Array.Empty<Control>();

        float[] itemTargetAlphas = items
            .Select(item =>
                item != null && GodotObject.IsInstanceValid(item) ? item.Modulate.A : 1.0f
            )
            .ToArray();
        Vector2 rootBasePosition =
            root != null && GodotObject.IsInstanceValid(root) ? root.Position : Vector2.Zero;
        Vector2 titleBasePosition = CatalogTitle.Position;
        Vector2 hintBasePosition = CatalogHint.Position;
        Vector2 titleEnterPosition = titleBasePosition + GetModuleEnterOffset(horizontalDirection) * 0.45f;
        Vector2 hintEnterPosition = hintBasePosition + GetModuleEnterOffset(horizontalDirection) * 0.3f;
        Vector2 titleExitPosition = titleBasePosition + GetModuleExitOffset(horizontalDirection) * 0.4f;
        Vector2 hintExitPosition = hintBasePosition + GetModuleExitOffset(horizontalDirection) * 0.26f;

        if (entering)
        {
            SetControlAlpha(CatalogTitle, 0.0f);
            SetControlAlpha(CatalogHint, 0.0f);
            CatalogTitle.Position = titleEnterPosition;
            CatalogHint.Position = hintEnterPosition;
            if (root != null && GodotObject.IsInstanceValid(root))
            {
                SetControlAlpha(root, 0.0f);
            }
            PrepareModuleItemsForTransition(items, entering: true);
        }
        else
        {
            SetControlAlpha(CatalogTitle, 1.0f);
            SetControlAlpha(CatalogHint, 1.0f);
            CatalogTitle.Position = titleBasePosition;
            CatalogHint.Position = hintBasePosition;
            if (root != null && GodotObject.IsInstanceValid(root))
                SetControlAlpha(root, 1.0f);
            PrepareModuleItemsForTransition(items, entering: false);
        }

        var tween = CreateTween();
        _moduleContentTween = tween;
        tween.SetParallel(true);
        tween.SetEase(entering ? Tween.EaseType.Out : Tween.EaseType.In);
        tween.SetTrans(Tween.TransitionType.Cubic);
        bool hasTweener = false;

        if (root != null && GodotObject.IsInstanceValid(root))
        {
            tween.TweenProperty(root, "modulate:a", entering ? 1.0f : 0.0f, duration * 0.92f);
            hasTweener = true;
        }

        tween.TweenProperty(
            CatalogTitle,
            "position",
            entering ? titleBasePosition : titleExitPosition,
            duration
        );
        tween.TweenProperty(
            CatalogHint,
            "position",
            entering ? hintBasePosition : hintExitPosition,
            duration
        );
        tween.TweenProperty(CatalogTitle, "modulate:a", entering ? 1.0f : 0.0f, duration * 0.84f);
        tween.TweenProperty(CatalogHint, "modulate:a", entering ? 1.0f : 0.0f, duration * 0.84f);
        hasTweener = true;

        for (int i = 0; i < items.Length; i++)
        {
            var item = items[i];
            if (item == null || !GodotObject.IsInstanceValid(item))
                continue;

            float delay = ModuleItemStagger * i;
            tween
                .TweenProperty(
                    item,
                    "modulate:a",
                    entering ? itemTargetAlphas[i] : 0.0f,
                    ModuleItemTweenDuration
                )
                .SetDelay(delay);
            hasTweener = true;
        }

        if (!hasTweener)
        {
            tween.Kill();
            SetControlAlpha(CatalogTitle, entering ? 1.0f : 0.0f);
            SetControlAlpha(CatalogHint, entering ? 1.0f : 0.0f);
            CatalogTitle.Position = titleBasePosition;
            CatalogHint.Position = hintBasePosition;
            if (root != null && GodotObject.IsInstanceValid(root))
            {
                root.Position = rootBasePosition;
                SetControlAlpha(root, entering ? 1.0f : 0.0f);
            }
            ResetModuleItemsToBase(
                items,
                entering
                    ? itemTargetAlphas
                    : Enumerable.Repeat(0.0f, itemTargetAlphas.Length).ToArray()
            );
            if (_moduleContentTween == tween)
                _moduleContentTween = null;
            return;
        }

        await ToSignal(tween, Tween.SignalName.Finished);
        SetControlAlpha(CatalogTitle, entering ? 1.0f : 0.0f);
        SetControlAlpha(CatalogHint, entering ? 1.0f : 0.0f);
        CatalogTitle.Position = titleBasePosition;
        CatalogHint.Position = hintBasePosition;
        if (root != null && GodotObject.IsInstanceValid(root))
        {
            root.Position = rootBasePosition;
            SetControlAlpha(root, entering ? 1.0f : 0.0f);
        }
        ResetModuleItemsToBase(
            items,
            entering ? itemTargetAlphas : Enumerable.Repeat(0.0f, itemTargetAlphas.Length).ToArray()
        );

        if (_moduleContentTween == tween)
            _moduleContentTween = null;
    }

    private void SetModule(
        ShopModule module,
        bool animateSelector = false,
        bool snapVisualState = true
    )
    {
        _currentModule = module;
        ApplyModuleVisibility();
        if (snapVisualState)
            SnapModuleContentVisualState();
        if (!SinglePageLayoutEnabled)
        {
            UpdateModuleButtons();
            UpdateModuleSelectorPosition(animateSelector);
        }
        RefreshCurrentModuleState();
    }

    private void ApplyModuleVisibility()
    {
        if (SinglePageLayoutEnabled)
        {
            StatPanel.Visible = false;
            TopRow.Visible = false;
            RelicViewport.Visible = false;
            PotionViewport.Visible = false;
            SkillPanel.Visible = true;
            UpdateSkillOfferColumns();
            InlineCatalogGrid.Columns = 1;
            InlinePotionGrid.Columns = 1;
            SkillPanel.SizeFlagsVertical = SizeFlags.ExpandFill;
            ArrangeSinglePageOffers();

            for (int i = 0; i < _catalogOffers.Count; i++)
            {
                var offer = _catalogOffers[i];
                if (offer?.View == null || !GodotObject.IsInstanceValid(offer.View))
                    continue;
                offer.View.Visible = true;
                if (offer.Sold)
                    ApplyCatalogOfferSoldPlaceholder(offer);
            }

            CatalogTitle.Text = "空间站补给";
            CatalogHint.Text = string.Empty;
            return;
        }

        bool statModule = _currentModule == ShopModule.Stat;
        bool skillModule = _currentModule == ShopModule.Skill;
        bool compactCatalogModule =
            _currentModule == ShopModule.Relic || _currentModule == ShopModule.Potion;
        bool catalogModule =
            _currentModule == ShopModule.Relic
            || _currentModule == ShopModule.Potion;
        StatPanel.Visible = true;
        CatalogViewport.Visible = true;
        SkillPanel.Visible = true;
        StatOffersContainer.Columns = GetShopCharacterCount();
        SkillOffersContainer.Columns = GetSkillOfferColumnCount();
        RelicGrid.Columns = 3;
        RelicGrid.SizeFlagsHorizontal = SizeFlags.ShrinkCenter;
        RelicGrid.SizeFlagsVertical = SizeFlags.ShrinkCenter;

        for (int i = 0; i < _catalogOffers.Count; i++)
        {
            var offer = _catalogOffers[i];
            if (offer?.View == null || !GodotObject.IsInstanceValid(offer.View))
                continue;
            offer.View.Visible = ModuleMatchesOffer(_currentModule, offer.Kind);
        }

        var activeRoot =
            catalogModule ? CatalogViewport
            : statModule ? StatPanel
            : SkillPanel;
        if (activeRoot != null && GodotObject.IsInstanceValid(activeRoot))
            ContentAreaNode.MoveChild(activeRoot, ContentAreaNode.GetChildCount() - 1);

        switch (_currentModule)
        {
            case ShopModule.Stat:
                CatalogTitle.Text = "属性模块";
                CatalogHint.Text = "队伍成员分别陈列，点击图标可永久提升对应角色的单项属性。";
                break;
            case ShopModule.Skill:
                CatalogTitle.Text = "技能模块";
                CatalogHint.Text = "随机展示队伍成员的技能卡，购买后直接加入对应角色技能池。";
                break;
            case ShopModule.Relic:
                CatalogTitle.Text = "遗物模块";
                CatalogHint.Text = "遗物与道具共用 3x3 居中网格展示，悬停查看效果，点击图标购买。";
                break;
            case ShopModule.Potion:
                CatalogTitle.Text = "道具模块";
                CatalogHint.Text = "3x3 居中网格陈列战斗道具，价格写在图标下方，购买后进入道具栏。";
                break;
        }
    }

    private void ApplyCombinedItemModuleText()
    {
        CatalogTitle.Text = "物品模块";
        CatalogHint.Text =
            "遗物与战斗道具合并陈列，悬停查看效果，点击图标购买。";
    }

    private void SnapModuleContentVisualState()
    {
        SetControlAlpha(CatalogTitle, 1.0f);
        SetControlAlpha(CatalogHint, 1.0f);
        if (SinglePageLayoutEnabled)
        {
            SetControlAlpha(StatPanel, 1.0f);
            SetControlAlpha(SkillPanel, 1.0f);
            SetControlAlpha(RelicViewport, 1.0f);
            SetControlAlpha(PotionViewport, 1.0f);
            return;
        }

        SetControlAlpha(StatPanel, _currentModule == ShopModule.Stat ? 1.0f : 0.0f);
        SetControlAlpha(SkillPanel, _currentModule == ShopModule.Skill ? 1.0f : 0.0f);
        SetControlAlpha(
            CatalogViewport,
            _currentModule is ShopModule.Relic or ShopModule.Potion
                ? 1.0f
                : 0.0f
        );
        ResetModuleItemsVisualState(GetModuleTransitionItems(_currentModule));
    }

    private bool ShouldUseSequentialModuleTransition(Control outgoingRoot, Control incomingRoot)
    {
        if (outgoingRoot == null || !GodotObject.IsInstanceValid(outgoingRoot))
            return false;

        return incomingRoot != null
            && GodotObject.IsInstanceValid(incomingRoot)
            && outgoingRoot == incomingRoot;
    }

    private void RestoreModuleTransitionVisualState(ShopModule module)
    {
        if (module != ShopModule.Skill)
            return;

        for (int i = 0; i < _skillOffers.Count; i++)
        {
            var card = _skillOffers[i]?.Card;
            if (card == null || !GodotObject.IsInstanceValid(card))
                continue;

            card.RestoreDisplayState();
        }
    }

    private Control[] GetModuleTransitionItems(ShopModule module)
    {
        return module switch
        {
            ShopModule.Stat => _statOffers
                .Where(offer => offer?.View != null && GodotObject.IsInstanceValid(offer.View))
                .Select(offer => (Control)offer.View)
                .ToArray(),
            ShopModule.Skill => _skillOffers
                .Where(offer => offer?.View != null && GodotObject.IsInstanceValid(offer.View))
                .Select(offer => offer.View)
                .ToArray(),
            _ => _catalogOffers
                .Where(offer =>
                    offer?.View != null
                    && GodotObject.IsInstanceValid(offer.View)
                    && ModuleMatchesOffer(module, offer.Kind)
                )
                .Select(offer => offer.View)
                .ToArray(),
        };
    }

    private void PrepareModuleItemsForTransition(Control[] items, bool entering)
    {
        if (items == null)
            return;

        for (int i = 0; i < items.Length; i++)
        {
            var item = items[i];
            if (item == null || !GodotObject.IsInstanceValid(item))
                continue;

            if (entering)
                SetControlAlpha(item, 0.0f);
        }
    }

    private void ResetModuleItemsVisualState(Control[] items)
    {
        if (items == null)
            return;

        for (int i = 0; i < items.Length; i++)
        {
            var item = items[i];
            if (item == null || !GodotObject.IsInstanceValid(item))
                continue;

            SetControlAlpha(item, 1.0f);
        }
    }

    private static void ResetModuleItemsToBase(Control[] items, float[] targetAlphas)
    {
        if (items == null)
            return;

        for (int i = 0; i < items.Length; i++)
        {
            var item = items[i];
            if (item == null || !GodotObject.IsInstanceValid(item))
                continue;

            SetControlAlpha(item, targetAlphas[i]);
        }
    }

    private static Vector2 GetModuleEnterOffset(int horizontalDirection)
    {
        return new Vector2(horizontalDirection * ModuleItemEnterOffsetX, ModuleItemEnterOffsetY);
    }

    private static Vector2 GetModuleExitOffset(int horizontalDirection)
    {
        return new Vector2(horizontalDirection * ModuleItemExitOffsetX, ModuleItemExitOffsetY);
    }

    private static int GetModuleTransitionDirection(ShopModule from, ShopModule to)
    {
        int delta = GetModuleOrderIndex(to) - GetModuleOrderIndex(from);
        return delta == 0 ? 1 : Math.Sign(delta);
    }

    private static int GetModuleOrderIndex(ShopModule module)
    {
        return module switch
        {
            ShopModule.Stat => 0,
            ShopModule.Skill => 1,
            ShopModule.Relic => 2,
            ShopModule.Potion => 3,
            _ => 0,
        };
    }

    private void UpdateModuleButtons()
    {
        SetModuleButtonState(StatModuleButton, _currentModule == ShopModule.Stat);
        SetModuleButtonState(SkillModuleButton, _currentModule == ShopModule.Skill);
        SetModuleButtonState(RelicModuleButton, _currentModule == ShopModule.Relic);
        SetModuleButtonState(PotionModuleButton, _currentModule == ShopModule.Potion);
    }

    private void UpdateModuleSelectorPosition(bool animate)
    {
        UpdateModuleSelectorPosition(_currentModule, animate);
    }

    private void UpdateModuleSelectorPosition(ShopModule module, bool animate)
    {
        if (!IsInsideTree())
            return;

        var targetButton = GetModuleButton(module);
        if (targetButton == null || !GodotObject.IsInstanceValid(targetButton))
            return;

        Rect2 selectorRect = ModuleSelector.GetGlobalRect();
        Rect2 buttonRect = targetButton.GetGlobalRect();
        if (selectorRect.Size.X <= 0f || buttonRect.Size.Y <= 0f)
        {
            CallDeferred(nameof(SnapModuleSelectorToCurrentButton));
            return;
        }

        Vector2 targetPosition = buttonRect.Position - selectorRect.Position;
        Vector2 targetSize = buttonRect.Size;

        _moduleSelectorTween?.Kill();
        if (animate && _moduleSelectorPositioned)
        {
            _moduleSelectorTween = CreateTween();
            _moduleSelectorTween.SetTrans(Tween.TransitionType.Cubic);
            _moduleSelectorTween.SetEase(Tween.EaseType.Out);
            _moduleSelectorTween.SetParallel(true);
            _moduleSelectorTween.TweenProperty(
                ModuleSelectorThumb,
                "position",
                targetPosition,
                ModuleSelectorTweenDuration
            );
            _moduleSelectorTween.TweenProperty(
                ModuleSelectorThumb,
                "size",
                targetSize,
                ModuleSelectorTweenDuration
            );
        }
        else
        {
            ModuleSelectorThumb.Position = targetPosition;
            ModuleSelectorThumb.Size = targetSize;
        }

        ModuleSelectorThumb.Visible = true;
        _moduleSelectorPositioned = true;
    }

    private void CaptureTransitionBases()
    {
        UpdatePanelPivot();
        _panelBasePosition = PanelNode.Position;
        _assemblyBasePositions.Clear();

        foreach (var item in GetAssemblyItems())
        {
            if (item.Control == null || !GodotObject.IsInstanceValid(item.Control))
                continue;
            _assemblyBasePositions[item.Control] = item.Control.Position;
        }
    }

    private void ApplyPreIntroVisualState() {
        _isTransitioning = true;
        SetControlAlpha(PanelNode, 0f);
        SetControlAlpha(BG, 0f);
        _transitionTween = CreateTween();
        _transitionTween.TweenProperty(BG, "modulate:a", 1f, .18f);
    }

    private void PlayIntroAnimation() {
        KillTransitionTween();
        SetControlAlpha(PanelNode, 1f);
        var tween = CreateTween().SetParallel().SetEase(Tween.EaseType.Out).SetTrans(Tween.TransitionType.Cubic);
        _transitionTween = tween;
        tween.TweenProperty(BG, "modulate:a", 1f, .12f);
        foreach (var item in GetAssemblyItems()) {
            var position = _assemblyBasePositions[item.Control];
            item.Control.Position = position + item.Offset;
            SetControlAlpha(item.Control, 0f);
            tween.TweenProperty(item.Control, "position", position, .22f).SetDelay(item.Delay);
            tween.TweenProperty(item.Control, "modulate:a", 1f, .18f).SetDelay(item.Delay);
        }
        for (int i = 0; i < _skillOffers.Count; i++)
            _skillOffers[i].Card.StartAnimationWithDuration(.016f * i, .22f);

        tween.Finished += () => {
            if (_transitionTween != tween) return;
            _transitionTween = null;
            _isTransitioning = false;
            SetUiInteractive(!_isClosing);
        };
    }

    private void PlayCloseAnimation(Action onComplete) {
        _moduleSelectorTween?.Kill();
        KillModuleContentTween();
        KillTransitionTween();
        _isTransitioning = true;
        SetUiInteractive(false);
        var tween = CreateTween().SetParallel().SetEase(Tween.EaseType.In).SetTrans(Tween.TransitionType.Quad);
        _transitionTween = tween;
        tween.TweenProperty(BG, "modulate:a", 0f, .18f);
        tween.TweenProperty(PanelNode, "position", _panelBasePosition + new Vector2(0f, 10f), .16f);
        tween.TweenProperty(PanelNode, "modulate:a", 0f, .14f);
        tween.Finished += () => onComplete?.Invoke();
    }

    private AssemblyItem[] GetAssemblyItems() => [
        new(HeaderNode, new Vector2(0f, -8f), 0f),
        new(TopLine, new Vector2(-12f, 0f), .015f),
        new(CloseButton, new Vector2(10f, 0f), .02f),
        new(ContentAreaNode, new Vector2(0f, 12f), .035f),
    ];

    private void KillTransitionTween()
    {
        if (_transitionTween == null || !GodotObject.IsInstanceValid(_transitionTween))
            return;

        _transitionTween.Kill();
        _transitionTween = null;
    }

    private void SetUiInteractive(bool interactive)
    {
        var blocker = EnsureInputBlocker();
        if (blocker != null)
            blocker.Visible = !interactive;

        CloseButton.Disabled = !interactive;
    }

    private void SetModuleTransitionInteractive(bool interactive)
    {
        var blocker = EnsureModuleTransitionBlocker();
        if (blocker != null)
            blocker.Visible = !interactive;
    }

    private Control EnsureInputBlocker()
    {
        if (_inputBlocker != null && GodotObject.IsInstanceValid(_inputBlocker))
            return _inputBlocker;

        _inputBlocker = new Control
        {
            Name = "InputBlocker",
            MouseFilter = MouseFilterEnum.Stop,
            Visible = false,
            FocusMode = FocusModeEnum.None,
        };
        _inputBlocker.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(_inputBlocker);
        MoveChild(_inputBlocker, GetChildCount() - 1);
        return _inputBlocker;
    }

    private Control EnsureModuleTransitionBlocker()
    {
        if (
            _moduleTransitionBlocker == null
            || !GodotObject.IsInstanceValid(_moduleTransitionBlocker)
        )
        {
            _moduleTransitionBlocker = new Control
            {
                Name = "ModuleTransitionBlocker",
                MouseFilter = MouseFilterEnum.Stop,
                Visible = false,
                FocusMode = FocusModeEnum.None,
            };
            PanelNode.AddChild(_moduleTransitionBlocker);
        }
        else if (_moduleTransitionBlocker.GetParent() != PanelNode)
        {
            (_moduleTransitionBlocker.GetParent() as Node)?.RemoveChild(_moduleTransitionBlocker);
            PanelNode.AddChild(_moduleTransitionBlocker);
        }

        int decorIndex = DecorNode.GetIndex();
        int blockerIndex = _moduleTransitionBlocker.GetIndex();
        if (decorIndex >= 0 && blockerIndex >= 0)
        {
            int targetIndex = blockerIndex < decorIndex ? decorIndex - 1 : decorIndex;
            if (targetIndex >= 0 && blockerIndex != targetIndex)
                PanelNode.MoveChild(_moduleTransitionBlocker, targetIndex);
        }

        UpdateModuleTransitionBlockerLayout();
        return _moduleTransitionBlocker;
    }

    private void UpdateModuleTransitionBlockerLayout()
    {
        if (
            _moduleTransitionBlocker == null
            || !GodotObject.IsInstanceValid(_moduleTransitionBlocker)
            || MainLayoutNode == null
            || !GodotObject.IsInstanceValid(MainLayoutNode)
        )
        {
            return;
        }

        _moduleTransitionBlocker.Position = MainLayoutNode.Position;
        _moduleTransitionBlocker.Size = MainLayoutNode.Size;
    }

    private void UpdatePanelPivot()
    {
        PanelNode.PivotOffset = PanelNode.Size * 0.5f;
    }

    private static void SetControlAlpha(Control control, float alpha)
    {
        if (control == null)
            return;

        control.Modulate = control.Modulate with { A = alpha };
    }

    private Button GetModuleButton(ShopModule module)
    {
        return module switch
        {
            ShopModule.Stat => StatModuleButton,
            ShopModule.Skill => SkillModuleButton,
            ShopModule.Relic => RelicModuleButton,
            ShopModule.Potion => PotionModuleButton,
            _ => StatModuleButton,
        };
    }

    private Control GetModuleContentRoot(ShopModule module)
    {
        return module switch
        {
            ShopModule.Stat => StatPanel,
            ShopModule.Skill => SkillPanel,
            ShopModule.Relic => CatalogViewport,
            ShopModule.Potion => CatalogViewport,
            _ => CatalogViewport,
        };
    }

    private static void SetModuleButtonState(Button button, bool active)
    {
        if (button == null)
            return;

        button.SetPressedNoSignal(active);
        button.Modulate = Colors.White;
    }

    private static bool ModuleMatchesOffer(ShopModule module, OfferKind kind)
    {
        return module switch
        {
            ShopModule.Skill => kind == OfferKind.Skill,
            ShopModule.Relic => kind is OfferKind.Relic or OfferKind.Item or OfferKind.CardRemovalService,
            ShopModule.Potion => kind == OfferKind.Item,
            _ => false,
        };
    }

    private void KillModuleContentTween()
    {
        if (_moduleContentTween != null && GodotObject.IsInstanceValid(_moduleContentTween))
            _moduleContentTween.Kill();

        _moduleContentTween = null;
    }

    private void Close()
    {
        if (!CanInteract)
            return;

        _isClosing = true;
        HideRelicTip();
        PlayCloseAnimation(() =>
        {
            if (WhichNode != null && WhichNode.State != LevelNode.LevelState.Completed)
                WhichNode.Completed();
            QueueFree();
        });
    }

    private static int ComputeSkillOfferPrice(Random rng, SkillID? skillId)
    {
        if (rng == null)
            return CommonSkillOfferBasePrice;

        int basePrice = Skill.GetRarity(skillId) switch
        {
            Skill.SkillRarity.Uncommon => UncommonSkillOfferBasePrice,
            Skill.SkillRarity.Rare => RareSkillOfferBasePrice,
            _ => CommonSkillOfferBasePrice,
        };

        return ComputeShopPrice(rng, basePrice, SkillOfferPriceVariance);
    }

    private static int ComputeShopPrice(Random rng, int basePrice, int variance)
    {
        if (rng == null || variance <= 0)
            return Math.Max(0, basePrice);

        return Math.Clamp(basePrice + rng.Next(-variance, variance + 1), 0, int.MaxValue);
    }

    private Random CreateShopRandom(int salt)
    {
        return GameInfo.CreateRunRng(WhichNode, salt);
    }

    private static bool CanApplyStatOffer(StatOffer offer)
    {
        return offer != null
            && GameInfo.PlayerCharacters != null
            && offer.PlayerIndex >= 0
            && offer.PlayerIndex < GameInfo.PlayerCharacters.Length;
    }
}
