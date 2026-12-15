using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Godot;

public partial class CharacterSelectionOverlay : Control
{
    private const int DefaultRequiredSelectionCount = GameInfo.DefaultPlayerPartySize;
    private const int MinDifficulty = GameInfo.MinDifficulty;
    private const int MaxDifficulty = GameInfo.MaxDifficulty;
    private const int MaxSeedDigits = 9;
    private const int MaxSeedValue = 999_999_999;
    private const float EnterAnimationDuration = 0.58f;
    private const float ExitAnimationDuration = 0.42f;
    private const string CharacterCardScenePath = "res://BeginGame/CharacterSelectButton.tscn";
    private const int SpaceSm = 6;
    private const int SpaceMd = 12;
    private sealed class CharacterOption
    {
        public PlayerInfoStructure Info;
        public Texture2D Portrait;
        public Texture2D Hero;
        public Texture2D Icon;
        public CharacterSelectButton CardButton;
        public bool Hovered;
    }

    private readonly List<CharacterOption> _displayedFormation = new();
    private readonly List<CharacterOption> _options = new();
    private readonly List<CharacterOption> _selectedOptions = new();
    private CharacterOption _focusedOption;
    private CharacterOption _previewOption;
    private CharacterOption _hoverOption;
    private float _previewDelay;
    private static readonly Dictionary<string, string> CharacterHeroPaths = new()
    {
        ["Echo"] = "res://asset/UI/CharacterSelect/EchoSelect.png",
        ["Kasiya"] = "res://asset/UI/CharacterSelect/KasiyaSelect.png",
        ["Mariya"] = "res://asset/UI/CharacterSelect/MariyaSelect.png",
        ["Nightingale"] = "res://asset/UI/CharacterSelect/NightingaleSelect.png",
    };
    private static readonly Dictionary<string, string> CharacterIconPaths = new()
    {
        ["Echo"] = "res://asset/svg/CharacterIcon/Echo.svg",
        ["Kasiya"] = "res://asset/svg/CharacterIcon/Kasiya.svg",
        ["Mariya"] = "res://asset/svg/CharacterIcon/Mariya.svg",
        ["Nightingale"] = "res://asset/svg/CharacterIcon/Nightingale.svg",
    };

    private Action<PlayerInfoStructure[], int, int> _confirmAction;
    private int _requiredSelectionCount = DefaultRequiredSelectionCount;
    private int _selectedDifficulty = MinDifficulty;
    private bool _openRequested;
    private bool _isAnimating;
    private bool _isClosing;
    private bool _normalizingSeedInput;
    private bool _difficultyTooltipVisible;
    private Tween _overlayTween;
    private float _travel;
    private Control SafeArea => field ??= GetNode<Control>("SafeArea");
    private ColorRect Space => field ??= GetNode<ColorRect>("Space");
    private Tween _previewTween;
    private Tip _difficultyTooltip;
    private PackedScene _characterCardScene;
    private const string FormationPath = "SafeArea/Center/Panel/Margin/VBox/TeamBar";
    private ColorRect Shade => field ??= GetNodeOrNull<ColorRect>("Shade");
    private Control Stage => field ??= GetNode<Control>("Stage");
    private TextureRect HeroImage => field ??= GetNode<TextureRect>("Stage/HeroImage");
    private ShaderMaterial Backlight => field ??= (ShaderMaterial)GetNode<ColorRect>("Stage/Backlight").Material;
    private Control DossierText => field ??= GetNode<Control>(DossierStackPath);
    private Label Callsign => field ??= GetNode<Label>(DossierStackPath + "/Identity/Callsign");
    private Label Guide => field ??= GetNode<Label>("SafeArea/Center/Panel/Margin/VBox/Header/TitleRow/Guide");
    private Label PassiveTitle => field ??= GetNode<Label>(DossierStackPath + "/DossierScroll/DossierContent/PassiveTitle");
    private Label TeamCount => field ??= GetNode<Label>(FormationPath + "/TeamCount");
    private const string DossierPath = "SafeArea/Center/Panel/Margin/VBox/Body/DossierColumn";
    private const string DossierStackPath = DossierPath + "/CaptionArea/Stack";

