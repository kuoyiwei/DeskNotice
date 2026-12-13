using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DeskNotice.Models;
using DeskNotice.Services;

namespace DeskNotice.ViewModels;

public sealed record FontOption(string Source, string DisplayName)
{
    public override string ToString() => DisplayName;
}

public sealed record FontWeightOption(string Name, string DisplayName);

public sealed record ThemeModeOption(string Key, string DisplayName);

public sealed record LanguageOption(string Key, string DisplayName);

public sealed record UpdateSourceOption(string Key, string DisplayName);

public sealed record PresetColorOption(string Hex, string Name)
{
    public SolidColorBrush Brush
    {
        get
        {
            var color = (Color)ColorConverter.ConvertFromString(Hex);
            var brush = new SolidColorBrush(color);
            brush.Freeze();
            return brush;
        }
    }
}

public partial class HistoryItemViewModel : ObservableObject
{
    public NoticeConfig Config { get; }

    public string PreviewText
    {
        get
        {
            if (!string.IsNullOrWhiteSpace(Config.Text))
            {
                return Config.Text.Replace("\r\n", " / ").Replace("\n", " / ");
            }
            if (!string.IsNullOrWhiteSpace(Config.SubtitleText))
            {
                return Config.SubtitleText.Replace("\r\n", " / ").Replace("\n", " / ");
            }
            return LocalizationManager.Instance.GetString("BlankPreview");
        }
    }

    public string SubtitlePreviewText => string.IsNullOrWhiteSpace(Config.SubtitleText)
        ? string.Empty
        : Config.SubtitleText.Replace("\r\n", " / ").Replace("\n", " / ");

    public bool HasSubtitle => !string.IsNullOrWhiteSpace(Config.Text) && !string.IsNullOrWhiteSpace(Config.SubtitleText);

    public string MetaText { get; }

    public string TimeText => Config.UpdatedAt.ToString("MM-dd HH:mm");

    public SolidColorBrush ColorBrush => Config.GetForegroundBrush();

    public HistoryItemViewModel(NoticeConfig config, string fontDisplayName)
    {
        Config = config;
        MetaText = $"{Config.FontSize:0}pt · {fontDisplayName}";
    }
}

public partial class MainViewModel : ObservableObject
{
    private const int MaxListCount = 50;

    private readonly AppSettings _settings;
    private readonly Action<NoticeConfig> _onLiveConfigChanged;
    private readonly Action _onCloseRequested;
    private readonly Action _onSaveSettingsOnly;
    private readonly Action<bool> _onOverlayVisibilityChanged;
    private readonly Action<bool> _onTopmostChanged;
    private readonly Action<bool> _onClickThroughChanged;
    private readonly Action<string> _onPositionPresetChanged;
    private readonly Action<string> _onTargetScreenChanged;
    private readonly Action<string> _onThemeModeChanged;
    private readonly Action<string> _onLanguageChanged;
    private readonly Action _onExitForUpdateRequested;
    private readonly UpdateService _updateService = new();
    private Dictionary<string, string> _fontDisplayLookup;
    private readonly DispatcherTimer _saveDebounceTimer;
    private UpdateCheckResult? _latestUpdateResult;

    private bool _isFillingEditor;
    private bool _isSyncingSelection;
    private bool _isSyncingOverlayVisibility;
    private bool _isSyncingTopmost;
    private bool _isSyncingClickThrough;
    private bool _isSyncingTargetScreen;
    private bool _isSyncingThemeMode;
    private bool _isSyncingLanguage;
    private bool _isSyncingUpdateSettings;
    private bool _hasPendingListCommit;

    public ObservableCollection<HistoryItemViewModel> HistoryItems { get; } = new();

    public ObservableCollection<ScreenOption> AvailableScreens { get; } = new();

    public ObservableCollection<FontOption> AvailableFonts { get; } = new();

    public ObservableCollection<FontWeightOption> FontWeightOptions { get; } = new();

    public ObservableCollection<ThemeModeOption> ThemeModeOptions { get; } = new();

    public ObservableCollection<LanguageOption> LanguageOptions { get; } = new();

    public ObservableCollection<UpdateSourceOption> UpdateSourceOptions { get; } = new();

    public IReadOnlyList<PresetColorOption> PresetColors { get; } = new[]
    {
        new PresetColorOption("#E81123", "Alert Red"),
        new PresetColorOption("#FF6B00", "Vibrant Orange"),
        new PresetColorOption("#FFB900", "Bright Yellow"),
        new PresetColorOption("#107C10", "Emerald Green"),
        new PresetColorOption("#0078D4", "Tech Blue"),
        new PresetColorOption("#744DA9", "Deep Purple"),
        new PresetColorOption("#FFFFFF", "Pure White"),
        new PresetColorOption("#1F1F1F", "Charcoal Black")
    };

    public IReadOnlyList<double> QuickFontSizes { get; } = new double[] { 32, 48, 64, 80, 96, 120, 150, 200 };

    public IReadOnlyList<double> SubtitleQuickFontSizes { get; } = new double[] { 20, 24, 32, 40, 48, 64, 80, 96 };

    // --- Main title properties ---
    [ObservableProperty]
    private string _noticeText = string.Empty;

    [ObservableProperty]
    private string _selectedFontFamily = "Microsoft YaHei";

    [ObservableProperty]
    private double _fontSize = 64;

    [ObservableProperty]
    private string _foregroundHex = "#E81123";

    [ObservableProperty]
    private SolidColorBrush _previewBrush = Brushes.Red;

    [ObservableProperty]
    private FontWeightOption _selectedFontWeight;

    [ObservableProperty]
    private double _opacityPercent = 100;

    // --- Subtitle properties ---
    [ObservableProperty]
    private string _subtitleText = string.Empty;

    [ObservableProperty]
    private string _subtitleFontFamily = "SimHei";

    [ObservableProperty]
    private double _subtitleFontSize = 40;

    [ObservableProperty]
    private string _subtitleForegroundHex = "#E81123";

    [ObservableProperty]
    private SolidColorBrush _subtitlePreviewBrush = Brushes.Red;

    [ObservableProperty]
    private FontWeightOption _selectedSubtitleFontWeight;

    [ObservableProperty]
    private double _subtitleOpacityPercent = 100;

    [ObservableProperty]
    private string _subtitleAlignment = "Right";

