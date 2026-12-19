using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Jellyfin.Data.Enums;
using Jellyfin.Plugin.MusicVideoFinder.Configuration;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Entities.Audio;
using MediaBrowser.Controller.Library;
using MediaBrowser.Model.Configuration;
using MediaBrowser.Model.Entities;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.MusicVideoFinder.Services;

/// <summary>
/// Summary of one run.
/// </summary>
/// <param name="TracksConsidered">Songs looked at.</param>
/// <param name="Downloaded">Videos downloaded (or that would be, in dry-run mode).</param>
/// <param name="NotFound">Songs with no acceptable video.</param>
/// <param name="Failed">Songs where search or download failed.</param>
/// <param name="Skipped">Songs skipped because they already have a video or were searched recently.</param>
public sealed record FinderRunSummary(int TracksConsidered, int Downloaded, int NotFound, int Failed, int Skipped);

/// <summary>
/// Walks the audio library, finds a music video for each song and adds it to the Music Videos library.
/// </summary>
public class MusicVideoFinderService
{
    private readonly ILibraryManager _libraryManager;
    private readonly YtDlpClient _ytDlp;
    private readonly ILogger<MusicVideoFinderService> _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="MusicVideoFinderService"/> class.
    /// </summary>
    /// <param name="libraryManager">Library manager.</param>
    /// <param name="ytDlp">yt-dlp client.</param>
    /// <param name="logger">Logger.</param>
    public MusicVideoFinderService(ILibraryManager libraryManager, YtDlpClient ytDlp, ILogger<MusicVideoFinderService> logger)
    {
        _libraryManager = libraryManager;
        _ytDlp = ytDlp;
        _logger = logger;
    }

    /// <summary>
    /// Runs the finder over the whole audio library.
    /// </summary>
    /// <param name="progress">Progress (0-100).</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Run summary.</returns>
    public async Task<FinderRunSummary> RunAsync(IProgress<double> progress, CancellationToken cancellationToken)
    {
        var plugin = Plugin.Instance ?? throw new InvalidOperationException("Plugin is not loaded.");
        var config = plugin.Configuration;

        if (string.IsNullOrWhiteSpace(config.OutputFolder))
        {
            throw new InvalidOperationException(
                "Set the music video folder in Dashboard > Plugins > Music Video Finder before running the task.");
        }

        var outputFolder = Path.GetFullPath(config.OutputFolder);
        Directory.CreateDirectory(outputFolder);

        if (!config.DryRun)
        {
            await EnsureLibraryAsync(outputFolder, config).ConfigureAwait(false);
        }

        var executable = await _ytDlp.ResolveExecutableAsync(config, plugin.DataFolderPath, cancellationToken).ConfigureAwait(false);
        _logger.LogInformation("Using yt-dlp at {Path}", executable);

        var history = SearchHistoryStore.Load(Path.Combine(plugin.DataFolderPath, "search-history.json"));
        var existingVideos = GetExistingMusicVideoKeys();
        var tracks = GetTracks();
        _logger.LogInformation(
            "Found {TrackCount} songs and {VideoCount} existing music videos",
            tracks.Count,
            existingVideos.Count);

        int downloaded = 0, notFound = 0, failed = 0, skipped = 0, considered = 0;
        var retryAfter = TimeSpan.FromDays(Math.Max(0, config.RetryNotFoundAfterDays));
        var maxDownloads = config.MaxDownloadsPerRun <= 0 ? int.MaxValue : config.MaxDownloadsPerRun;
        var delay = TimeSpan.FromSeconds(Math.Max(0, config.DelayBetweenSearchesSeconds));
        var searchedAny = false;

        for (var i = 0; i < tracks.Count; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            progress.Report(100.0 * i / Math.Max(1, tracks.Count));

            if (downloaded >= maxDownloads)
            {
                _logger.LogInformation("Reached the limit of {Max} downloads for this run", maxDownloads);
                break;
            }

            var (key, track) = tracks[i];
            considered++;

            var target = MusicVideoFiles.GetTargetPathWithoutExtension(outputFolder, track);
            if (existingVideos.Contains(key) || MusicVideoFiles.VideoExists(target)
                || !history.ShouldSearch(key, retryAfter, DateTime.UtcNow))
            {
                skipped++;
                continue;
            }

            if (searchedAny && delay > TimeSpan.Zero)
            {
                await Task.Delay(delay, cancellationToken).ConfigureAwait(false);
            }

            searchedAny = true;
            var outcome = await ProcessTrackAsync(executable, track, target, config, cancellationToken).ConfigureAwait(false);
            switch (outcome.Outcome)
            {
                case SearchOutcome.Downloaded:
                    downloaded++;
                    break;
                case SearchOutcome.NotFound:
                    notFound++;
                    break;
                default:
                    failed++;
                    break;
            }

            if (!config.DryRun)
            {
                history.Record(key, outcome);
                history.Save();
            }
        }

        if (downloaded > 0 && !config.DryRun)
        {
            _logger.LogInformation("Downloaded {Count} music videos; starting a library scan", downloaded);
            _libraryManager.QueueLibraryScan();
        }

        progress.Report(100);
        var summary = new FinderRunSummary(considered, downloaded, notFound, failed, skipped);
        _logger.LogInformation(
            "Music Video Finder finished{DryRun}: {Downloaded} downloaded, {NotFound} not found, {Failed} failed, {Skipped} skipped",
            config.DryRun ? " (dry run)" : string.Empty,
            summary.Downloaded,
            summary.NotFound,
            summary.Failed,
            summary.Skipped);
        return summary;
    }