    private Label TitleLabel => field ??= GetNodeOrNull<Label>(DossierStackPath + "/Title");
    private Label ScreenTitleLabel =>
        field ??= GetNodeOrNull<Label>("SafeArea/Center/Panel/Margin/VBox/Header/TitleRow/ScreenTitle");
    private Control DossierColumn => field ??= GetNodeOrNull<Control>(DossierPath);
    private Label HintLabel =>
        field ??= GetNodeOrNull<Label>(DossierStackPath + "/DossierScroll/DossierContent/HintLabel")
            ?? GetNodeOrNull<Label>(DossierStackPath + "/HintLabel");
    private Label TeamLabel =>
        field ??= GetNodeOrNull<Label>(FormationPath + "/TeamLabel");
    private HBoxContainer TeamSlotsContainer =>
        field ??= GetNodeOrNull<HBoxContainer>(FormationPath + "/TeamSlots");
    private VBoxContainer CardGrid =>
        field ??= GetNodeOrNull<VBoxContainer>(
            "SafeArea/Center/Panel/Margin/VBox/Body/RosterColumn/CardGrid"
        );
    private Button ConfirmButton =>
        field ??= GetNodeOrNull<Button>("SafeArea/Center/Panel/Margin/VBox/Footer/ConfirmButton");
    private Button RandomStartButton =>
        field ??= GetNodeOrNull<Button>(
            "SafeArea/Center/Panel/Margin/VBox/Footer/RandomStartButton"
        );
    private Button CancelButton =>
        field ??= GetNodeOrNull<Button>("SafeArea/Center/Panel/Margin/VBox/Footer/CancelButton");
    private Control DifficultyBox =>
        field ??= GetNodeOrNull<Control>("SafeArea/Center/Panel/Margin/VBox/Footer/DifficultyBox");
    private Button DifficultyMinusButton =>
        field ??= GetNodeOrNull<Button>(
            "SafeArea/Center/Panel/Margin/VBox/Footer/DifficultyBox/DifficultyMinusButton"
        );
    private Button DifficultyPlusButton =>
        field ??= GetNodeOrNull<Button>(
            "SafeArea/Center/Panel/Margin/VBox/Footer/DifficultyBox/DifficultyPlusButton"
        );
    private Label DifficultyValueLabel =>
        field ??= GetNodeOrNull<Label>(
            "SafeArea/Center/Panel/Margin/VBox/Footer/DifficultyBox/DifficultyValueLabel"
        );
    private Label DifficultyLabel =>
        field ??= GetNodeOrNull<Label>(
            "SafeArea/Center/Panel/Margin/VBox/Footer/DifficultyBox/DifficultyLabel"
        );
    private Label SeedLabel =>
        field ??= GetNodeOrNull<Label>("SafeArea/Center/Panel/Margin/VBox/Footer/SeedBox/SeedLabel");
    private Tip DifficultyTooltip => _difficultyTooltip ??= EnsureDifficultyTooltip();
    private LineEdit SeedInput =>
        field ??= GetNodeOrNull<LineEdit>("SafeArea/Center/Panel/Margin/VBox/Footer/SeedBox/SeedInput");
    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Stop;
        FocusMode = FocusModeEnum.All;
        ProcessMode = ProcessModeEnum.Always;
        LocalizeStaticTexts();
        ApplyMobileTouchLayout();

        if (CancelButton != null)
        {
            CancelButton.ActionMode = BaseButton.ActionModeEnum.Press;
            CancelButton.Pressed += Close;
        }
        if (ConfirmButton != null)
        {
            ConfirmButton.ActionMode = BaseButton.ActionModeEnum.Press;
            ConfirmButton.Pressed += ConfirmSelection;
        }
        if (RandomStartButton != null)
        {
            RandomStartButton.ActionMode = BaseButton.ActionModeEnum.Press;
            RandomStartButton.Pressed += RandomizeSelectionAndStart;
        }
        SetupDifficultyButton(DifficultyMinusButton, -1);
        SetupDifficultyButton(DifficultyPlusButton, 1);
        WireDifficultyTooltipTarget(DifficultyBox);
        WireDifficultyTooltipTarget(DifficultyLabel);
        WireDifficultyTooltipTarget(DifficultyValueLabel);
        WireDifficultyTooltipTarget(DifficultyMinusButton);
        WireDifficultyTooltipTarget(DifficultyPlusButton);
        if (SeedInput != null)
        {
            SeedInput.ProcessMode = ProcessModeEnum.Always;
            SeedInput.MaxLength = MaxSeedDigits;
            SeedInput.TextChanged += NormalizeSeedInput;
            SeedInput.TextSubmitted += _ => ConfirmSelection();
        }

