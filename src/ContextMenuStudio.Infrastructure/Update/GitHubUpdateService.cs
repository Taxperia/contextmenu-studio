using System.IO;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.Json;
using ContextMenuStudio.Core;
using ContextMenuStudio.Core.Abstractions;
using ContextMenuStudio.Core.Models;
using Microsoft.Extensions.Logging;

namespace ContextMenuStudio.Infrastructure.Update;

/// <summary>
/// Checks GitHub Releases for new versions, downloads assets and verifies them with
/// SHA-256 digests. Fully offline capable: failures are returned, never crash the app.
/// </summary>
public sealed class GitHubUpdateService : IUpdateService
{
    private readonly HttpClient _http;
    private readonly IEnvironmentInfo _environment;
    private readonly ILogger<GitHubUpdateService>? _logger;

    public GitHubUpdateService(IEnvironmentInfo environment, ILogger<GitHubUpdateService>? logger = null)
    {
        _environment = environment;
        _logger = logger;
        _http = new HttpClient();
        _http.DefaultRequestHeaders.UserAgent.ParseAdd("ContextMenuStudio-Update/" + environment.AppVersion);
        _http.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
        _http.Timeout = TimeSpan.FromSeconds(30);
    }

    public async Task<UpdateCheckResult> CheckForUpdatesAsync(CancellationToken cancellation = default)
    {
        try
        {
            using var response = await _http.GetAsync(AppMetadata.ReleasesApiUrl + "?per_page=10", cancellation);
            if (!response.IsSuccessStatusCode)
            {
                return new UpdateCheckResult
                {
                    Success = false,
                    ErrorMessage = $"GitHub returned {(int)response.StatusCode}.",
                    CurrentVersion = _environment.AppVersion,
                };
            }

            var json = await response.Content.ReadAsStringAsync(cancellation);
            var releases = JsonSerializer.Deserialize<List<GitHubRelease>>(json, UpdateJson.Options);
            if (releases is null || releases.Count == 0)
            {
                return new UpdateCheckResult { Success = true, UpdateAvailable = false, CurrentVersion = _environment.AppVersion };
            }

            var channel = CurrentChannel();
            var latest = releases
                .FirstOrDefault(r => !r.Draft && (channel == UpdateChannel.Beta || !r.PreRelease));
            if (latest is null)
            {
                return new UpdateCheckResult { Success = true, UpdateAvailable = false, CurrentVersion = _environment.AppVersion };
            }

            var latestVersion = NormalizeVersion(latest.TagName);
            var current = new Version(_environment.AppVersion);
            var available = latestVersion > current;

            var installer = latest.Assets?.FirstOrDefault(a =>
                a.Name?.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) == true)
                ?? latest.Assets?.FirstOrDefault(a =>
                    a.Name?.EndsWith(".msi", StringComparison.OrdinalIgnoreCase) == true);
            var digest = installer?.Digest;
            const string digestPrefix = "sha256:";
            var sha256 = digest is { Length: 71 } && digest.StartsWith(digestPrefix, StringComparison.OrdinalIgnoreCase)
                ? digest[digestPrefix.Length..]
                : null;

            return new UpdateCheckResult
            {
                Success = true,
                UpdateAvailable = available,
                CurrentVersion = _environment.AppVersion,
                Latest = new UpdateInfo
                {
                    Version = latestVersion.ToString(),
                    TagName = latest.TagName ?? string.Empty,
                    Title = latest.Name ?? latest.TagName ?? string.Empty,
                    ReleaseNotes = latest.Body ?? string.Empty,
                    IsPrerelease = latest.PreRelease,
                    PublishedUtc = latest.PublishedAt?.ToUniversalTime() ?? DateTime.UtcNow,
                    InstallerUrl = installer?.BrowserDownloadUrl,
                    InstallerSha256 = sha256,
                    InstallerSizeBytes = installer?.Size ?? 0,
                    HtmlUrl = latest.HtmlUrl ?? AppMetadata.RepositoryUrl + "/releases",
                },
            };
        }
        catch (HttpRequestException ex)
        {
            _logger?.LogWarning(ex, "Update check failed");
            return new UpdateCheckResult { Success = false, ErrorMessage = ex.Message, CurrentVersion = _environment.AppVersion };
        }
        catch (TaskCanceledException) when (!cancellation.IsCancellationRequested)
        {
            return new UpdateCheckResult { Success = false, ErrorMessage = "The update check timed out.", CurrentVersion = _environment.AppVersion };
        }
    }

    public async Task<OperationResult<string>> DownloadAsync(
        UpdateInfo update, IProgress<(long received, long total)> progress, CancellationToken cancellation = default)
    {
        if (update.InstallerUrl is null)
        {
            return OperationResult<string>.Fail(ResultErrorCode.Unsupported, "The release has no downloadable installer.");
        }

        if (update.InstallerSha256 is not { Length: 64 } || !update.InstallerSha256.All(Uri.IsHexDigit))
        {
            return OperationResult<string>.Fail(ResultErrorCode.VerificationFailed,
                "GitHub did not provide a valid SHA-256 digest for the installer.");
        }

        try
        {
            var targetFile = Path.Combine(Path.GetTempPath(),
                "ContextMenuStudio-" + (update.TagName?.TrimStart('v') ?? "update") + Path.GetExtension(update.InstallerUrl));

            using var response = await _http.GetAsync(update.InstallerUrl, HttpCompletionOption.ResponseHeadersRead, cancellation);
            response.EnsureSuccessStatusCode();

            var total = response.Content.Headers.ContentLength ?? -1;
            await using var source = await response.Content.ReadAsStreamAsync(cancellation);
            await using var target = File.Create(targetFile);

            var buffer = new byte[81920];
            long received = 0;
            int read;
            while ((read = await source.ReadAsync(buffer, cancellation)) > 0)
            {
                await target.WriteAsync(buffer.AsMemory(0, read), cancellation);
                received += read;
                progress.Report((received, total));
            }

            var sha256 = await ComputeSha256Async(targetFile, cancellation);
            if (!sha256.Equals(update.InstallerSha256, StringComparison.OrdinalIgnoreCase))
            {
                File.Delete(targetFile);
                return OperationResult<string>.Fail(ResultErrorCode.VerificationFailed,
                    "The downloaded file failed the integrity check.");
            }

            return OperationResult<string>.Ok(targetFile);
        }
        catch (HttpRequestException ex)
        {
            _logger?.LogWarning(ex, "Update download failed");
            return OperationResult<string>.Fail(ResultErrorCode.NetworkError, "The download failed.", ex.Message);
        }
        catch (IOException ex)
        {
            return OperationResult<string>.Fail(ResultErrorCode.OperationFailed, "The download could not be written.", ex.Message);
        }
    }

    public async Task<IReadOnlyList<UpdateInfo>> GetRecentReleasesAsync(int count, CancellationToken cancellation = default)
    {
        try
        {
            using var response = await _http.GetAsync($"{AppMetadata.ReleasesApiUrl}?per_page={count}", cancellation);
            if (!response.IsSuccessStatusCode)
            {
                return Array.Empty<UpdateInfo>();
            }

            var json = await response.Content.ReadAsStringAsync(cancellation);
            var releases = JsonSerializer.Deserialize<List<GitHubRelease>>(json, UpdateJson.Options) ?? new();
            return releases.Where(r => !r.Draft).Select(r => new UpdateInfo
            {
                Version = NormalizeVersion(r.TagName).ToString(),
                TagName = r.TagName ?? string.Empty,
                Title = r.Name ?? r.TagName ?? string.Empty,
                ReleaseNotes = r.Body ?? string.Empty,
                IsPrerelease = r.PreRelease,
                PublishedUtc = r.PublishedAt?.ToUniversalTime() ?? DateTime.UtcNow,
                HtmlUrl = r.HtmlUrl ?? string.Empty,
            }).ToList();
        }
        catch (HttpRequestException)
        {
            return Array.Empty<UpdateInfo>();
        }
    }

    /// <summary>Set by the app so the configured update channel (stable/beta) is respected.</summary>
    public Func<UpdateChannel>? ChannelProvider { get; set; }

    private UpdateChannel CurrentChannel() => ChannelProvider?.Invoke() ?? UpdateChannel.Stable;

    private static Version NormalizeVersion(string? tag)
    {
        var text = tag?.TrimStart('v', 'V') ?? "0.0.0";
        var dash = text.IndexOf('-');
        if (dash > 0)
        {
            text = text[..dash];
        }

        return Version.TryParse(text, out var version) ? version : new Version(0, 0, 0);
    }

    private static async Task<string> ComputeSha256Async(string file, CancellationToken cancellation)
    {
        await using var stream = File.OpenRead(file);
        var hash = await SHA256.HashDataAsync(stream, cancellation);
        return Convert.ToHexString(hash);
    }

    private sealed class GitHubRelease
    {
        public string? TagName { get; set; }
        public string? Name { get; set; }
        public string? Body { get; set; }
        public bool Draft { get; set; }
        public bool PreRelease { get; set; }
        public DateTime? PublishedAt { get; set; }
        public string? HtmlUrl { get; set; }
        public List<GitHubAsset>? Assets { get; set; }
    }

    private sealed class GitHubAsset
    {
        public string? Name { get; set; }
        public long Size { get; set; }
        public string? BrowserDownloadUrl { get; set; }
        public string? Digest { get; set; }
    }
}

internal static class UpdateJson
{
    public static readonly JsonSerializerOptions Options = new()
    {
        PropertyNameCaseInsensitive = true,
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
    };
}
