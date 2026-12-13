using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;

namespace DeskNotice.Services;

public sealed record UpdateCheckResult(
    bool IsUpdateAvailable,
    string CurrentVersion,
    string LatestVersion,
    string TagName,
    string SourceName,
    string ReleaseUrl,
    string ReleaseNotes,
    string? DownloadUrl,
    string? AssetName,
    long AssetSizeBytes,
    bool IsSelfContainedPackage);

public sealed class UpdateService
{
    private const string LatestReleaseApiUrl = "https://api.github.com/repos/kuoyiwei/DeskNotice/releases/latest";
    private const string FallbackReleasesPageUrl = "https://github.com/kuoyiwei/DeskNotice/releases";

    private static readonly HttpClient HttpClient = CreateHttpClient();

    private static HttpClient CreateHttpClient()
    {
        var client = new HttpClient
        {
            Timeout = TimeSpan.FromSeconds(30)
        };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("DeskNotice-Updater/1.0");
        client.DefaultRequestHeaders.Accept.ParseAdd("application/json");
        return client;
    }

    public static string GetCurrentVersionString()
    {
        var assembly = Assembly.GetExecutingAssembly();
        var infoVersion = assembly
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?
            .InformationalVersion;

        if (!string.IsNullOrWhiteSpace(infoVersion))
        {
            var plusIndex = infoVersion.IndexOf('+');
            var clean = (plusIndex >= 0 ? infoVersion[..plusIndex] : infoVersion).Trim();
            if (!string.IsNullOrWhiteSpace(clean))
            {
                return clean.TrimStart('v', 'V');
            }
        }

        var asmVersion = assembly.GetName().Version;
        return asmVersion != null
            ? $"{asmVersion.Major}.{asmVersion.Minor}.{Math.Max(0, asmVersion.Build)}"
            : "1.0.0";
    }

