using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace Jellyfin.Plugin.MusicVideoFinder.Services;

/// <summary>
/// A song from the audio library that we want a video for.
/// </summary>
/// <param name="Artist">Primary artist.</param>
/// <param name="Title">Track title.</param>
/// <param name="Album">Album name, if known.</param>
/// <param name="Year">Release year, if known.</param>
/// <param name="Duration">Track duration, if known.</param>
public sealed record TrackInfo(string Artist, string Title, string? Album, int? Year, TimeSpan? Duration);

/// <summary>
/// One search result returned by yt-dlp.
/// </summary>
/// <param name="Id">Video id.</param>
/// <param name="Title">Video title.</param>
/// <param name="Channel">Uploader / channel name.</param>
/// <param name="Url">Watch URL.</param>
/// <param name="Duration">Video duration, if known.</param>
/// <param name="ViewCount">View count, if known.</param>
public sealed record VideoCandidate(string Id, string Title, string Channel, string Url, TimeSpan? Duration, long? ViewCount);

/// <summary>
/// The outcome of scoring one candidate.
/// </summary>
/// <param name="Candidate">The candidate.</param>
/// <param name="Score">Score from 0 to 100; 0 means rejected.</param>
/// <param name="Reason">Why it scored this way.</param>
public sealed record MatchResult(VideoCandidate Candidate, int Score, string Reason);

/// <summary>
/// Scores search results against a track so that only the real music video is downloaded.
/// Pure logic with no I/O, so it can be unit tested.
/// </summary>
public static partial class VideoMatcher
{
    // Words that indicate the result is not the music video, unless the track title itself contains them.
    private static readonly string[] AlwaysRejectedWords =
    [
        "karaoke", "cover", "reaction", "reacts", "tutorial", "lesson", "how to play", "instrumental",
        "nightcore", "slowed", "sped up", "8d", "reverb", "bass boosted", "remix", "mashup", "drum cover",
        "guitar cover", "piano cover", "fan made", "fanmade", "amv", "edit audio", "1 hour", "10 hours",
        "full album", "playlist", "interview", "behind the scenes", "making of", "teaser", "trailer",
        "official audio", "audio only", "visualizer", "visualiser"
    ];

    private static readonly string[] LiveWords = ["live", "concert", "tour", "session", "acoustic", "unplugged"];

    private static readonly string[] LyricWords = ["lyric", "lyrics", "letra", "paroles"];

    /// <summary>
    /// Picks the best candidate for a track, or null when nothing reaches <paramref name="minimumScore"/>.
    /// </summary>
    /// <param name="track">The track.</param>
    /// <param name="candidates">Search results.</param>
    /// <param name="minimumScore">Minimum score to accept.</param>
    /// <param name="allowLive">Whether live versions are acceptable.</param>
    /// <param name="allowLyricVideos">Whether lyric videos are acceptable.</param>
    /// <returns>The best match, or null.</returns>
    public static MatchResult? PickBest(
        TrackInfo track,
        IEnumerable<VideoCandidate> candidates,
        int minimumScore,
        bool allowLive,
        bool allowLyricVideos)
    {
        return candidates
            .Select(c => Score(track, c, allowLive, allowLyricVideos))
            .Where(r => r.Score >= minimumScore && r.Score > 0)
            .OrderByDescending(r => r.Score)
            .ThenByDescending(r => r.Candidate.ViewCount ?? 0)
            .FirstOrDefault();
    }

