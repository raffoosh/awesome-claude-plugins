using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Jellyfin.Plugin.MusicVideoFinder.Configuration;
using MediaBrowser.Controller.MediaEncoding;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.MusicVideoFinder.Services;

/// <summary>
/// Thin wrapper around the yt-dlp command line tool.
/// </summary>
public class YtDlpClient
{
    private const string ReleaseBaseUrl = "https://github.com/yt-dlp/yt-dlp/releases/latest/download/";

    private readonly ILogger<YtDlpClient> _logger;
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly IMediaEncoder _mediaEncoder;
    private readonly SemaphoreSlim _installLock = new(1, 1);
    private bool _updatedThisSession;

    /// <summary>
    /// Initializes a new instance of the <see cref="YtDlpClient"/> class.
    /// </summary>
    /// <param name="logger">Logger.</param>
    /// <param name="httpClientFactory">HTTP client factory.</param>
    /// <param name="mediaEncoder">Jellyfin's media encoder, used to find ffmpeg.</param>
    public YtDlpClient(ILogger<YtDlpClient> logger, IHttpClientFactory httpClientFactory, IMediaEncoder mediaEncoder)
    {
        _logger = logger;
        _httpClientFactory = httpClientFactory;
        _mediaEncoder = mediaEncoder;
    }

    /// <summary>
    /// Finds (and if allowed, installs or updates) a usable yt-dlp executable.
    /// </summary>
    /// <param name="config">Plugin configuration.</param>
    /// <param name="dataFolder">Plugin data folder for the managed copy.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The path to the executable.</returns>
    /// <exception cref="InvalidOperationException">When no yt-dlp can be found or installed.</exception>
    public async Task<string> ResolveExecutableAsync(PluginConfiguration config, string dataFolder, CancellationToken cancellationToken)
    {
        if (!string.IsNullOrWhiteSpace(config.YtDlpPath))
        {
            if (!File.Exists(config.YtDlpPath))
            {
                throw new InvalidOperationException($"yt-dlp was not found at the configured path \"{config.YtDlpPath}\".");
            }

            return config.YtDlpPath;
        }

        var managedPath = Path.Combine(dataFolder, OperatingSystem.IsWindows() ? "yt-dlp.exe" : "yt-dlp");
        if (File.Exists(managedPath))
        {
            if (config.ManageYtDlp)
            {
                await SelfUpdateAsync(managedPath, cancellationToken).ConfigureAwait(false);
            }

            return managedPath;
        }

        var onPath = FindOnPath(OperatingSystem.IsWindows() ? "yt-dlp.exe" : "yt-dlp");
        if (onPath is not null)
        {
            return onPath;
        }

        if (!config.ManageYtDlp)
        {
            throw new InvalidOperationException(
                "yt-dlp is not installed. Install it on the server, set its path in the plugin settings, or enable \"Manage yt-dlp automatically\".");
        }

        await InstallAsync(managedPath, cancellationToken).ConfigureAwait(false);
        return managedPath;
    }

    /// <summary>
    /// Searches for videos.
    /// </summary>
    /// <param name="executable">yt-dlp path.</param>
    /// <param name="query">Search query.</param>
    /// <param name="count">Number of results.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The search results.</returns>
    public async Task<IReadOnlyList<VideoCandidate>> SearchAsync(string executable, string query, int count, CancellationToken cancellationToken)
    {
        var args = new List<string>
        {
            "--dump-single-json",
            "--flat-playlist",
            "--skip-download",
            "--no-warnings",
            "--ignore-config",
            string.Create(CultureInfo.InvariantCulture, $"ytsearch{Math.Clamp(count, 1, 25)}:{query}")
        };

        var result = await RunAsync(executable, args, TimeSpan.FromMinutes(2), cancellationToken).ConfigureAwait(false);
        if (result.ExitCode != 0)
        {
            throw new InvalidOperationException($"yt-dlp search failed ({result.ExitCode}): {Tail(result.StdErr)}");
        }

        return ParseSearchResults(result.StdOut);
    }