    public static bool IsCurrentBuildSelfContained()
    {
        var attr = Assembly.GetExecutingAssembly()
            .GetCustomAttributes<AssemblyMetadataAttribute>()
            .FirstOrDefault(a => string.Equals(a.Key, "IsSelfContained", StringComparison.OrdinalIgnoreCase));

        if (attr != null && bool.TryParse(attr.Value, out bool isSelfContained))
        {
            return isSelfContained;
        }

        var runtimeDir = RuntimeEnvironment.GetRuntimeDirectory();
        return !runtimeDir.Contains($"{Path.DirectorySeparatorChar}shared{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase);
    }

    public static bool CanSelfReplaceExecutable(out string? reason)
    {
        var processPath = Environment.ProcessPath;
        if (string.IsNullOrWhiteSpace(processPath) || !File.Exists(processPath))
        {
            reason = LocalizationManager.Instance.GetString("ErrExePathUnavailable");
            return false;
        }

        var fileName = Path.GetFileName(processPath);
        if (string.Equals(fileName, "dotnet.exe", StringComparison.OrdinalIgnoreCase))
        {
            reason = LocalizationManager.Instance.GetString("ErrDebugModeReplace");
            return false;
        }

        var dir = Path.GetDirectoryName(processPath);
        if (string.IsNullOrWhiteSpace(dir))
        {
            reason = LocalizationManager.Instance.GetString("ErrDirUnavailable");
            return false;
        }

        try
        {
            var probePath = Path.Combine(dir, $".write_test_{Guid.NewGuid():N}.tmp");
            File.WriteAllText(probePath, "ok");
            File.Delete(probePath);
            reason = null;
            return true;
        }
        catch
        {
            reason = LocalizationManager.Instance.GetString("ErrNoWritePermission");
            return false;
        }
    }

    public async Task<UpdateCheckResult> CheckForUpdatesAsync(
        string? sourceMode = null,
        string? pocketBaseUrl = null,
        string? pocketBaseCollection = null,
        CancellationToken cancellationToken = default)
    {
        var mode = sourceMode switch
        {
            "GitHubOnly" => "GitHubOnly",
            "PocketBaseOnly" => "PocketBaseOnly",
            _ => "GitHubThenPocketBase"
        };

        var normalizedPbUrl = NormalizeHttpBaseUrl(pocketBaseUrl);
        var collection = string.IsNullOrWhiteSpace(pocketBaseCollection)
            ? "desknotice_releases"
            : pocketBaseCollection.Trim();

        if (mode == "PocketBaseOnly")
        {
            if (string.IsNullOrEmpty(normalizedPbUrl))
            {
                throw new InvalidOperationException(LocalizationManager.Instance.GetString("ErrInvalidFallbackUrl"));
            }

            return await CheckPocketBaseAsync(normalizedPbUrl, collection, cancellationToken).ConfigureAwait(false);
        }

        if (mode == "GitHubOnly" || string.IsNullOrEmpty(normalizedPbUrl))
        {
            return await CheckGitHubAsync(TimeSpan.FromSeconds(15), cancellationToken).ConfigureAwait(false);
        }

        // GitHubThenPocketBase: fast fail on GitHub (5s), then automatically fall back to LAN PocketBase.
        try
        {
            return await CheckGitHubAsync(TimeSpan.FromSeconds(5), cancellationToken).ConfigureAwait(false);
        }
        catch when (!cancellationToken.IsCancellationRequested)
        {
            return await CheckPocketBaseAsync(normalizedPbUrl, collection, cancellationToken).ConfigureAwait(false);
        }
    }

    private static async Task<UpdateCheckResult> CheckGitHubAsync(TimeSpan timeout, CancellationToken cancellationToken)
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        cts.CancelAfter(timeout);

        using var request = new HttpRequestMessage(HttpMethod.Get, LatestReleaseApiUrl);
        request.Headers.Accept.ParseAdd("application/vnd.github+json");

        using var response = await HttpClient.SendAsync(request, cts.Token).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();

        await using var stream = await response.Content.ReadAsStreamAsync(cts.Token).ConfigureAwait(false);
        var release = await JsonSerializer.DeserializeAsync<GitHubReleaseDto>(stream, cancellationToken: cts.Token).ConfigureAwait(false)
            ?? throw new InvalidOperationException(LocalizationManager.Instance.GetString("ErrEmptyGitHubResponse"));

        var currentVersion = GetCurrentVersionString();
        var tagName = string.IsNullOrWhiteSpace(release.TagName) ? "v0.0.0" : release.TagName.Trim();
        var latestVersion = tagName.TrimStart('v', 'V');

        bool isSelfContained = IsCurrentBuildSelfContained();
        var matchedAsset = SelectMatchingAsset(release.Assets, isSelfContained);
        bool isNewer = CompareSemVer(latestVersion, currentVersion) > 0;

        return new UpdateCheckResult(
            IsUpdateAvailable: isNewer,
            CurrentVersion: currentVersion,
            LatestVersion: latestVersion,
            TagName: tagName,
            SourceName: "GitHub",
            ReleaseUrl: string.IsNullOrWhiteSpace(release.HtmlUrl) ? FallbackReleasesPageUrl : release.HtmlUrl,
            ReleaseNotes: release.Body ?? string.Empty,
            DownloadUrl: matchedAsset?.BrowserDownloadUrl,
            AssetName: matchedAsset?.Name,
            AssetSizeBytes: matchedAsset?.Size ?? 0,
            IsSelfContainedPackage: isSelfContained);
    }

    private static async Task<UpdateCheckResult> CheckPocketBaseAsync(
        string baseUrl,
        string collection,
        CancellationToken cancellationToken)
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        cts.CancelAfter(TimeSpan.FromSeconds(8));

        var encodedCollection = Uri.EscapeDataString(collection);
        var queryUrl = $"{baseUrl}/api/collections/{encodedCollection}/records?filter=(published=true)&perPage=50";

        using var response = await HttpClient.GetAsync(queryUrl, cts.Token).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();

        await using var stream = await response.Content.ReadAsStreamAsync(cts.Token).ConfigureAwait(false);
        var list = await JsonSerializer.DeserializeAsync<PocketBaseListDto>(stream, cancellationToken: cts.Token).ConfigureAwait(false)
            ?? throw new InvalidOperationException(LocalizationManager.Instance.GetString("ErrEmptyFallbackResponse"));

        var latestRecord = list.Items?
            .Where(r => r.Published && !string.IsNullOrWhiteSpace(r.Version) && !string.IsNullOrWhiteSpace(r.Id))
            .OrderByDescending(r => r.Version, Comparer<string?>.Create(CompareSemVer))
            .FirstOrDefault();

        var currentVersion = GetCurrentVersionString();
        bool isSelfContained = IsCurrentBuildSelfContained();
        var fallbackSourceName = LocalizationManager.Instance.GetString("UpdateSourceFallbackName");

