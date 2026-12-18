using System;
using System.Collections.Generic;
using Godot;

public static class UserSettings
{
    private const string SettingsPath = "user://settings.cfg";
    private const string SectionName = "Preferences";
    private const string FormulaCardDescriptionsKey = "FormulaCardDescriptions";
    private const string HideStatXKeywordTooltipsKey = "HideStatXKeywordTooltips";
    private const string LegacyCompactBattleCardDescriptionsKey = "CompactBattleCardDescriptions";
    private const string BattleTurnOrderPreviewKey = "BattleTurnOrderPreview";
    private const string IncomingDamagePreviewKey = "IncomingDamagePreview";
    private const string ShowIntentionTargetNamesKey = "ShowIntentionTargetNames";
    private const string HideEnemySkillsKey = "HideEnemySkills";
    private const string GroupBattlePilesByCharacterKey = "GroupBattlePilesByCharacter";
    private const string GroupHandCardsByCharacterKey = "GroupHandCardsByCharacter";
    private const string ShowHandCardIndicesKey = "ShowHandCardIndices";
    private const string TextSizeLevelKey = "TextSizeLevel";
    private const string BattleShakeLevelKey = "BattleShakeLevel";
    private const string LastSelectedDifficultyKey = "LastSelectedDifficulty";
    private const string MasterVolumePercentKey = "MasterVolumePercent";
    private const string MusicVolumePercentKey = "MusicVolumePercent";
    private const string SfxVolumePercentKey = "SfxVolumePercent";
    private const string LocaleKey = "Locale";
    private const string WindowWidthKey = "WindowWidth";
    private const string WindowHeightKey = "WindowHeight";
    private static readonly Vector2I[] FullscreenResolutionOptions =
    {
        new(1280, 720),
        new(1366, 768),
        new(1600, 900),
        new(1920, 1080),
        new(2560, 1440),
    };

    public const int TextSizeLevelSmall = 0;
    public const int TextSizeLevelStandard = 1;
    public const int TextSizeLevelLarge = 2;
    public const int TextSizeLevelExtraLarge = 3;

    public const int BattleShakeLevelOff = 0;
    public const int BattleShakeLevelSmall = 1;
    public const int BattleShakeLevelStandard = 2;
    public const int BattleShakeLevelLarge = 3;

    public const double MaxReplayCommandDelay = 10.0;
    public static double ReplayFirstCommandDelay { get; private set; }
    public static bool ShowReplayOperations { get; private set; } = true;
    public static double ReplayCommandInterval { get; private set; }
    public static double ReplayPileSelectionDelay { get; private set; } = 1.0;

    private static bool _loaded;

    public static bool UseFormulaCardDescriptions { get; private set; }
    public static bool HideStatXKeywordTooltips { get; private set; } = true;
    public static bool ShowBattleTurnOrderPreview { get; private set; } = true;
    public static bool ShowIncomingDamagePreview { get; private set; } = true;
    public static bool ShowIntentionTargetNames { get; private set; }
    public static bool HideEnemySkills { get; private set; } = true;
    public static bool GroupBattlePilesByCharacter { get; private set; }
    public static bool GroupHandCardsByCharacter { get; private set; }
    public static bool ShowHandCardIndices { get; private set; } = true;
    public static int TextSizeLevel { get; private set; } = TextSizeLevelStandard;
    public static int BattleShakeLevel { get; private set; } = BattleShakeLevelStandard;
    public static int LastSelectedDifficulty { get; private set; } = 5;
    public static int MasterVolumePercent { get; private set; } = 100;
    public static int MusicVolumePercent { get; private set; } = 100;
    public static int SfxVolumePercent { get; private set; } = 100;
    public static string Locale { get; private set; } = "zh_CN";
    public static int WindowWidth { get; private set; }
    public static int WindowHeight { get; private set; }
    public static bool HasCustomWindowResolution => WindowWidth > 0 && WindowHeight > 0;

    public static void EnsureLoaded()
    {
        if (!_loaded)
            Load();
    }