    /// <summary>
    /// Forgets all previous searches.
    /// </summary>
    public void ClearHistory()
    {
        var plugin = Plugin.Instance ?? throw new InvalidOperationException("Plugin is not loaded.");
        var history = SearchHistoryStore.Load(Path.Combine(plugin.DataFolderPath, "search-history.json"));
        history.Clear();
        history.Save();
    }

    private async Task<SearchHistoryEntry> ProcessTrackAsync(
        string executable,
        TrackInfo track,
        string target,
        PluginConfiguration config,
        CancellationToken cancellationToken)
    {
        var query = config.SearchQueryTemplate
            .Replace("{artist}", track.Artist, StringComparison.OrdinalIgnoreCase)
            .Replace("{title}", VideoMatcher.StripDecorations(track.Title), StringComparison.OrdinalIgnoreCase)
            .Replace("{album}", track.Album ?? string.Empty, StringComparison.OrdinalIgnoreCase)
            .Trim();

        try
        {
            var candidates = await _ytDlp.SearchAsync(executable, query, config.SearchResultCount, cancellationToken).ConfigureAwait(false);
            var best = VideoMatcher.PickBest(track, candidates, config.MinimumMatchScore, config.AllowLiveVersions, config.AllowLyricVideos);

            if (best is null)
            {
                if (_logger.IsEnabled(LogLevel.Debug))
                {
                    foreach (var c in candidates)
                    {
                        var r = VideoMatcher.Score(track, c, config.AllowLiveVersions, config.AllowLyricVideos);
                        _logger.LogDebug("  [{Score}] {Title} ({Channel}): {Reason}", r.Score, c.Title, c.Channel, r.Reason);
                    }
                }

                _logger.LogInformation("No music video found for {Artist} - {Title}", track.Artist, track.Title);
                return new SearchHistoryEntry { Outcome = SearchOutcome.NotFound, SearchedAtUtc = DateTime.UtcNow };
            }

            var video = best.Candidate;
            if (config.DryRun)
            {
                _logger.LogInformation(
                    "[Dry run] Would download \"{VideoTitle}\" ({Url}) for {Artist} - {Title}, score {Score}: {Reason}",
                    video.Title,
                    video.Url,
                    track.Artist,
                    track.Title,
                    best.Score,
                    best.Reason);
                return new SearchHistoryEntry { Outcome = SearchOutcome.Downloaded, SearchedAtUtc = DateTime.UtcNow, VideoId = video.Id };
            }

            _logger.LogInformation(
                "Downloading \"{VideoTitle}\" for {Artist} - {Title} (score {Score}: {Reason})",
                video.Title,
                track.Artist,
                track.Title,
                best.Score,
                best.Reason);

            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            var file = await _ytDlp.DownloadAsync(executable, video.Url, target, config, cancellationToken).ConfigureAwait(false);
            MusicVideoFiles.WriteSidecars(file, track, video);

            return new SearchHistoryEntry
            {
                Outcome = SearchOutcome.Downloaded,
                SearchedAtUtc = DateTime.UtcNow,
                VideoId = video.Id,
                FilePath = file,
                Message = video.Title
            };
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Could not get a music video for {Artist} - {Title}", track.Artist, track.Title);
            TryCleanUpPartial(target);
            return new SearchHistoryEntry { Outcome = SearchOutcome.Failed, SearchedAtUtc = DateTime.UtcNow, Message = ex.Message };
        }
    }