        if (latestRecord == null)
        {
            return new UpdateCheckResult(
                IsUpdateAvailable: false,
                CurrentVersion: currentVersion,
                LatestVersion: currentVersion,
                TagName: $"v{currentVersion}",
                SourceName: fallbackSourceName,
                ReleaseUrl: $"{baseUrl}/_/",
                ReleaseNotes: string.Empty,
                DownloadUrl: null,
                AssetName: null,
                AssetSizeBytes: 0,
                IsSelfContainedPackage: isSelfContained);
        }

        var latestVersion = latestRecord.Version!.Trim().TrimStart('v', 'V');
        var tagName = $"v{latestVersion}";

        var selectedFile = isSelfContained
            ? (!string.IsNullOrWhiteSpace(latestRecord.StandaloneFile) ? latestRecord.StandaloneFile : latestRecord.LiteFile)
            : (!string.IsNullOrWhiteSpace(latestRecord.LiteFile) ? latestRecord.LiteFile : latestRecord.StandaloneFile);

        string? downloadUrl = null;
        if (!string.IsNullOrWhiteSpace(selectedFile))
        {
            downloadUrl = $"{baseUrl}/api/files/{encodedCollection}/{Uri.EscapeDataString(latestRecord.Id!)}/{Uri.EscapeDataString(selectedFile)}";
        }

        bool isNewer = CompareSemVer(latestVersion, currentVersion) > 0;

