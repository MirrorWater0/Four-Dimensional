using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Godot;

public partial class Encyclopedia : Control
{
    private const float SkillCardSwitchExitStagger = 0.01f;
    private const float SkillCardSwitchExitDuration = 0.22f;
    private const float SkillCardSwitchMaxExitTotalDuration = 0.32f;
    private const float SkillCardSwitchEnterStagger = 0.024f;
    private const float SkillCardSwitchMaxTotalDuration = 0.5f;
    private const float InterfaceEnterDuration = 0.34f;
    private const float InterfaceExitDuration = 0.22f;
    private const float InterfaceEnterStagger = 0.035f;
    private const float InterfaceExitStagger = 0.018f;
    private const int SkillCardsBuildPerFrame = 3;
    private const int SkillCardsAnimatedOnSwitch = 12;
    private const float EncyclopediaSkillCardHoverScale = 1.055f;
    private static readonly Vector2 EncyclopediaSkillCardDisplaySize = new(240f, 370f);
    private static readonly Vector2 EncyclopediaSkillCardHoverPadding = new(12f, 14f);
    private static readonly Vector2 FlatEntryButtonSize = new(230f, 74f);

    private static readonly Dictionary<EncyclopediaModule, string> ModuleIconPaths = new()
    {
        [EncyclopediaModule.Home] =
            "res://asset/third_party/kenney_board_game_icons/Vector/Icons/structure_house.svg",
        [EncyclopediaModule.Skills] =
            "res://asset/third_party/kenney_board_game_icons/Vector/Icons/cards_collection.svg",
        [EncyclopediaModule.Relics] =
            "res://asset/third_party/kenney_board_game_icons/Vector/Icons/crown_b.svg",
        [EncyclopediaModule.Buffs] =
            "res://asset/third_party/kenney_board_game_icons/Vector/Icons/shield.svg",
        [EncyclopediaModule.Enemies] =
            "res://asset/third_party/kenney_board_game_icons/Vector/Icons/skull.svg",
    };

    private readonly struct AssemblyItem
    {
        public AssemblyItem(Control control, Vector2 offset, float delay)
        {
            Control = control;
            Offset = offset;
            Delay = delay;
        }

        public Control Control { get; }
        public Vector2 Offset { get; }
        public float Delay { get; }
    }

    private enum EncyclopediaModule
    {
        Home,
        Buffs,
        Skills,
        Relics,
        Items,
        Enemies,
    }

    private enum SkillTypeFilter
    {
        All,
        Attack,
        Permanent,
        Special,
        Ability,
        Status,
    }

    private enum SkillCostFilter
    {
        All,
        Zero,
        One,
        Two,
        ThreePlus,
        X,
    }

    private enum SkillSortMode
    {
        Type,
        Name,
        Cost,
        Rarity,
    }

    private enum RelicSource
    {
        All,
        Standard,
        Boss,
        Starter,
    }

    private enum RelicEffect
    {
        All,
        Offense,
        Defense,
        Economy,
        Utility,
    }

    private sealed class EncyclopediaEntry
    {
        public string Title { get; init; }
        public string Subtitle { get; init; }
        public string Group { get; init; }
        public string Detail { get; init; }
        public string SearchText { get; init; }
        public PlayerCharacterKey? CharacterKey { get; init; }
        public SkillID? SkillId { get; init; }
        public RelicID? RelicId { get; init; }
        public RelicSource Source { get; init; }
        public RelicEffect Effect { get; init; }
        public ItemID? ItemId { get; init; }
        public Buff.BuffName? BuffName { get; init; }
        public string EnemyKey { get; init; }
        public SkillTypeFilter SkillTypeFilter { get; init; }
        public Skill.SkillRarity SkillRarity { get; init; }
        public SkillCostFilter SkillCostFilter { get; init; }
        public int SkillCostSortValue { get; init; }
        public bool IsStatusCard { get; init; }
    }

    private readonly Dictionary<EncyclopediaModule, string> ModuleNames = new()
    {
        [EncyclopediaModule.Home] = I18n.Tr("ui.encyclopedia.title", "百科"),
        [EncyclopediaModule.Buffs] = I18n.Tr("ui.encyclopedia.module.buffs", "Buff图鉴"),
        [EncyclopediaModule.Skills] = I18n.Tr("ui.encyclopedia.module.skills", "卡牌图鉴"),
        [EncyclopediaModule.Relics] = I18n.Tr("ui.encyclopedia.module.relics", "遗物图鉴"),
        [EncyclopediaModule.Items] = I18n.Tr("ui.encyclopedia.module.items", "道具"),
        [EncyclopediaModule.Enemies] = I18n.Tr("ui.encyclopedia.module.enemies", "敌人"),
    };

    private static PackedScene SkillCardScene =>
        field ??= PreloadeScene.GetPackedScene("res://battle/UIScene/Reward/SkillCard.tscn");

    private const ulong BuildBudgetUsec = 4000;
    private readonly Dictionary<EncyclopediaModule, List<EncyclopediaEntry>> _entries = new();
    private readonly Dictionary<CardGroup, List<EncyclopediaEntry>> _skillEntries = new();
    private readonly Dictionary<EncyclopediaModule, Button> _moduleButtons = new();
    private readonly Dictionary<Button, EncyclopediaEntry> _buttonEntries = new();
    private readonly Dictionary<CardGroup, Button> _characterFilterButtons = new();
    private readonly Dictionary<SkillTypeFilter, Button> _skillTypeFilterButtons = new();
    private readonly Dictionary<Skill.SkillRarity, Button> _skillRarityFilterButtons = new();
    private readonly Dictionary<SkillCostFilter, Button> _skillCostFilterButtons = new();
    private readonly Dictionary<EncyclopediaEntry, Control> _skillCardFrames = new();
    private readonly Dictionary<SkillCard, Tween> _skillCardHoverTweens = new();
    private readonly Dictionary<SkillID, Skill> _previewSkillCache = new();
    private readonly Random _skillAnimationRandom = new();
    private readonly List<ScrollFeelState> _scrollFeelStates = new();

    private ColorRect _backdrop;
    private Control _home;
    private HBoxContainer _covers;
    private Control _body;
    private Control _rail;
    private HBoxContainer _header;
    private HBoxContainer _moduleNavigationPanel;
    private Label _emptyLabel;
    private HBoxContainer _searchRow;
    private LineEdit _searchBox;
    private Label _moduleTitle;
    private Label _countLabel;
    private HBoxContainer _characterFilterRow;
    private SettingsDropdown _relicSourceOption;
    private SettingsDropdown _relicEffectOption;
    private bool _relicGridReady;
    private RelicSource _relicSource = RelicSource.All;
    private RelicEffect _relicEffect = RelicEffect.All;
    private RichTextLabel _detailLabel;
    private Control _detailPanel;
    private Control _skillGridPanel;
    private ScrollContainer _gridScroll;
    private GridContainer _skillGrid;
    private VBoxContainer _skillFilterPanel;
    private ScrollContainer _filterScroll;
    private SettingsDropdown _skillSortOption;
    private Button _allSkillRarityFilterButton;
    private CenterContainer _detailIconHost;
    private Label _relicDetailTitle;
    private Label _relicDetailFolio;
    private HBoxContainer _relicDetailCategory;
    private TextureRect _relicDetailCategoryIcon;
    private Label _relicDetailCategoryLabel;
    private VBoxContainer _relicEffectHeader;
    private Label _relicEffectHeading;
    private Label _relicSourceDescription;

    private EncyclopediaModule _currentModule = EncyclopediaModule.Home;
    private CardGroup _selectedSkillCharacter = new(PlayerCharacterKey.Echo);
    private SkillTypeFilter _selectedSkillTypeFilter = SkillTypeFilter.All;
    private Skill.SkillRarity? _selectedSkillRarityFilter;
    private SkillCostFilter _selectedSkillCostFilter = SkillCostFilter.All;
    private SkillSortMode _selectedSkillSortMode = SkillSortMode.Type;
    private EncyclopediaEntry _selectedEntry;
    private int _resultRefreshVersion;
    private int _observedSkillTuningRevision;
    private Task _prepareSkills;
    private Task _prepareEnemies;
    private Tween _interfaceTween;
    private bool _isClosing;