    private static void TryCleanUpPartial(string target)
    {
        try
        {
            var dir = Path.GetDirectoryName(target);
            if (dir is null || !Directory.Exists(dir))
            {
                return;
            }

            foreach (var file in Directory.EnumerateFiles(dir, "*.part"))
            {
                File.Delete(file);
            }

            if (!Directory.EnumerateFileSystemEntries(dir).Any())
            {
                Directory.Delete(dir);
            }
        }
        catch (IOException)
        {
            // Best effort.
        }
        catch (UnauthorizedAccessException)
        {
            // Best effort.
        }
    }

    private List<(string Key, TrackInfo Track)> GetTracks()
    {
        var items = _libraryManager.GetItemList(new InternalItemsQuery
        {
            IncludeItemTypes = [BaseItemKind.Audio],
            Recursive = true,
            IsVirtualItem = false
        });

        var seen = new HashSet<string>(StringComparer.Ordinal);
        var result = new List<(string, TrackInfo)>();
        foreach (var item in items.OfType<Audio>())
        {
            var artist = item.AlbumArtists?.FirstOrDefault(a => !string.IsNullOrWhiteSpace(a))
                ?? item.Artists?.FirstOrDefault(a => !string.IsNullOrWhiteSpace(a));
            var title = item.Name;
            if (string.IsNullOrWhiteSpace(artist) || string.IsNullOrWhiteSpace(title)
                || artist.Equals("Various Artists", StringComparison.OrdinalIgnoreCase))
            {
                artist = item.Artists?.FirstOrDefault(a => !string.IsNullOrWhiteSpace(a));
                if (string.IsNullOrWhiteSpace(artist) || string.IsNullOrWhiteSpace(title))
                {
                    continue;
                }
            }

            var key = SearchHistoryStore.KeyFor(artist, title);
            if (!seen.Add(key))
            {
                continue;
            }

            TimeSpan? duration = item.RunTimeTicks is > 0 ? TimeSpan.FromTicks(item.RunTimeTicks.Value) : null;
            result.Add((key, new TrackInfo(artist.Trim(), title.Trim(), item.Album, item.ProductionYear, duration)));
        }

        return result;
    }

    private HashSet<string> GetExistingMusicVideoKeys()
    {
        var videos = _libraryManager.GetItemList(new InternalItemsQuery
        {
            IncludeItemTypes = [BaseItemKind.MusicVideo],
            Recursive = true,
            IsVirtualItem = false
        });

        var keys = new HashSet<string>(StringComparer.Ordinal);
        foreach (var video in videos.OfType<MusicVideo>())
        {
            foreach (var artist in video.Artists ?? [])
            {
                if (!string.IsNullOrWhiteSpace(artist) && !string.IsNullOrWhiteSpace(video.Name))
                {
                    keys.Add(SearchHistoryStore.KeyFor(artist, video.Name));
                }
            }
        }

        return keys;
    }

    private async Task EnsureLibraryAsync(string outputFolder, PluginConfiguration config)
    {
        var folders = _libraryManager.GetVirtualFolders();
        var containing = folders.FirstOrDefault(f => (f.Locations ?? []).Any(l => IsSameOrParent(l, outputFolder)));
        if (containing is not null)
        {
            if (containing.CollectionType != CollectionTypeOptions.musicvideos)
            {
                _logger.LogWarning(
                    "The music video folder {Folder} is inside the library \"{Library}\", which is not a Music Videos library. Videos may not show up correctly.",
                    outputFolder,
                    containing.Name);
            }

            return;
        }

        if (!config.CreateLibraryIfMissing)
        {
            _logger.LogWarning(
                "No library contains {Folder}. Add it to a Music Videos library so the downloaded videos appear in Jellyfin.",
                outputFolder);
            return;
        }

        var name = string.IsNullOrWhiteSpace(config.LibraryName) ? "Music Videos" : config.LibraryName.Trim();
        _logger.LogInformation("Creating the Music Videos library \"{Name}\" for {Folder}", name, outputFolder);
        var options = new LibraryOptions
        {
            PathInfos = [new MediaPathInfo(outputFolder)],
            EnableRealtimeMonitor = true
        };
        await _libraryManager.AddVirtualFolder(name, CollectionTypeOptions.musicvideos, options, refreshLibrary: false).ConfigureAwait(false);
    }

    private static bool IsSameOrParent(string libraryPath, string folder)
    {
        var lib = Path.TrimEndingDirectorySeparator(Path.GetFullPath(libraryPath));
        var target = Path.TrimEndingDirectorySeparator(folder);
        var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        return target.Equals(lib, comparison)
            || target.StartsWith(lib + Path.DirectorySeparatorChar, comparison);
    }
}