        return new UpdateCheckResult(
            IsUpdateAvailable: isNewer,
            CurrentVersion: currentVersion,
            LatestVersion: latestVersion,
            TagName: tagName,
            SourceName: fallbackSourceName,
            ReleaseUrl: $"{baseUrl}/_/",
            ReleaseNotes: latestRecord.Notes ?? string.Empty,
            DownloadUrl: downloadUrl,
            AssetName: selectedFile,
            AssetSizeBytes: 0,
            IsSelfContainedPackage: isSelfContained);
    }

    public static string? NormalizeHttpBaseUrl(string? rawUrl)
    {
        if (string.IsNullOrWhiteSpace(rawUrl))
        {
            return null;
        }

        var trimmed = rawUrl.Trim().TrimEnd('/');
        if (Uri.TryCreate(trimmed, UriKind.Absolute, out var uri) &&
            (string.Equals(uri.Scheme, Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase) ||
             string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase)))
        {
            return trimmed;
        }

        return null;
    }

    public async Task<string> DownloadUpdateAsync(
        UpdateCheckResult update,
        IProgress<double>? progress = null,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(update.DownloadUrl) ||
            !Uri.TryCreate(update.DownloadUrl, UriKind.Absolute, out var downloadUri) ||
            (!string.Equals(downloadUri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase) &&
             !string.Equals(downloadUri.Scheme, Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase)))
        {
            throw new InvalidOperationException(LocalizationManager.Instance.GetString("ErrInvalidDownloadUrl"));
        }

        var tempDir = Path.Combine(Path.GetTempPath(), "DeskNotice", "Updates");
        Directory.CreateDirectory(tempDir);

        var safeTag = string.Concat(update.TagName.Where(c => char.IsLetterOrDigit(c) || c is '.' or '-' or '_'));
        if (string.IsNullOrWhiteSpace(safeTag))
        {
            safeTag = "latest";
        }

        var targetExePath = Path.Combine(tempDir, $"DeskNotice_{safeTag}.exe");
        var partPath = targetExePath + ".part";

        try
        {
            using var downloadClient = new HttpClient
            {
                Timeout = TimeSpan.FromMinutes(10)
            };
            downloadClient.DefaultRequestHeaders.UserAgent.ParseAdd("DeskNotice-Updater/1.0");

            using var response = await downloadClient.GetAsync(
                downloadUri,
                HttpCompletionOption.ResponseHeadersRead,
                cancellationToken).ConfigureAwait(false);
            response.EnsureSuccessStatusCode();

            long? totalBytes = response.Content.Headers.ContentLength ?? (update.AssetSizeBytes > 0 ? update.AssetSizeBytes : null);

            await using (var contentStream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false))
            await using (var fileStream = new FileStream(partPath, FileMode.Create, FileAccess.Write, FileShare.None, 81920, useAsync: true))
            {
                var buffer = new byte[81920];
                long totalRead = 0;
                int bytesRead;

                while ((bytesRead = await contentStream.ReadAsync(buffer.AsMemory(0, buffer.Length), cancellationToken).ConfigureAwait(false)) > 0)
                {
                    await fileStream.WriteAsync(buffer.AsMemory(0, bytesRead), cancellationToken).ConfigureAwait(false);
                    totalRead += bytesRead;

                    if (totalBytes.HasValue && totalBytes.Value > 0)
                    {
                        var pct = Math.Clamp(totalRead * 100.0 / totalBytes.Value, 0, 100);
                        progress?.Report(pct);
                    }
                }
            }

            ValidateDownloadedExecutable(partPath);

            if (File.Exists(targetExePath))
            {
                File.Delete(targetExePath);
            }
            File.Move(partPath, targetExePath);
            progress?.Report(100);

            return targetExePath;
        }
        catch
        {
            TryDeleteFile(partPath);
            throw;
        }
    }

    public static void LaunchSelfReplaceAndExit(string downloadedExePath, Action exitCurrentApp)
    {
        var currentExePath = Environment.ProcessPath;
        if (string.IsNullOrWhiteSpace(currentExePath))
        {
            throw new InvalidOperationException(LocalizationManager.Instance.GetString("ErrExePathUnavailable"));
        }

        if (!File.Exists(downloadedExePath))
        {
            throw new FileNotFoundException(LocalizationManager.Instance.GetString("ErrUpdateFileMissing"), downloadedExePath);
        }

        var tempDir = Path.GetDirectoryName(downloadedExePath) ?? Path.Combine(Path.GetTempPath(), "DeskNotice", "Updates");
        Directory.CreateDirectory(tempDir);
        var scriptPath = Path.Combine(tempDir, $"apply_update_{Guid.NewGuid():N}.ps1");

        int currentPid = Environment.ProcessId;
        var escapedSrc = EscapeSingleQuotedPs(downloadedExePath);
        var escapedDst = EscapeSingleQuotedPs(currentExePath);

        var script = $@"
$ErrorActionPreference = 'Stop'
$targetPid = {currentPid}
$src = '{escapedSrc}'
$dst = '{escapedDst}'

try {{
    Wait-Process -Id $targetPid -Timeout 15 -ErrorAction SilentlyContinue
}} catch {{}}

$replaced = $false
for ($i = 0; $i -lt 30; $i++) {{
    try {{
        if (Test-Path -LiteralPath $src) {{
            Copy-Item -LiteralPath $src -Destination $dst -Force
            $replaced = $true
            break
        }}
    }} catch {{
        Start-Sleep -Milliseconds 300
    }}
}}

if ($replaced) {{
    Remove-Item -LiteralPath $src -Force -ErrorAction SilentlyContinue
    Start-Process -FilePath $dst
}}

Remove-Item -LiteralPath $PSCommandPath -Force -ErrorAction SilentlyContinue
";

        File.WriteAllText(scriptPath, script, new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));

        var psi = new ProcessStartInfo
        {
            FileName = "powershell.exe",
            Arguments = $"-NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File \"{scriptPath}\"",
            UseShellExecute = false,
            CreateNoWindow = true
        };

        Process.Start(psi);
        exitCurrentApp();
    }

    private static string EscapeSingleQuotedPs(string value) => value.Replace("'", "''");

    private static void ValidateDownloadedExecutable(string filePath)
    {
        var info = new FileInfo(filePath);
        if (!info.Exists || info.Length < 64 * 1024)
        {
            throw new InvalidOperationException(LocalizationManager.Instance.GetString("ErrInvalidFileSize"));
        }

        Span<byte> header = stackalloc byte[2];
        using var fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (fs.Read(header) != 2 || header[0] != (byte)'M' || header[1] != (byte)'Z')
        {
            throw new InvalidOperationException(LocalizationManager.Instance.GetString("ErrInvalidPeHeader"));
        }
    }

    private static void TryDeleteFile(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch
        {
            // Ignore cleanup failures.
        }
    }

    private static GitHubAssetDto? SelectMatchingAsset(GitHubAssetDto[]? assets, bool preferStandalone)
    {
        if (assets == null || assets.Length == 0)
        {
            return null;
        }

        var exeAssets = assets
            .Where(a => !string.IsNullOrWhiteSpace(a.Name) &&
                        a.Name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) &&
                        !string.IsNullOrWhiteSpace(a.BrowserDownloadUrl))
            .ToArray();

        if (exeAssets.Length == 0)
        {
            return null;
        }

        if (preferStandalone)
        {
            return exeAssets.FirstOrDefault(a => a.Name!.Contains("standalone", StringComparison.OrdinalIgnoreCase))
                ?? exeAssets[0];
        }

        return exeAssets.FirstOrDefault(a => a.Name!.Contains("lite", StringComparison.OrdinalIgnoreCase))
            ?? exeAssets.FirstOrDefault(a => !a.Name!.Contains("standalone", StringComparison.OrdinalIgnoreCase))
            ?? exeAssets[0];
    }

    public static int CompareSemVer(string? left, string? right)
    {
        var (lCore, lPre) = ParseSemVer(left);
        var (rCore, rPre) = ParseSemVer(right);

        for (int i = 0; i < 3; i++)
        {
            if (lCore[i] != rCore[i])
            {
                return lCore[i].CompareTo(rCore[i]);
            }
        }

        bool lHasPre = !string.IsNullOrEmpty(lPre);
        bool rHasPre = !string.IsNullOrEmpty(rPre);

        if (!lHasPre && !rHasPre) return 0;
        if (!lHasPre && rHasPre) return 1;
        if (lHasPre && !rHasPre) return -1;

        var lParts = lPre.Split('.');
        var rParts = rPre.Split('.');
        int max = Math.Max(lParts.Length, rParts.Length);
        for (int i = 0; i < max; i++)
        {
            if (i >= lParts.Length) return -1;
            if (i >= rParts.Length) return 1;

            bool lNum = int.TryParse(lParts[i], out int li);
            bool rNum = int.TryParse(rParts[i], out int ri);

            if (lNum && rNum)
            {
                if (li != ri) return li.CompareTo(ri);
            }
            else if (lNum != rNum)
            {
                return lNum ? -1 : 1;
            }
            else
            {
                int cmp = string.Compare(lParts[i], rParts[i], StringComparison.OrdinalIgnoreCase);
                if (cmp != 0) return cmp;
            }
        }

        return 0;
    }

    private static (int[] Core, string PreRelease) ParseSemVer(string? version)
    {
        if (string.IsNullOrWhiteSpace(version))
        {
            return (new[] { 0, 0, 0 }, string.Empty);
        }

        var trimmed = version.Trim().TrimStart('v', 'V');
        var plusIdx = trimmed.IndexOf('+');
        if (plusIdx >= 0)
        {
            trimmed = trimmed[..plusIdx];
        }

        string pre = string.Empty;
        var dashIdx = trimmed.IndexOf('-');
        if (dashIdx >= 0)
        {
            pre = trimmed[(dashIdx + 1)..];
            trimmed = trimmed[..dashIdx];
        }

        var parts = trimmed.Split('.');
        var core = new int[3];
        for (int i = 0; i < Math.Min(3, parts.Length); i++)
        {
            int.TryParse(parts[i], out core[i]);
        }

        return (core, pre);
    }

    private sealed class GitHubReleaseDto
    {
        [JsonPropertyName("tag_name")]
        public string? TagName { get; set; }

        [JsonPropertyName("html_url")]
        public string? HtmlUrl { get; set; }

        [JsonPropertyName("body")]
        public string? Body { get; set; }

        [JsonPropertyName("assets")]
        public GitHubAssetDto[]? Assets { get; set; }
    }

    private sealed class GitHubAssetDto
    {
        [JsonPropertyName("name")]
        public string? Name { get; set; }

        [JsonPropertyName("size")]
        public long Size { get; set; }

        [JsonPropertyName("browser_download_url")]
        public string? BrowserDownloadUrl { get; set; }
    }

    private sealed class PocketBaseListDto
    {
        [JsonPropertyName("items")]
        public PocketBaseReleaseItemDto[]? Items { get; set; }
    }

    private sealed class PocketBaseReleaseItemDto
    {
        [JsonPropertyName("id")]
        public string? Id { get; set; }

        [JsonPropertyName("version")]
        public string? Version { get; set; }

        [JsonPropertyName("notes")]
        public string? Notes { get; set; }

        [JsonPropertyName("standalone_file")]
        public string? StandaloneFile { get; set; }

        [JsonPropertyName("lite_file")]
        public string? LiteFile { get; set; }

        [JsonPropertyName("published")]
        public bool Published { get; set; }
    }
}