    /// <summary>
    /// Downloads one video.
    /// </summary>
    /// <param name="executable">yt-dlp path.</param>
    /// <param name="url">Video URL.</param>
    /// <param name="outputPathWithoutExtension">Target path without extension.</param>
    /// <param name="config">Plugin configuration.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The path of the downloaded video file.</returns>
    public async Task<string> DownloadAsync(
        string executable,
        string url,
        string outputPathWithoutExtension,
        PluginConfiguration config,
        CancellationToken cancellationToken)
    {
        var height = Math.Clamp(config.MaxVideoHeight, 144, 4320).ToString(CultureInfo.InvariantCulture);
        var args = new List<string>
        {
            "--ignore-config",
            "--no-playlist",
            "--no-warnings",
            "--no-progress",
            "-f", $"bv*[height<={height}][ext=mp4]+ba[ext=m4a]/bv*[height<={height}]+ba/b[height<={height}]/b",
            "--merge-output-format", "mp4",
            "--write-thumbnail",
            "--convert-thumbnails", "jpg",
            "-o", outputPathWithoutExtension + ".%(ext)s",
            "--print", "after_move:filepath"
        };

        var ffmpeg = _mediaEncoder.EncoderPath;
        if (!string.IsNullOrEmpty(ffmpeg) && File.Exists(ffmpeg))
        {
            args.Add("--ffmpeg-location");
            args.Add(ffmpeg);
        }

        args.AddRange(SplitArguments(config.ExtraYtDlpArguments));
        args.Add("--");
        args.Add(url);

        var result = await RunAsync(executable, args, TimeSpan.FromMinutes(30), cancellationToken).ConfigureAwait(false);
        if (result.ExitCode != 0)
        {
            throw new InvalidOperationException($"yt-dlp download failed ({result.ExitCode}): {Tail(result.StdErr)}");
        }

        var printed = result.StdOut
            .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .LastOrDefault(File.Exists);
        if (printed is not null)
        {
            return printed;
        }

        var fallback = outputPathWithoutExtension + ".mp4";
        if (File.Exists(fallback))
        {
            return fallback;
        }

        throw new InvalidOperationException("yt-dlp finished but the downloaded file could not be found.");
    }

