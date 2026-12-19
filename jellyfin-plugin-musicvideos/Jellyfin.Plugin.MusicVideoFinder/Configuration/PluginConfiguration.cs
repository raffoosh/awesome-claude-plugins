using MediaBrowser.Model.Plugins;

namespace Jellyfin.Plugin.MusicVideoFinder.Configuration;

/// <summary>
/// User-editable settings for the Music Video Finder plugin.
/// </summary>
public class PluginConfiguration : BasePluginConfiguration
{
    /// <summary>
    /// Gets or sets the folder that downloaded music videos are written to.
    /// This folder should belong to a library with the "Music Videos" content type.
    /// </summary>
    public string OutputFolder { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets a value indicating whether a "Music Videos" library should be created
    /// for <see cref="OutputFolder"/> when no library contains it yet.
    /// </summary>
    public bool CreateLibraryIfMissing { get; set; } = true;

    /// <summary>
    /// Gets or sets the name used when the plugin creates the Music Videos library.
    /// </summary>
    public string LibraryName { get; set; } = "Music Videos";

    /// <summary>
    /// Gets or sets the path to the yt-dlp executable. Leave empty to use the managed copy or the one on PATH.
    /// </summary>
    public string YtDlpPath { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets a value indicating whether the plugin may download and update its own copy of yt-dlp
    /// when none is configured or found on PATH.
    /// </summary>
    public bool ManageYtDlp { get; set; } = true;

    /// <summary>
    /// Gets or sets the search query template. Placeholders: {artist}, {title}, {album}.
    /// </summary>
    public string SearchQueryTemplate { get; set; } = "{artist} - {title} official music video";

    /// <summary>
    /// Gets or sets how many search results are evaluated per track.
    /// </summary>
    public int SearchResultCount { get; set; } = 8;

    /// <summary>
    /// Gets or sets the minimum match score (0-100) a result needs to be downloaded.
    /// </summary>
    public int MinimumMatchScore { get; set; } = 60;

    /// <summary>
    /// Gets or sets the maximum number of videos downloaded per task run (0 = unlimited).
    /// </summary>
    public int MaxDownloadsPerRun { get; set; } = 25;

    /// <summary>
    /// Gets or sets the maximum video height to download (e.g. 720, 1080, 2160).
    /// </summary>
    public int MaxVideoHeight { get; set; } = 1080;

    /// <summary>
    /// Gets or sets the pause between searches in seconds, to stay polite to the video site.
    /// </summary>
    public int DelayBetweenSearchesSeconds { get; set; } = 3;

    /// <summary>
    /// Gets or sets a value indicating whether live performances may be matched.
    /// </summary>
    public bool AllowLiveVersions { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether lyric videos may be matched when no official video exists.
    /// </summary>
    public bool AllowLyricVideos { get; set; }

    /// <summary>
    /// Gets or sets the number of days before a track with no match is searched again.
    /// </summary>
    public int RetryNotFoundAfterDays { get; set; } = 30;

    /// <summary>
    /// Gets or sets a value indicating whether the task only logs what it would download.
    /// </summary>
    public bool DryRun { get; set; }

    /// <summary>
    /// Gets or sets additional arguments passed to yt-dlp when downloading (space separated).
    /// </summary>
    public string ExtraYtDlpArguments { get; set; } = string.Empty;
}
