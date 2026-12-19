using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Xml.Linq;

namespace Jellyfin.Plugin.MusicVideoFinder.Services;

/// <summary>
/// Decides where a music video goes on disk and writes its NFO metadata so Jellyfin
/// links it to the right artist, album and title.
/// </summary>
public static class MusicVideoFiles
{
    /// <summary>
    /// Builds the target path (without extension) for a track's video:
    /// <c>{output}/{Artist}/{Artist} - {Title}/{Artist} - {Title}</c>.
    /// </summary>
    /// <param name="outputFolder">Library folder.</param>
    /// <param name="track">The track.</param>
    /// <returns>Path without extension.</returns>
    public static string GetTargetPathWithoutExtension(string outputFolder, TrackInfo track)
    {
        var artist = SafeName(track.Artist);
        var baseName = SafeName($"{track.Artist} - {track.Title}");
        return Path.Combine(outputFolder, artist, baseName, baseName);
    }

    /// <summary>
    /// Returns true when a video file already exists for the target path.
    /// </summary>
    /// <param name="pathWithoutExtension">Target path without extension.</param>
    /// <returns>True when a video exists.</returns>
    public static bool VideoExists(string pathWithoutExtension)
    {
        var dir = Path.GetDirectoryName(pathWithoutExtension);
        if (dir is null || !Directory.Exists(dir))
        {
            return false;
        }

        var name = Path.GetFileName(pathWithoutExtension);
        string[] videoExtensions = [".mp4", ".mkv", ".webm", ".mov", ".m4v"];
        return Directory.EnumerateFiles(dir, name + ".*")
            .Any(f => videoExtensions.Contains(Path.GetExtension(f), StringComparer.OrdinalIgnoreCase));
    }

    /// <summary>
    /// Builds the Kodi/Jellyfin <c>musicvideo</c> NFO document.
    /// </summary>
    /// <param name="track">The track.</param>
    /// <param name="video">The downloaded video.</param>
    /// <returns>NFO XML text.</returns>
    public static string BuildNfo(TrackInfo track, VideoCandidate video)
    {
        var root = new XElement(
            "musicvideo",
            new XElement("title", track.Title),
            new XElement("artist", track.Artist));

        if (!string.IsNullOrWhiteSpace(track.Album))
        {
            root.Add(new XElement("album", track.Album));
        }

        if (track.Year is { } year)
        {
            root.Add(new XElement("year", year.ToString(CultureInfo.InvariantCulture)));
            root.Add(new XElement("premiered", year.ToString(CultureInfo.InvariantCulture) + "-01-01"));
        }

        var runtime = video.Duration ?? track.Duration;
        if (runtime is { } length)
        {
            root.Add(new XElement("runtime", Math.Max(1, (int)Math.Round(length.TotalMinutes)).ToString(CultureInfo.InvariantCulture)));
        }

        root.Add(new XElement("plot", $"Music video for \"{track.Title}\" by {track.Artist}. Source: {video.Url}"));
        root.Add(new XElement("uniqueid", new XAttribute("type", "youtube"), video.Id));
        root.Add(new XElement("trailer", video.Url));

        var doc = new XDocument(new XDeclaration("1.0", "utf-8", "yes"), root);
        var sb = new StringBuilder();
        using (var writer = new Utf8StringWriter(sb))
        {
            doc.Save(writer);
        }

        return sb.ToString();
    }

    /// <summary>
    /// Writes the NFO next to the video and renames the thumbnail to <c>poster.jpg</c>.
    /// </summary>
    /// <param name="videoPath">Path of the downloaded video.</param>
    /// <param name="track">The track.</param>
    /// <param name="video">The video.</param>
    public static void WriteSidecars(string videoPath, TrackInfo track, VideoCandidate video)
    {
        var dir = Path.GetDirectoryName(videoPath)!;
        var baseName = Path.GetFileNameWithoutExtension(videoPath);
        File.WriteAllText(Path.Combine(dir, baseName + ".nfo"), BuildNfo(track, video), new UTF8Encoding(false));

        var thumbnail = Path.Combine(dir, baseName + ".jpg");
        var poster = Path.Combine(dir, "poster.jpg");
        if (File.Exists(thumbnail) && !File.Exists(poster))
        {
            File.Move(thumbnail, poster);
        }
    }

    /// <summary>
    /// Makes a string safe to use as a file or folder name on every platform.
    /// </summary>
    /// <param name="name">Input.</param>
    /// <returns>Safe name.</returns>
    public static string SafeName(string name)
    {
        var invalid = Path.GetInvalidFileNameChars().Concat(['<', '>', ':', '"', '/', '\\', '|', '?', '*']).ToHashSet();
        var sb = new StringBuilder(name.Length);
        foreach (var ch in name)
        {
            sb.Append(invalid.Contains(ch) || char.IsControl(ch) ? '_' : ch);
        }

        var result = sb.ToString().Trim().TrimEnd('.', ' ');
        if (result.Length > 120)
        {
            result = result[..120].TrimEnd('.', ' ');
        }

        return result.Length == 0 ? "Unknown" : result;
    }

    private sealed class Utf8StringWriter(StringBuilder sb) : StringWriter(sb, CultureInfo.InvariantCulture)
    {
        public override Encoding Encoding => new UTF8Encoding(false);
    }
}