        if (!_openRequested)
        {
            Visible = false;
            Modulate = Colors.White;
        }
    }

    public override void _ExitTree()
    {
        _overlayTween?.Kill();
        _previewTween?.Kill();
        if (GetParent() is StartInterface home && !home.IsQueuedForDeletion())
            home.SetRosterTravel(0f);
        HideDifficultyTooltip();
    }

    private void ApplyMobileTouchLayout()
    {
        if (!MobilePlatform.IsMobile)
            return;

        MobilePlatform.EnsureContainerTouchTarget(DifficultyMinusButton, 72f, 60f);
        MobilePlatform.EnsureContainerTouchTarget(DifficultyPlusButton, 72f, 60f);
        MobilePlatform.EnsureContainerTouchTarget(CancelButton, minimumHeight: 72f);
        MobilePlatform.EnsureContainerTouchTarget(RandomStartButton, minimumHeight: 72f);
        MobilePlatform.EnsureContainerTouchTarget(ConfirmButton, minimumHeight: 72f);
        if (SeedInput != null)
            SeedInput.VirtualKeyboardType = LineEdit.VirtualKeyboardTypeEnum.Number;
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (!Visible || _isClosing)
            return;

        if (
            @event is InputEventKey keyEvent
            && keyEvent.Pressed
            && !keyEvent.Echo
            && keyEvent.Keycode == Key.Escape
        )
        {
            GetViewport().SetInputAsHandled();
            Close();
        }
    }

    public override void _GuiInput(InputEvent @event)
    {
        if (
            !Visible
            || _isAnimating
            || _isClosing
            || @event is not InputEventMouseButton mouseEvent
            || !mouseEvent.Pressed
            || mouseEvent.ButtonIndex != MouseButton.Left
        )
        {
            return;
        }

        var option = FindOptionAtGlobalPosition(mouseEvent.GlobalPosition);
        if (option != null)
        {
            GetViewport().SetInputAsHandled();
            ToggleSelection(option);
            return;
        }

        if (IsButtonAtGlobalPosition(CancelButton, mouseEvent.GlobalPosition))
        {
            GetViewport().SetInputAsHandled();
            Close();
            return;
        }

        if (
            IsButtonAtGlobalPosition(RandomStartButton, mouseEvent.GlobalPosition)
            && RandomStartButton != null
            && !RandomStartButton.Disabled
        )
        {
            GetViewport().SetInputAsHandled();
            RandomizeSelectionAndStart();
            return;
        }

        if (IsButtonAtGlobalPosition(DifficultyMinusButton, mouseEvent.GlobalPosition))
        {
            GetViewport().SetInputAsHandled();
            AdjustDifficulty(-1);
            return;
        }

        if (IsButtonAtGlobalPosition(DifficultyPlusButton, mouseEvent.GlobalPosition))
        {
            GetViewport().SetInputAsHandled();
            AdjustDifficulty(1);
            return;
        }

        if (
            IsButtonAtGlobalPosition(ConfirmButton, mouseEvent.GlobalPosition)
            && ConfirmButton != null
            && !ConfirmButton.Disabled
        )
        {
            GetViewport().SetInputAsHandled();
            ConfirmSelection();
            return;
        }
    }

    public void Open(
        IReadOnlyList<PlayerInfoStructure> availableCharacters,
        int requiredSelectionCount,
        Action<PlayerInfoStructure[], int, int> confirmAction,
        bool playEnterAnimation = true
    )
    {
        _openRequested = true;
        _confirmAction = confirmAction;
        UserSettings.EnsureLoaded();
        _selectedDifficulty = Math.Clamp(
            UserSettings.LastSelectedDifficulty,
            MinDifficulty,
            MaxDifficulty
        );
        _requiredSelectionCount = Math.Max(
            1,
            Math.Min(requiredSelectionCount, availableCharacters?.Count ?? DefaultRequiredSelectionCount)
        );

        PopulateCharacters(availableCharacters ?? Array.Empty<PlayerInfoStructure>());
        RefreshDifficultyState();
        _isClosing = false;
        Visible = true;
        RefreshFocusedCharacterPreview(wipePortrait: false);
        RevealRoster();
        Modulate = Colors.White;
        _overlayTween?.Kill();
        SetTravel(playEnterAnimation ? 0f : 1f);
        if (playEnterAnimation)
            AnimateTravel(true);
    }

    private void PopulateCharacters(IReadOnlyList<PlayerInfoStructure> availableCharacters)
    {
        ClearChildren(CardGrid);
        _options.Clear();
        _displayedFormation.Clear();
        _selectedOptions.Clear();
        _hoverOption = _previewOption = null;
        _previewDelay = 0;

        for (int i = 0; i < availableCharacters.Count; i++)
        {
            var info = availableCharacters[i];
            var option = new CharacterOption
            {
                Info = info,
                Hero = LoadHeroTexture(info),
                Icon = LoadCharacterIcon(info),
            };
            if ((option.Hero == null || option.Icon == null) && !string.IsNullOrWhiteSpace(info.PortaitPath)
                && ResourceLoader.Exists(info.PortaitPath))
                option.Portrait = GD.Load<Texture2D>(info.PortaitPath);

            option.CardButton = CreateCharacterCard(option);
            if (option.CardButton == null)
                continue;

            _options.Add(option);
            CardGrid?.AddChild(option.CardButton);
        }

        for (int i = 0; i < Math.Min(_requiredSelectionCount, _options.Count); i++)
            _selectedOptions.Add(_options[i]);

        _focusedOption = _options.FirstOrDefault();
        RefreshSelectionState();
    }

    private CharacterSelectButton CreateCharacterCard(CharacterOption option)
    {
        if (option == null)
            return null;

        _characterCardScene ??= GD.Load<PackedScene>(CharacterCardScenePath);
        var card = _characterCardScene?.Instantiate<CharacterSelectButton>();
        if (card == null)
            return null;

        card.Name = $"{option.Info.CharacterName}Card";
        card.Visible = true;
        card.Disabled = false;
        card.ToggleMode = false;
        card.ButtonPressed = false;
        card.ActionMode = BaseButton.ActionModeEnum.Press;
        card.MouseFilter = MouseFilterEnum.Stop;
        card.FocusMode = FocusModeEnum.None;
        card.SetCharacter(option.Hero, option.Icon ?? option.Portrait, option.Info,
            ResolveCharacterAssetKey(option.Info), AccentFor(option));

        ApplyCardVisualState(option);
        card.MouseEntered += () =>
        {
            card.SetHoverMotion(true);
            option.Hovered = true;
            _hoverOption = option;
            _previewDelay = .085f;
            ApplyCardVisualState(option);
        };
        card.MouseExited += () =>
        {
            card.SetHoverMotion(false);
            option.Hovered = false;
            if (_hoverOption == option)
            {
                _hoverOption = null;
                _previewDelay = .12f;
            }
            ApplyCardVisualState(option);
        };
        card.Pressed += () => ToggleSelection(option);
        return card;
    }

    private void ToggleSelection(CharacterOption option)
    {
        if (_isClosing || option == null)
            return;

        _previewDelay = 0;
        bool wasSelected = _selectedOptions.Contains(option);
        if (wasSelected)
        {
            _focusedOption = option;
        }
        else if (_selectedOptions.Count < _requiredSelectionCount)
        {
            _selectedOptions.Add(option);
            _focusedOption = option;
        }
        else if (_selectedOptions.Count > 0)
        {
            int replaceIndex = _focusedOption != null
                ? _selectedOptions.IndexOf(_focusedOption)
                : -1;
            if (replaceIndex < 0)
                replaceIndex = _selectedOptions.Count - 1;

            _selectedOptions[replaceIndex] = option;
            _focusedOption = option;
        }
        else
        {
            _selectedOptions.Add(option);
            _focusedOption = option;
        }

        RefreshSelectionState();
        if (_focusedOption != _previewOption)
            RefreshFocusedCharacterPreview();
    }

    private CharacterOption FindOptionAtGlobalPosition(Vector2 globalPosition)
    {
        for (int i = _options.Count - 1; i >= 0; i--)
        {
            var option = _options[i];
            var card = option.CardButton;
            if (
                card == null
                || !GodotObject.IsInstanceValid(card)
                || !card.Visible
                || !card.GetGlobalRect().HasPoint(globalPosition)
            )
            {
                continue;
            }

            return option;
        }

        return null;
    }

    private static bool IsButtonAtGlobalPosition(Button button, Vector2 globalPosition)
    {
        return button != null
            && GodotObject.IsInstanceValid(button)
            && button.Visible
            && button.GetGlobalRect().HasPoint(globalPosition);
    }

    private void RefreshSelectionState()
    {
        for (int i = 0; i < _options.Count; i++)
        {
            var option = _options[i];
            ApplyCardVisualState(option);
        }

        bool exactSelection = _selectedOptions.Count == _requiredSelectionCount;
        if (RandomStartButton != null)
            RandomStartButton.Disabled = _options.Count < _requiredSelectionCount;

        if (ConfirmButton != null)
        {
            ConfirmButton.Disabled = !exactSelection;
            ConfirmButton.Text = exactSelection
                ? I18n.Tr("ui.character_select.confirm", "确认并开始")
                : I18n.Format(
                    "ui.character_select.confirm_progress",
                    "确认并开始 {selected}/{required}",
                    ("selected", _selectedOptions.Count),
                    ("required", _requiredSelectionCount)
                );
        }

        TeamCount.Text = $"{_selectedOptions.Count:00} / {_requiredSelectionCount:00}";
        RefreshTeamSlots();
        RefreshGuide(_focusedOption);
    }

    private void RefreshTeamSlots()
    {
        var container = TeamSlotsContainer;
        if (container == null)
            return;

        var prior = _displayedFormation.ToArray();
        _displayedFormation.Clear();
        ClearChildren(container);

        for (int i = 0; i < _requiredSelectionCount; i++)
        {
            CharacterOption option = i < _selectedOptions.Count ? _selectedOptions[i] : null;
            var slot = CreateTeamSlot(option, i);
            container.AddChild(slot);
            _displayedFormation.Add(option);
            if (i < prior.Length && prior[i] != option && IsVisibleInTree())
                RevealItem(slot, 0);
        }
    }

    private Button CreateTeamSlot(CharacterOption option, int index)
    {
        bool filled = option != null;
        bool focused = filled && option == _focusedOption;
        var slot = new Button
        {
            Name = $"TeamSlot{index + 1}",
            CustomMinimumSize = new Vector2(148, 60),
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            MouseDefaultCursorShape = filled ? CursorShape.PointingHand : CursorShape.Arrow,
            TooltipText = filled ? I18n.Tr("ui.character_select.remove_hint", "点击移出小队") : string.Empty,
            FocusMode = FocusModeEnum.None,
            MouseFilter = MouseFilterEnum.Stop,
            Disabled = !filled,
        };
        Color accent = filled ? AccentFor(option) : Colors.White;
        slot.AddThemeStyleboxOverride("normal", SlotStyle(accent, focused ? .95f : .25f));
        slot.AddThemeStyleboxOverride("hover", SlotStyle(accent, 1f));
        slot.AddThemeStyleboxOverride("pressed", SlotStyle(accent, .8f));
        slot.AddThemeStyleboxOverride("disabled", SlotStyle(accent, .12f));

        var margin = new MarginContainer
        {
            MouseFilter = MouseFilterEnum.Ignore,
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill,
        };
        margin.AddThemeConstantOverride("margin_left", SpaceMd);
        margin.AddThemeConstantOverride("margin_top", SpaceSm);
        margin.AddThemeConstantOverride("margin_right", SpaceMd);
        margin.AddThemeConstantOverride("margin_bottom", SpaceSm);
        slot.AddChild(margin);
        margin.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);

        var row = new HBoxContainer
        {
            MouseFilter = MouseFilterEnum.Ignore,
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill,
        };
        row.AddThemeConstantOverride("separation", SpaceMd);
        margin.AddChild(row);

        var order = new Label {
            Text = (index + 1).ToString("00"), MouseFilter = MouseFilterEnum.Ignore,
            CustomMinimumSize = new Vector2(52, 0),
        };
        order.AddThemeFontSizeOverride("font_size", 20);
        order.AddThemeColorOverride("font_color", filled ? accent : new Color("98a7b1"));
        row.AddChild(order);
        if (filled)
            row.AddChild(new TextureRect {
                CustomMinimumSize = new Vector2(38, 38),
                Texture = option.Icon ?? option.Portrait,
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
                MouseFilter = MouseFilterEnum.Ignore,
            });
        var nameLabel = new Label {
            Text = filled ? option.Info.CharacterName : I18n.Tr("ui.character_select.slot.click_to_join", "点击角色加入"),
            MouseFilter = MouseFilterEnum.Ignore, ClipText = true, SizeFlagsHorizontal = SizeFlags.ExpandFill,
        };
        nameLabel.AddThemeFontSizeOverride("font_size", 21);
        nameLabel.AddThemeColorOverride("font_color", filled ? new Color("e7edf2") : new Color("abb7c3"));
        row.AddChild(nameLabel);

        if (filled)
        {
            var remove = new Label { Text = "×", MouseFilter = MouseFilterEnum.Ignore };
            remove.AddThemeFontSizeOverride("font_size", 24);
            remove.Modulate = Colors.White with { A = .42f };
            row.AddChild(remove);
            slot.MouseEntered += () => remove.Modulate = Colors.White;
            slot.MouseExited += () => remove.Modulate = Colors.White with { A = .42f };
            slot.Pressed += () =>
            {
                if (_isClosing)
                    return;
                RemoveFromTeam(option);
                RefreshSelectionState();
            };
        }

        return slot;
    }

    private void RemoveFromTeam(CharacterOption option)
    {
        if (option == null)
            return;

        int removedIndex = _selectedOptions.IndexOf(option);
        if (removedIndex < 0)
            return;

        _selectedOptions.RemoveAt(removedIndex);
    }

    private static StyleBoxFlat SlotStyle(Color accent, float emphasis) => new() {
        BgColor = accent with { A = .065f * emphasis },
        BorderColor = accent with { A = emphasis },
        BorderWidthBottom = emphasis > .5f ? 2 : 1,
    };

    private void RefreshGuide(CharacterOption option)
    {
        if (option != null && !_selectedOptions.Contains(option) && _selectedOptions.Count == _requiredSelectionCount)
        {
            var target = _selectedOptions.Contains(_focusedOption) ? _focusedOption : _selectedOptions[^1];
            Guide.Text = I18n.Format("ui.character_select.swap", "{candidate}  替换  {member}",
                ("candidate", option.Info.CharacterName), ("member", target.Info.CharacterName));
            Guide.AddThemeColorOverride("font_color", AccentFor(option));
        }
        else
        {
            Guide.Text = string.Empty;
        }
    }

    private void RefreshFocusedCharacterPreview(bool animate = true, bool wipePortrait = true)
    {
        ShowPreview(_focusedOption, animate, wipePortrait);
    }

    private void ShowPreview(CharacterOption option, bool animate = true, bool wipePortrait = true)
    {
        _previewTween?.Kill();
        _previewOption = option;
        DossierColumn.Visible = Stage.Visible = option != null;
        if (option == null)
            return;

        RefreshGuide(option);
        var material = (ShaderMaterial)HeroImage.Material;
        var outgoing = HeroImage.Texture;
        if (material.GetShaderParameter("reveal").AsSingle() < 0.5f)
            outgoing = material.GetShaderParameter("previous_plate").AsGodotObject() as Texture2D ?? outgoing;
        ApplyFocusedCharacterPreview(option);
        material.SetShaderParameter("previous_plate", outgoing ?? HeroImage.Texture);
        AnimateDossier(animate && IsVisibleInTree(), wipePortrait);
    }


    private void ApplyFocusedCharacterPreview(CharacterOption option)
    {
        if (option == null)
            return;

        GetNode<Label>(DossierStackPath + "/Vitals/Life/Value").Text = option.Info.LifeMax.ToString();
        GetNode<Label>(DossierStackPath + "/Vitals/Power/Value").Text = option.Info.Power.ToString();
        GetNode<Label>(DossierStackPath + "/Vitals/Survival/Value").Text = option.Info.Survivability.ToString();
        HeroImage.Texture = option.Hero ?? option.Portrait;
        var key = ResolveCharacterAssetKey(option.Info);
        Callsign.Text = string.Equals(key, option.Info.CharacterName, StringComparison.OrdinalIgnoreCase)
            ? I18n.Tr("ui.character_select.profile", "角色档案") : key?.ToUpperInvariant();
        DossierText.GetNode<TextureRect>("Identity/Emblem").Texture = option.Icon;
        GetNode<ScrollContainer>(DossierStackPath + "/DossierScroll").ScrollVertical = 0;

        if (TitleLabel != null)
            TitleLabel.Text = option.Info.CharacterName ?? I18n.Tr("ui.common.character", "Character");

        if (HintLabel != null)
        {
            string passiveTag = I18n.Tr("ui.common.passive_tag", "被动");
            string passiveName = string.IsNullOrWhiteSpace(option.Info.PassiveName)
                ? passiveTag
                : option.Info.PassiveName;
            string passiveDesc = string.IsNullOrWhiteSpace(option.Info.PassiveDescription)
                ? "-"
                : option.Info.PassiveDescription;
            PassiveTitle.Text = $"{passiveName}  /  {passiveTag}";
            HintLabel.Text = StripBbcode(passiveDesc);
        }
    }

    private static Texture2D LoadHeroTexture(PlayerInfoStructure info)
    {
        string characterKey = ResolveCharacterAssetKey(info);
        if (!string.IsNullOrWhiteSpace(characterKey)
            && CharacterHeroPaths.TryGetValue(characterKey, out string heroPath)
            && ResourceLoader.Exists(heroPath))
        {
            return PreloadeScene.GetTexture(heroPath) ?? GD.Load<Texture2D>(heroPath);
        }

        return null;
    }

    private static Texture2D LoadCharacterIcon(PlayerInfoStructure info)
    {
        string characterKey = ResolveCharacterAssetKey(info);
        if (!string.IsNullOrWhiteSpace(characterKey)
            && CharacterIconPaths.TryGetValue(characterKey, out string iconPath))
        {
            return PreloadeScene.GetTexture(iconPath) ?? GD.Load<Texture2D>(iconPath);
        }

        return null;
    }

    private static string ResolveCharacterAssetKey(PlayerInfoStructure info)
    {
        string scenePath = info.CharacterScenePath ?? string.Empty;
        foreach (string key in CharacterHeroPaths.Keys)
        {
            if (scenePath.Contains($"/{key}/", StringComparison.OrdinalIgnoreCase))
                return key;
        }

        string name = info.CharacterName ?? string.Empty;
        foreach (string key in CharacterHeroPaths.Keys)
        {
            if (string.Equals(name, key, StringComparison.OrdinalIgnoreCase))
                return key;
        }

        return null;
    }

    private static string StripBbcode(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return string.Empty;

        return Regex.Replace(text, "\\[[^\\]]+\\]", string.Empty);
    }

    private void ConfirmSelection()
    {
        if (_isClosing || _selectedOptions.Count != _requiredSelectionCount)
            return;

        var selectedCharacters = new List<PlayerInfoStructure>(_requiredSelectionCount);
        for (int i = 0; i < _selectedOptions.Count; i++)
        {
            var option = _selectedOptions[i];
            if (option == null)
                continue;

            selectedCharacters.Add(
                ClonePlayerInfo(option.Info, GameInfo.GetDefaultPlayerFormationPosition(i))
            );
        }

        _ = ConfirmSelectionAsync(selectedCharacters.ToArray(), ResolveSeed(), _selectedDifficulty);
    }

    private void RandomizeSelectionAndStart()
    {
        if (_isClosing || _options.Count < _requiredSelectionCount)
            return;

        var shuffledOptions = new List<CharacterOption>(_options);
        for (int i = shuffledOptions.Count - 1; i > 0; i--)
        {
            int swapIndex = Random.Shared.Next(i + 1);
            (shuffledOptions[i], shuffledOptions[swapIndex]) =
                (shuffledOptions[swapIndex], shuffledOptions[i]);
        }

        _selectedOptions.Clear();
        _selectedOptions.AddRange(shuffledOptions.Take(_requiredSelectionCount));
        _focusedOption = _selectedOptions.FirstOrDefault();
        RefreshSelectionState();
        RefreshFocusedCharacterPreview(animate: false);
        ConfirmSelection();
    }

    private void Close()
    {
        if (_isClosing)
            return;

        if (!IsInsideTree())
        {
            QueueFree();
            return;
        }

        _isClosing = true;
        _previewTween?.Kill();
        SetSelectionControlsEnabled(false);
        HideDifficultyTooltip();
        AnimateTravel(false);
    }

    private async Task ConfirmSelectionAsync(
        PlayerInfoStructure[] selectedCharacters,
        int seed,
        int difficulty
    )
    {
        if (_isClosing)
            return;

        _isClosing = true;
        _isAnimating = true;
        _overlayTween?.Kill();
        SetSelectionControlsEnabled(false);

        if (ConfirmButton != null)
            ConfirmButton.Text = I18n.Tr("ui.character_select.starting", "启动中...");

        if (GetTree() != null)
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);

        UserSettings.SetLastSelectedDifficulty(difficulty);
        _confirmAction?.Invoke(selectedCharacters, seed, difficulty);
    }

    private void AnimateTravel(bool opening) {
        _overlayTween?.Kill();
        _isAnimating = true;
        float target = opening ? 1f : 0f;
        float duration = Mathf.Abs(target - _travel) * (opening ? EnterAnimationDuration : ExitAnimationDuration);
        _overlayTween = CreateTween();
        _overlayTween.TweenMethod(Callable.From<float>(SetTravel), _travel, target, duration);
        _overlayTween.TweenCallback(Callable.From(() => {
            _isAnimating = false;
            if (!opening)
                QueueFree();
        }));
    }

    private void SetTravel(float progress) {
        _travel = progress;
        float movement = Mathf.SmoothStep(0f, 1f, progress);
        if (GetParent() is StartInterface home)
            home.SetRosterTravel(movement);

        float background = Mathf.SmoothStep(0.12f, 0.94f, progress);
        SetCanvasItemAlpha(Space, background);
        SetCanvasItemAlpha(Shade, background);
        SetCanvasItemAlpha(Stage, Mathf.SmoothStep(.14f, .85f, progress));
        Stage.PivotOffset = Stage.Size * new Vector2(.5f, .35f);
        Stage.Scale = Vector2.One * Mathf.Lerp(1.065f, 1f, movement);
        SetCanvasItemAlpha(SafeArea, Mathf.SmoothStep(0.18f, 0.91f, progress));
        SafeArea.PivotOffset = SafeArea.Size * new Vector2(0.70f, 0.40f);
        SafeArea.Scale = Vector2.One * Mathf.Lerp(0.94f, 1f, movement);
        SafeArea.Position = new Vector2(-36f * (1f - movement), 0f);
    }

    private static void SetCanvasItemAlpha(CanvasItem item, float alpha)
    {
        if (item == null)
            return;

        Color color = item.Modulate;
        color.A = alpha;
        item.Modulate = color;
    }

    private void SetSelectionControlsEnabled(bool enabled)
    {
        if (CancelButton != null)
            CancelButton.Disabled = !enabled;
        if (ConfirmButton != null)
            ConfirmButton.Disabled = !enabled;
        if (RandomStartButton != null)
            RandomStartButton.Disabled = !enabled || _options.Count < _requiredSelectionCount;
        if (DifficultyMinusButton != null)
            DifficultyMinusButton.Disabled = !enabled || _selectedDifficulty <= MinDifficulty;
        if (DifficultyPlusButton != null)
            DifficultyPlusButton.Disabled = !enabled || _selectedDifficulty >= MaxDifficulty;
        if (SeedInput != null)
            SeedInput.Editable = enabled;

        foreach (var option in _options)
        {
            if (option?.CardButton != null)
                option.CardButton.Disabled = !enabled;
        }
    }

    private void SetupDifficultyButton(Button button, int delta)
    {
        if (button == null)
            return;

        button.ActionMode = BaseButton.ActionModeEnum.Press;
        button.Pressed += () => AdjustDifficulty(delta);
    }

    private void AdjustDifficulty(int delta)
    {
        int nextDifficulty = Math.Clamp(
            _selectedDifficulty + delta,
            MinDifficulty,
            MaxDifficulty
        );
        if (nextDifficulty == _selectedDifficulty)
            return;

        _selectedDifficulty = nextDifficulty;
        RefreshDifficultyState();
        if (_difficultyTooltipVisible)
            ShowDifficultyTooltip();
    }

    private void RefreshDifficultyState()
    {
        if (DifficultyValueLabel != null)
            DifficultyValueLabel.Text = _selectedDifficulty.ToString();

        if (DifficultyMinusButton != null)
            DifficultyMinusButton.Disabled = _selectedDifficulty <= MinDifficulty;

        if (DifficultyPlusButton != null)
            DifficultyPlusButton.Disabled = _selectedDifficulty >= MaxDifficulty;
    }

    private void LocalizeStaticTexts()
    {
        GetNode<Label>(DossierStackPath + "/Vitals/Life/Caption").Text = I18n.Tr("ui.common.life", "生命");
        GetNode<Label>(DossierStackPath + "/Vitals/Power/Caption").Text = I18n.Tr("property.power", "力量");
        GetNode<Label>(DossierStackPath + "/Vitals/Survival/Caption").Text = I18n.Tr("property.survivability", "生存");
        if (TeamLabel != null)
            TeamLabel.Text = I18n.Tr("ui.character_select.team", "出战顺序");
        if (ScreenTitleLabel != null)
            ScreenTitleLabel.Text = I18n.Tr("ui.character_select.screen_title", "选择出击小队");
        if (SeedLabel != null)
            SeedLabel.Text = I18n.Tr("ui.character_select.seed", "SEED");
        if (SeedInput != null)
        {
            SeedInput.PlaceholderText = I18n.Tr(
                "ui.character_select.seed_placeholder",
                "empty = random, 0-999999999"
            );
        }
        if (DifficultyLabel != null)
            DifficultyLabel.Text = I18n.Tr("ui.character_select.difficulty", "DIFFICULTY");
        if (CancelButton != null)
            CancelButton.Text = I18n.Tr("ui.common.cancel", "返回");
        if (RandomStartButton != null)
            RandomStartButton.Text = I18n.Tr("ui.character_select.random_start", "随机并开始");
        if (HintLabel != null)
            HintLabel.Text = I18n.Tr("ui.common.passive", "被动");
    }

    private void ShowDifficultyTooltip()
    {
        var tip = DifficultyTooltip;
        if (tip == null)
            return;

        _difficultyTooltipVisible = true;
        tip.FollowMouse = true;
        tip.AnchorOffset = new Vector2(20f, 20f);
        tip.MinContentWidth = 360f;
        tip.SetText(GameInfo.BuildDifficultyTooltipText(_selectedDifficulty));
    }

    private void HideDifficultyTooltip()
    {
        _difficultyTooltipVisible = false;
        _difficultyTooltip?.HideTooltip();
    }

    private void WireDifficultyTooltipTarget(Control control)
    {
        if (control == null)
            return;

        control.MouseEntered += ShowDifficultyTooltip;
        control.MouseExited += QueueHideDifficultyTooltipIfNeeded;
        control.FocusEntered += ShowDifficultyTooltip;
        control.FocusExited += QueueHideDifficultyTooltipIfNeeded;
        control.TreeExiting += HideDifficultyTooltip;
    }

    private void QueueHideDifficultyTooltipIfNeeded()
    {
        CallDeferred(nameof(HideDifficultyTooltipIfCursorLeft));
    }

    private void HideDifficultyTooltipIfCursorLeft()
    {
        if (!_difficultyTooltipVisible)
            return;

        if (
            DifficultyBox != null
            && GodotObject.IsInstanceValid(DifficultyBox)
            && DifficultyBox.GetGlobalRect().HasPoint(GetViewport().GetMousePosition())
        )
        {
            return;
        }

        HideDifficultyTooltip();
    }

    private Tip EnsureDifficultyTooltip()
    {
        var tree = GetTree();
        var root = tree?.Root;
        if (root == null)
            return null;

        var layer = root.GetNodeOrNull<CanvasLayer>("TipLayer");
        if (layer == null)
        {
            layer = new CanvasLayer { Layer = 6, Name = "TipLayer" };
            root.AddChild(layer);
        }

        var tip = layer.GetNodeOrNull<Tip>("Tip");
        if (tip != null)
            return tip;

        var tipScene = GD.Load<PackedScene>("res://battle/UIScene/Tip.tscn");
        tip = tipScene?.Instantiate<Tip>();
        if (tip == null)
            return null;

        tip.Name = "Tip";
        tip.FollowMouse = true;
        layer.AddChild(tip);
        return tip;
    }

    private int ResolveSeed()
    {
        string text = SanitizeSeedText(SeedInput?.Text);
        if (string.IsNullOrWhiteSpace(text))
            return GenerateRandomSeed();

        return int.TryParse(text, out int numericSeed) ? numericSeed : MaxSeedValue;
    }

    private static int GenerateRandomSeed()
    {
        int seed = Random.Shared.Next(0, MaxSeedValue + 1);
        return seed == 0 ? 1 : seed;
    }

    private void NormalizeSeedInput(string text)
    {
        if (_normalizingSeedInput || SeedInput == null)
            return;

        string sanitized = SanitizeSeedText(text);
        if (string.Equals(text, sanitized, StringComparison.Ordinal))
            return;

        _normalizingSeedInput = true;
        SeedInput.Text = sanitized;
        SeedInput.CaretColumn = sanitized.Length;
        _normalizingSeedInput = false;
    }

    private static string SanitizeSeedText(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return string.Empty;

        var digits = new char[Math.Min(text.Length, MaxSeedDigits)];
        int count = 0;
        for (int i = 0; i < text.Length && count < MaxSeedDigits; i++)
        {
            if (char.IsDigit(text[i]))
                digits[count++] = text[i];
        }

        if (count == 0)
            return string.Empty;

        string seedText = new(digits, 0, count);
        return long.TryParse(seedText, out long value) && value > MaxSeedValue
            ? MaxSeedValue.ToString()
            : seedText;
    }

    private static PlayerInfoStructure ClonePlayerInfo(PlayerInfoStructure source, int positionIndex)
    {
        return new PlayerInfoStructure
        {
            CharacterScenePath = source.CharacterScenePath,
            Life = source.LifeInitialized ? source.Life : source.LifeMax,
            LifeMax = source.LifeMax,
            LifeInitialized = true,
            Power = source.Power,
            Survivability = source.Survivability,
            TalentPoints = source.TalentPoints,
            UnlockedTalents = source.UnlockedTalents != null
                ? new List<string>(source.UnlockedTalents)
                : new List<string>(),
            AppliedTalentMaxLifeBonus = source.AppliedTalentMaxLifeBonus,
            GainedSkills = source.GainedSkills != null
                ? new List<SkillID>(source.GainedSkills)
                : new List<SkillID>(),
            TakenSkills = source.TakenSkills?.ToArray() ?? new SkillID[3],
            AllSkills = source.AllSkills?.ToArray(),
            PositionIndex = positionIndex,
            PortaitPath = source.PortaitPath,
            CharacterName = source.CharacterName,
            PassiveName = source.PassiveName,
            PassiveDescription = source.PassiveDescription,
        };
    }

    private static string FormatPassiveDescription(string description)
    {
        string text = string.IsNullOrWhiteSpace(description) ? "-" : description;
        text = GlobalFunction.ColorizeNumbers(text);
        text = GlobalFunction.ColorizeKeywords(text);
        return text;
    }

    private static void ClearChildren(Node parent)
    {
        if (parent == null)
            return;

        foreach (Node child in parent.GetChildren())
        {
            parent.RemoveChild(child);
            child.QueueFree();
        }
    }


    private void ApplyCardVisualState(CharacterOption option)
    {
        int index = _selectedOptions.IndexOf(option);
        option.CardButton?.SetState(index, option == _focusedOption, option.Hovered);
    }
}
