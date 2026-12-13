using System;
using System.IO;
using System.Text.Json;
using DeskNotice.Models;

namespace DeskNotice.Services;

public class SettingsService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true
    };

    public string ConfigFilePath { get; }

    public string SidecarUpdateConfigPath { get; }

    public SettingsService()
    {
        var appDataDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "DeskNotice");
        Directory.CreateDirectory(appDataDir);
        ConfigFilePath = Path.Combine(appDataDir, "config.json");
        SidecarUpdateConfigPath = Path.Combine(AppContext.BaseDirectory, "update-config.json");
    }

    public AppSettings Load()
    {
        AppSettings settings;
        try
        {
            if (!File.Exists(ConfigFilePath))
            {
                settings = new AppSettings();
            }
            else
            {
                var json = File.ReadAllText(ConfigFilePath);
                settings = JsonSerializer.Deserialize<AppSettings>(json, JsonOptions) ?? new AppSettings();
            }
        }
        catch
        {
            settings = new AppSettings();
        }

        ApplySidecarUpdateDefaults(settings);
        NormalizeUpdateSettings(settings);
        return settings;
    }

    private void ApplySidecarUpdateDefaults(AppSettings settings)
    {
        try
        {
            if (!File.Exists(SidecarUpdateConfigPath))
            {
                return;
            }

            var json = File.ReadAllText(SidecarUpdateConfigPath);
            var sidecar = JsonSerializer.Deserialize<SidecarUpdateConfig>(json, JsonOptions);
            if (sidecar is null)
            {
                return;
            }

            // Allow a portable update-config.json next to the executable to pre-configure LAN fallback defaults.
            if (!string.IsNullOrWhiteSpace(sidecar.PocketBaseUrl) &&
                (string.IsNullOrWhiteSpace(settings.PocketBaseUrl) ||
                 string.Equals(settings.PocketBaseUrl, AppSettings.DefaultPocketBaseUrl, StringComparison.OrdinalIgnoreCase)))
            {
                settings.PocketBaseUrl = sidecar.PocketBaseUrl.Trim();
            }

            if (!File.Exists(ConfigFilePath) && !string.IsNullOrWhiteSpace(sidecar.UpdateSourceMode))
            {
                settings.UpdateSourceMode = sidecar.UpdateSourceMode.Trim();
            }

            if (!string.IsNullOrWhiteSpace(sidecar.PocketBaseCollection) &&
                (string.IsNullOrWhiteSpace(settings.PocketBaseCollection) ||
                 string.Equals(settings.PocketBaseCollection, AppSettings.DefaultPocketBaseCollection, StringComparison.OrdinalIgnoreCase)))
            {
                settings.PocketBaseCollection = sidecar.PocketBaseCollection.Trim();
            }
        }
        catch
        {
            // Ignore malformed sidecar update-config.json.
        }
    }

    private static void NormalizeUpdateSettings(AppSettings settings)
    {
        settings.UpdateSourceMode = settings.UpdateSourceMode switch
        {
            "GitHubOnly" => "GitHubOnly",
            "PocketBaseOnly" => "PocketBaseOnly",
            _ => "GitHubThenPocketBase"
        };

        settings.PocketBaseUrl = string.IsNullOrWhiteSpace(settings.PocketBaseUrl)
            ? AppSettings.DefaultPocketBaseUrl
            : settings.PocketBaseUrl.Trim();
        settings.PocketBaseCollection = string.IsNullOrWhiteSpace(settings.PocketBaseCollection)
            ? AppSettings.DefaultPocketBaseCollection
            : settings.PocketBaseCollection.Trim();
        settings.Language = LocalizationManager.NormalizeLanguageMode(settings.Language);
    }

    private sealed class SidecarUpdateConfig
    {
        public string? UpdateSourceMode { get; set; }
        public string? PocketBaseUrl { get; set; }
        public string? PocketBaseCollection { get; set; }
    }

    public void Save(AppSettings settings)
    {
        try
        {
            var dir = Path.GetDirectoryName(ConfigFilePath);
            if (!string.IsNullOrEmpty(dir))
            {
                Directory.CreateDirectory(dir);
            }

            var json = JsonSerializer.Serialize(settings, JsonOptions);
            File.WriteAllText(ConfigFilePath, json);
        }
        catch
        {
            // Ignore IO write failures to keep the tray app responsive.
        }
    }
}
