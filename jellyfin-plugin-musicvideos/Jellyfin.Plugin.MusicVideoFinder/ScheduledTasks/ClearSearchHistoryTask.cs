using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Jellyfin.Plugin.MusicVideoFinder.Services;
using MediaBrowser.Model.Tasks;

namespace Jellyfin.Plugin.MusicVideoFinder.ScheduledTasks;

/// <summary>
/// Manual task that forgets previous searches so every song is searched again on the next run.
/// </summary>
public class ClearSearchHistoryTask : IScheduledTask
{
    private readonly MusicVideoFinderService _service;

    /// <summary>
    /// Initializes a new instance of the <see cref="ClearSearchHistoryTask"/> class.
    /// </summary>
    /// <param name="service">Finder service.</param>
    public ClearSearchHistoryTask(MusicVideoFinderService service)
    {
        _service = service;
    }

    /// <inheritdoc />
    public string Name => "Reset music video search history";

    /// <inheritdoc />
    public string Key => "MusicVideoFinderClearHistory";

    /// <inheritdoc />
    public string Description => "Forgets which songs were already searched, so the next run searches every song without a video again.";

    /// <inheritdoc />
    public string Category => "Music Video Finder";

    /// <inheritdoc />
    public Task ExecuteAsync(IProgress<double> progress, CancellationToken cancellationToken)
    {
        _service.ClearHistory();
        progress.Report(100);
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public IEnumerable<TaskTriggerInfo> GetDefaultTriggers() => [];
}