    private sealed class ScrollFeelState
    {
        public ScrollContainer Scroll;
        public VScrollBar ScrollBar;
        public float BaseOffsetTop;
        public Tween BounceTween;
        public bool BounceCheckPending;
        public float PendingBounceDirection;
        public float PendingBounceStrength;
        public bool SmoothScrollActive;
        public double SmoothScrollPosition;
        public double SmoothScrollTarget;
        public double SmoothScrollVelocity;
        public Control.GuiInputEventHandler ScrollInputHandler;
        public Control.GuiInputEventHandler ScrollBarInputHandler;
    }

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Stop;
        BindUi();
        _tuningPanel = GetNode<Control>(TuningPanelPath);
        BindEnemyEditor();
        SelectModule(EncyclopediaModule.Home);
        _observedSkillTuningRevision = SkillTuning.Revision;
        _observedEnemyTuningRevision = EnemyTuning.Revision;
        PrepareInterfaceEnterState();
        PlayEnterAnimationDeferred();
    }

    public override void _Process(double delta)
    {
        UpdateScrollFeel((float)delta);

        bool skillsChanged = SkillTuning.Revision != _observedSkillTuningRevision;
        bool enemiesChanged = EnemyTuning.Revision != _observedEnemyTuningRevision;
        // The first lazy load also increments Revision; there is no earlier data to invalidate.
        bool refreshSkills = skillsChanged && _observedSkillTuningRevision != 0;
        bool refreshEnemies = enemiesChanged && _observedEnemyTuningRevision != 0;
        _observedSkillTuningRevision = SkillTuning.Revision;
        _observedEnemyTuningRevision = EnemyTuning.Revision;
        if (refreshSkills) {
            RefreshSkillTuningCatalog();
            RefreshTuningEditorRevision();
        }
        if (refreshSkills || refreshEnemies)
            RefreshEnemyTuningCatalog();
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (@event.IsActionPressed("ui_cancel"))
        {
            GetViewport().SetInputAsHandled();
            CloseWithExitAnimation();
        }
    }

    public override void _ExitTree()
    {
        _resultRefreshVersion++;
        _interfaceTween?.Kill();
        _interfaceTween = null;
        _skillSortOption?.ClosePopup();
        DisposeScrollFeel();
    }

    private void BindUi()
    {
        _backdrop = GetNode<ColorRect>("Backdrop");
        _header = GetNode<HBoxContainer>("ScreenMargin/Root/Header");
        _home = GetNode<Control>("ScreenMargin/Root/Home");
        _covers = _home.GetNode<HBoxContainer>("Covers");
        _body = GetNode<Control>("ScreenMargin/Root/Body");
        _rail = _body.GetNode<Control>("Rail");
        _header.GetNode<Label>("TitleBlock/Title").Text = ModuleNames[EncyclopediaModule.Home];
        _moduleNavigationPanel = _header.GetNode<HBoxContainer>("ModuleNavigationPanel");
        var reset = _rail.GetNode<Button>("RailMargin/RailVBox/ResetFilters");
        reset.Text = I18n.Tr("ui.encyclopedia.reset", "重置筛选");
        ApplyButtonTheme(reset);
        reset.Pressed += ResetSkillFilters;
        _searchRow = GetNode<HBoxContainer>("ScreenMargin/Root/Body/Content/SearchRow");
        _moduleTitle = GetNode<Label>("ScreenMargin/Root/Body/Content/SearchRow/ModuleTitle");
        _searchBox = GetNode<LineEdit>("ScreenMargin/Root/Body/Content/SearchRow/SearchBox");
        _countLabel = GetNode<Label>("ScreenMargin/Root/Body/Content/SearchRow/CountLabel");
        _characterFilterRow = GetNode<HBoxContainer>(
            "ScreenMargin/Root/Body/Content/CharacterFilterRow"
        );
        _filterScroll = GetNode<ScrollContainer>(
            "ScreenMargin/Root/Body/Rail/RailMargin/RailVBox/FilterScroll"
        );
        _skillFilterPanel = GetNode<VBoxContainer>(
            "ScreenMargin/Root/Body/Rail/RailMargin/RailVBox/FilterScroll/SkillFilterPanel"
        );
        _skillSortOption = GetNode<SettingsDropdown>(
            "ScreenMargin/Root/Body/Rail/RailMargin/RailVBox/FilterScroll/SkillFilterPanel/SortSection/SkillSortOptionHost/SkillSortOptionHostInner/SkillSortOption"
        );
        _skillGridPanel = GetNode<Control>(
            "ScreenMargin/Root/Body/Content/Split/SkillGridPanel"
        );
        _emptyLabel = _skillGridPanel.GetNode<Label>("Empty");
        _emptyLabel.Text = I18n.Tr("ui.encyclopedia.no_match", "没有找到匹配条目。");
        _gridScroll = GetNode<ScrollContainer>(
            "ScreenMargin/Root/Body/Content/Split/SkillGridPanel/GridMargin/GridScroll"
        );
        _skillGrid = GetNode<GridContainer>(
            "ScreenMargin/Root/Body/Content/Split/SkillGridPanel/GridMargin/GridScroll/GridContentMargin/SkillGrid"
        );
        _detailPanel = GetNode<Control>(
            "ScreenMargin/Root/Body/Content/Split/DetailPanel"
        );
        _detailPanel.CustomMinimumSize = new Vector2(464, 0);
        _detailPanel.SizeFlagsHorizontal = SizeFlags.Fill;
        _detailIconHost = GetNode<CenterContainer>(
            "ScreenMargin/Root/Body/Content/Split/DetailPanel/DetailMargin/DetailRoot/DetailIconHost"
        );
        _detailLabel = GetNode<RichTextLabel>(
            "ScreenMargin/Root/Body/Content/Split/DetailPanel/DetailMargin/DetailRoot/DetailLabel"
        );

        ApplyScrollBarTheme();
        ConfigureScrollFeel(_filterScroll);
        ConfigureScrollFeel(_gridScroll);

        BindRelicUi();
        _searchBox.TextChanged += _ => RefreshResults();
        ApplySearchTheme(_searchBox);
        _detailLabel.AddThemeColorOverride(
            "default_color",
            new Color(0.84f, 0.88f, 0.94f, 0.96f)
        );
        _detailLabel.AddThemeConstantOverride("line_separation", 5);

        var closeButton = GetNode<Button>("ScreenMargin/Root/Header/CloseButton");
        closeButton.Text = I18n.Tr("ui.party.close", "关闭") + "   ×";
        ApplyTabTheme(closeButton, Colors.White);
        closeButton.Pressed += CloseWithExitAnimation;

        ApplyButtonTheme(_skillSortOption);
        _skillSortOption.AddItem(
            I18n.Tr("ui.encyclopedia.sort.type", "按类型"),
            (int)SkillSortMode.Type,
            (int)SkillSortMode.Type
        );
        _skillSortOption.AddItem(
            I18n.Tr("ui.encyclopedia.sort.name", "按名称"),
            (int)SkillSortMode.Name,
            (int)SkillSortMode.Name
        );
        _skillSortOption.AddItem(
            I18n.Tr("ui.encyclopedia.sort.cost", "按费用"),
            (int)SkillSortMode.Cost,
            (int)SkillSortMode.Cost
        );
        _skillSortOption.AddItem(
            I18n.Tr("ui.encyclopedia.sort.rarity", "按稀有度"),
            (int)SkillSortMode.Rarity,
            (int)SkillSortMode.Rarity
        );
        _skillSortOption.ItemSelected += OnSkillSortSelected;

        BuildModuleNavigationButtons();

        _characterFilterButtons.Clear();
        const string row = "ScreenMargin/Root/Body/Content/CharacterFilterRow/";
        foreach (var character in Enum.GetValues<PlayerCharacterKey>())
            RegisterCharacterButton(new CardGroup(character), $"{row}{character}Button");
        RegisterCharacterButton(CardGroup.Colorless, row + "ColorlessButton");
        RegisterCharacterButton(CardGroup.Other, row + "OtherButton");
    }

    private void BindRelicUi()
    {
        _relicSourceOption = _searchRow.GetNode<SettingsDropdown>("RelicSource");
        _relicEffectOption = _searchRow.GetNode<SettingsDropdown>("RelicEffectOption");
        ApplyButtonTheme(_relicSourceOption);
        ApplyButtonTheme(_relicEffectOption);
        AddRelicSourceOption(I18n.Tr("ui.encyclopedia.relic.filter.all", "全部来源"), RelicSource.All);
        AddRelicSourceOption(I18n.Tr("ui.encyclopedia.relic.filter.standard", "常规遗物"), RelicSource.Standard);
        AddRelicSourceOption(I18n.Tr("ui.encyclopedia.relic.filter.boss", "首领遗物"), RelicSource.Boss);
        AddRelicSourceOption(I18n.Tr("ui.encyclopedia.relic.filter.starter", "开局遗物"), RelicSource.Starter);
        AddRelicEffectOption(I18n.Tr("ui.encyclopedia.relic.effect.all", "全部效果"), RelicEffect.All);
        AddRelicEffectOption(I18n.Tr("ui.encyclopedia.relic.effect.offense", "输出与削弱"), RelicEffect.Offense);
        AddRelicEffectOption(I18n.Tr("ui.encyclopedia.relic.effect.defense", "防护与回复"), RelicEffect.Defense);
        AddRelicEffectOption(I18n.Tr("ui.encyclopedia.relic.effect.economy", "能量与资源"), RelicEffect.Economy);
        AddRelicEffectOption(I18n.Tr("ui.encyclopedia.relic.effect.utility", "功能与特殊"), RelicEffect.Utility);
        _relicSourceOption.ItemSelected += index => {
            _relicSource = (RelicSource)_relicSourceOption.GetItemId((int)index);
            FilterRelics();
        };
        _relicEffectOption.ItemSelected += index => {
            _relicEffect = (RelicEffect)_relicEffectOption.GetItemId((int)index);
            FilterRelics();
        };

        _relicDetailFolio = GetNode<Label>(
            "ScreenMargin/Root/Body/Content/Split/DetailPanel/DetailMargin/DetailRoot/DetailHeading/Folio"
        );
        _relicDetailTitle = GetNode<Label>(
            "ScreenMargin/Root/Body/Content/Split/DetailPanel/DetailMargin/DetailRoot/RelicTitle"
        );
        _relicDetailCategory = GetNode<HBoxContainer>(
            "ScreenMargin/Root/Body/Content/Split/DetailPanel/DetailMargin/DetailRoot/RelicCategory"
        );
        _relicDetailCategoryIcon = _relicDetailCategory.GetNode<TextureRect>("Icon");
        _relicDetailCategoryLabel = _relicDetailCategory.GetNode<Label>("Label");
        _relicEffectHeader = GetNode<VBoxContainer>(
            "ScreenMargin/Root/Body/Content/Split/DetailPanel/DetailMargin/DetailRoot/EffectHeader"
        );
        _relicEffectHeading = _relicEffectHeader.GetNode<Label>("Heading");
        _relicSourceDescription = _detailPanel.GetNode<Label>("DetailMargin/DetailRoot/SourceDescription");
        SetRelicDetailChrome(false);
    }

    private void AddRelicSourceOption(string text, RelicSource source)
    {
        _relicSourceOption.AddItem(text, (int)source, (int)source);
    }

    private void AddRelicEffectOption(string text, RelicEffect effect)
    {
        _relicEffectOption.AddItem(text, (int)effect, (int)effect);
    }

    private void PrepareInterfaceEnterState()
    {
        SetControlAlpha(_backdrop, 0f);
        foreach (var item in CreateInterfaceAssemblyItems(entering: true))
            SetControlAlpha(item.Control, 0f);
    }

    private async void PlayEnterAnimationDeferred()
    {
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        if (!IsInsideTree() || _isClosing)
            return;

        PlayInterfaceAssemblyAnimation();
    }

    private void PlayInterfaceAssemblyAnimation()
    {
        _interfaceTween?.Kill();
        _interfaceTween = CreateTween();
        _interfaceTween.SetParallel(true);

        if (_backdrop != null)
        {
            SetControlAlpha(_backdrop, 0f);
            _interfaceTween
                .TweenProperty(_backdrop, "modulate:a", 1.0f, InterfaceEnterDuration * 0.72f)
                .SetEase(Tween.EaseType.Out)
                .SetTrans(Tween.TransitionType.Sine);
        }

        foreach (var item in CreateInterfaceAssemblyItems(entering: true))
        {
            var control = item.Control;
            if (control == null || !GodotObject.IsInstanceValid(control) || !control.Visible)
                continue;

            Vector2 basePosition = control.Position;
            control.Position = basePosition + item.Offset;
            SetControlAlpha(control, 0f);
            _interfaceTween
                .TweenProperty(control, "position", basePosition, InterfaceEnterDuration)
                .SetDelay(item.Delay)
                .SetEase(Tween.EaseType.Out)
                .SetTrans(Tween.TransitionType.Cubic);
            _interfaceTween
                .TweenProperty(control, "modulate:a", 1.0f, InterfaceEnterDuration * 0.75f)
                .SetDelay(item.Delay)
                .SetEase(Tween.EaseType.Out)
                .SetTrans(Tween.TransitionType.Sine);
        }
    }

    private async void CloseWithExitAnimation()
    {
        if (_isClosing)
            return;

        _isClosing = true;
        _resultRefreshVersion++;
        _interfaceTween?.Kill();
        _interfaceTween = CreateTween();
        _interfaceTween.SetParallel(true);

        if (_backdrop != null)
        {
            _interfaceTween
                .TweenProperty(_backdrop, "modulate:a", 0.0f, InterfaceExitDuration)
                .SetEase(Tween.EaseType.In)
                .SetTrans(Tween.TransitionType.Sine);
        }

        float maxDelay = 0f;
        foreach (var item in CreateInterfaceAssemblyItems(entering: false))
        {
            var control = item.Control;
            if (control == null || !GodotObject.IsInstanceValid(control) || !control.Visible)
                continue;

            maxDelay = Math.Max(maxDelay, item.Delay);
            Vector2 targetPosition = control.Position + item.Offset;
            _interfaceTween
                .TweenProperty(control, "position", targetPosition, InterfaceExitDuration)
                .SetDelay(item.Delay)
                .SetEase(Tween.EaseType.In)
                .SetTrans(Tween.TransitionType.Cubic);
            _interfaceTween
                .TweenProperty(control, "modulate:a", 0.0f, InterfaceExitDuration * 0.88f)
                .SetDelay(item.Delay)
                .SetEase(Tween.EaseType.In)
                .SetTrans(Tween.TransitionType.Sine);
        }

        await ToSignal(
            GetTree().CreateTimer(InterfaceExitDuration + maxDelay),
            SceneTreeTimer.SignalName.Timeout
        );

        if (IsInsideTree())
            QueueFree();
    }

    private List<AssemblyItem> CreateInterfaceAssemblyItems(bool entering) {
        float stagger = entering ? InterfaceEnterStagger : InterfaceExitStagger;
        var items = new List<AssemblyItem> {
            new(_header, new Vector2(0f, -26f), 0f),
            new(GetNode<Control>("ScreenMargin/Root/HeaderLine"), Vector2.Zero, 0f),
        };
        if (_home.Visible) {
            foreach (Control cover in _covers.GetChildren())
                items.Add(new AssemblyItem(cover, new Vector2(0, 38), stagger * (cover.GetIndex() + 1)));
        } else {
            items.Add(new AssemblyItem(_body, new Vector2(0, 24), stagger));
        }
        return items;
    }

    private static void SetControlAlpha(CanvasItem control, float alpha)
    {
        if (control == null || !GodotObject.IsInstanceValid(control))
            return;

        Color modulate = control.Modulate;
        modulate.A = alpha;
        control.Modulate = modulate;
    }

    private void RegisterCharacterButton(CardGroup character, string nodePath)
    {
        var button = GetNode<Button>(nodePath);
        ApplyTabTheme(button, GetModuleAccent(EncyclopediaModule.Skills));
        button.Text = character.DisplayName;
        button.Pressed += () => SelectSkillCharacter(character);
        _characterFilterButtons[character] = button;
    }

    private void BuildSkillFilterButtons()
    {
        if (_skillFilterPanel == null)
            return;

        var typeFlow = FindSkillFilterNode<GridContainer>("TypeFilterGrid");
        if (typeFlow == null)
            return;

        AddSkillTypeFilterButton(typeFlow, I18n.Tr("ui.common.all", "全部"), SkillTypeFilter.All);
        AddSkillTypeFilterButton(
            typeFlow,
            I18n.Tr("skill_type.attack", "攻击"),
            SkillTypeFilter.Attack
        );
        AddSkillTypeFilterButton(
            typeFlow,
            I18n.Tr("skill_type.permanent", "常驻"),
            SkillTypeFilter.Permanent
        );
        AddSkillTypeFilterButton(
            typeFlow,
            I18n.Tr("skill_type.special", "特殊"),
            SkillTypeFilter.Special
        );
        AddSkillTypeFilterButton(
            typeFlow,
            I18n.Tr("skill_type.ability", "能力"),
            SkillTypeFilter.Ability
        );
        AddSkillTypeFilterButton(
            typeFlow,
            I18n.Tr("ui.encyclopedia.skill_type.status", "状态"),
            SkillTypeFilter.Status
        );

        var rarityFlow = FindSkillFilterNode<VBoxContainer>("RarityFilterList");
        if (rarityFlow == null)
            return;

        AddSkillRarityFilterButton(rarityFlow, I18n.Tr("ui.common.all", "全部"), null);
        AddSkillRarityFilterButton(
            rarityFlow,
            I18n.Tr("ui.encyclopedia.rarity.common", "普通"),
            Skill.SkillRarity.Common
        );
        AddSkillRarityFilterButton(
            rarityFlow,
            I18n.Tr("ui.encyclopedia.rarity.uncommon", "罕见"),
            Skill.SkillRarity.Uncommon
        );
        AddSkillRarityFilterButton(
            rarityFlow,
            I18n.Tr("ui.encyclopedia.rarity.rare", "稀有"),
            Skill.SkillRarity.Rare
        );

        var costFlow = FindSkillFilterNode<GridContainer>("CostFilterGrid");
        if (costFlow == null)
            return;

        AddSkillCostFilterButton(costFlow, I18n.Tr("ui.common.all", "全部"), SkillCostFilter.All);
        AddSkillCostFilterButton(costFlow, "0", SkillCostFilter.Zero);
        AddSkillCostFilterButton(costFlow, "1", SkillCostFilter.One);
        AddSkillCostFilterButton(costFlow, "2", SkillCostFilter.Two);
        AddSkillCostFilterButton(costFlow, "3+", SkillCostFilter.ThreePlus);
        AddSkillCostFilterButton(costFlow, "X", SkillCostFilter.X);
    }

    private void BuildModuleNavigationButtons() {
        AddModuleNavigationButton(EncyclopediaModule.Home, I18n.Tr("ui.encyclopedia.entry.home", "首页"));
        var coverScene = PreloadeScene.GetPackedScene("res://Menu/EncyclopediaCover.tscn");
        foreach (var module in new[] { EncyclopediaModule.Skills, EncyclopediaModule.Relics,
                     EncyclopediaModule.Buffs, EncyclopediaModule.Enemies }) {
            AddModuleNavigationButton(module, ModuleNames[module]);
            AddCover(coverScene, module);
        }
    }

    private void ApplyScrollBarTheme()
    {
        StyleBoxFlat grabber = CreateScrollGrabberStyle(new Color(0.58f, 0.6f, 0.66f, 0.45f));
        StyleBoxFlat grabberHover = CreateScrollGrabberStyle(new Color(0.86f, 0.88f, 0.93f, 0.75f));
        StyleBoxEmpty track = new();

        foreach (
            ScrollContainer scroll in new[]
            {
                _filterScroll,
                GetNodeOrNull<ScrollContainer>(
                    "ScreenMargin/Root/Body/Content/Split/SkillGridPanel/GridMargin/GridScroll"
                ),
            }
        )
        {
            VScrollBar bar = scroll?.GetVScrollBar();
            if (bar == null)
                continue;

            bar.CustomMinimumSize = new Vector2(6f, 0f);
            bar.AddThemeStyleboxOverride("scroll", track);
            bar.AddThemeStyleboxOverride("grabber", grabber);
            bar.AddThemeStyleboxOverride("grabber_highlight", grabberHover);
            bar.AddThemeStyleboxOverride("grabber_pressed", grabberHover);
        }
    }

    private static StyleBoxFlat CreateScrollGrabberStyle(Color color)
    {
        return new StyleBoxFlat
        {
            BgColor = color,
            ContentMarginLeft = 1,
            ContentMarginRight = 1,
        };
    }

    private void ConfigureScrollFeel(ScrollContainer scroll)
    {
        if (scroll == null || !GodotObject.IsInstanceValid(scroll))
            return;

        if (_scrollFeelStates.Any(state => state.Scroll == scroll))
            return;

        VScrollBar scrollBar = scroll.GetVScrollBar();
        if (scrollBar == null || !GodotObject.IsInstanceValid(scrollBar))
            return;

        var state = new ScrollFeelState
        {
            Scroll = scroll,
            ScrollBar = scrollBar,
            BaseOffsetTop = scroll.OffsetTop,
        };
        state.ScrollInputHandler = inputEvent => OnScrollFeelGuiInput(state, inputEvent);
        state.ScrollBarInputHandler = inputEvent => OnScrollFeelScrollBarGuiInput(state, inputEvent);
        scroll.GuiInput += state.ScrollInputHandler;
        scrollBar.GuiInput += state.ScrollBarInputHandler;
        _scrollFeelStates.Add(state);
    }

    private void DisposeScrollFeel()
    {
        foreach (ScrollFeelState state in _scrollFeelStates)
        {
            if (state.Scroll != null && GodotObject.IsInstanceValid(state.Scroll))
                state.Scroll.GuiInput -= state.ScrollInputHandler;
            if (state.ScrollBar != null && GodotObject.IsInstanceValid(state.ScrollBar))
                state.ScrollBar.GuiInput -= state.ScrollBarInputHandler;

            state.BounceTween?.Kill();
        }

        _scrollFeelStates.Clear();
    }

    private void OnScrollFeelGuiInput(ScrollFeelState state, InputEvent inputEvent)
    {
        if (inputEvent is InputEventMouseButton mouseButton)
        {
            if (
                !mouseButton.Pressed
                || mouseButton.ButtonIndex is not MouseButton.WheelUp and not MouseButton.WheelDown
            )
            {
                return;
            }

            float visualDirection = mouseButton.ButtonIndex == MouseButton.WheelUp ? 1f : -1f;
            float scrollDirection = mouseButton.ButtonIndex == MouseButton.WheelUp ? -1f : 1f;
            float wheelFactor = Math.Max(0.35f, Math.Abs(mouseButton.Factor));
            if (
                QueueSmoothScroll(
                    state,
                    scrollDirection * CardPileOverlayUi.SmoothWheelStep * wheelFactor,
                    visualDirection,
                    wheelFactor
                )
            )
            {
                GetViewport().SetInputAsHandled();
            }

            return;
        }

        if (inputEvent is InputEventPanGesture panGesture)
        {
            float scrollDelta = panGesture.Delta.Y * CardPileOverlayUi.PanGestureMultiplier;
            if (Mathf.Abs(scrollDelta) <= 0.01f)
                return;

            float visualDirection = scrollDelta < 0f ? 1f : -1f;
            float bounceStrength = Mathf.Clamp(
                Mathf.Abs(scrollDelta) / CardPileOverlayUi.SmoothWheelStep,
                0.5f,
                1.4f
            );
            if (QueueSmoothScroll(state, scrollDelta, visualDirection, bounceStrength))
                GetViewport().SetInputAsHandled();
            return;
        }

        if (MobilePlatform.TryGetTouchScrollDelta(inputEvent, out float touchDelta, 1.15f))
        {
            float visualDirection = touchDelta < 0f ? 1f : -1f;
            float bounceStrength = Mathf.Clamp(
                Mathf.Abs(touchDelta) / CardPileOverlayUi.SmoothWheelStep,
                0.35f,
                1.1f
            );
            if (QueueSmoothScroll(state, touchDelta, visualDirection, bounceStrength))
                GetViewport().SetInputAsHandled();
        }
    }

    private void OnScrollFeelScrollBarGuiInput(ScrollFeelState state, InputEvent inputEvent)
    {
        if (
            state.SmoothScrollActive
            && inputEvent is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left }
        )
        {
            CancelSmoothScroll(state);
        }
    }

    private bool QueueSmoothScroll(
        ScrollFeelState state,
        float scrollDelta,
        float visualDirection,
        float bounceStrength
    )
    {
        if (!CanReceiveSmoothScroll(state))
            return false;

        double minValue = state.ScrollBar.MinValue;
        double maxValue = GetScrollMaxValue(state);
        double currentValue = state.ScrollBar.Value;
        if (!state.SmoothScrollActive)
        {
            state.SmoothScrollPosition = currentValue;
            state.SmoothScrollTarget = currentValue;
            state.SmoothScrollVelocity = 0d;
        }

        double requestedTarget = state.SmoothScrollTarget + scrollDelta;
        double clampedTarget = Math.Clamp(requestedTarget, minValue, maxValue);
        bool hitEdge = !Mathf.IsEqualApprox((float)requestedTarget, (float)clampedTarget);

        state.SmoothScrollTarget = clampedTarget;
        state.SmoothScrollActive =
            Math.Abs(state.SmoothScrollTarget - state.SmoothScrollPosition)
                > CardPileOverlayUi.SmoothScrollSnapDistance
            || Math.Abs(state.SmoothScrollVelocity) > CardPileOverlayUi.SmoothScrollStopSpeed;
        if (hitEdge)
            QueueScrollBounceCheck(state, visualDirection, bounceStrength);

        return true;
    }

    private void UpdateScrollFeel(float delta)
    {
        foreach (ScrollFeelState state in _scrollFeelStates)
            UpdateSmoothScroll(state, delta);
    }

    private void UpdateSmoothScroll(ScrollFeelState state, float delta)
    {
        if (!state.SmoothScrollActive)
            return;

        if (!CanReceiveSmoothScroll(state))
        {
            CancelSmoothScroll(state);
            return;
        }

        float frameDelta = Mathf.Clamp(delta, 0f, 0.05f);
        if (frameDelta <= 0f)
            return;

        double minValue = state.ScrollBar.MinValue;
        double maxValue = GetScrollMaxValue(state);
        state.SmoothScrollTarget = Math.Clamp(state.SmoothScrollTarget, minValue, maxValue);
        state.SmoothScrollPosition = Math.Clamp(state.SmoothScrollPosition, minValue, maxValue);

        double distance = state.SmoothScrollTarget - state.SmoothScrollPosition;
        if (
            Math.Abs(distance) <= CardPileOverlayUi.SmoothScrollSnapDistance
            && Math.Abs(state.SmoothScrollVelocity) <= CardPileOverlayUi.SmoothScrollStopSpeed
        )
        {
            SetScrollValue(state, state.SmoothScrollTarget);
            CancelSmoothScroll(state);
            return;
        }

        state.SmoothScrollVelocity +=
            distance * CardPileOverlayUi.SmoothScrollSpring * frameDelta;
        state.SmoothScrollVelocity *= Math.Exp(-CardPileOverlayUi.SmoothScrollDamping * frameDelta);
        state.SmoothScrollVelocity = Math.Clamp(
            state.SmoothScrollVelocity,
            -CardPileOverlayUi.SmoothScrollMaxVelocity,
            CardPileOverlayUi.SmoothScrollMaxVelocity
        );

        double nextValue =
            state.SmoothScrollPosition + state.SmoothScrollVelocity * frameDelta;
        if (nextValue <= minValue || nextValue >= maxValue)
        {
            nextValue = Math.Clamp(nextValue, minValue, maxValue);
            state.SmoothScrollTarget = Math.Clamp(state.SmoothScrollTarget, minValue, maxValue);
            state.SmoothScrollVelocity = 0d;
        }

        state.SmoothScrollPosition = nextValue;
        SetScrollValue(state, state.SmoothScrollPosition);
    }

    private bool CanReceiveSmoothScroll(ScrollFeelState state)
    {
        return !_isClosing
            && Visible
            && state.Scroll != null
            && GodotObject.IsInstanceValid(state.Scroll)
            && state.Scroll.IsVisibleInTree()
            && state.ScrollBar != null
            && GodotObject.IsInstanceValid(state.ScrollBar)
            && GetScrollMaxValue(state) > state.ScrollBar.MinValue + 0.5d;
    }

    private static void SetScrollValue(ScrollFeelState state, double value)
    {
        if (state.Scroll == null || !GodotObject.IsInstanceValid(state.Scroll))
            return;

        state.Scroll.ScrollVertical = Mathf.RoundToInt((float)value);
    }

    private static void CancelSmoothScroll(ScrollFeelState state)
    {
        state.SmoothScrollActive = false;
        state.SmoothScrollPosition =
            state.ScrollBar != null && GodotObject.IsInstanceValid(state.ScrollBar)
                ? state.ScrollBar.Value
                : 0d;
        state.SmoothScrollTarget = state.SmoothScrollPosition;
        state.SmoothScrollVelocity = 0d;
    }

    private void ResetScrollFeel(ScrollContainer scroll)
    {
        ScrollFeelState state = _scrollFeelStates.FirstOrDefault(item => item.Scroll == scroll);
        if (state == null)
        {
            scroll?.SetDeferred(ScrollContainer.PropertyName.ScrollVertical, 0);
            return;
        }

        CancelSmoothScroll(state);
        CancelScrollBounce(state, resetOffsetTop: true);
        state.BaseOffsetTop = state.Scroll.OffsetTop;
        state.Scroll.ScrollVertical = 0;
        if (state.ScrollBar != null && GodotObject.IsInstanceValid(state.ScrollBar))
            state.ScrollBar.Value = state.ScrollBar.MinValue;
    }

    private void QueueScrollBounceCheck(
        ScrollFeelState state,
        float visualDirection,
        float strength = 1f
    )
    {
        if (!CanReceiveScrollBounce(state))
            return;

        state.PendingBounceDirection = visualDirection >= 0f ? 1f : -1f;
        state.PendingBounceStrength = Math.Max(
            state.PendingBounceStrength,
            Math.Max(0.5f, strength)
        );
        if (state.BounceCheckPending)
            return;

        state.BounceCheckPending = true;
        int stateIndex = _scrollFeelStates.IndexOf(state);
        if (stateIndex >= 0)
            CallDeferred(nameof(DeferredApplyScrollBounce), stateIndex);
    }

    private void DeferredApplyScrollBounce(int stateIndex)
    {
        if (stateIndex < 0 || stateIndex >= _scrollFeelStates.Count)
            return;

        ScrollFeelState state = _scrollFeelStates[stateIndex];

        state.BounceCheckPending = false;
        float visualDirection = state.PendingBounceDirection;
        float strength = state.PendingBounceStrength;
        state.PendingBounceDirection = 0f;
        state.PendingBounceStrength = 0f;

        if (
            visualDirection == 0f
            || !CanReceiveScrollBounce(state)
            || !IsScrollAtEdge(state, visualDirection)
        )
        {
            return;
        }

        PlayScrollBounce(state, visualDirection, strength);
    }

    private bool CanReceiveScrollBounce(ScrollFeelState state) => CanReceiveSmoothScroll(state);

    private bool IsScrollAtEdge(ScrollFeelState state, float visualDirection)
    {
        if (state.ScrollBar == null || !GodotObject.IsInstanceValid(state.ScrollBar))
            return false;

        double value = state.ScrollBar.Value;
        double minValue = state.ScrollBar.MinValue;
        double maxValue = GetScrollMaxValue(state);
        return visualDirection > 0f
            ? value <= minValue + 0.5d
            : value >= maxValue - 0.5d;
    }

    private static double GetScrollMaxValue(ScrollFeelState state)
    {
        if (state.ScrollBar == null || !GodotObject.IsInstanceValid(state.ScrollBar))
            return 0d;

        return Math.Max(state.ScrollBar.MinValue, state.ScrollBar.MaxValue - state.ScrollBar.Page);
    }

    private void PlayScrollBounce(ScrollFeelState state, float visualDirection, float strength)
    {
        if (state.Scroll == null || !GodotObject.IsInstanceValid(state.Scroll))
            return;

        float direction = visualDirection >= 0f ? 1f : -1f;
        float currentOffset = state.Scroll.OffsetTop - state.BaseOffsetTop;
        if (Math.Sign(currentOffset) != Math.Sign(direction))
            currentOffset = 0f;

        float targetOffset = Mathf.Clamp(
            currentOffset
                + direction
                    * CardPileOverlayUi.ScrollBounceStep
                    * Mathf.Clamp(strength, 0.5f, 2f),
            -CardPileOverlayUi.ScrollBounceMaxOffset,
            CardPileOverlayUi.ScrollBounceMaxOffset
        );

        state.BounceTween?.Kill();
        state.BounceTween = state.Scroll.CreateTween();
        state.BounceTween.SetParallel(false);
        state.BounceTween
            .TweenProperty(
                state.Scroll,
                "offset_top",
                state.BaseOffsetTop + targetOffset,
                CardPileOverlayUi.ScrollBounceOutDuration
            )
            .SetTrans(Tween.TransitionType.Cubic)
            .SetEase(Tween.EaseType.Out);
        state.BounceTween
            .TweenProperty(
                state.Scroll,
                "offset_top",
                state.BaseOffsetTop,
                CardPileOverlayUi.ScrollBounceBackDuration
            )
            .SetTrans(Tween.TransitionType.Cubic)
            .SetEase(Tween.EaseType.Out);
        state.BounceTween.TweenCallback(Callable.From(() => state.BounceTween = null));
    }

    private static void CancelScrollBounce(ScrollFeelState state, bool resetOffsetTop)
    {
        state.BounceCheckPending = false;
        state.PendingBounceDirection = 0f;
        state.PendingBounceStrength = 0f;
        state.BounceTween?.Kill();
        state.BounceTween = null;

        if (
            resetOffsetTop
            && state.Scroll != null
            && GodotObject.IsInstanceValid(state.Scroll)
        )
        {
            state.Scroll.OffsetTop = state.BaseOffsetTop;
        }
    }

    private void AddModuleNavigationButton(EncyclopediaModule module, string text) {
        var button = new Button {
            Name = module.ToString(), Text = text, Icon = GetModuleIcon(module), ExpandIcon = true,
            CustomMinimumSize = new Vector2(156, 54), Alignment = HorizontalAlignment.Left,
            MouseDefaultCursorShape = CursorShape.PointingHand,
        };
        button.AddThemeConstantOverride("icon_max_width", 25);
        button.AddThemeConstantOverride("h_separation", 12);
        ApplyTabTheme(button, GetModuleAccent(module));
        button.Pressed += () => SelectModule(module);
        _moduleNavigationPanel.AddChild(button);
        _moduleButtons[module] = button;
    }

    private T FindSkillFilterNode<T>(string name)
        where T : Node
    {
        return _skillFilterPanel?.FindChild(name, recursive: true, owned: false) as T;
    }

    // The covers and the detail pages must use the same IDs, including shared basic cards.
    private readonly record struct CardGroup(PlayerCharacterKey? Character, bool IsColorless = false) {
        public static readonly CardGroup Colorless = new(null, true);
        public static readonly CardGroup Other = new(null);

        public string DisplayName => Character is PlayerCharacterKey key
            ? GetPlayerCharacterDisplayName(key)
            : IsColorless ? I18n.Tr("keyword.colorless", "无色") : I18n.Tr("ui.encyclopedia.card_group.other", "其他");
    }

    private static readonly Lazy<Dictionary<CardGroup, SkillID[]>> SkillIdsByCharacter = new(() => {
        var shared = Enum.GetValues<SkillID>()
            .Where(GameInfo.IsBasicSkill)
            .Where(id => Skill.IsSkillRegistered(id) && !Skill.TryGetPlayerCharacterKey(id, out _))
            .ToArray();
        var groups = Enum.GetValues<PlayerCharacterKey>().ToDictionary(
            character => new CardGroup(character),
            character => Skill.GetPlayerSkillPool(character).Concat(shared).Distinct().ToArray());
        groups[CardGroup.Colorless] = Skill.GetColorlessSkillPool();
        groups[CardGroup.Other] = Enum.GetValues<SkillID>()
            .Where(id => id == SkillID.GreedAdvance || id.ToString().EndsWith("Status", StringComparison.Ordinal))
            .Where(id => Skill.IsSkillRegistered(id))
            .ToArray();
        return groups;
    });

    private static IEnumerable<Buff.BuffName> CatalogBuffs => Enum.GetValues<Buff.BuffName>()
        .Where(buff => buff is not (Buff.BuffName.AttackCount or Buff.BuffName.TemporaryAttackCount));
    private static IEnumerable<RelicID> CatalogRelics => Enum.GetValues<RelicID>().Where(id => id != RelicID.curse);

    private static int GetCoverCount(EncyclopediaModule module) => module switch {
        EncyclopediaModule.Skills => SkillIdsByCharacter.Value.Values.Sum(ids => ids.Length),
        EncyclopediaModule.Relics => CatalogRelics.Count(),
        EncyclopediaModule.Buffs => CatalogBuffs.Count(),
        EncyclopediaModule.Enemies => EnemyCatalog.Keys.Count(),
        _ => throw new ArgumentOutOfRangeException(nameof(module)),
    };

    private void RefreshSkillTuningCatalog()
    {
        _previewSkillCache.Clear();
        _skillEntries.Clear();

        if (_currentModule == EncyclopediaModule.Skills)
            RefreshResults();

        GD.Print($"[SkillTuning] refreshed encyclopedia at revision {_observedSkillTuningRevision}");
    }

    private List<EncyclopediaEntry> BuildBuffEntries()
    {
        return CatalogBuffs
            .Select(buff =>
            {
                string name = Buff.GetBuffDisplayName(buff);
                string nature = Buff.IsDebuff(buff)
                    ? I18n.Tr("ui.encyclopedia.buff.debuff", "负面状态")
                    : I18n.Tr("ui.encyclopedia.buff.buff", "正面状态");
                string effect = Buff.GetBuffEffectText(buff);
                string detail = $"[font_size=28]{EscapeBbcode(name)}[/font_size]\n"
                    + $"[color=#{BuffAccent(buff).ToHtml(false)}]{nature}[/color]\n\n{effect}";
                return CreateEntry(name, nature, detail, buff.ToString(), buffName: buff);
            })
            .OrderBy(entry => entry.Title)
            .ToList();
    }

    private List<EncyclopediaEntry> BuildRelicEntries()
    {
        var bossRelics = Relic.GetBossRelicOfferPool(1)
            .Concat(Relic.GetBossRelicOfferPool(2))
            .ToHashSet();
        var standardRelics = Relic.GetStandardOfferPool().ToHashSet();
        var starterRelics = Relic.GetStarterBonusRelicPool().ToHashSet();

        return CatalogRelics
            .Select(id =>
            {
                Relic relic = Relic.Create(id);
                RelicSource source = starterRelics.Contains(id)
                    ? RelicSource.Starter
                    : bossRelics.Contains(id)
                        ? RelicSource.Boss
                        : standardRelics.Contains(id) ? RelicSource.Standard : RelicSource.All;
                RelicEffect effect = GetRelicEffect(id);
                string sourceText = GetRelicSourceLabel(source, id);
                string effectText = GetRelicEffectLabel(effect);
                string subtitle = $"{sourceText}  ·  {effectText}";
                string detail = GlobalFunction.ColorizeNumbers(relic.RelicDescription);
                return CreateEntry(
                    relic.RelicName,
                    subtitle,
                    detail,
                    $"{id} {sourceText} {effectText}",
                    group: sourceText,
                    relicId: id,
                    source: source,
                    effect: effect
                );
            })
            .OrderBy(entry => entry.Source == RelicSource.Boss ? 1 : 0)
            .ThenBy(entry => entry.Title)
            .ToList();
    }

    private static RelicEffect GetRelicEffect(RelicID id) => id switch
    {
        RelicID.Blessing or RelicID.BattleBanner or RelicID.ArmorBreaker or RelicID.WeakeningEye
            or RelicID.KingsSword or RelicID.PulseController => RelicEffect.Offense,
        RelicID.GuardBadge or RelicID.VitalityCapsule or RelicID.HealingBeacon
            or RelicID.MatrixShield or RelicID.Refractometer or RelicID.Purifier
            or RelicID.KnightHelmet or RelicID.MirrorReflection => RelicEffect.Defense,
        RelicID.CompressionCore or RelicID.MembershipCard or RelicID.EnergyTank
            or RelicID.EnergyStorageTank or RelicID.FusionCore or RelicID.SpiralAccelerator
            or RelicID.MechanicalEnergyConverter or RelicID.EternalGlass
            or RelicID.Backpack or RelicID.IonizedVoice or RelicID.PhilosophersStone
            or RelicID.FieldEquation => RelicEffect.Economy,
        _ => RelicEffect.Utility,
    };

    private static string GetRelicSourceLabel(RelicSource source, RelicID id) => source switch
    {
        RelicSource.Standard => I18n.Tr("ui.encyclopedia.relic.filter.standard", "常规遗物"),
        RelicSource.Starter => I18n.Tr("ui.encyclopedia.relic.filter.starter", "开局遗物"),
        RelicSource.Boss => Relic.GetBossRelicOfferPool(2).Contains(id)
            ? I18n.Tr("ui.encyclopedia.relic.source.boss_two", "首领遗物 · 区域二")
            : I18n.Tr("ui.encyclopedia.relic.source.boss_one", "首领遗物 · 区域一"),
        _ => I18n.Tr("ui.encyclopedia.relic.subtitle", "遗物"),
    };

    private static string GetRelicEffectLabel(RelicEffect effect) => effect switch
    {
        RelicEffect.Offense => I18n.Tr("ui.encyclopedia.relic.effect.offense", "输出与削弱"),
        RelicEffect.Defense => I18n.Tr("ui.encyclopedia.relic.effect.defense", "防护与回复"),
        RelicEffect.Economy => I18n.Tr("ui.encyclopedia.relic.effect.economy", "能量与资源"),
        RelicEffect.Utility => I18n.Tr("ui.encyclopedia.relic.effect.utility", "功能与特殊"),
        _ => I18n.Tr("ui.encyclopedia.relic.effect.all", "全部效果"),
    };

    private static void ConfigureRelicTile(Button button, EncyclopediaEntry entry) {
        Color gold = GetModuleAccent(EncyclopediaModule.Relics);
        button.AddThemeStyleboxOverride("normal", RuleStyle(new Color("10171de0"), new Color("a7bdc736")));
        button.AddThemeStyleboxOverride("hover", new StyleBoxFlat {
            BgColor = new Color("3a3329eb"), BorderColor = gold, BorderWidthLeft = 2,
        });
        button.AddThemeStyleboxOverride("pressed", new StyleBoxFlat {
            BgColor = new Color("50412cef"), BorderColor = gold, BorderWidthLeft = 4,
        });
        button.AddThemeStyleboxOverride("hover_pressed", new StyleBoxFlat {
            BgColor = new Color("635034f5"), BorderColor = new Color("ffe1a8"), BorderWidthLeft = 4,
        });
        button.AddThemeStyleboxOverride("focus", RuleStyle(Colors.Transparent, gold, 2));

        const float iconSize = 64f;
        var icon = new TextureRect {
            Name = "RelicIcon",
            MouseFilter = MouseFilterEnum.Ignore,
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            Size = Vector2.One * iconSize,
            PivotOffset = Vector2.One * (iconSize / 2),
        };
        icon.Texture = Relic.CreateIconTexture(icon, entry.RelicId.Value, 128);
        button.AddChild(icon);
        icon.SetAnchorsPreset(LayoutPreset.CenterLeft);
        icon.Position = new Vector2(10, (button.Size.Y - iconSize) / 2);

        var captions = new VBoxContainer {
            MouseFilter = MouseFilterEnum.Ignore,
            Alignment = BoxContainer.AlignmentMode.Center,
        };
        button.AddChild(captions);
        captions.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        captions.OffsetLeft = 82;
        captions.OffsetRight = -10;
        captions.AddThemeConstantOverride("separation", 5);
        void AddCaption(string text, int size, Color color) {
            var label = new Label {
                Text = text, MouseFilter = MouseFilterEnum.Ignore,
                TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis,
                ClipText = true,
            };
            label.AddThemeFontSizeOverride("font_size", size);
            label.AddThemeColorOverride("font_color", color);
            captions.AddChild(label);
        }
        AddCaption(entry.Title, 19, new Color("f3eee4"));
        AddCaption(GetRelicEffectLabel(entry.Effect), 15, new Color("b1bdc4"));

        Tween hoverTween = null;
        void AnimateIcon(bool hovered) {
            if (hoverTween?.IsValid() == true)
                hoverTween.Kill();
            hoverTween = icon.CreateTween().SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
            hoverTween.TweenProperty(icon, "scale", Vector2.One * (hovered ? 1.12f : 1f), 0.15f);
        }
        button.MouseEntered += () => AnimateIcon(true);
        button.MouseExited += () => AnimateIcon(false);
    }

    private void FilterRelics()
    {
        if (!_relicGridReady || _currentModule != EncyclopediaModule.Relics)
            return;

        string query = NormalizeSearch(_searchBox.Text);
        var filtered = new List<EncyclopediaEntry>();
        foreach (var pair in _buttonEntries)
        {
            EncyclopediaEntry entry = pair.Value;
            bool matches = (string.IsNullOrWhiteSpace(query) || entry.SearchText.Contains(query))
                && (_relicSource == RelicSource.All || entry.Source == _relicSource)
                && (_relicEffect == RelicEffect.All || entry.Effect == _relicEffect);
            pair.Key.Visible = matches;
            if (matches)
                filtered.Add(entry);
        }

        var source = _entries.TryGetValue(EncyclopediaModule.Relics, out var all)
            ? all
            : filtered;
        _countLabel.Text = $"{filtered.Count} / {source.Count}";
        _emptyLabel.Visible = filtered.Count == 0;
        _detailPanel.Visible = filtered.Count > 0;
        var selected = filtered.FirstOrDefault(entry => entry == _selectedEntry) ?? filtered.FirstOrDefault();
        SelectEntry(selected, syncTuning: false);
    }

    private void SetRelicLayout(bool visible)
    {
        if (_relicSourceOption == null || _relicEffectOption == null)
            return;
        _relicSourceOption.Visible = visible;
        _relicEffectOption.Visible = visible;
        SetRelicDetailChrome(visible);
    }

    private void SetRelicDetailChrome(bool visible)
    {
        if (_relicDetailTitle == null)
            return;
        _relicDetailTitle.Visible = visible;
        _relicDetailFolio.Visible = visible;
        _relicDetailCategory.Visible = visible;
        _relicEffectHeader.Visible = visible;
        _relicSourceDescription.Visible = visible;
        _detailLabel.Visible = true;
        if (!visible)
            _detailIconHost.Visible = false;
    }

    private void UpdateRelicDetail(EncyclopediaEntry entry)
    {
        if (entry?.RelicId is not RelicID id)
            return;
        SetRelicDetailChrome(true);
        _relicDetailTitle.Text = entry.Title;
        _relicDetailFolio.Text = $"RELIC  /  {((int)id + 1):D2}";
        _relicDetailCategoryLabel.Text = GetRelicEffectLabel(entry.Effect);
        _relicDetailCategoryIcon.Texture = GetModuleIcon(EncyclopediaModule.Relics);
        _relicEffectHeading.Text = I18n.Tr("ui.encyclopedia.relic.effect_heading", "效果");
        _relicSourceDescription.Text = I18n.Format(
            "ui.encyclopedia.relic.origin",
            "来源：{source}",
            ("source", GetRelicSourceLabel(entry.Source, id))
        );
    }

    private IEnumerable<EncyclopediaEntry> BuildSkillEntries(CardGroup character) {
        string characterName = character.DisplayName;
        foreach (SkillID skillId in SkillIdsByCharacter.Value[character]) {
            Skill skill = GetPreviewSkill(skillId);
            if (skill == null)
                continue;

            bool isStatusCard = skill.IsStatusCard;
            SkillTypeFilter typeFilter = ToSkillTypeFilter(skill.SkillType, isStatusCard);
            Skill.SkillRarity rarity = skill.Rarity;
            SkillCostFilter costFilter = ToSkillCostFilter(skill);
            int sortCost = GetSkillCostSortValue(skill);
            string type = isStatusCard
                ? I18n.Tr("ui.encyclopedia.skill_type.status", "状态")
                : skill.SkillType.GetDescription();
            string rarityText = GetRarityLabel(rarity);
            string costText = !skill.CanBePlayed
                ? I18n.Tr("ui.encyclopedia.skill_cost.unplayable", "不可打出")
                : skill.CardEnergyCostText;
            string costDisplayText = !skill.CanBePlayed
                ? EscapeBbcode(costText)
                : $"[color=#ffd36b]{EscapeBbcode(costText)}[/color]";
            string description = string.IsNullOrWhiteSpace(skill.Description)
                ? I18n.Tr("ui.encyclopedia.no_description", "暂无描述。")
                : skill.Description;
            string detail =
                $"[b]{EscapeBbcode(skill.SkillName)}[/b]\n"
                + $"{EscapeBbcode(characterName)} · {EscapeBbcode(type)} · {EscapeBbcode(rarityText)}\n"
                + I18n.Format(
                    "ui.encyclopedia.detail.cost_line",
                    "费用：{cost}\n",
                    ("cost", costDisplayText)
                )
                + $"ID: {skillId}\n\n"
                + description;

            yield return CreateEntry(
                skill.SkillName,
                I18n.Format(
                    "ui.encyclopedia.skill.subtitle",
                    "{type} · {rarity} · 费用 {cost}",
                    ("type", type),
                    ("rarity", rarityText),
                    ("cost", costText)
                ),
                detail,
                $"{skillId} {rarityText} {costText}",
                characterName,
                character.Character,
                skillId,
                typeFilter,
                rarity,
                costFilter,
                sortCost,
                isStatusCard
            );
        }
    }

    private List<EncyclopediaEntry> BuildItemEntries()
    {
        return Enum.GetValues<ItemID>()
            .Where(id => id != ItemID.None)
            .Select(id =>
            {
                string name = ConsumeItem.GetItemName(id);
                string description = ConsumeItem.GetItemDescription(id);
                string subtitle = I18n.Format(
                    "ui.encyclopedia.item.value",
                    "数值：{value}",
                    ("value", ConsumeItem.GetItemValue(id))
                );
                string detail =
                    $"[b]{EscapeBbcode(name)}[/b]\n{EscapeBbcode(subtitle)}\nID: {id}\n\n{GlobalFunction.ColorizeNumbers(description)}";
                return CreateEntry(name, subtitle, detail, id.ToString(), itemId: id);
            })
            .OrderBy(entry => entry.Title)
            .ToList();
    }

    private IEnumerable<EncyclopediaEntry> BuildEnemyEntries() {
        foreach (string key in EnemyCatalog.Keys) {
            var regedit = EnemyCatalog.Create(key);
            string title = LocalizationHelper.GetEnemyDisplayName(regedit);
            string subtitle = I18n.Format(
                "ui.encyclopedia.enemy.subtitle",
                "生命 {life} · 力量 {power} · 生存 {survivability}",
                ("life", regedit.MaxLife),
                ("power", regedit.Power),
                ("survivability", regedit.Survivability)
            );
            string detail =
                $"[b]{EscapeBbcode(title)}[/b]\n{EscapeBbcode(subtitle)}\n\n"
                + BuildPassiveDetail(regedit)
                + BuildEnemySkillDetail(regedit);
            yield return CreateEntry(title, subtitle, detail, regedit.GetType().Name,
                enemyKey: regedit.TuningKey);
        }
    }

    private static string BuildPassiveDetail(EnemyRegedit regedit)
    {
        if (
            string.IsNullOrWhiteSpace(regedit.PassiveName)
            && string.IsNullOrWhiteSpace(regedit.PassiveDescription)
        )
        {
            return string.Empty;
        }

        return I18n.Format(
            "ui.encyclopedia.enemy.passive_block",
            "[b]被动 · {name}[/b]\n{description}\n\n",
            ("name", EscapeBbcode(LocalizationHelper.GetEnemyPassiveName(regedit))),
            ("description", LocalizationHelper.GetEnemyPassiveDescription(regedit))
        );
    }

    private static string BuildEnemySkillDetail(EnemyRegedit regedit)
    {
        var ids = GetEnemySkillIds(regedit);
        if (ids.Length == 0)
            return string.Empty;

        var lines = new List<string>
        {
            BuildEnemyIntentionCycleDetail(regedit),
            I18n.Tr("ui.encyclopedia.enemy.skills_header", "[b]技能[/b]"),
        };
        var insertions = regedit.GetIntentionCycleInsertions();
        foreach (SkillID id in ids)
        {
            try {
                Skill skill = Skill.GetSkill(id);
                if (skill == null)
                    continue;

                skill.SetPreviewStats(
                    regedit.Power,
                    regedit.Survivability,
                    1,
                    isPlayer: false,
                    basePowerContribution: regedit.BasePowerContribution,
                    baseSurvivabilityContribution: regedit.BaseSurvivabilityContribution
                );
                skill.UpdateDescription();
                string type = skill.SkillType.GetDescription();
                string role = string.Empty;
                if (regedit.SkillIDs?.Contains(id) == true)
                    role += I18n.Tr("ui.encyclopedia.enemy.random_pool_tag", " · 随机池");
                if (regedit.IntentionCycle?.Any(step => step.SkillId == id) == true)
                    role += I18n.Tr("ui.encyclopedia.enemy.fixed_cycle_tag", " · 固定流程");
                if (regedit.ConditionalSkillIDs.Contains(id))
                    role += I18n.Tr("ui.encyclopedia.enemy.conditional_tag", " · 被动替换");
                if (insertions.Any(insertion => insertion.SkillId == id))
                    role += I18n.Tr("ui.encyclopedia.enemy.insertion_tag", " · 临时插入");
                lines.Add($"[b]{EscapeBbcode(skill.SkillName)}[/b] · {EscapeBbcode(type)}{role}");
                if (!string.IsNullOrWhiteSpace(skill.Description))
                    lines.Add(skill.Description);
            } catch (Exception e) {
                // A malformed skill must stay visible so its resource can be repaired.
                string error = $"{id}：{e.GetBaseException().Message}";
                lines.Add($"[color=#ff8888]{EscapeBbcode(error)}[/color]");
                GD.PushWarning($"[Encyclopedia] {error}");
            }
        }

        return string.Join("\n", lines);
    }

    private static string BuildEnemyIntentionCycleDetail(EnemyRegedit regedit)
    {
        var cycle = regedit.IntentionCycle ?? Array.Empty<EnemyIntentionStep>();
        string randomText = I18n.Tr("ui.encyclopedia.enemy.random_step", "随机");
        string sequence = cycle.Length == 0 ? randomText
            : string.Join(" → ", cycle.Select(step => step.IsRandom ? randomText
                : GetEnemyIntentionStepName(step.SkillId.Value)));
        string detail = I18n.Format("ui.encyclopedia.enemy.cycle_line",
            "[b]意图循环[/b]：{sequence} → 循环\n", ("sequence", sequence));
        var insertions = regedit.GetIntentionCycleInsertions();
        if (insertions.Length > 0)
        {
            string schedule = string.Join("；", insertions.Select(insertion =>
                I18n.Format("ui.encyclopedia.enemy.insertion_step", "第{turn}回合：{skill}",
                    ("turn", insertion.Turn), ("skill", GetEnemyIntentionStepName(insertion.SkillId)))));
            detail += I18n.Format("ui.encyclopedia.enemy.insertions_line",
                "[b]临时插入[/b]：{schedule}\n", ("schedule", schedule));
        }
        return detail;
    }

    private static string GetEnemyIntentionStepName(SkillID id)
    {
        try {
            return EscapeBbcode(SkillTuning.GetCard(id).DisplayName);
        } catch (Exception) {
            // The skill detail below reports errors; the sequence itself should remain readable.
            return EscapeBbcode(id.ToString());
        }
    }

    private void SelectModule(EncyclopediaModule module) {
        if (_isClosing)
            return;

        _skillSortOption.ClosePopup();
        _relicSourceOption?.ClosePopup();
        _relicEffectOption?.ClosePopup();
        _currentModule = module;
        _selectedEntry = null;
        _relicSource = RelicSource.All;
        _relicEffect = RelicEffect.All;
        _relicSourceOption.Select((int)_relicSource);
        _relicEffectOption.Select((int)_relicEffect);
        _searchBox.Text = string.Empty;
        RefreshCharacterFilter();
        RefreshFilterStates();
        RefreshContentMode();
        RefreshResults();
    }

    private void SelectSkillCharacter(CardGroup character)
    {
        if (_selectedSkillCharacter == character)
            return;

        _selectedSkillCharacter = character;
        RefreshCharacterFilter();
        RefreshResults();
    }

    private bool IsRefreshCurrent(int version) =>
        version == _resultRefreshVersion && !_isClosing && IsInsideTree();

    private async Task<List<EncyclopediaEntry>> GetPageEntriesAsync(int version) {
        var module = _currentModule;
        var character = _selectedSkillCharacter;
        if (module == EncyclopediaModule.Skills
            ? _skillEntries.TryGetValue(character, out var cached)
            : _entries.TryGetValue(module, out cached))
            return cached;

        _countLabel.Text = "…";
        _emptyLabel.Visible = false;
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        if (!IsRefreshCurrent(version))
            return null;

        if (module is EncyclopediaModule.Skills or EncyclopediaModule.Enemies) {
            _prepareSkills ??= SkillTuning.PrepareAsync(GetTree());
            if (module == EncyclopediaModule.Enemies)
                await (_prepareEnemies ??= TuningParameterSchema.PrepareEnemiesAsync());
            await _prepareSkills;
            if (!IsRefreshCurrent(version))
                return null;
        }

        if (module == EncyclopediaModule.Skills && _tuningCardChoice == null) {
            BuildSkillFilterButtons();
            RefreshFilterStates();
            BindTuningEditor();
        }

        IEnumerable<EncyclopediaEntry> entries = module switch {
            EncyclopediaModule.Skills => BuildSkillEntries(character),
            EncyclopediaModule.Enemies => BuildEnemyEntries(),
            EncyclopediaModule.Buffs => BuildBuffEntries(),
            EncyclopediaModule.Relics => BuildRelicEntries(),
            EncyclopediaModule.Items => BuildItemEntries(),
            _ => throw new ArgumentOutOfRangeException(nameof(module)),
        };

        // Build on the main thread; only publish a complete page from the current refresh.
        var page = new List<EncyclopediaEntry>();
        ulong deadline = Time.GetTicksUsec() + BuildBudgetUsec;
        foreach (var entry in entries) {
            page.Add(entry);
            if (Time.GetTicksUsec() < deadline)
                continue;
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            if (!IsRefreshCurrent(version))
                return null;
            deadline = Time.GetTicksUsec() + BuildBudgetUsec;
        }

        if (module == EncyclopediaModule.Skills)
            _skillEntries[character] = page;
        else {
            if (module == EncyclopediaModule.Enemies)
                page = page.OrderBy(entry => entry.Title).ToList();
            _entries[module] = page;
        }
        return page;
    }

    private async void RefreshResults()
    {
        if (_isClosing || !IsInsideTree())
            return;
        if (_currentModule == EncyclopediaModule.Relics && _relicGridReady) {
            FilterRelics();
            return;
        }
        int refreshVersion = ++_resultRefreshVersion;
        if (ShouldAnimateSkillCardSwitch())
            await ClearSkillCardResultsAnimatedAsync(refreshVersion);
        else
            ClearResultNodes();

        if (!IsRefreshCurrent(refreshVersion))
            return;

        ResetScrollFeel(_gridScroll);

        if (_currentModule == EncyclopediaModule.Home)
        {
            SelectEntry(null);
            return;
        }

        var source = await GetPageEntriesAsync(refreshVersion);
        if (source == null || !IsRefreshCurrent(refreshVersion))
            return;

        // Keep the live model viewports while filtering within the relic page.
        if (_currentModule == EncyclopediaModule.Relics) {
            await AddFlatResultsAsync(source, refreshVersion);
            if (IsRefreshCurrent(refreshVersion)) {
                _relicGridReady = true;
                FilterRelics();
            }
            return;
        }

        string query = NormalizeSearch(_searchBox.Text);
        var filtered = source
            .Where(entry => string.IsNullOrWhiteSpace(query) || entry.SearchText.Contains(query))
            .ToList();

        if (_currentModule == EncyclopediaModule.Skills)
        {
            filtered = filtered.Where(MatchesSkillFilters).ToList();
            filtered = SortSkillEntries(filtered).ToList();
        }

        _countLabel.Text = $"{filtered.Count} / {source.Count}";
        _emptyLabel.Visible = filtered.Count == 0;
        if (_currentModule == EncyclopediaModule.Buffs)
            _detailPanel.Visible = filtered.Count > 0;

        if (_currentModule == EncyclopediaModule.Skills)
            await AddSkillCardResultsAsync(filtered, refreshVersion);
        else
            await AddFlatResultsAsync(filtered, refreshVersion);
        if (!IsRefreshCurrent(refreshVersion))
            return;

        var selected = filtered.FirstOrDefault(entry => entry == _selectedEntry
            || (entry.EnemyKey != null && entry.EnemyKey == _selectedEntry?.EnemyKey)
            || (entry.SkillId.HasValue && entry.SkillId == _selectedEntry?.SkillId));
        SelectEntry(selected ?? filtered.FirstOrDefault(), syncTuning: false);
    }

    private void RefreshCharacterFilter()
    {
        bool show = _currentModule == EncyclopediaModule.Skills;
        _characterFilterRow.Visible = show;
        if (!show)
            return;

        SetControlAlpha(_characterFilterRow, 1f);
        foreach (var pair in _characterFilterButtons)
        {
            bool selected = pair.Key == _selectedSkillCharacter;
            pair.Value.Text = pair.Key.DisplayName;
            pair.Value.Disabled = selected;
            pair.Value.Modulate = Colors.White;
        }
    }

    private void RefreshContentMode() {
        bool home = _currentModule == EncyclopediaModule.Home;
        bool skills = _currentModule == EncyclopediaModule.Skills;
        _home.Visible = home;
        _body.Visible = !home;
        _rail.Visible = skills;
        _tuningPanel.Visible = skills;
        _enemyPanel.Visible = _currentModule == EncyclopediaModule.Enemies;
        _detailPanel.Visible = _currentModule is EncyclopediaModule.Buffs or EncyclopediaModule.Relics;
        SetRelicLayout(_currentModule == EncyclopediaModule.Relics);
        foreach (var (module, button) in _moduleButtons) {
            button.Visible = !home;
            button.Disabled = module == _currentModule;
        }
        if (home)
            return;

        _moduleTitle.Text = ModuleNames[_currentModule];
        Color accent = GetModuleAccent(_currentModule);
        _searchRow.GetNode<ColorRect>("Accent").Color = accent;
        _detailPanel.GetNode<ColorRect>("DetailMargin/DetailRoot/DetailHeading/Accent").Color = accent;
        bool relics = _currentModule == EncyclopediaModule.Relics;
        _skillGrid.Columns = relics ? 5 : _currentModule == EncyclopediaModule.Enemies ? 2 : 3;
        _skillGrid.AddThemeConstantOverride("h_separation", skills ? 20 : relics ? 12 : 14);
        _skillGrid.AddThemeConstantOverride("v_separation", skills ? 20 : relics ? 10 : 12);
        _searchBox.PlaceholderText = _currentModule switch {
            EncyclopediaModule.Relics => I18n.Tr("ui.encyclopedia.search.relics", "搜索名称、效果或来源"),
            EncyclopediaModule.Buffs => I18n.Tr("ui.encyclopedia.search.buffs", "搜索Buff名称或效果"),
            EncyclopediaModule.Enemies => I18n.Tr("ui.encyclopedia.search.enemies", "搜索敌人名称、被动或技能"),
            _ => I18n.Tr("ui.encyclopedia.search.skills", "搜索卡牌名称、类型或描述"),
        };
    }

    private void ResetSkillFilters() {
        _selectedSkillTypeFilter = SkillTypeFilter.All;
        _selectedSkillRarityFilter = null;
        _selectedSkillCostFilter = SkillCostFilter.All;
        _selectedSkillSortMode = SkillSortMode.Type;
        _searchBox.Text = string.Empty;
        RefreshFilterStates();
        RefreshResults();
    }

    private void RefreshFilterStates()
    {
        foreach (var pair in _skillTypeFilterButtons)
        {
            bool selected = pair.Key == _selectedSkillTypeFilter;
            pair.Value.Disabled = selected;
            pair.Value.Modulate = Colors.White;
        }

        foreach (var pair in _skillRarityFilterButtons)
        {
            bool selected =
                _selectedSkillRarityFilter.HasValue && pair.Key == _selectedSkillRarityFilter.Value;
            pair.Value.Disabled = selected;
            pair.Value.Modulate = Colors.White;
        }

        if (_allSkillRarityFilterButton != null)
        {
            bool selected = !_selectedSkillRarityFilter.HasValue;
            _allSkillRarityFilterButton.Disabled = selected;
            _allSkillRarityFilterButton.Modulate = Colors.White;
        }

        foreach (var pair in _skillCostFilterButtons)
        {
            bool selected = pair.Key == _selectedSkillCostFilter;
            pair.Value.Disabled = selected;
            pair.Value.Modulate = Colors.White;
        }

        if (_skillSortOption != null)
        {
            int index = FindSkillSortOptionIndex((int)_selectedSkillSortMode);
            if (index >= 0 && _skillSortOption.Selected != index)
                _skillSortOption.Select(index);
        }
    }

    private async void LoadCoverArt(TextureRect target, string path) {
        if (!ResourceLoader.HasCached(path) && ResourceLoader.LoadThreadedRequest(path) == Error.Ok) {
            var tree = GetTree();
            while (ResourceLoader.LoadThreadedGetStatus(path) == ResourceLoader.ThreadLoadStatus.InProgress)
                await tree.ToSignal(tree, SceneTree.SignalName.ProcessFrame);
            var texture = ResourceLoader.LoadThreadedGet(path) as Texture2D;
            if (texture == null || !IsInstanceValid(target))
                return;
            target.Texture = texture;
        }
        target.Texture = PreloadeScene.GetTexture(path);
    }

    private void AddCover(PackedScene scene, EncyclopediaModule module) {
        var button = scene.Instantiate<Button>();
        button.Name = module.ToString();
        var art = button.GetNode<Control>("Art");
        var paper = art.GetNode<TextureRect>("Paper");
        var subject = art.GetNode<TextureRect>("Subject");
        switch (module) {
            case EncyclopediaModule.Skills:
                LoadCoverArt(paper, "res://asset/CardPicture/Echo/FinalResonance.png");
                paper.OffsetLeft = -138f;
                break;
            case EncyclopediaModule.Relics:
                LoadCoverArt(paper, "res://asset/CardPicture/Status/DazeStatus.jpg");
                paper.Modulate = new Color(0.47f, 0.38f, 0.29f);
                subject.Texture = Relic.CreateIconTexture(subject, RelicID.FusionCore, 512);
                break;
            case EncyclopediaModule.Buffs:
                LoadCoverArt(paper, "res://asset/CardPicture/Mariya/HolyOfHolies.jpg");
                break;
            case EncyclopediaModule.Enemies:
                LoadCoverArt(paper, "res://asset/CardPicture/Status/WoundStatus.jpg");
                paper.Modulate = new Color(0.58f, 0.46f, 0.45f);
                LoadCoverArt(subject, "res://asset/EnemyCharater/Death.png");
                subject.OffsetLeft = -90f;
                subject.OffsetRight = 90f;
                subject.OffsetTop = 50f;
                subject.OffsetBottom = 180f;
                break;
        }

        Color accent = GetModuleAccent(module);
        button.GetNode<Label>("Folio/Number").Text = (_covers.GetChildCount() + 1).ToString("D2");
        button.GetNode<TextureRect>("Folio/Icon").Texture = GetModuleIcon(module);
        button.GetNode<Label>("Caption/Row/Title").Text = ModuleNames[module];
        var count = button.GetNode<Label>("Caption/Count");
        count.Text = I18n.Format("ui.encyclopedia.entry.count", "ARCHIVE  ·  {count} 条记录",
            ("count", GetCoverCount(module).ToString()));
        count.AddThemeColorOverride("font_color", accent);
        button.GetNode<ColorRect>("Stripe").Color = accent;
        var arrow = button.GetNode<Line2D>("Caption/Row/ArrowHost/Arrow");
        arrow.DefaultColor = accent;
        button.AccessibilityName = ModuleNames[module];
        button.Pressed += () => SelectModule(module);
        _covers.AddChild(button);

        Tween hover = null;
        void Highlight() {
            bool active = button.IsHovered() || button.HasFocus();
            hover?.Kill();
            art.PivotOffset = art.Size * 0.5f;
            hover = button.CreateTween().SetParallel().SetTrans(Tween.TransitionType.Cubic)
                .SetEase(Tween.EaseType.Out);
            hover.TweenProperty(art, "scale", Vector2.One * (active ? 1.055f : 1f), 0.32f);
            hover.TweenProperty(art, "modulate", active ? Colors.White : new Color(0.86f, 0.86f, 0.86f), 0.22f);
            hover.TweenProperty(arrow, "position:x", active ? 46f : 36f, 0.22f);
        }
        art.Modulate = new Color(0.86f, 0.86f, 0.86f);
        button.MouseEntered += Highlight;
        button.MouseExited += Highlight;
        button.FocusEntered += Highlight;
        button.FocusExited += Highlight;
    }

    private async Task AddFlatResultsAsync(IEnumerable<EncyclopediaEntry> entries, int refreshVersion) {
        ulong deadline = Time.GetTicksUsec() + BuildBudgetUsec;
        foreach (var entry in entries) {
            if (Time.GetTicksUsec() >= deadline) {
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                if (!IsRefreshCurrent(refreshVersion))
                    return;
                deadline = Time.GetTicksUsec() + BuildBudgetUsec;
            }

            bool relic = entry.RelicId.HasValue;
            Button button = CreateButton(
                relic || entry.BuffName.HasValue ? string.Empty : $"{entry.Title}\n{entry.Subtitle}",
                relic ? new Vector2(0, 92) : FlatEntryButtonSize
            );
            button.Alignment = HorizontalAlignment.Left;
            button.ToggleMode = true;
            button.AccessibilityName = entry.Title;
            var selected = CreateSelectionStyle(GetModuleAccent(_currentModule));
            button.AddThemeStyleboxOverride("pressed", selected);
            button.AddThemeStyleboxOverride("hover_pressed", selected);
            button.AddThemeFontSizeOverride("font_size", 18);
            button.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;

            if (relic) {
                ConfigureRelicTile(button, entry);
            }
            else if (entry.ItemId is ItemID item)
            {
                Texture2D texture = ItemModel.CreateTexture(button, item, 96);
                if (texture != null)
                {
                    button.Icon = texture;
                    button.ExpandIcon = true;
                    button.AddThemeConstantOverride("icon_max_width", 46);
                    button.IconAlignment = HorizontalAlignment.Left;
                }
            }
            else if (entry.BuffName.HasValue)
            {
                ConfigureBuffEntryButton(button, entry);
            }
            else if (entry.EnemyKey != null) {
                string path = EnemyCatalog.Create(entry.EnemyKey).PortaitPath;
                if (!string.IsNullOrEmpty(path) && ResourceLoader.Exists(path)) {
                    button.Icon = GD.Load<Texture2D>(path);
                    button.ExpandIcon = true;
                    button.AddThemeConstantOverride("icon_max_width", 52);
                }
            }

            button.Pressed += () => SelectEntry(entry);
            _skillGrid.AddChild(button);
            _buttonEntries[button] = entry;
        }
    }

    private static Control CreateBuffIcon(Buff.BuffName name, float size) {
        Control icon = Buff.CreateBuffTooltipIcon(name);
        if (icon == null)
            return null;

        icon.Name = "BuffIcon";
        icon.MouseFilter = MouseFilterEnum.Ignore;
        icon.Modulate = Colors.White;
        if (icon is ColorRect colorRect && HasTextureIconChild(icon))
            colorRect.Color = Colors.Transparent;
        icon.CustomMinimumSize = new Vector2(size, size);
        icon.Size = icon.CustomMinimumSize;
        icon.SetAnchorsPreset(LayoutPreset.TopLeft);
        Buff.RefreshTextureIconOverrideLayout(icon);
        return icon;
    }

    private static Color BuffAccent(Buff.BuffName name) =>
        Buff.IsDebuff(name) ? new Color("edada6") : new Color("9dd3bf");

    private static void ConfigureBuffEntryButton(Button button, EncyclopediaEntry entry)
    {
        if (button == null)
            return;

        var margin = new MarginContainer
        {
            MouseFilter = MouseFilterEnum.Ignore,
        };
        margin.SetAnchorsPreset(LayoutPreset.FullRect);
        margin.AddThemeConstantOverride("margin_left", 16);
        margin.AddThemeConstantOverride("margin_top", 8);
        margin.AddThemeConstantOverride("margin_right", 12);
        margin.AddThemeConstantOverride("margin_bottom", 8);

        var row = new HBoxContainer
        {
            MouseFilter = MouseFilterEnum.Ignore,
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill,
            Alignment = BoxContainer.AlignmentMode.Begin,
        };
        row.AddThemeConstantOverride("separation", 14);

        var iconHost = new CenterContainer
        {
            CustomMinimumSize = new Vector2(48f, 0f),
            MouseFilter = MouseFilterEnum.Ignore,
        };

        Control icon = CreateBuffIcon(entry.BuffName.Value, 42f);
        if (icon != null)
            iconHost.AddChild(icon);

        var textColumn = new VBoxContainer
        {
            MouseFilter = MouseFilterEnum.Ignore,
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ShrinkCenter,
        };
        textColumn.AddThemeConstantOverride("separation", 0);

        var title = new Label
        {
            Text = entry.Title,
            ClipText = true,
            TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis,
            MouseFilter = MouseFilterEnum.Ignore,
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
        };
        title.AddThemeFontSizeOverride("font_size", 18);
        title.AddThemeColorOverride("font_color", new Color(0.94f, 0.95f, 0.92f, 0.96f));

        var subtitle = new Label
        {
            Text = entry.Subtitle,
            ClipText = true,
            TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis,
            MouseFilter = MouseFilterEnum.Ignore,
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
        };
        subtitle.AddThemeFontSizeOverride("font_size", 17);
        subtitle.AddThemeColorOverride("font_color", BuffAccent(entry.BuffName.Value));

        textColumn.AddChild(title);
        textColumn.AddChild(subtitle);
        row.AddChild(iconHost);
        row.AddChild(textColumn);
        margin.AddChild(row);
        button.AddChild(margin);
    }

    private static bool HasTextureIconChild(Node root)
    {
        if (root == null || !GodotObject.IsInstanceValid(root))
            return false;

        foreach (Node child in root.GetChildren())
        {
            if (child is TextureRect)
                return true;

            if (HasTextureIconChild(child))
                return true;
        }

        return false;
    }

    private async Task AddSkillCardResultsAsync(
        IReadOnlyList<EncyclopediaEntry> entries,
        int refreshVersion
    )
    {
        ulong deadline = Time.GetTicksUsec() + BuildBudgetUsec;
        for (int i = 0; i < entries.Count; i++)
        {
            if (!IsRefreshCurrent(refreshVersion))
                return;

            var card = AddSkillCard(entries[i]);
            if (card != null)
            {
                if (ShouldAnimateSkillCardAtIndex(i))
                {
                    card.CallDeferred(
                        nameof(SkillCard.StartAnimation),
                        GetSkillCardEnterDelay(i, GetSkillCardAnimatedCount(entries.Count))
                    );
                }
                else
                    CallDeferred(
                        nameof(RestoreSkillCardDisplayState),
                        card.GetParent() as Control,
                        card
                    );
            }

            if (i + 1 < entries.Count && ((i + 1) % SkillCardsBuildPerFrame == 0 || Time.GetTicksUsec() >= deadline)) {
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                deadline = Time.GetTicksUsec() + BuildBudgetUsec;
            }
        }
    }

    private SkillCard AddSkillCard(EncyclopediaEntry entry)
    {
        var frame = new Control
        {
            CustomMinimumSize =
                EncyclopediaSkillCardDisplaySize + EncyclopediaSkillCardHoverPadding * 2f,
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ShrinkCenter,
            MouseFilter = MouseFilterEnum.Ignore,
        };

        Skill skill = entry.SkillId.HasValue ? GetPreviewSkill(entry.SkillId.Value) : null;
        var card = SkillCardScene.Instantiate<SkillCard>();
        card.AutoPressEffect = false;
        card.UseDefaultHoverEffect = false;
        card.Set("stretch", true);
        card.Set("stretch_shrink", 1);
        card.PreviewCharacterName = entry.Group;
        card.PreviewCharacterKey = entry.CharacterKey?.ToString();
        card.DisplayNameOverride = entry.Title;
        card.CustomMinimumSize = EncyclopediaSkillCardDisplaySize;
        card.Size = EncyclopediaSkillCardDisplaySize;
        card.SizeFlagsHorizontal = SizeFlags.ShrinkCenter;
        card.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        card.PivotOffset = Vector2.Zero;
        card.Resized += () => PositionSkillCardInFrame(frame, card);
        frame.Resized += () => PositionSkillCardInFrame(frame, card);
        card.SetSkill(skill);
        card.Button.Pressed += () => SelectEntry(entry);
        card.Button.MouseEntered += () => TweenSkillCardHover(frame, card, true);
        card.Button.MouseExited += () => TweenSkillCardHover(card, false);

        frame.AddChild(card);
        _skillGrid.AddChild(frame);
        PositionSkillCardInFrame(frame, card);
        _skillCardFrames[entry] = frame;
        return card;
    }

    private static void PositionSkillCardInFrame(Control frame, SkillCard card)
    {
        if (
            frame == null
            || card == null
            || !GodotObject.IsInstanceValid(frame)
            || !GodotObject.IsInstanceValid(card)
        )
        {
            return;
        }

        card.PivotOffset = Vector2.Zero;
        card.Position = (frame.Size - card.Size * card.Scale) * 0.5f;
    }

    private static void RestoreSkillCardDisplayState(Control frame, SkillCard card)
    {
        if (card == null || !GodotObject.IsInstanceValid(card))
            return;

        card.RestoreDisplayState();
        PositionSkillCardInFrame(frame, card);
    }

    private void TweenSkillCardHover(Control frame, SkillCard card, bool hovered)
    {
        if (
            frame == null
            || card == null
            || !GodotObject.IsInstanceValid(frame)
            || !GodotObject.IsInstanceValid(card)
        )
        {
            return;
        }

        if (
            _skillCardHoverTweens.TryGetValue(card, out Tween previousTween)
            && previousTween != null
            && GodotObject.IsInstanceValid(previousTween)
        )
        {
            previousTween.Kill();
        }

        PositionSkillCardInFrame(frame, card);
        if (hovered)
            frame.ZIndex = 2;

        float scaleFactor = hovered ? EncyclopediaSkillCardHoverScale : 1f;
        Vector2 targetScale = Vector2.One * scaleFactor;
        Tween tween = card.TweenCenteredScale(
            targetScale,
            hovered ? 0.14f : 0.11f,
            Tween.TransitionType.Cubic,
            hovered ? Tween.EaseType.Out : Tween.EaseType.InOut
        );
        if (!hovered && tween != null)
            tween.Finished += () =>
            {
                if (GodotObject.IsInstanceValid(frame))
                    frame.ZIndex = 0;
            };
        _skillCardHoverTweens[card] = tween;
    }

    private void TweenSkillCardHover(SkillCard card, bool hovered)
    {
        Control frame = card?.GetParent() as Control;
        TweenSkillCardHover(frame, card, hovered);
    }

    private void SelectEntry(EncyclopediaEntry entry, bool syncTuning = true)
    {
        bool sameRelic = entry?.RelicId != null && entry == _selectedEntry;
        _selectedEntry = entry;
        if (syncTuning && entry?.SkillId is SkillID id)
            SelectTuningCard(SkillTuning.ResolveKey(id));
        if (_currentModule == EncyclopediaModule.Enemies)
            SelectEnemyEntry(entry);
        if (!sameRelic) {
            _detailLabel.Text = entry?.Detail ?? string.Empty;
            UpdateDetailIcon(entry);
            if (entry?.RelicId != null)
                UpdateRelicDetail(entry);
            _detailLabel.ScrollToLine(0);
        }
        foreach (var (button, item) in _buttonEntries)
            button.SetPressedNoSignal(item == entry);
    }

    private void UpdateDetailIcon(EncyclopediaEntry entry)
    {
        if (_detailIconHost == null)
            return;

        foreach (Node child in _detailIconHost.GetChildren())
            child.QueueFree();

        Control iconContent = null;
        if (entry?.RelicId != null || entry?.ItemId != null)
        {
            var icon = new TextureRect
            {
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
                MouseFilter = MouseFilterEnum.Ignore,
            };
            Texture2D texture = entry.ItemId is ItemID item
                ? ItemModel.CreateTexture(icon, item, 320)
                : Relic.CreateIconTexture(icon, entry.RelicId.Value, 384);
            if (texture != null)
            {
                icon.CustomMinimumSize = Vector2.One * (entry.RelicId.HasValue ? 246 : 164);
                icon.Texture = texture;
                iconContent = icon;
            }
            else
                icon.Free();
        }
        else if (entry?.BuffName != null)
        {
            iconContent = CreateBuffIcon(entry.BuffName.Value, 112f);
        }

        _detailIconHost.Visible = iconContent != null;
        if (iconContent != null)
            _detailIconHost.AddChild(iconContent);
    }

    private void ClearResultNodes()
    {
        foreach (Tween tween in _skillCardHoverTweens.Values)
        {
            if (tween != null && GodotObject.IsInstanceValid(tween))
                tween.Kill();
        }
        _skillCardHoverTweens.Clear();

        foreach (Node child in _skillGrid.GetChildren())
            child.QueueFree();

        _buttonEntries.Clear();
        _relicGridReady = false;
        _skillCardFrames.Clear();
    }

    private bool ShouldAnimateSkillCardSwitch()
    {
        return _currentModule == EncyclopediaModule.Skills
            && _skillCardFrames.Count > 0
            && IsInsideTree();
    }

    private async Task ClearSkillCardResultsAnimatedAsync(int refreshVersion)
    {
        _buttonEntries.Clear();
        _skillCardFrames.Clear();

        var holdersToAnimate = new List<Control>();
        foreach (Node child in _skillGrid.GetChildren())
        {
            if (child is Control holder)
                holdersToAnimate.Add(holder);
        }

        if (holdersToAnimate.Count <= 0)
        {
            ClearResultNodes();
            return;
        }

        int animatedCount = GetSkillCardAnimatedCount(holdersToAnimate.Count);
        for (int i = 0; i < holdersToAnimate.Count; i++)
        {
            var holder = holdersToAnimate[i];
            bool animateCard = ShouldAnimateSkillCardAtIndex(i);
            float delay = animateCard ? GetSkillCardExitDelay(i, animatedCount) : 0f;
            var tween = holder.CreateTween();
            tween.TweenProperty(holder, "modulate:a", 0.0f, 0.10f).SetDelay(delay);

            if (animateCard && TryGetSkillCardFromHolder(holder, out var card))
            {
                var cardTween = card.CreateTween();
                cardTween.TweenCallback(Callable.From(() => card.Vanish())).SetDelay(delay);
            }
        }

        float waitTime =
            SkillCardSwitchExitDuration
            + GetSkillCardExitDelay(animatedCount - 1, animatedCount);
        await ToSignal(GetTree().CreateTimer(waitTime), SceneTreeTimer.SignalName.Timeout);

        if (!IsRefreshCurrent(refreshVersion))
            return;

        ClearResultNodes();
    }

    private void ShuffleSkillAnimationOrder<T>(IList<T> items)
    {
        for (int i = items.Count - 1; i > 0; i--)
        {
            int swapIndex = _skillAnimationRandom.Next(i + 1);
            (items[i], items[swapIndex]) = (items[swapIndex], items[i]);
        }
    }

    private static bool TryGetSkillCardFromHolder(Control holder, out SkillCard card)
    {
        card = null;
        if (holder == null)
            return false;

        foreach (Node child in holder.GetChildren())
        {
            if (child is SkillCard directCard)
            {
                card = directCard;
                return true;
            }

            if (child is Control nestedControl)
            {
                foreach (Node nestedChild in nestedControl.GetChildren())
                {
                    if (nestedChild is SkillCard nestedCard)
                    {
                        card = nestedCard;
                        return true;
                    }
                }
            }
        }

        return false;
    }

    private static float GetSkillCardEnterDelay(int index, int count)
    {
        if (index <= 0 || count <= 1)
            return 0f;

        float maxDelay = Mathf.Max(
            0f,
            SkillCardSwitchMaxTotalDuration - SkillCard.DefaultEnterAnimationDuration
        );
        float stagger = Mathf.Min(SkillCardSwitchEnterStagger, maxDelay / (count - 1));
        return stagger * index;
    }

    private static float GetSkillCardExitDelay(int index, int count)
    {
        if (index <= 0 || count <= 1)
            return 0f;

        float maxDelay = Mathf.Max(
            0f,
            SkillCardSwitchMaxExitTotalDuration - SkillCardSwitchExitDuration
        );
        float stagger = Mathf.Min(SkillCardSwitchExitStagger, maxDelay / (count - 1));
        return stagger * index;
    }

    private static bool ShouldAnimateSkillCardAtIndex(int index)
    {
        return index >= 0 && index < SkillCardsAnimatedOnSwitch;
    }

    private static int GetSkillCardAnimatedCount(int count)
    {
        return Math.Min(Math.Max(count, 0), SkillCardsAnimatedOnSwitch);
    }

    private bool MatchesSkillFilters(EncyclopediaEntry entry)
    {
        if (
            _selectedSkillTypeFilter != SkillTypeFilter.All
            && entry.SkillTypeFilter != _selectedSkillTypeFilter
        )
            return false;

        if (
            _selectedSkillRarityFilter.HasValue
            && entry.SkillRarity != _selectedSkillRarityFilter.Value
        )
            return false;

        if (
            _selectedSkillCostFilter != SkillCostFilter.All
            && entry.SkillCostFilter != _selectedSkillCostFilter
        )
            return false;

        return true;
    }

    private IEnumerable<EncyclopediaEntry> SortSkillEntries(IEnumerable<EncyclopediaEntry> entries)
    {
        return _selectedSkillSortMode switch
        {
            SkillSortMode.Name => entries
                .OrderBy(entry => entry.Title)
                .ThenBy(entry => entry.SkillCostSortValue)
                .ThenBy(entry => entry.SkillRarity),
            SkillSortMode.Cost => entries
                .OrderBy(entry => entry.SkillCostSortValue)
                .ThenBy(entry => GetSkillTypeSortOrder(entry.SkillTypeFilter))
                .ThenBy(entry => entry.Title),
            SkillSortMode.Rarity => entries
                .OrderByDescending(entry => GetSkillRaritySortOrder(entry.SkillRarity))
                .ThenBy(entry => entry.SkillCostSortValue)
                .ThenBy(entry => entry.Title),
            _ => entries
                .OrderBy(entry => GetSkillTypeSortOrder(entry.SkillTypeFilter))
                .ThenBy(entry => entry.SkillCostSortValue)
                .ThenByDescending(entry => GetSkillRaritySortOrder(entry.SkillRarity))
                .ThenBy(entry => entry.Title),
        };
    }

    private void AddSkillTypeFilterButton(
        GridContainer container,
        string text,
        SkillTypeFilter filter
    )
    {
        Button button = CreateFilterButton(text);
        button.Pressed += () =>
        {
            _selectedSkillTypeFilter = filter;
            RefreshFilterStates();
            RefreshResults();
        };
        container.AddChild(button);
        _skillTypeFilterButtons[filter] = button;
    }

    private void AddSkillRarityFilterButton(
        VBoxContainer container,
        string text,
        Skill.SkillRarity? rarity
    )
    {
        Button button = CreateFilterButton(text);
        button.Alignment = HorizontalAlignment.Left;
        button.Pressed += () =>
        {
            _selectedSkillRarityFilter = rarity;
            RefreshFilterStates();
            RefreshResults();
        };
        container.AddChild(button);
        if (rarity.HasValue)
            _skillRarityFilterButtons[rarity.Value] = button;
        else
            _allSkillRarityFilterButton = button;
    }

    private void AddSkillCostFilterButton(
        GridContainer container,
        string text,
        SkillCostFilter filter
    )
    {
        Button button = CreateFilterButton(text);
        button.Pressed += () =>
        {
            _selectedSkillCostFilter = filter;
            RefreshFilterStates();
            RefreshResults();
        };
        container.AddChild(button);
        _skillCostFilterButtons[filter] = button;
    }

    private void OnSkillSortSelected(long index)
    {
        if (_skillSortOption == null)
            return;

        int selectedIndex = (int)index;
        if (selectedIndex < 0 || selectedIndex >= _skillSortOption.ItemCount)
            return;

        _selectedSkillSortMode = (SkillSortMode)_skillSortOption.GetItemId(selectedIndex);
        RefreshResults();
    }

    private static EncyclopediaEntry CreateEntry(
        string title,
        string subtitle,
        string detail,
        string extraSearch = null,
        string group = null,
        PlayerCharacterKey? characterKey = null,
        SkillID? skillId = null,
        SkillTypeFilter skillTypeFilter = SkillTypeFilter.All,
        Skill.SkillRarity skillRarity = Skill.SkillRarity.Common,
        SkillCostFilter skillCostFilter = SkillCostFilter.All,
        int skillCostSortValue = 0,
        bool isStatusCard = false,
        RelicID? relicId = null,
        Buff.BuffName? buffName = null,
        string enemyKey = null,
        ItemID? itemId = null,
        RelicSource source = RelicSource.All,
        RelicEffect effect = RelicEffect.All
    )
    {
        string search = NormalizeSearch(
            $"{title} {subtitle} {group} {StripBbcode(detail)} {extraSearch}"
        );
        return new EncyclopediaEntry
        {
            Title = title ?? string.Empty,
            Subtitle = subtitle ?? string.Empty,
            Group = group ?? string.Empty,
            Detail = detail ?? string.Empty,
            SearchText = search,
            CharacterKey = characterKey,
            SkillId = skillId,
            RelicId = relicId,
            Source = source,
            Effect = effect,
            ItemId = itemId,
            BuffName = buffName,
            EnemyKey = enemyKey,
            SkillTypeFilter = skillTypeFilter,
            SkillRarity = skillRarity,
            SkillCostFilter = skillCostFilter,
            SkillCostSortValue = skillCostSortValue,
            IsStatusCard = isStatusCard,
        };
    }

    private Skill GetPreviewSkill(SkillID skillId)
    {
        if (_previewSkillCache.TryGetValue(skillId, out Skill cachedSkill) && cachedSkill != null)
            return cachedSkill;

        Skill skill = CreatePreviewSkill(skillId);
        if (skill != null)
            _previewSkillCache[skillId] = skill;
        return skill;
    }

    private static Skill CreatePreviewSkill(SkillID skillId)
    {
        Skill skill = Skill.GetSkill(skillId);
        skill?.SetPreviewStats(0, 0, 1);
        skill?.UpdateDescription();
        return skill;
    }

    private static string GetPlayerCharacterDisplayName(PlayerCharacterKey character)
    {
        return character switch
        {
            PlayerCharacterKey.Echo => I18n.Tr("character.echo.name", "Echo"),
            PlayerCharacterKey.Kasiya => I18n.Tr("character.kasiya.name", "Kasiya"),
            PlayerCharacterKey.Mariya => I18n.Tr("character.mariya.name", "Mariya"),
            PlayerCharacterKey.Nightingale => I18n.Tr("character.nightingale.name", "Nightingale"),
            _ => character.ToString(),
        };
    }

    private static SkillTypeFilter ToSkillTypeFilter(Skill.SkillTypes skillType, bool isStatusCard)
    {
        if (isStatusCard)
            return SkillTypeFilter.Status;

        return skillType switch
        {
            Skill.SkillTypes.Attack => SkillTypeFilter.Attack,
            Skill.SkillTypes.Permanent => SkillTypeFilter.Permanent,
            Skill.SkillTypes.Special => SkillTypeFilter.Special,
            Skill.SkillTypes.Ability => SkillTypeFilter.Ability,
            _ => SkillTypeFilter.Status,
        };
    }

    private static SkillCostFilter ToSkillCostFilter(Skill skill)
    {
        if (skill == null)
            return SkillCostFilter.All;

        if (!skill.CanBePlayed)
            return SkillCostFilter.X;

        if (skill.UsesXEnergyCost)
            return SkillCostFilter.X;

        return skill.CardEnergyCost switch
        {
            <= 0 => SkillCostFilter.Zero,
            1 => SkillCostFilter.One,
            2 => SkillCostFilter.Two,
            _ => SkillCostFilter.ThreePlus,
        };
    }

    private static int GetSkillCostSortValue(Skill skill)
    {
        if (skill == null)
            return int.MaxValue;

        if (!skill.CanBePlayed)
            return 100;

        if (skill.UsesXEnergyCost)
            return 99;

        return Math.Max(skill.CardEnergyCost, 0);
    }

    private static int GetSkillTypeSortOrder(SkillTypeFilter filter)
    {
        return filter switch
        {
            SkillTypeFilter.Attack => 0,
            SkillTypeFilter.Permanent => 1,
            SkillTypeFilter.Special => 2,
            SkillTypeFilter.Ability => 3,
            SkillTypeFilter.Status => 4,
            _ => 5,
        };
    }

    private static int GetSkillRaritySortOrder(Skill.SkillRarity rarity)
    {
        return rarity switch
        {
            Skill.SkillRarity.Rare => 3,
            Skill.SkillRarity.Uncommon => 2,
            _ => 1,
        };
    }

    private static string GetRarityLabel(Skill.SkillRarity rarity)
    {
        return rarity switch
        {
            Skill.SkillRarity.Uncommon => I18n.Tr("ui.encyclopedia.rarity.uncommon", "罕见"),
            Skill.SkillRarity.Rare => I18n.Tr("ui.encyclopedia.rarity.rare", "稀有"),
            _ => I18n.Tr("ui.encyclopedia.rarity.common", "普通"),
        };
    }

    private static string NormalizeSearch(string text)
    {
        return (text ?? string.Empty).Trim().ToLowerInvariant();
    }

    private static string StripBbcode(string text)
    {
        return Regex.Replace(text ?? string.Empty, "\\[.*?\\]", string.Empty);
    }

    private static string EscapeBbcode(string text)
    {
        return (text ?? string.Empty).Replace("[", "[lb]").Replace("]", "[rb]");
    }

    private static Button CreateFilterButton(string text) {
        var button = CreateButton(text, new Vector2(0, 39));
        button.AddThemeFontSizeOverride("font_size", 16);
        button.AddThemeStyleboxOverride("disabled", CreateSelectionStyle(GetModuleAccent(EncyclopediaModule.Skills)));
        return button;
    }

    private static Button CreateButton(string text, Vector2 minSize) {
        var button = new Button {
            Text = text,
            CustomMinimumSize = minSize,
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            ClipText = true,
            MouseDefaultCursorShape = CursorShape.PointingHand,
        };
        ApplyButtonTheme(button);
        return button;
    }

    private static StyleBoxFlat CreateSelectionStyle(Color accent) => new() {
        BgColor = accent with { A = 0.16f }, BorderColor = accent, BorderWidthLeft = 3,
        ContentMarginLeft = 12, ContentMarginRight = 12,
    };

    private static StyleBoxFlat RuleStyle(Color fill, Color rule, int thickness = 1) => new() {
        BgColor = fill, BorderColor = rule, BorderWidthBottom = thickness,
        ContentMarginLeft = 12, ContentMarginRight = 12,
    };

    private static void ApplyButtonTheme(Button button) {
        Color silver = new("b3cbd4");
        button.AddThemeFontSizeOverride("font_size", 17);
        button.AddThemeConstantOverride("h_separation", 15);
        button.AddThemeStyleboxOverride("normal", RuleStyle(new Color("10171db0"), new Color("a7bdc736")));
        button.AddThemeStyleboxOverride("hover", RuleStyle(new Color("37434be0"), silver));
        button.AddThemeStyleboxOverride("focus", RuleStyle(Colors.Transparent, silver, 2));
        button.AddThemeStyleboxOverride("pressed", CreateSelectionStyle(silver));
        button.AddThemeStyleboxOverride("disabled", CreateSelectionStyle(silver));
        button.AddThemeColorOverride("font_color", new Color("d1dce0"));
        button.AddThemeColorOverride("font_hover_color", Colors.White);
        button.AddThemeColorOverride("font_disabled_color", Colors.White);
    }

    private static void ApplyTabTheme(Button button, Color accent) {
        ApplyButtonTheme(button);
        button.MouseDefaultCursorShape = CursorShape.PointingHand;
        button.AddThemeFontSizeOverride("font_size", 19);
        button.AddThemeStyleboxOverride("normal", new StyleBoxEmpty { ContentMarginLeft = 12, ContentMarginRight = 12 });
        button.AddThemeStyleboxOverride("hover", RuleStyle(new Color(1, 1, 1, 0.05f), accent));
        var selected = RuleStyle(accent with { A = 0.10f }, accent, 2);
        button.AddThemeStyleboxOverride("pressed", selected);
        button.AddThemeStyleboxOverride("disabled", selected);
        button.AddThemeColorOverride("icon_normal_color", new Color("bfccd1"));
        button.AddThemeColorOverride("icon_disabled_color", accent);
        button.AddThemeColorOverride("font_disabled_color", accent);
    }

    private static void ApplySearchTheme(LineEdit searchBox) {
        searchBox.ClearButtonEnabled = true;
        searchBox.AddThemeFontSizeOverride("font_size", 18);
        searchBox.AddThemeColorOverride("font_placeholder_color", new Color("a5b4bb"));
        searchBox.AddThemeColorOverride("caret_color", Colors.White);
        searchBox.AddThemeStyleboxOverride("normal", RuleStyle(new Color("10161b99"), new Color("70858e")));
        searchBox.AddThemeStyleboxOverride("focus", RuleStyle(new Color("10161bc0"), new Color("ccdde2"), 2));
    }

    private int FindSkillSortOptionIndex(int itemId)
    {
        if (_skillSortOption == null)
            return -1;

        for (int i = 0; i < _skillSortOption.ItemCount; i++)
        {
            if (_skillSortOption.GetItemId(i) == itemId)
                return i;
        }

        return -1;
    }

    private static Texture2D GetModuleIcon(EncyclopediaModule module) =>
        ModuleIconPaths.TryGetValue(module, out string path) ? PreloadeScene.GetTexture(path) : null;

    private static Color GetModuleAccent(EncyclopediaModule module) => module switch {
        EncyclopediaModule.Skills => new Color("c7bfea"),
        EncyclopediaModule.Relics => new Color("e6c48e"),
        EncyclopediaModule.Buffs => new Color("95d5bf"),
        EncyclopediaModule.Enemies => new Color("e2a8a1"),
        _ => new Color("bed2db"),
    };
}