    /// <summary>
    /// Scores one candidate.
    /// </summary>
    /// <param name="track">The track.</param>
    /// <param name="candidate">The candidate.</param>
    /// <param name="allowLive">Whether live versions are acceptable.</param>
    /// <param name="allowLyricVideos">Whether lyric videos are acceptable.</param>
    /// <returns>The score and reason.</returns>
    public static MatchResult Score(TrackInfo track, VideoCandidate candidate, bool allowLive, bool allowLyricVideos)
    {
        var videoTitle = Normalize(candidate.Title);
        var channel = Normalize(candidate.Channel);
        var trackTitle = Normalize(StripDecorations(track.Title));
        var trackTitleFull = Normalize(track.Title);
        var artist = Normalize(track.Artist);

        // Auto-generated "Artist - Topic" channels only host the album audio with a still image.
        if (candidate.Channel.EndsWith(" - Topic", StringComparison.OrdinalIgnoreCase))
        {
            return Reject(candidate, "auto-generated audio-only channel");
        }

        if (trackTitle.Length == 0 || artist.Length == 0)
        {
            return Reject(candidate, "track has no usable artist or title");
        }

        // The video must actually be this song.
        var titleCoverage = TokenCoverage(trackTitle, videoTitle);
        if (titleCoverage < 0.8)
        {
            return Reject(candidate, $"title words missing ({titleCoverage:P0} found)");
        }

        // ...by this artist.
        var artistInTitle = ContainsPhrase(videoTitle, artist);
        var artistIsChannel = IsArtistChannel(channel, artist);
        if (!artistInTitle && !artistIsChannel && TokenCoverage(artist, videoTitle + " " + channel) < 0.99)
        {
            return Reject(candidate, "artist not mentioned in title or channel");
        }

        foreach (var word in AlwaysRejectedWords)
        {
            if (ContainsPhrase(videoTitle, word) && !ContainsPhrase(trackTitleFull, word))
            {
                return Reject(candidate, $"title contains \"{word}\"");
            }
        }

        var isLive = LiveWords.Any(w => ContainsPhrase(videoTitle, w) && !ContainsPhrase(trackTitleFull, w));
        if (isLive && !allowLive)
        {
            return Reject(candidate, "live version");
        }

        var isLyric = LyricWords.Any(w => ContainsPhrase(videoTitle, w) && !ContainsPhrase(trackTitleFull, w));
        if (isLyric && !allowLyricVideos)
        {
            return Reject(candidate, "lyric video");
        }

        if (candidate.Duration is { } videoLength)
        {
            if (videoLength < TimeSpan.FromSeconds(45) || videoLength > TimeSpan.FromMinutes(20))
            {
                return Reject(candidate, $"implausible length {videoLength:mm\\:ss}");
            }

            if (track.Duration is { TotalSeconds: > 0 } trackLength)
            {
                // Music videos often add an intro or outro, rarely cut the song much.
                var ratio = videoLength.TotalSeconds / trackLength.TotalSeconds;
                if (ratio < 0.8 || ratio > 1.8)
                {
                    return Reject(candidate, $"length {videoLength:mm\\:ss} far from track {trackLength:mm\\:ss}");
                }
            }
        }

        var score = 40;
        var reasons = new List<string> { "title and artist match" };

        if (ContainsPhrase(videoTitle, "official music video") || ContainsPhrase(videoTitle, "official video"))
        {
            score += 30;
            reasons.Add("marked official video");
        }
        else if (ContainsPhrase(videoTitle, "music video") || ContainsPhrase(videoTitle, "mv"))
        {
            score += 15;
            reasons.Add("marked music video");
        }
        else if (ContainsPhrase(videoTitle, "official"))
        {
            score += 10;
            reasons.Add("marked official");
        }

        if (channel.EndsWith("vevo", StringComparison.Ordinal))
        {
            score += 20;
            reasons.Add("VEVO channel");
        }
        else if (artistIsChannel)
        {
            score += 15;
            reasons.Add("artist's own channel");
        }

        if (track.Duration is { TotalSeconds: > 0 } trackDuration && candidate.Duration is { } duration)
        {
            var diff = Math.Abs(duration.TotalSeconds - trackDuration.TotalSeconds);
            if (diff <= 15)
            {
                score += 10;
                reasons.Add("length matches");
            }
            else if (diff <= 60)
            {
                score += 5;
            }
        }

        if (candidate.ViewCount is > 1_000_000)
        {
            score += 5;
        }

        if (isLive)
        {
            score -= 15;
            reasons.Add("live");
        }

        if (isLyric)
        {
            score -= 20;
            reasons.Add("lyric video");
        }

        return new MatchResult(candidate, Math.Clamp(score, 0, 100), string.Join(", ", reasons));
    }