    public bool IsSubtitleAlignLeft
    {
        get => string.Equals(SubtitleAlignment, "Left", StringComparison.OrdinalIgnoreCase);
        set
        {
            if (value) SubtitleAlignment = "Left";
        }
    }

    public bool IsSubtitleAlignCenter
    {
        get => string.Equals(SubtitleAlignment, "Center", StringComparison.OrdinalIgnoreCase);
        set
        {
            if (value) SubtitleAlignment = "Center";
        }
    }

    public bool IsSubtitleAlignRight
    {
        get => !IsSubtitleAlignLeft && !IsSubtitleAlignCenter;
        set
        {
            if (value) SubtitleAlignment = "Right";
        }
    }

    // --- Behavior, position & appearance ---
    [ObservableProperty]
    private bool _isClickThrough = true;

    [ObservableProperty]
    private bool _isTopmost = true;

    [ObservableProperty]
    private bool _isOverlayVisible = true;

    [ObservableProperty]
    private ThemeModeOption _selectedThemeMode = null!;

    [ObservableProperty]
    private LanguageOption _selectedLanguage = null!;

    [ObservableProperty]
    private string _selectedScreenDeviceName = string.Empty;

    [ObservableProperty]
    private string _positionPreset = "TopRight";

    [ObservableProperty]
    private bool _useCustomPosition;

    [ObservableProperty]
    private double _customLeft;

    [ObservableProperty]
    private double _customTop;

    [ObservableProperty]
    private HistoryItemViewModel? _selectedHistoryItem;

    public bool IsTopLeft => !UseCustomPosition && string.Equals(PositionPreset, "TopLeft", StringComparison.OrdinalIgnoreCase);
    public bool IsTopCenter => !UseCustomPosition && string.Equals(PositionPreset, "TopCenter", StringComparison.OrdinalIgnoreCase);
    public bool IsTopRight => !UseCustomPosition && string.Equals(PositionPreset, "TopRight", StringComparison.OrdinalIgnoreCase);
    public bool IsMiddleLeft => !UseCustomPosition && string.Equals(PositionPreset, "MiddleLeft", StringComparison.OrdinalIgnoreCase);
    public bool IsCenter => !UseCustomPosition && string.Equals(PositionPreset, "Center", StringComparison.OrdinalIgnoreCase);
    public bool IsMiddleRight => !UseCustomPosition && string.Equals(PositionPreset, "MiddleRight", StringComparison.OrdinalIgnoreCase);
    public bool IsBottomLeft => !UseCustomPosition && string.Equals(PositionPreset, "BottomLeft", StringComparison.OrdinalIgnoreCase);
    public bool IsBottomCenter => !UseCustomPosition && string.Equals(PositionPreset, "BottomCenter", StringComparison.OrdinalIgnoreCase);
    public bool IsBottomRight => !UseCustomPosition && string.Equals(PositionPreset, "BottomRight", StringComparison.OrdinalIgnoreCase);

    public string PositionStatusText
    {
        get
        {
            var loc = LocalizationManager.Instance;
            var screenName = ScreenHelper.GetFriendlyScreenName(SelectedScreenDeviceName);
            if (UseCustomPosition)
            {
                return loc.Format("PositionStatusCustomFormat", screenName, CustomLeft, CustomTop);
            }

            var posKey = PositionPreset switch
            {
                "TopLeft" => "PosNameTopLeft",
                "TopCenter" => "PosNameTopCenter",
                "MiddleLeft" => "PosNameMiddleLeft",
                "Center" => "PosNameCenter",
                "MiddleRight" => "PosNameMiddleRight",
                "BottomLeft" => "PosNameBottomLeft",
                "BottomCenter" => "PosNameBottomCenter",
                "BottomRight" => "PosNameBottomRight",
                _ => "PosNameTopRight"
            };

            return loc.Format("PositionStatusPresetFormat", screenName, loc.GetString(posKey));
        }
    }

    public bool HasHistory => HistoryItems.Count > 0;

