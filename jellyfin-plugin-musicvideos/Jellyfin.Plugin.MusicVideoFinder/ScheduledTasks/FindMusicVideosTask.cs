using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Jellyfin.Plugin.MusicVideoFinder.Services;
using MediaBrowser.Model.Tasks;

namespace Jellyfin.Plugin.MusicVideoFinder.ScheduledTasks;

/// <summary>
/// Scheduled task that finds and downloads music videos for songs in the library.
/// Shows up in Dashboard &gt; Scheduled Tasks &gt; Music Video Finder.
/// </summary>
public class FindMusicVideosTask : IScheduledTask
{
    private readonly MusicVideoFinderService _service;

    /// <summary>
    /// Initializes a new instance of the <see cref="FindMusicVideosTask"/> class.
    /// </summary>
    /// <param name="service">Finder service.</param>
    public FindMusicVideosTask(MusicVideoFinderService service)
    {
        _service = service;
    }

    /// <inheritdoc />
    public string Name => "Find music videos";

    /// <inheritdoc />
    public string Key => "MusicVideoFinderFindVideos";

    /// <inheritdoc />
    public string Description => "Searches for official music videos of the songs in your music libraries and adds them to your Music Videos library.";

    /// <inheritdoc />
    public string Category => "Music Video Finder";

    /// <inheritdoc />
    public Task ExecuteAsync(IProgress<double> progress, CancellationToken cancellationToken)
        => _service.RunAsync(progress, cancellationToken);

    /// <inheritdoc />
    public IEnumerable<TaskTriggerInfo> GetDefaultTriggers()
    {
        // Daily at 3 AM.
        yield return new TaskTriggerInfo
        {
            Type = TaskTriggerInfoType.DailyTrigger,
            TimeOfDayTicks = TimeSpan.FromHours(3).Ticks
        };
    }
}