    public static void Load()
    {
        var config = new ConfigFile();
        if (config.Load(SettingsPath) == Error.Ok)
        {
            ReplayFirstCommandDelay = NormalizeReplayDelay(config.GetValue(SectionName, nameof(ReplayFirstCommandDelay), 0.0).AsDouble());
            ShowReplayOperations = config.GetValue(SectionName, nameof(ShowReplayOperations), true).AsBool();
            ReplayCommandInterval = NormalizeReplayDelay(config.GetValue(SectionName, nameof(ReplayCommandInterval), 0.0).AsDouble());
            ReplayPileSelectionDelay = NormalizeReplayDelay(config.GetValue(SectionName, nameof(ReplayPileSelectionDelay), 1.0).AsDouble());
            if (config.HasSectionKey(SectionName, FormulaCardDescriptionsKey))
            {
                UseFormulaCardDescriptions = config
                    .GetValue(
                        SectionName,
                        FormulaCardDescriptionsKey,
                        UseFormulaCardDescriptions
                    )
                    .AsBool();
            }
            else if (config.HasSectionKey(SectionName, LegacyCompactBattleCardDescriptionsKey))
            {
                UseFormulaCardDescriptions = !config
                    .GetValue(SectionName, LegacyCompactBattleCardDescriptionsKey, false)
                    .AsBool();
            }
            HideStatXKeywordTooltips = config
                .GetValue(SectionName, HideStatXKeywordTooltipsKey, HideStatXKeywordTooltips)
                .AsBool();
            ShowBattleTurnOrderPreview = config
                .GetValue(SectionName, BattleTurnOrderPreviewKey, ShowBattleTurnOrderPreview)
                .AsBool();
            ShowIncomingDamagePreview = config
                .GetValue(SectionName, IncomingDamagePreviewKey, ShowIncomingDamagePreview)
                .AsBool();
            ShowIntentionTargetNames = config
                .GetValue(SectionName, ShowIntentionTargetNamesKey, ShowIntentionTargetNames)
                .AsBool();
            HideEnemySkills = config
                .GetValue(SectionName, HideEnemySkillsKey, HideEnemySkills)
                .AsBool();
            GroupBattlePilesByCharacter = config
                .GetValue(
                    SectionName,
                    GroupBattlePilesByCharacterKey,
                    GroupBattlePilesByCharacter
                )
                .AsBool();
            GroupHandCardsByCharacter = config
                .GetValue(SectionName, GroupHandCardsByCharacterKey, GroupHandCardsByCharacter)
                .AsBool();
            ShowHandCardIndices = config
                .GetValue(SectionName, ShowHandCardIndicesKey, ShowHandCardIndices)
                .AsBool();
            TextSizeLevel = NormalizeTextSizeLevel(
                config.GetValue(SectionName, TextSizeLevelKey, TextSizeLevel).AsInt32()
            );
            BattleShakeLevel = NormalizeBattleShakeLevel(
                config.GetValue(SectionName, BattleShakeLevelKey, BattleShakeLevel).AsInt32()
            );
            LastSelectedDifficulty = NormalizeDifficulty(
                config
                    .GetValue(SectionName, LastSelectedDifficultyKey, LastSelectedDifficulty)
                    .AsInt32()
            );
            MasterVolumePercent = NormalizeVolumePercent(
                config.GetValue(SectionName, MasterVolumePercentKey, MasterVolumePercent).AsInt32()
            );
            MusicVolumePercent = NormalizeVolumePercent(
                config.GetValue(SectionName, MusicVolumePercentKey, MusicVolumePercent).AsInt32()
            );
            SfxVolumePercent = NormalizeVolumePercent(
                config.GetValue(SectionName, SfxVolumePercentKey, SfxVolumePercent).AsInt32()
            );
            Locale = NormalizeLocale(
                config.GetValue(SectionName, LocaleKey, Locale).AsString()
            );
            WindowWidth = NormalizeWindowDimension(
                config.GetValue(SectionName, WindowWidthKey, WindowWidth).AsInt32()
            );
            WindowHeight = NormalizeWindowDimension(
                config.GetValue(SectionName, WindowHeightKey, WindowHeight).AsInt32()
            );
        }

        _loaded = true;
    }

    public static void SetFormulaCardDescriptions(bool value)
    {
        EnsureLoaded();
        UseFormulaCardDescriptions = value;
        Save();
    }

    public static void SetHideStatXKeywordTooltips(bool value)
    {
        EnsureLoaded();
        HideStatXKeywordTooltips = value;
        Save();
    }

    public static void SetBattleTurnOrderPreview(bool value)
    {
        EnsureLoaded();
        ShowBattleTurnOrderPreview = value;
        Save();
    }

    public static void SetIncomingDamagePreview(bool value)
    {
        EnsureLoaded();
        ShowIncomingDamagePreview = value;
        Save();
    }

    public static void SetShowIntentionTargetNames(bool value)
    {
        EnsureLoaded();
        ShowIntentionTargetNames = value;
        Save();
    }

    public static void SetHideEnemySkills(bool value)
    {
        EnsureLoaded();
        HideEnemySkills = value;
        Save();
    }

    public static void SetGroupBattlePilesByCharacter(bool value)
    {
        EnsureLoaded();
        GroupBattlePilesByCharacter = value;
        Save();
    }

    public static void SetShowHandCardIndices(bool value)
    {
        EnsureLoaded();
        ShowHandCardIndices = value;
        Save();
    }

    public static void SetGroupHandCardsByCharacter(bool value)
    {
        EnsureLoaded();
        GroupHandCardsByCharacter = value;
        Save();
    }

