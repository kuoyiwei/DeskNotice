using System;
using System.ComponentModel;
using System.Globalization;
using System.Resources;
using System.Threading;

namespace DeskNotice.Services;

public sealed class LocalizationManager : INotifyPropertyChanged
{
    public const string LanguageChinese = "zh-CN";
    public const string LanguageEnglish = "en-US";
    public const string LanguageSystem = "System";

    private static readonly ResourceManager ResourceManager =
        new("DeskNotice.Resources.Strings", typeof(LocalizationManager).Assembly);

    private static readonly CultureInfo ChineseCulture = CultureInfo.GetCultureInfo("zh-CN");
    private static readonly CultureInfo EnglishCulture = CultureInfo.GetCultureInfo("en-US");

    public static LocalizationManager Instance { get; } = new();

    private string _languageMode = LanguageChinese;
    private CultureInfo _currentCulture = ChineseCulture;

    public event PropertyChangedEventHandler? PropertyChanged;
    public event Action? LanguageChanged;

    private LocalizationManager()
    {
    }

    public string LanguageMode => _languageMode;

    public CultureInfo CurrentCulture => _currentCulture;

    public bool IsChinese =>
        string.Equals(_currentCulture.TwoLetterISOLanguageName, "zh", StringComparison.OrdinalIgnoreCase);

    public string this[string key] => GetString(key);

    public string GetString(string key)
    {
        if (string.IsNullOrWhiteSpace(key))
        {
            return string.Empty;
        }

        // For Chinese, return the neutral resource directly to avoid unnecessary fallback probing.
        var lookupCulture = IsChinese ? CultureInfo.InvariantCulture : _currentCulture;
        return ResourceManager.GetString(key, lookupCulture) ?? key;
    }

    public string Format(string key, params object[] args)
    {
        var template = GetString(key);
        try
        {
            return string.Format(_currentCulture, template, args);
        }
        catch
        {
            return template;
        }
    }

    public void SetLanguage(string? languageMode)
    {
        var normalized = NormalizeLanguageMode(languageMode);
        var targetCulture = ResolveCulture(normalized);

        bool changed = !string.Equals(_languageMode, normalized, StringComparison.OrdinalIgnoreCase)
            || !Equals(_currentCulture, targetCulture);

        _languageMode = normalized;
        _currentCulture = targetCulture;

        CultureInfo.DefaultThreadCurrentUICulture = targetCulture;
        Thread.CurrentThread.CurrentUICulture = targetCulture;

        if (changed)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs("Item[]"));
            LanguageChanged?.Invoke();
        }
    }

    public static string NormalizeLanguageMode(string? languageMode)
    {
        if (string.Equals(languageMode, LanguageEnglish, StringComparison.OrdinalIgnoreCase) ||
            string.Equals(languageMode, "en", StringComparison.OrdinalIgnoreCase))
        {
            return LanguageEnglish;
        }

        if (string.Equals(languageMode, LanguageSystem, StringComparison.OrdinalIgnoreCase))
        {
            return LanguageSystem;
        }

        return LanguageChinese;
    }

    private static CultureInfo ResolveCulture(string normalizedMode)
    {
        if (normalizedMode == LanguageEnglish)
        {
            return EnglishCulture;
        }

        if (normalizedMode == LanguageSystem)
        {
            var sys = CultureInfo.InstalledUICulture;
            return string.Equals(sys.TwoLetterISOLanguageName, "zh", StringComparison.OrdinalIgnoreCase)
                ? ChineseCulture
                : EnglishCulture;
        }

        return ChineseCulture;
    }
}