    /// <summary>
    /// Parses the JSON that <c>yt-dlp --dump-single-json --flat-playlist ytsearchN:...</c> prints.
    /// </summary>
    /// <param name="json">The JSON text.</param>
    /// <returns>The candidates.</returns>
    internal static IReadOnlyList<VideoCandidate> ParseSearchResults(string json)
    {
        var list = new List<VideoCandidate>();
        if (string.IsNullOrWhiteSpace(json))
        {
            return list;
        }

        using var doc = JsonDocument.Parse(json);
        if (!doc.RootElement.TryGetProperty("entries", out var entries) || entries.ValueKind != JsonValueKind.Array)
        {
            return list;
        }

        foreach (var entry in entries.EnumerateArray())
        {
            var id = GetString(entry, "id");
            var title = GetString(entry, "title");
            if (string.IsNullOrEmpty(id) || string.IsNullOrEmpty(title))
            {
                continue;
            }

            var channel = GetString(entry, "channel") ?? GetString(entry, "uploader") ?? string.Empty;
            var url = GetString(entry, "webpage_url") ?? GetString(entry, "url") ?? $"https://www.youtube.com/watch?v={id}";
            if (!url.StartsWith("http", StringComparison.OrdinalIgnoreCase))
            {
                url = $"https://www.youtube.com/watch?v={id}";
            }

            TimeSpan? duration = entry.TryGetProperty("duration", out var d) && d.ValueKind == JsonValueKind.Number
                ? TimeSpan.FromSeconds(d.GetDouble())
                : null;
            long? views = entry.TryGetProperty("view_count", out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt64(out var n)
                ? n
                : null;

            list.Add(new VideoCandidate(id, title, channel, url, duration, views));
        }

        return list;
    }

    private static string? GetString(JsonElement element, string name)
        => element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private static IEnumerable<string> SplitArguments(string? value)
        => string.IsNullOrWhiteSpace(value)
            ? []
            : value.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    private static string Tail(string text)
    {
        var trimmed = text.Trim();
        return trimmed.Length <= 500 ? trimmed : trimmed[^500..];
    }

    private static string? FindOnPath(string fileName)
    {
        var path = Environment.GetEnvironmentVariable("PATH");
        if (string.IsNullOrEmpty(path))
        {
            return null;
        }

        foreach (var dir in path.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            var candidate = Path.Combine(dir.Trim(), fileName);
            if (File.Exists(candidate))
            {
                return candidate;
            }
        }

        return null;
    }

    private static string GetReleaseAssetName()
    {
        if (OperatingSystem.IsWindows())
        {
            return "yt-dlp.exe";
        }

        if (OperatingSystem.IsMacOS())
        {
            return "yt-dlp_macos";
        }

        return RuntimeInformation.OSArchitecture switch
        {
            Architecture.Arm64 => "yt-dlp_linux_aarch64",
            Architecture.Arm => "yt-dlp_linux_armv7l",
            _ => "yt-dlp_linux"
        };
    }

    private async Task InstallAsync(string targetPath, CancellationToken cancellationToken)
    {
        await _installLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (File.Exists(targetPath))
            {
                return;
            }

            var asset = GetReleaseAssetName();
            _logger.LogInformation("Downloading yt-dlp ({Asset}) to {Path}", asset, targetPath);
            Directory.CreateDirectory(Path.GetDirectoryName(targetPath)!);

            var client = _httpClientFactory.CreateClient();
            var tempPath = targetPath + ".download";
            using (var response = await client.GetAsync(ReleaseBaseUrl + asset, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false))
            {
                response.EnsureSuccessStatusCode();
                var stream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
                await using (stream.ConfigureAwait(false))
                {
                    var file = File.Create(tempPath);
                    await using (file.ConfigureAwait(false))
                    {
                        await stream.CopyToAsync(file, cancellationToken).ConfigureAwait(false);
                    }
                }
            }

            if (!OperatingSystem.IsWindows())
            {
                File.SetUnixFileMode(
                    tempPath,
                    UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute
                    | UnixFileMode.GroupRead | UnixFileMode.GroupExecute
                    | UnixFileMode.OtherRead | UnixFileMode.OtherExecute);
            }

            File.Move(tempPath, targetPath, overwrite: true);
            _updatedThisSession = true;
        }
        finally
        {
            _installLock.Release();
        }
    }

    private async Task SelfUpdateAsync(string managedPath, CancellationToken cancellationToken)
    {
        if (_updatedThisSession)
        {
            return;
        }

        _updatedThisSession = true;
        try
        {
            var result = await RunAsync(managedPath, ["-U", "--no-warnings"], TimeSpan.FromMinutes(3), cancellationToken).ConfigureAwait(false);
            _logger.LogDebug("yt-dlp self-update: {Output}", result.StdOut.Trim());
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex, "Could not update yt-dlp; continuing with the installed version");
        }
    }

    private async Task<ProcessResult> RunAsync(string executable, IEnumerable<string> args, TimeSpan timeout, CancellationToken cancellationToken)
    {
        var psi = new ProcessStartInfo(executable)
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8
        };
        foreach (var arg in args)
        {
            psi.ArgumentList.Add(arg);
        }

        _logger.LogDebug("Running {Executable} {Arguments}", executable, string.Join(' ', psi.ArgumentList));

        using var process = new Process { StartInfo = psi };
        process.Start();

        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutCts.CancelAfter(timeout);

        var stdOutTask = process.StandardOutput.ReadToEndAsync(timeoutCts.Token);
        var stdErrTask = process.StandardError.ReadToEndAsync(timeoutCts.Token);
        try
        {
            await process.WaitForExitAsync(timeoutCts.Token).ConfigureAwait(false);
            return new ProcessResult(process.ExitCode, await stdOutTask.ConfigureAwait(false), await stdErrTask.ConfigureAwait(false));
        }
        catch (OperationCanceledException)
        {
            try
            {
                process.Kill(entireProcessTree: true);
            }
            catch (InvalidOperationException)
            {
                // Already exited.
            }

            if (cancellationToken.IsCancellationRequested)
            {
                throw;
            }

            throw new TimeoutException($"yt-dlp did not finish within {timeout.TotalMinutes:0} minutes.");
        }
    }

    private sealed record ProcessResult(int ExitCode, string StdOut, string StdErr);
}