    public static void SetTextSizeLevel(int value)
    {
        EnsureLoaded();
        TextSizeLevel = NormalizeTextSizeLevel(value);
        Save();
    }

    private static double NormalizeReplayDelay(double value) => double.IsFinite(value)
        ? Math.Round(Math.Clamp(value, 0, MaxReplayCommandDelay), 1, MidpointRounding.AwayFromZero) : 0;

    public static void SetShowReplayOperations(bool enabled) {
        EnsureLoaded();
        if (enabled == ShowReplayOperations) return;
        ShowReplayOperations = enabled;
        Save();
    }

    public static void SetReplayTiming(double firstDelay, double interval) {
        EnsureLoaded();
        firstDelay = NormalizeReplayDelay(firstDelay);
        interval = NormalizeReplayDelay(interval);
        if (firstDelay == ReplayFirstCommandDelay && interval == ReplayCommandInterval) return;
        ReplayFirstCommandDelay = firstDelay;
        ReplayCommandInterval = interval;
        Save();
    }

    public static void SetReplayPileSelectionDelay(double value) {
        EnsureLoaded();
        value = NormalizeReplayDelay(value);
        if (value == ReplayPileSelectionDelay) return;
        ReplayPileSelectionDelay = value;
        Save();
    }

    public static void SetBattleShakeLevel(int value)
    {
        EnsureLoaded();
        BattleShakeLevel = NormalizeBattleShakeLevel(value);
        Save();
    }

    public static void SetLastSelectedDifficulty(int value)
    {
        EnsureLoaded();
        LastSelectedDifficulty = NormalizeDifficulty(value);
        Save();
    }

    public static void SetMasterVolumePercent(int value)
    {
        EnsureLoaded();
        MasterVolumePercent = NormalizeVolumePercent(value);
        Save();
        AudioManager.RefreshSettings();
    }

    public static void SetMusicVolumePercent(int value)
    {
        EnsureLoaded();
        MusicVolumePercent = NormalizeVolumePercent(value);
        Save();
        AudioManager.RefreshSettings();
    }

    public static void SetSfxVolumePercent(int value)
    {
        EnsureLoaded();
        SfxVolumePercent = NormalizeVolumePercent(value);
        Save();
        AudioManager.RefreshSettings();
    }

    public static void SetLocale(string value)
    {
        EnsureLoaded();
        Locale = NormalizeLocale(value);
        Save();
    }

    public static void SetWindowResolution(int width, int height)
    {
        EnsureLoaded();
        WindowWidth = NormalizeWindowDimension(width);
        WindowHeight = NormalizeWindowDimension(height);
        Save();
    }

    public static void ClearWindowResolution()
    {
        EnsureLoaded();
        WindowWidth = 0;
        WindowHeight = 0;
        Save();
    }

    public static IReadOnlyList<Vector2I> GetFullscreenResolutionOptions() =>
        FullscreenResolutionOptions;

    public static Vector2I GetDesktopResolution(Window window = null)
    {
        window ??= (Engine.GetMainLoop() as SceneTree)?.Root;
        int screen = window?.CurrentScreen ?? DisplayServer.GetPrimaryScreen();
        Vector2I resolution = DisplayServer.ScreenGetSize(screen);
        return resolution.X > 0 && resolution.Y > 0 ? resolution : new Vector2I(1920, 1080);
    }

    public static string GetDefaultFullscreenResolutionLabel(Window window = null)
    {
        Vector2I resolution = GetDesktopResolution(window);
        return I18n.Format(
            "ui.settings.resolution_default",
            "默认（{resolution}，全屏）",
            ("resolution", $"{resolution.X} x {resolution.Y}")
        );
    }

    public static string GetFullscreenResolutionLabel(Vector2I resolution)
    {
        return I18n.Format(
            "ui.settings.resolution_fullscreen",
            "{resolution}（全屏）",
            ("resolution", $"{resolution.X} x {resolution.Y}")
        );
    }

    public static int NormalizeTextSizeLevel(int value) =>
        Math.Clamp(value, TextSizeLevelSmall, TextSizeLevelExtraLarge);

    public static int NormalizeBattleShakeLevel(int value) =>
        Math.Clamp(value, BattleShakeLevelOff, BattleShakeLevelLarge);

    public static int NormalizeDifficulty(int value) =>
        Math.Clamp(value, GameInfo.MinDifficulty, GameInfo.MaxDifficulty);

    public static int NormalizeVolumePercent(int value) => Math.Clamp(value, 0, 100);

    public static int NormalizeWindowDimension(int value) => value > 0 ? value : 0;

    public static string NormalizeLocale(string value)
    {
        return string.Equals(value, "en", StringComparison.OrdinalIgnoreCase) ? "en" : "zh_CN";
    }

