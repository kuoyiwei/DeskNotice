using System.Collections.Generic;

namespace DeskNotice.Models;

public class AppSettings
{
    public const string DefaultLanguage = "zh-CN";
    public const string DefaultUpdateSourceMode = "GitHubThenPocketBase";
    public const string DefaultPocketBaseUrl = "http://192.168.65.9:8090";
    public const string DefaultPocketBaseCollection = "desknotice_releases";

    public NoticeConfig Current { get; set; } = new();

    public bool IsOverlayVisible { get; set; } = true;

    /// <summary>
    /// "Light", "Dark", or "System"
    /// </summary>
    public string ThemeMode { get; set; } = "Light";

    /// <summary>
    /// "zh-CN", "en-US", or "System"
    /// </summary>
    public string Language { get; set; } = DefaultLanguage;

    /// <summary>
    /// "GitHubThenPocketBase", "GitHubOnly", or "PocketBaseOnly"
    /// </summary>
    public string UpdateSourceMode { get; set; } = DefaultUpdateSourceMode;

    public string PocketBaseUrl { get; set; } = DefaultPocketBaseUrl;

    public string PocketBaseCollection { get; set; } = DefaultPocketBaseCollection;

    public List<NoticeConfig> History { get; set; } = new();
}
