using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Reflection;
using System.Text.Json;

namespace NexusTerm.Presentation.Services;

public sealed class UpdateInfo
{
    public required Version LatestVersion { get; init; }
    public required string DownloadUrl { get; init; }
    public string ReleaseNotes { get; init; } = string.Empty;
}

public static class UpdateService
{
#pragma warning disable S1075
    private const string LatestReleaseApiUrl = "https://api.github.com/repos/kaddirov/NexusTerm/releases/latest";
#pragma warning restore S1075

    private static readonly HttpClient SharedHttpClient = CreateHttpClient();

    public static Version CurrentVersion =>
        Assembly.GetExecutingAssembly().GetName().Version ?? new Version(0, 0, 0);

    public static string CurrentVersionText =>
        $"{CurrentVersion.Major}.{CurrentVersion.Minor}.{Math.Max(0, CurrentVersion.Build)}";

    public static string StatusBarVersionText => $"NexusTerm V{CurrentVersionText}";

    private static HttpClient CreateHttpClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromMinutes(10) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd($"NexusTerm-Updater/{CurrentVersionText}");
        return client;
    }

    public static UpdateInfo? LatestUpdate { get; private set; }

    public static string FormatVersion(Version version) =>
        version.Build >= 0 ? version.ToString(3) : version.ToString(2);

    public static (double Percent, bool IsIndeterminate, string Label) FormatProgress(long bytesRead, long? totalBytes)
    {
        double readMb = bytesRead / (1024.0 * 1024.0);
        if (totalBytes is > 0)
        {
            double totalMb = totalBytes.Value / (1024.0 * 1024.0);
            double percent = (double)bytesRead / totalBytes.Value * 100.0;
            return (percent, false, $"{readMb:F1} / {totalMb:F1} Mo ({percent:F0} %)");
        }
        return (0, true, $"{readMb:F1} Mo téléchargés...");
    }

    private static bool TryParseReleaseVersion(string tagName, out Version version)
    {
        string normalized = tagName.TrimStart('v', 'V').Split('-')[0];
        return Version.TryParse(normalized, out version!);
    }

    public static async Task<UpdateInfo?> CheckForUpdateAsync()
    {
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        using var response = await SharedHttpClient.GetAsync(LatestReleaseApiUrl, cts.Token);
        if (!response.IsSuccessStatusCode)
        {
            return null;
        }

        using var stream = await response.Content.ReadAsStreamAsync();
        using var doc = await JsonDocument.ParseAsync(stream);
        var root = doc.RootElement;

        string? tagName = root.TryGetProperty("tag_name", out var tagProp) ? tagProp.GetString() : null;
        if (string.IsNullOrWhiteSpace(tagName))
        {
            return null;
        }

        if (!TryParseReleaseVersion(tagName, out var latestVersion))
        {
            return null;
        }

        if (latestVersion <= CurrentVersion)
        {
            return null;
        }

        string? downloadUrl = null;
        if (root.TryGetProperty("assets", out var assets) && assets.ValueKind == JsonValueKind.Array)
        {
            foreach (var asset in assets.EnumerateArray())
            {
                string? url = asset.TryGetProperty("browser_download_url", out var urlProp) ? urlProp.GetString() : null;
                if (!string.IsNullOrEmpty(url) && url.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                {
                    downloadUrl = url;
                    break;
                }
            }
        }

        if (string.IsNullOrEmpty(downloadUrl))
        {
            return null;
        }

        string notes = root.TryGetProperty("body", out var bodyProp) ? (bodyProp.GetString() ?? string.Empty) : string.Empty;

        LatestUpdate = new UpdateInfo
        {
            LatestVersion = latestVersion,
            DownloadUrl = downloadUrl,
            ReleaseNotes = notes
        };
        return LatestUpdate;
    }

    public static async Task DownloadAndInstallAsync(string downloadUrl, IProgress<(long BytesRead, long? TotalBytes)>? progress = null)
    {
        string tempSetupPath = Path.Combine(Path.GetTempPath(), "NexusTerm_Setup_Update.exe");

        using var response = await SharedHttpClient.GetAsync(downloadUrl, HttpCompletionOption.ResponseHeadersRead);
        response.EnsureSuccessStatusCode();
        long? totalBytes = response.Content.Headers.ContentLength;

        await using (var remoteStream = await response.Content.ReadAsStreamAsync())
        await using (var localFile = File.Create(tempSetupPath))
        {
            var buffer = new byte[81920];
            long totalRead = 0;
            int read;
            while ((read = await remoteStream.ReadAsync(buffer)) > 0)
            {
                await localFile.WriteAsync(buffer.AsMemory(0, read));
                totalRead += read;
                progress?.Report((totalRead, totalBytes));
            }
        }

        Process.Start(new ProcessStartInfo(tempSetupPath, "/SILENT /CLOSEAPPLICATIONS")
        {
            UseShellExecute = true
        });

        System.Windows.Application.Current.Shutdown();
    }
}