    /// <summary>
    /// Lower-cases, removes accents and punctuation, and collapses whitespace.
    /// </summary>
    /// <param name="value">Input text.</param>
    /// <returns>Normalized text.</returns>
    public static string Normalize(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return string.Empty;
        }

        var decomposed = value.Replace("&", " and ", StringComparison.Ordinal).Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder(decomposed.Length);
        foreach (var ch in decomposed)
        {
            var category = CharUnicodeInfo.GetUnicodeCategory(ch);
            if (category == UnicodeCategory.NonSpacingMark)
            {
                continue;
            }

            sb.Append(char.IsLetterOrDigit(ch) ? char.ToLowerInvariant(ch) : ' ');
        }

        return WhitespaceRegex().Replace(sb.ToString(), " ").Trim();
    }

    /// <summary>
    /// Removes "(feat. X)", "[Remastered 2011]" and similar decorations from a track title.
    /// </summary>
    /// <param name="title">Track title.</param>
    /// <returns>The bare title.</returns>
    public static string StripDecorations(string title)
    {
        var stripped = DecorationRegex().Replace(title, " ");
        stripped = FeatRegex().Replace(stripped, " ");
        stripped = RemasterSuffixRegex().Replace(stripped, " ");
        stripped = stripped.Trim();
        return stripped.Length == 0 ? title : stripped;
    }

    private static bool IsArtistChannel(string channel, string artist)
    {
        if (channel.Length == 0)
        {
            return false;
        }

        var compactChannel = channel.Replace(" ", string.Empty, StringComparison.Ordinal);
        var compactArtist = artist.Replace(" ", string.Empty, StringComparison.Ordinal);
        if (compactChannel == compactArtist
            || compactChannel == compactArtist + "vevo"
            || compactChannel == compactArtist + "official"
            || compactChannel == "the" + compactArtist
            || compactChannel == compactArtist + "music")
        {
            return true;
        }

        return compactChannel.StartsWith(compactArtist, StringComparison.Ordinal) && compactArtist.Length >= 4;
    }

    private static double TokenCoverage(string needle, string haystack)
    {
        var needleTokens = needle.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (needleTokens.Length == 0)
        {
            return 0;
        }

        var haystackTokens = new HashSet<string>(haystack.Split(' ', StringSplitOptions.RemoveEmptyEntries), StringComparer.Ordinal);
        var found = needleTokens.Count(haystackTokens.Contains);
        return (double)found / needleTokens.Length;
    }

    private static bool ContainsPhrase(string normalizedText, string phrase)
    {
        var normalizedPhrase = Normalize(phrase);
        if (normalizedPhrase.Length == 0)
        {
            return false;
        }

        return (" " + normalizedText + " ").Contains(" " + normalizedPhrase + " ", StringComparison.Ordinal);
    }

    private static MatchResult Reject(VideoCandidate candidate, string reason) => new(candidate, 0, reason);

    [GeneratedRegex(@"\s+")]
    private static partial Regex WhitespaceRegex();

    [GeneratedRegex(@"[\(\[][^\)\]]*(feat|ft\.|with |remaster|version|edit|mono|stereo|explicit|clean|bonus|deluxe|single)[^\)\]]*[\)\]]", RegexOptions.IgnoreCase)]
    private static partial Regex DecorationRegex();

    [GeneratedRegex(@"\s(feat\.?|ft\.?|featuring)\s.*$", RegexOptions.IgnoreCase)]
    private static partial Regex FeatRegex();

    [GeneratedRegex(@"\s-\s.*(remaster|version|edit|mix|mono|stereo).*$", RegexOptions.IgnoreCase)]
    private static partial Regex RemasterSuffixRegex();
}
