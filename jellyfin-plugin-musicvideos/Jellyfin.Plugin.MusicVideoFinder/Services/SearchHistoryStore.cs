using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Jellyfin.Plugin.MusicVideoFinder.Services;

/// <summary>
/// Outcome of looking for a song's video.
/// </summary>
public enum SearchOutcome
{
    /// <summary>A video was downloaded.</summary>
    Downloaded,

    /// <summary>No acceptable video was found.</summary>
    NotFound,

    /// <summary>Searching or downloading failed.</summary>
    Failed
}

/// <summary>
/// One remembered search.
/// </summary>
public sealed class SearchHistoryEntry
{
    /// <summary>Gets or sets the outcome.</summary>
    public SearchOutcome Outcome { get; set; }

    /// <summary>Gets or sets when the search happened (UTC).</summary>
    public DateTime SearchedAtUtc { get; set; }

    /// <summary>Gets or sets the video id that was downloaded, if any.</summary>
    public string? VideoId { get; set; }

    /// <summary>Gets or sets the downloaded file, if any.</summary>
    public string? FilePath { get; set; }

    /// <summary>Gets or sets a short message.</summary>
    public string? Message { get; set; }
}

/// <summary>
/// Remembers which songs were already searched so each run only does new work.
/// Keyed by normalized "artist|title", so the same song on several albums is fetched once.
/// </summary>
public sealed class SearchHistoryStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() }
    };

    private readonly string _path;
    private readonly Dictionary<string, SearchHistoryEntry> _entries;

    private SearchHistoryStore(string path, Dictionary<string, SearchHistoryEntry> entries)
    {
        _path = path;
        _entries = entries;
    }

    /// <summary>
    /// Gets the number of remembered songs.
    /// </summary>
    public int Count => _entries.Count;

    /// <summary>
    /// Loads the store from disk, or starts empty.
    /// </summary>
    /// <param name="path">JSON file path.</param>
    /// <returns>The store.</returns>
    public static SearchHistoryStore Load(string path)
    {
        Dictionary<string, SearchHistoryEntry>? entries = null;
        if (File.Exists(path))
        {
            try
            {
                entries = JsonSerializer.Deserialize<Dictionary<string, SearchHistoryEntry>>(File.ReadAllText(path), JsonOptions);
            }
            catch (JsonException)
            {
                // Corrupt file: start again rather than failing every run.
                entries = null;
            }
        }

        return new SearchHistoryStore(path, entries ?? new Dictionary<string, SearchHistoryEntry>(StringComparer.Ordinal));
    }

    /// <summary>
    /// Builds the key for a song.
    /// </summary>
    /// <param name="artist">Artist.</param>
    /// <param name="title">Title.</param>
    /// <returns>The key.</returns>
    public static string KeyFor(string artist, string title)
        => VideoMatcher.Normalize(artist) + "|" + VideoMatcher.Normalize(VideoMatcher.StripDecorations(title));

    /// <summary>
    /// Decides whether a song should be searched (again).
    /// </summary>
    /// <param name="key">Song key.</param>
    /// <param name="retryNotFoundAfter">How long to wait before retrying songs with no match.</param>
    /// <param name="nowUtc">Current time.</param>
    /// <returns>True when the song should be searched.</returns>
    public bool ShouldSearch(string key, TimeSpan retryNotFoundAfter, DateTime nowUtc)
    {
        if (!_entries.TryGetValue(key, out var entry))
        {
            return true;
        }

        return entry.Outcome switch
        {
            // If you delete a downloaded video, it stays deleted: we don't fetch it again.
            SearchOutcome.Downloaded => false,
            SearchOutcome.NotFound => nowUtc - entry.SearchedAtUtc >= retryNotFoundAfter,
            SearchOutcome.Failed => nowUtc - entry.SearchedAtUtc >= TimeSpan.FromDays(1),
            _ => true
        };
    }

    /// <summary>
    /// Records a result.
    /// </summary>
    /// <param name="key">Song key.</param>
    /// <param name="entry">The entry.</param>
    public void Record(string key, SearchHistoryEntry entry) => _entries[key] = entry;

    /// <summary>
    /// Forgets everything, so the next run searches every song again.
    /// </summary>
    public void Clear() => _entries.Clear();

    /// <summary>
    /// Writes the store to disk.
    /// </summary>
    public void Save()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
        var temp = _path + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(_entries, JsonOptions));
        File.Move(temp, _path, overwrite: true);
    }
}