    public static string GetTextSizeLevelLabel(int value)
    {
        return NormalizeTextSizeLevel(value) switch
        {
            TextSizeLevelSmall => I18n.Tr("ui.settings.option.small", "小"),
            TextSizeLevelLarge => I18n.Tr("ui.settings.option.large", "大"),
            TextSizeLevelExtraLarge => I18n.Tr("ui.settings.option.extra_large", "特大"),
            _ => I18n.Tr("ui.settings.option.standard", "标准"),
        };
    }

    public static string GetBattleShakeLevelLabel(int value)
    {
        return NormalizeBattleShakeLevel(value) switch
        {
            BattleShakeLevelOff => I18n.Tr("ui.settings.option.off", "关闭"),
            BattleShakeLevelSmall => I18n.Tr("ui.settings.option.small", "小"),
            BattleShakeLevelLarge => I18n.Tr("ui.settings.option.large", "大"),
            _ => I18n.Tr("ui.settings.option.standard", "标准"),
        };
    }

    public static string GetVolumePercentLabel(int value)
    {
        int normalized = NormalizeVolumePercent(value);
        return normalized == 0
            ? I18n.Tr("ui.settings.option.muted", "静音")
            : $"{normalized}%";
    }

    public static float GetBattleShakeMultiplier()
    {
        EnsureLoaded();
        return BattleShakeLevel switch
        {
            BattleShakeLevelOff => 0.0f,
            BattleShakeLevelSmall => 0.6f,
            BattleShakeLevelLarge => 1.4f,
            _ => 1.0f,
        };
    }

    public static int ScaleTextFontSize(int baseFontSize)
    {
        EnsureLoaded();
        int delta = TextSizeLevel switch
        {
            TextSizeLevelSmall => -2,
            TextSizeLevelLarge => 3,
            TextSizeLevelExtraLarge => 6,
            _ => 0,
        };
        return Math.Max(8, baseFontSize + delta);
    }

    public static void ApplyWindowSettings(Window window = null)
    {
        EnsureLoaded();
        window ??= (Engine.GetMainLoop() as SceneTree)?.Root;
        if (window == null)
            return;

        if (MobilePlatform.IsMobile)
        {
            window.Mode = Window.ModeEnum.Fullscreen;
            return;
        }

        // Resolution presets affect the saved display preference only. Godot's fullscreen
        // modes always use the monitor's active video mode, so never downgrade to a window.
        window.Mode = Window.ModeEnum.Fullscreen;
    }

    public static void Save()
    {
        var config = new ConfigFile();
        config.SetValue(
            SectionName,
            FormulaCardDescriptionsKey,
            UseFormulaCardDescriptions
        );
        config.SetValue(SectionName, HideStatXKeywordTooltipsKey, HideStatXKeywordTooltips);
        config.SetValue(SectionName, BattleTurnOrderPreviewKey, ShowBattleTurnOrderPreview);
        config.SetValue(SectionName, IncomingDamagePreviewKey, ShowIncomingDamagePreview);
        config.SetValue(SectionName, ShowIntentionTargetNamesKey, ShowIntentionTargetNames);
        config.SetValue(SectionName, HideEnemySkillsKey, HideEnemySkills);
        config.SetValue(
            SectionName,
            GroupBattlePilesByCharacterKey,
            GroupBattlePilesByCharacter
        );
        config.SetValue(SectionName, GroupHandCardsByCharacterKey, GroupHandCardsByCharacter);
        config.SetValue(SectionName, ShowHandCardIndicesKey, ShowHandCardIndices);
        config.SetValue(SectionName, TextSizeLevelKey, TextSizeLevel);
        config.SetValue(SectionName, BattleShakeLevelKey, BattleShakeLevel);
        config.SetValue(SectionName, nameof(ReplayFirstCommandDelay), ReplayFirstCommandDelay);
        config.SetValue(SectionName, nameof(ShowReplayOperations), ShowReplayOperations);
        config.SetValue(SectionName, nameof(ReplayCommandInterval), ReplayCommandInterval);
        config.SetValue(SectionName, nameof(ReplayPileSelectionDelay), ReplayPileSelectionDelay);
        config.SetValue(SectionName, LastSelectedDifficultyKey, LastSelectedDifficulty);
        config.SetValue(SectionName, MasterVolumePercentKey, MasterVolumePercent);
        config.SetValue(SectionName, MusicVolumePercentKey, MusicVolumePercent);
        config.SetValue(SectionName, SfxVolumePercentKey, SfxVolumePercent);
        config.SetValue(SectionName, LocaleKey, Locale);
        config.SetValue(SectionName, WindowWidthKey, WindowWidth);
        config.SetValue(SectionName, WindowHeightKey, WindowHeight);
        config.Save(SettingsPath);
    }
}