    // --- Navigation state ---
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsNoticePageSelected))]
    [NotifyPropertyChangedFor(nameof(IsSettingsPageSelected))]
    private int _selectedNavIndex;

    public bool IsNoticePageSelected => SelectedNavIndex == 0;
    public bool IsSettingsPageSelected => SelectedNavIndex == 1;

    public string ConfigDirectoryPath { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "DeskNotice");

    public string ConfigFilePath => Path.Combine(ConfigDirectoryPath, "config.json");

    // --- Software update properties ---
    public string CurrentVersionText => LocalizationManager.Instance.Format(
        "CurrentVersionFormat",
        UpdateService.GetCurrentVersionString(),
        LocalizationManager.Instance.GetString(
            UpdateService.IsCurrentBuildSelfContained() ? "PkgStandalone" : "PkgLite"));

    [ObservableProperty]
    private string _updateStatusText = LocalizationManager.Instance.GetString("UpdateStatusIdle");

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsUpdateBusy))]
    [NotifyPropertyChangedFor(nameof(CanCheckUpdate))]
    [NotifyPropertyChangedFor(nameof(CanInstallUpdate))]
    private bool _isCheckingUpdate;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsUpdateBusy))]
    [NotifyPropertyChangedFor(nameof(CanCheckUpdate))]
    [NotifyPropertyChangedFor(nameof(CanInstallUpdate))]
    private bool _isDownloadingUpdate;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanInstallUpdate))]
    private bool _hasAvailableUpdate;

    [ObservableProperty]
    private double _downloadProgress;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsPocketBaseConfigVisible))]
    private UpdateSourceOption _selectedUpdateSourceMode;

    [ObservableProperty]
    private string _pocketBaseUrl = AppSettings.DefaultPocketBaseUrl;

    [ObservableProperty]
    private string _pocketBaseCollection = AppSettings.DefaultPocketBaseCollection;

    public bool IsPocketBaseConfigVisible =>
        SelectedUpdateSourceMode is not null &&
        !string.Equals(SelectedUpdateSourceMode.Key, "GitHubOnly", StringComparison.OrdinalIgnoreCase);

    public bool IsUpdateBusy => IsCheckingUpdate || IsDownloadingUpdate;
    public bool CanCheckUpdate => !IsUpdateBusy;
    public bool CanInstallUpdate => HasAvailableUpdate && !IsUpdateBusy;

    public MainViewModel(
        AppSettings settings,
        Action<NoticeConfig> onLiveConfigChanged,
        Action onCloseRequested,
        Action onSaveSettingsOnly,
        Action<bool> onOverlayVisibilityChanged,
        Action<bool> onTopmostChanged,
        Action<bool> onClickThroughChanged,
        Action<string> onPositionPresetChanged,
        Action<string> onTargetScreenChanged,
        Action<string> onThemeModeChanged,
        Action<string> onLanguageChanged,
        Action onExitForUpdateRequested)
    {
        _settings = settings;
        _onLiveConfigChanged = onLiveConfigChanged;
        _onCloseRequested = onCloseRequested;
        _onSaveSettingsOnly = onSaveSettingsOnly;
        _onOverlayVisibilityChanged = onOverlayVisibilityChanged;
        _onTopmostChanged = onTopmostChanged;
        _onClickThroughChanged = onClickThroughChanged;
        _onPositionPresetChanged = onPositionPresetChanged;
        _onTargetScreenChanged = onTargetScreenChanged;
        _onThemeModeChanged = onThemeModeChanged;
        _onLanguageChanged = onLanguageChanged;
        _onExitForUpdateRequested = onExitForUpdateRequested;

        _saveDebounceTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(300)
        };
        _saveDebounceTimer.Tick += (_, _) =>
        {
            _saveDebounceTimer.Stop();
            _onSaveSettingsOnly();
        };

        _fontDisplayLookup = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        RefreshFontList();
        RebuildLocalizedOptions();

        _selectedFontWeight = FontWeightOptions[3];          // Bold
        _selectedSubtitleFontWeight = FontWeightOptions[0];  // Normal
        _selectedThemeMode = ThemeModeOptions[0];            // Light
        _selectedLanguage = LanguageOptions[0];              // zh-CN
        _selectedUpdateSourceMode = UpdateSourceOptions[0];  // GitHubThenPocketBase

        LocalizationManager.Instance.LanguageChanged += OnLanguageChanged;

        LoadFromSettings();
    }

    private static IReadOnlyList<FontOption> BuildFontList()
    {
        bool isChinese = LocalizationManager.Instance.IsChinese;
        var zhCn = XmlLanguage.GetLanguage("zh-cn");
        var zhHans = XmlLanguage.GetLanguage("zh-hans");

        var preferredFonts = new (string[] MatchKeys, string ZhName, string EnName)[]
        {
            (new[] { "Microsoft YaHei", "微软雅黑" }, "微软雅黑", "Microsoft YaHei"),
            (new[] { "Microsoft YaHei UI", "微软雅黑 UI" }, "微软雅黑 UI", "Microsoft YaHei UI"),
            (new[] { "Source Han Sans CN", "Source Han Sans SC", "Source Han Sans", "思源黑体" }, "思源黑体", "Source Han Sans"),
            (new[] { "SimHei", "黑体" }, "黑体", "SimHei"),
            (new[] { "SimSun", "宋体" }, "宋体", "SimSun"),
            (new[] { "KaiTi", "楷体" }, "楷体", "KaiTi"),
            (new[] { "FangSong", "仿宋" }, "仿宋", "FangSong"),
            (new[] { "DengXian", "等线" }, "等线", "DengXian"),
            (new[] { "NSimSun", "新宋体" }, "新宋体", "NSimSun"),
            (new[] { "YouYuan", "幼圆" }, "幼圆", "YouYuan"),
            (new[] { "LiSu", "隶书" }, "隶书", "LiSu"),
            (new[] { "STXihei", "华文细黑" }, "华文细黑", "STXihei"),
            (new[] { "STKaiti", "华文楷体" }, "华文楷体", "STKaiti"),
            (new[] { "STSong", "华文宋体" }, "华文宋体", "STSong"),
            (new[] { "STZhongsong", "华文中宋" }, "华文中宋", "STZhongsong"),
            (new[] { "STFangsong", "华文仿宋" }, "华文仿宋", "STFangsong"),
            (new[] { "FZShuTi", "方正舒体" }, "方正舒体", "FZShuTi"),
            (new[] { "FZYaoti", "方正姚体" }, "方正姚体", "FZYaoti"),
            (new[] { "Segoe UI" }, "Segoe UI", "Segoe UI"),
            (new[] { "Consolas" }, "Consolas", "Consolas")
        };

        var allFonts = new List<FontOption>();
        var seenSources = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var family in Fonts.SystemFontFamilies)
        {
            var source = family.Source;
            if (!seenSources.Add(source))
            {
                continue;
            }

            string displayName = source;
            if (isChinese)
            {
                if (family.FamilyNames.TryGetValue(zhCn, out var cnName) && !string.IsNullOrWhiteSpace(cnName))
                {
                    displayName = cnName;
                }
                else if (family.FamilyNames.TryGetValue(zhHans, out var hansName) && !string.IsNullOrWhiteSpace(hansName))
                {
                    displayName = hansName;
                }
            }

            allFonts.Add(new FontOption(source, displayName));
        }

        var ordered = new List<FontOption>();
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var (keys, zhName, enName) in preferredFonts)
        {
            var match = allFonts.FirstOrDefault(f =>
                !used.Contains(f.Source) &&
                keys.Any(k =>
                    string.Equals(f.Source, k, StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(f.DisplayName, k, StringComparison.OrdinalIgnoreCase)));

            if (match != null)
            {
                used.Add(match.Source);
                ordered.Add(new FontOption(match.Source, isChinese ? zhName : enName));
            }
        }

        var remaining = allFonts
            .Where(f => !used.Contains(f.Source))
            .OrderBy(f => f.DisplayName, StringComparer.CurrentCultureIgnoreCase);

        ordered.AddRange(remaining);
        return ordered;
    }

    private void RefreshFontList()
    {
        var built = BuildFontList();
        AvailableFonts.Clear();
        foreach (var f in built)
        {
            AvailableFonts.Add(f);
        }

        _fontDisplayLookup = built
            .GroupBy(f => f.Source, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First().DisplayName, StringComparer.OrdinalIgnoreCase);
    }

    private void RebuildLocalizedOptions()
    {
        var loc = LocalizationManager.Instance;

        var selectedMainWeight = SelectedFontWeight?.Name ?? _settings.Current.FontWeightName;
        var selectedSubWeight = SelectedSubtitleFontWeight?.Name ?? _settings.Current.SubtitleFontWeightName;
        var selectedTheme = SelectedThemeMode?.Key ?? _settings.ThemeMode;
        var selectedLang = SelectedLanguage?.Key ?? _settings.Language;
        var selectedUpdateMode = SelectedUpdateSourceMode?.Key ?? _settings.UpdateSourceMode;

        bool wasFilling = _isFillingEditor;
        bool wasSyncingTheme = _isSyncingThemeMode;
        bool wasSyncingLang = _isSyncingLanguage;
        bool wasSyncingUpdate = _isSyncingUpdateSettings;

        _isFillingEditor = true;
        _isSyncingThemeMode = true;
        _isSyncingLanguage = true;
        _isSyncingUpdateSettings = true;

        try
        {
            FontWeightOptions.Clear();
            FontWeightOptions.Add(new FontWeightOption("Normal", loc.GetString("WeightNormal")));
            FontWeightOptions.Add(new FontWeightOption("Medium", loc.GetString("WeightMedium")));
            FontWeightOptions.Add(new FontWeightOption("SemiBold", loc.GetString("WeightSemiBold")));
            FontWeightOptions.Add(new FontWeightOption("Bold", loc.GetString("WeightBold")));
            FontWeightOptions.Add(new FontWeightOption("ExtraBold", loc.GetString("WeightExtraBold")));

            ThemeModeOptions.Clear();
            ThemeModeOptions.Add(new ThemeModeOption("Light", loc.GetString("ThemeLight")));
            ThemeModeOptions.Add(new ThemeModeOption("Dark", loc.GetString("ThemeDark")));
            ThemeModeOptions.Add(new ThemeModeOption("System", loc.GetString("ThemeSystem")));

            LanguageOptions.Clear();
            LanguageOptions.Add(new LanguageOption(LocalizationManager.LanguageChinese, loc.GetString("LangChinese")));
            LanguageOptions.Add(new LanguageOption(LocalizationManager.LanguageEnglish, loc.GetString("LangEnglish")));
            LanguageOptions.Add(new LanguageOption(LocalizationManager.LanguageSystem, loc.GetString("LangSystem")));

            UpdateSourceOptions.Clear();
            UpdateSourceOptions.Add(new UpdateSourceOption("GitHubThenPocketBase", loc.GetString("UpdateModeAuto")));
            UpdateSourceOptions.Add(new UpdateSourceOption("GitHubOnly", loc.GetString("UpdateModeGitHub")));
            UpdateSourceOptions.Add(new UpdateSourceOption("PocketBaseOnly", loc.GetString("UpdateModeFallback")));

            SelectedFontWeight = FontWeightOptions.FirstOrDefault(
                w => string.Equals(w.Name, selectedMainWeight, StringComparison.OrdinalIgnoreCase))
                ?? FontWeightOptions[3];
            SelectedSubtitleFontWeight = FontWeightOptions.FirstOrDefault(
                w => string.Equals(w.Name, selectedSubWeight, StringComparison.OrdinalIgnoreCase))
                ?? FontWeightOptions[0];
            SelectedThemeMode = ThemeModeOptions.FirstOrDefault(
                t => string.Equals(t.Key, selectedTheme, StringComparison.OrdinalIgnoreCase))
                ?? ThemeModeOptions[0];
            SelectedLanguage = LanguageOptions.FirstOrDefault(
                l => string.Equals(l.Key, selectedLang, StringComparison.OrdinalIgnoreCase))
                ?? LanguageOptions[0];
            SelectedUpdateSourceMode = UpdateSourceOptions.FirstOrDefault(
                u => string.Equals(u.Key, selectedUpdateMode, StringComparison.OrdinalIgnoreCase))
                ?? UpdateSourceOptions[0];
        }
        finally
        {
            _isFillingEditor = wasFilling;
            _isSyncingThemeMode = wasSyncingTheme;
            _isSyncingLanguage = wasSyncingLang;
            _isSyncingUpdateSettings = wasSyncingUpdate;
        }
    }

    private void OnLanguageChanged()
    {
        bool wasFilling = _isFillingEditor;
        bool wasSyncingScreen = _isSyncingTargetScreen;
        _isFillingEditor = true;
        _isSyncingTargetScreen = true;
        try
        {
            var prevMainFont = SelectedFontFamily;
            var prevSubFont = SubtitleFontFamily;
            var prevScreen = SelectedScreenDeviceName;

            RefreshFontList();
            SelectedFontFamily = prevMainFont;
            SubtitleFontFamily = prevSubFont;

            RefreshAvailableScreens();
            SelectedScreenDeviceName = prevScreen;
        }
        finally
        {
            _isFillingEditor = wasFilling;
            _isSyncingTargetScreen = wasSyncingScreen;
        }

        RebuildLocalizedOptions();
        RefreshHistoryCollection();
        NotifyPositionProperties();
        OnPropertyChanged(nameof(CurrentVersionText));

        if (!IsUpdateBusy)
        {
            if (_latestUpdateResult != null)
            {
                ApplyUpdateCheckResultText(_latestUpdateResult, isSilent: false);
            }
            else
            {
                UpdateStatusText = LocalizationManager.Instance.GetString("UpdateStatusIdle");
            }
        }
    }

    private string ResolveFontDisplayName(string fontSource)
    {
        if (string.IsNullOrWhiteSpace(fontSource))
        {
            return _fontDisplayLookup.TryGetValue("Microsoft YaHei", out var fallbackName)
                ? fallbackName
                : "Microsoft YaHei";
        }

        return _fontDisplayLookup.TryGetValue(fontSource, out var name) ? name : fontSource;
    }

    private string MatchInstalledFontSource(string? fontName, string fallbackFont)
    {
        var matched = AvailableFonts.FirstOrDefault(f =>
            string.Equals(f.Source, fontName, StringComparison.OrdinalIgnoreCase) ||
            string.Equals(f.DisplayName, fontName, StringComparison.OrdinalIgnoreCase));

        if (matched != null)
        {
            return matched.Source;
        }

        var fallback = AvailableFonts.FirstOrDefault(f =>
            string.Equals(f.Source, fallbackFont, StringComparison.OrdinalIgnoreCase) ||
            string.Equals(f.DisplayName, fallbackFont, StringComparison.OrdinalIgnoreCase));

        return fallback?.Source ?? AvailableFonts.FirstOrDefault()?.Source ?? fallbackFont;
    }

    public void RefreshAvailableScreens()
    {
        var screens = ScreenHelper.GetAvailableScreens();
        AvailableScreens.Clear();
        foreach (var s in screens)
        {
            AvailableScreens.Add(s);
        }
    }

    public void LoadFromSettings()
    {
        RefreshAvailableScreens();
        FillEditorFromConfig(_settings.Current);
        SyncOverlayVisibility(_settings.IsOverlayVisible);
        SyncTopmost(_settings.Current.IsTopmost);
        SyncClickThrough(_settings.Current.IsClickThrough);
        SyncThemeMode(_settings.ThemeMode);
        SyncLanguage(_settings.Language);
        SyncUpdateSettings();
        RefreshHistoryCollection();
        _hasPendingListCommit = false;
    }

    public void SyncOverlayVisibility(bool isVisible)
    {
        _isSyncingOverlayVisibility = true;
        try
        {
            IsOverlayVisible = isVisible;
        }
        finally
        {
            _isSyncingOverlayVisibility = false;
        }
    }

    public void SyncTopmost(bool isTopmost)
    {
        _isSyncingTopmost = true;
        try
        {
            IsTopmost = isTopmost;
        }
        finally
        {
            _isSyncingTopmost = false;
        }
    }

    public void SyncClickThrough(bool isClickThrough)
    {
        _isSyncingClickThrough = true;
        try
        {
            IsClickThrough = isClickThrough;
        }
        finally
        {
            _isSyncingClickThrough = false;
        }
    }

    public void SyncTargetScreen(string? deviceName)
    {
        _isSyncingTargetScreen = true;
        try
        {
            var resolved = ScreenHelper.ResolveScreen(deviceName)?.DeviceName
                ?? ScreenHelper.GetPrimaryDeviceName();
            SelectedScreenDeviceName = resolved;
            NotifyPositionProperties();
        }
        finally
        {
            _isSyncingTargetScreen = false;
        }
    }

    public void SyncThemeMode(string? themeMode)
    {
        _isSyncingThemeMode = true;
        try
        {
            SelectedThemeMode = ThemeModeOptions.FirstOrDefault(
                t => string.Equals(t.Key, themeMode, StringComparison.OrdinalIgnoreCase))
                ?? ThemeModeOptions[0];
        }
        finally
        {
            _isSyncingThemeMode = false;
        }
    }

    public void SyncLanguage(string? language)
    {
        _isSyncingLanguage = true;
        try
        {
            var normalized = LocalizationManager.NormalizeLanguageMode(language);
            SelectedLanguage = LanguageOptions.FirstOrDefault(
                l => string.Equals(l.Key, normalized, StringComparison.OrdinalIgnoreCase))
                ?? LanguageOptions[0];
        }
        finally
        {
            _isSyncingLanguage = false;
        }
    }

    public void SyncUpdateSettings()
    {
        _isSyncingUpdateSettings = true;
        try
        {
            SelectedUpdateSourceMode = UpdateSourceOptions.FirstOrDefault(
                o => string.Equals(o.Key, _settings.UpdateSourceMode, StringComparison.OrdinalIgnoreCase))
                ?? UpdateSourceOptions[0];
            PocketBaseUrl = string.IsNullOrWhiteSpace(_settings.PocketBaseUrl)
                ? AppSettings.DefaultPocketBaseUrl
                : _settings.PocketBaseUrl;
            PocketBaseCollection = string.IsNullOrWhiteSpace(_settings.PocketBaseCollection)
                ? AppSettings.DefaultPocketBaseCollection
                : _settings.PocketBaseCollection;
        }
        finally
        {
            _isSyncingUpdateSettings = false;
        }
    }

    public void SyncCustomPosition(double left, double top, string screenDeviceName)
    {
        _isFillingEditor = true;
        try
        {
            UseCustomPosition = true;
            CustomLeft = left;
            CustomTop = top;
            SyncTargetScreen(screenDeviceName);
            NotifyPositionProperties();
        }
        finally
        {
            _isFillingEditor = false;
        }
    }

    private void NotifyPositionProperties()
    {
        OnPropertyChanged(nameof(PositionStatusText));
        OnPropertyChanged(nameof(IsTopLeft));
        OnPropertyChanged(nameof(IsTopCenter));
        OnPropertyChanged(nameof(IsTopRight));
        OnPropertyChanged(nameof(IsMiddleLeft));
        OnPropertyChanged(nameof(IsCenter));
        OnPropertyChanged(nameof(IsMiddleRight));
        OnPropertyChanged(nameof(IsBottomLeft));
        OnPropertyChanged(nameof(IsBottomCenter));
        OnPropertyChanged(nameof(IsBottomRight));
    }

    private void FillEditorFromConfig(NoticeConfig config)
    {
        _isFillingEditor = true;
        try
        {
            // Main title
            NoticeText = config.Text ?? string.Empty;
            SelectedFontFamily = MatchInstalledFontSource(config.FontFamily, "Microsoft YaHei");
            FontSize = Math.Clamp(config.FontSize > 0 ? config.FontSize : 64, 12, 400);
            ForegroundHex = string.IsNullOrWhiteSpace(config.ForegroundHex) ? "#E81123" : config.ForegroundHex;
            SelectedFontWeight = FontWeightOptions.FirstOrDefault(
                w => string.Equals(w.Name, config.FontWeightName, StringComparison.OrdinalIgnoreCase))
                ?? FontWeightOptions[3];
            OpacityPercent = Math.Clamp(config.OpacityPercent > 0 ? config.OpacityPercent : 100, 10, 100);
            PreviewBrush = TryParseBrush(ForegroundHex, PreviewBrush);

            // Subtitle
            SubtitleText = config.SubtitleText ?? string.Empty;
            SubtitleFontFamily = MatchInstalledFontSource(config.SubtitleFontFamily, "SimHei");
            SubtitleFontSize = Math.Clamp(config.SubtitleFontSize > 0 ? config.SubtitleFontSize : 40, 10, 300);
            SubtitleForegroundHex = string.IsNullOrWhiteSpace(config.SubtitleForegroundHex) ? "#E81123" : config.SubtitleForegroundHex;
            SelectedSubtitleFontWeight = FontWeightOptions.FirstOrDefault(
                w => string.Equals(w.Name, config.SubtitleFontWeightName, StringComparison.OrdinalIgnoreCase))
                ?? FontWeightOptions[0];
            SubtitleOpacityPercent = Math.Clamp(config.SubtitleOpacityPercent > 0 ? config.SubtitleOpacityPercent : 100, 10, 100);
            SubtitlePreviewBrush = TryParseBrush(SubtitleForegroundHex, SubtitlePreviewBrush);
            SubtitleAlignment = NormalizeAlignment(config.SubtitleAlignment);

            // Behavior & position
            SyncClickThrough(config.IsClickThrough);
            SyncTopmost(config.IsTopmost);
            SyncTargetScreen(config.TargetScreenDeviceName);
            PositionPreset = string.IsNullOrWhiteSpace(config.PositionPreset) ? "TopRight" : config.PositionPreset;
            UseCustomPosition = config.UseCustomPosition;
            CustomLeft = config.CustomLeft;
            CustomTop = config.CustomTop;
            NotifyPositionProperties();
        }
        finally
        {
            _isFillingEditor = false;
        }
    }

    private static string NormalizeAlignment(string? alignment)
    {
        if (string.Equals(alignment, "Left", StringComparison.OrdinalIgnoreCase)) return "Left";
        if (string.Equals(alignment, "Center", StringComparison.OrdinalIgnoreCase)) return "Center";
        return "Right";
    }

    private void RefreshHistoryCollection()
    {
        HistoryItems.Clear();
        foreach (var item in _settings.History)
        {
            HistoryItems.Add(new HistoryItemViewModel(item, ResolveFontDisplayName(item.FontFamily)));
        }
        OnPropertyChanged(nameof(HasHistory));
    }

    private void PushLiveUpdate(bool markListDirty)
    {
        if (_isFillingEditor)
        {
            return;
        }

        if (markListDirty)
        {
            _hasPendingListCommit = true;
        }

        var config = BuildConfigFromEditor(normalizeHexInputs: false);
        _onLiveConfigChanged(config);
        ScheduleDebouncedSave();
    }

    private void ScheduleDebouncedSave()
    {
        _saveDebounceTimer.Stop();
        _saveDebounceTimer.Start();
    }

    public void CommitBeforeHide()
    {
        _saveDebounceTimer.Stop();

        var config = BuildConfigFromEditor(normalizeHexInputs: true);
        if (config.HasAnyText && (_hasPendingListCommit || !IsAlreadyInList(config)))
        {
            UpsertIntoList(config);
        }

        _hasPendingListCommit = false;
        _onLiveConfigChanged(config);
        _onSaveSettingsOnly();
    }

    public void FlushPendingSave()
    {
        if (_saveDebounceTimer.IsEnabled)
        {
            _saveDebounceTimer.Stop();
        }

        if (_hasPendingListCommit)
        {
            var config = BuildConfigFromEditor(normalizeHexInputs: true);
            if (config.HasAnyText)
            {
                UpsertIntoList(config);
            }
            _hasPendingListCommit = false;
        }

        _onSaveSettingsOnly();
    }

    private bool IsAlreadyInList(NoticeConfig config)
    {
        var keyTitle = (config.Text ?? string.Empty).Trim();
        var keySubtitle = (config.SubtitleText ?? string.Empty).Trim();

        return _settings.History.Any(h =>
            string.Equals((h.Text ?? string.Empty).Trim(), keyTitle, StringComparison.Ordinal) &&
            string.Equals((h.SubtitleText ?? string.Empty).Trim(), keySubtitle, StringComparison.Ordinal));
    }

    partial void OnNoticeTextChanged(string value) => PushLiveUpdate(markListDirty: true);

    partial void OnSelectedFontFamilyChanged(string value) => PushLiveUpdate(markListDirty: true);

    partial void OnFontSizeChanged(double value) => PushLiveUpdate(markListDirty: true);

    partial void OnSelectedFontWeightChanged(FontWeightOption value) => PushLiveUpdate(markListDirty: true);

    partial void OnOpacityPercentChanged(double value) => PushLiveUpdate(markListDirty: true);

    partial void OnForegroundHexChanged(string value)
    {
        PreviewBrush = TryParseBrush(value, PreviewBrush);
        PushLiveUpdate(markListDirty: true);
    }

    partial void OnSubtitleTextChanged(string value) => PushLiveUpdate(markListDirty: true);

    partial void OnSubtitleFontFamilyChanged(string value) => PushLiveUpdate(markListDirty: true);

    partial void OnSubtitleFontSizeChanged(double value) => PushLiveUpdate(markListDirty: true);

    partial void OnSelectedSubtitleFontWeightChanged(FontWeightOption value) => PushLiveUpdate(markListDirty: true);

    partial void OnSubtitleOpacityPercentChanged(double value) => PushLiveUpdate(markListDirty: true);

    partial void OnSubtitleForegroundHexChanged(string value)
    {
        SubtitlePreviewBrush = TryParseBrush(value, SubtitlePreviewBrush);
        PushLiveUpdate(markListDirty: true);
    }

    partial void OnSubtitleAlignmentChanged(string value)
    {
        OnPropertyChanged(nameof(IsSubtitleAlignLeft));
        OnPropertyChanged(nameof(IsSubtitleAlignCenter));
        OnPropertyChanged(nameof(IsSubtitleAlignRight));
        PushLiveUpdate(markListDirty: true);
    }

    partial void OnPositionPresetChanged(string value)
    {
        NotifyPositionProperties();
    }

    partial void OnUseCustomPositionChanged(bool value)
    {
        NotifyPositionProperties();
    }

    partial void OnSelectedScreenDeviceNameChanged(string value)
    {
        if (_isSyncingTargetScreen || string.IsNullOrWhiteSpace(value))
        {
            return;
        }

        _hasPendingListCommit = true;
        UseCustomPosition = false;
        CustomLeft = 0;
        CustomTop = 0;
        NotifyPositionProperties();
        _onTargetScreenChanged(value);
    }

    partial void OnIsOverlayVisibleChanged(bool value)
    {
        if (_isSyncingOverlayVisibility)
        {
            return;
        }

        _onOverlayVisibilityChanged(value);
    }

    partial void OnIsTopmostChanged(bool value)
    {
        if (_isSyncingTopmost)
        {
            return;
        }

        _hasPendingListCommit = true;
        _onTopmostChanged(value);
    }

    partial void OnIsClickThroughChanged(bool value)
    {
        if (_isSyncingClickThrough)
        {
            return;
        }

        _hasPendingListCommit = true;
        _onClickThroughChanged(value);
    }

    partial void OnSelectedThemeModeChanged(ThemeModeOption value)
    {
        if (_isSyncingThemeMode || value is null)
        {
            return;
        }

        _onThemeModeChanged(value.Key);
    }

    partial void OnSelectedLanguageChanged(LanguageOption value)
    {
        if (_isSyncingLanguage || value is null)
        {
            return;
        }

        _onLanguageChanged(value.Key);
    }

    partial void OnSelectedUpdateSourceModeChanged(UpdateSourceOption value)
    {
        if (_isSyncingUpdateSettings || value is null)
        {
            return;
        }

        _settings.UpdateSourceMode = value.Key;
        ScheduleDebouncedSave();
    }

    partial void OnPocketBaseUrlChanged(string value)
    {
        if (_isSyncingUpdateSettings)
        {
            return;
        }

        _settings.PocketBaseUrl = (value ?? string.Empty).Trim();
        ScheduleDebouncedSave();
    }

    partial void OnPocketBaseCollectionChanged(string value)
    {
        if (_isSyncingUpdateSettings)
        {
            return;
        }

        _settings.PocketBaseCollection = string.IsNullOrWhiteSpace(value)
            ? "desknotice_releases"
            : value.Trim();
        ScheduleDebouncedSave();
    }

    partial void OnSelectedHistoryItemChanged(HistoryItemViewModel? value)
    {
        if (_isSyncingSelection || value is null)
        {
            return;
        }

        // Snapshot target item before saving the previous edited item (which rebuilds HistoryItems).
        var targetId = value.Config.Id;
        var targetConfig = value.Config.Clone();

        if (_hasPendingListCommit)
        {
            var previousConfig = BuildConfigFromEditor(normalizeHexInputs: true);
            if (previousConfig.HasAnyText)
            {
                UpsertIntoList(previousConfig);
            }
            _hasPendingListCommit = false;
        }

        FillEditorFromConfig(targetConfig);

        _isSyncingSelection = true;
        try
        {
            SelectedHistoryItem = HistoryItems.FirstOrDefault(h => h.Config.Id == targetId);
        }
        finally
        {
            _isSyncingSelection = false;
        }

        _onLiveConfigChanged(BuildConfigFromEditor(normalizeHexInputs: true));
        _onSaveSettingsOnly();
    }

    private static SolidColorBrush TryParseBrush(string hex, SolidColorBrush fallback)
    {
        try
        {
            if (!string.IsNullOrWhiteSpace(hex))
            {
                var normalized = hex.StartsWith('#') ? hex : "#" + hex;
                var color = (Color)ColorConverter.ConvertFromString(normalized);
                var brush = new SolidColorBrush(color);
                brush.Freeze();
                return brush;
            }
        }
        catch
        {
            // Keep previous valid brush while typing.
        }

        return fallback;
    }

    private NoticeConfig BuildConfigFromEditor(bool normalizeHexInputs)
    {
        var normalizedHex = NormalizeHex(ForegroundHex);
        var normalizedSubHex = NormalizeHex(SubtitleForegroundHex);

        if (normalizeHexInputs)
        {
            bool wasFilling = _isFillingEditor;
            _isFillingEditor = true;
            try
            {
                ForegroundHex = normalizedHex;
                SubtitleForegroundHex = normalizedSubHex;
            }
            finally
            {
                _isFillingEditor = wasFilling;
            }
        }

        return new NoticeConfig
        {
            Id = Guid.NewGuid().ToString("N"),
            Text = NoticeText ?? string.Empty,
            FontFamily = string.IsNullOrWhiteSpace(SelectedFontFamily) ? "Microsoft YaHei" : SelectedFontFamily,
            FontSize = Math.Clamp(FontSize > 0 ? FontSize : 64, 12, 400),
            ForegroundHex = normalizedHex,
            FontWeightName = SelectedFontWeight?.Name ?? "Bold",
            OpacityPercent = Math.Round(Math.Clamp(OpacityPercent > 0 ? OpacityPercent : 100, 10, 100)),

            SubtitleText = SubtitleText ?? string.Empty,
            SubtitleFontFamily = string.IsNullOrWhiteSpace(SubtitleFontFamily) ? "SimHei" : SubtitleFontFamily,
            SubtitleFontSize = Math.Clamp(SubtitleFontSize > 0 ? SubtitleFontSize : 40, 10, 300),
            SubtitleForegroundHex = normalizedSubHex,
            SubtitleFontWeightName = SelectedSubtitleFontWeight?.Name ?? "Normal",
            SubtitleOpacityPercent = Math.Round(Math.Clamp(SubtitleOpacityPercent > 0 ? SubtitleOpacityPercent : 100, 10, 100)),
            SubtitleAlignment = NormalizeAlignment(SubtitleAlignment),

            IsClickThrough = IsClickThrough,
            IsTopmost = IsTopmost,
            TargetScreenDeviceName = SelectedScreenDeviceName ?? string.Empty,
            PositionPreset = string.IsNullOrWhiteSpace(PositionPreset) ? "TopRight" : PositionPreset,
            UseCustomPosition = UseCustomPosition,
            CustomLeft = CustomLeft,
            CustomTop = CustomTop,
            UpdatedAt = DateTime.Now
        };
    }

    private void UpsertIntoList(NoticeConfig config)
    {
        if (!config.HasAnyText)
        {
            return;
        }

        var keyTitle = (config.Text ?? string.Empty).Trim();
        var keySubtitle = (config.SubtitleText ?? string.Empty).Trim();

        _settings.History.RemoveAll(h =>
            string.Equals((h.Text ?? string.Empty).Trim(), keyTitle, StringComparison.Ordinal) &&
            string.Equals((h.SubtitleText ?? string.Empty).Trim(), keySubtitle, StringComparison.Ordinal));

        _settings.History.Insert(0, config.Clone());

        if (_settings.History.Count > MaxListCount)
        {
            _settings.History.RemoveRange(MaxListCount, _settings.History.Count - MaxListCount);
        }

        RefreshHistoryCollection();
    }

    [RelayCommand]
    private void SelectPresetColor(string hex) => ForegroundHex = hex;

    [RelayCommand]
    private void SetQuickFontSize(double size) => FontSize = size;

    [RelayCommand]
    private void SelectSubtitlePresetColor(string hex) => SubtitleForegroundHex = hex;

    [RelayCommand]
    private void SetSubtitleQuickFontSize(double size) => SubtitleFontSize = size;

    [RelayCommand]
    private void SelectPositionPreset(string preset)
    {
        _hasPendingListCommit = true;
        PositionPreset = string.IsNullOrWhiteSpace(preset) ? "TopRight" : preset;
        UseCustomPosition = false;
        CustomLeft = 0;
        CustomTop = 0;
        NotifyPositionProperties();
        _onPositionPresetChanged(PositionPreset);
    }

    [RelayCommand]
    private void DeleteHistoryItem(HistoryItemViewModel? item)
    {
        if (item is null)
        {
            return;
        }

        _settings.History.RemoveAll(h => h.Id == item.Config.Id);
        HistoryItems.Remove(item);
        if (SelectedHistoryItem == item)
        {
            SelectedHistoryItem = null;
        }

        OnPropertyChanged(nameof(HasHistory));
        _onSaveSettingsOnly();
    }

    [RelayCommand]
    private void SelectNavPage(string? pageIndex)
    {
        if (int.TryParse(pageIndex, out int idx) && idx is 0 or 1)
        {
            SelectedNavIndex = idx;
        }
    }

    [RelayCommand]
    private void OpenConfigDirectory()
    {
        try
        {
            Directory.CreateDirectory(ConfigDirectoryPath);
            Process.Start(new ProcessStartInfo(ConfigDirectoryPath) { UseShellExecute = true });
        }
        catch
        {
            // Ignore shell open failures.
        }
    }

    [RelayCommand]
    private void CloseWindow()
    {
        CommitBeforeHide();
        _onCloseRequested();
    }

    public Task CheckForUpdatesSilentlyAsync() => CheckForUpdatesCoreAsync(isSilent: true);

    [RelayCommand]
    private Task CheckForUpdatesAsync() => CheckForUpdatesCoreAsync(isSilent: false);

    private async Task CheckForUpdatesCoreAsync(bool isSilent)
    {
        if (IsUpdateBusy)
        {
            return;
        }

        IsCheckingUpdate = true;
        if (!isSilent)
        {
            UpdateStatusText = LocalizationManager.Instance.GetString("UpdateStatusChecking");
        }

        try
        {
            var result = await _updateService.CheckForUpdatesAsync(
                _settings.UpdateSourceMode,
                _settings.PocketBaseUrl,
                _settings.PocketBaseCollection);
            _latestUpdateResult = result;
            ApplyUpdateCheckResultText(result, isSilent);
        }
        catch (Exception ex)
        {
            if (!isSilent)
            {
                UpdateStatusText = LocalizationManager.Instance.Format("UpdateStatusCheckFailedFormat", ex.Message);
            }
        }
        finally
        {
            IsCheckingUpdate = false;
        }
    }

    private void ApplyUpdateCheckResultText(UpdateCheckResult result, bool isSilent)
    {
        var loc = LocalizationManager.Instance;
        if (result.IsUpdateAvailable)
        {
            HasAvailableUpdate = true;
            var sizeText = result.AssetSizeBytes > 0
                ? $" ({result.AssetSizeBytes / (1024.0 * 1024.0):F1} MB)"
                : string.Empty;
            UpdateStatusText = loc.Format("UpdateStatusAvailableFormat", result.TagName, sizeText, result.SourceName);
        }
        else
        {
            HasAvailableUpdate = false;
            if (!isSilent)
            {
                UpdateStatusText = loc.Format("UpdateStatusLatestFormat", result.TagName, result.SourceName);
            }
        }
    }

    [RelayCommand]
    private async Task InstallUpdateAsync()
    {
        if (IsUpdateBusy || _latestUpdateResult is not { IsUpdateAvailable: true } update)
        {
            return;
        }

        var loc = LocalizationManager.Instance;

        if (string.IsNullOrWhiteSpace(update.DownloadUrl))
        {
            UpdateStatusText = loc.GetString("UpdateStatusNoAsset");
            OpenReleasePage();
            return;
        }

        if (!UpdateService.CanSelfReplaceExecutable(out var reason))
        {
            UpdateStatusText = loc.Format("UpdateStatusCannotReplaceFormat", reason ?? string.Empty);
            OpenReleasePage();
            return;
        }

        IsDownloadingUpdate = true;
        DownloadProgress = 0;
        UpdateStatusText = loc.Format("UpdateStatusDownloadingFormat", update.TagName, 0);

        try
        {
            var progress = new Progress<double>(pct =>
            {
                DownloadProgress = pct;
                UpdateStatusText = loc.Format("UpdateStatusDownloadingFormat", update.TagName, pct);
            });

            var downloadedPath = await _updateService.DownloadUpdateAsync(update, progress);
            UpdateStatusText = loc.GetString("UpdateStatusApplying");
            UpdateService.LaunchSelfReplaceAndExit(downloadedPath, _onExitForUpdateRequested);
        }
        catch (Exception ex)
        {
            UpdateStatusText = loc.Format("UpdateStatusFailedFormat", ex.Message);
            IsDownloadingUpdate = false;
        }
    }

    [RelayCommand]
    private void OpenReleasePage()
    {
        var url = _latestUpdateResult?.ReleaseUrl ?? "https://github.com/kuoyiwei/DeskNotice/releases";
        try
        {
            Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
        }
        catch
        {
            // Ignore browser launch errors.
        }
    }

    private static string NormalizeHex(string input)
    {
        if (string.IsNullOrWhiteSpace(input))
        {
            return "#E81123";
        }

        var trimmed = input.Trim();
        if (!trimmed.StartsWith('#'))
        {
            trimmed = "#" + trimmed;
        }

        try
        {
            _ = (Color)ColorConverter.ConvertFromString(trimmed);
            return trimmed.ToUpperInvariant();
        }
        catch
        {
            return "#E81123";
        }
    }
}
