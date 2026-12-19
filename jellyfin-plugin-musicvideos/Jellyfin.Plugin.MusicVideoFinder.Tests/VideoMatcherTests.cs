using Jellyfin.Plugin.MusicVideoFinder.Services;
using Xunit;

namespace Jellyfin.Plugin.MusicVideoFinder.Tests;

public class VideoMatcherTests
{
    private static readonly TrackInfo Track = new("Rick Astley", "Never Gonna Give You Up", "Whenever You Need Somebody", 1987, TimeSpan.FromSeconds(213));

    private static VideoCandidate Video(string title, string channel, int seconds = 213, long views = 1_000)
        => new("id" + title.GetHashCode(), title, channel, "https://www.youtube.com/watch?v=x", TimeSpan.FromSeconds(seconds), views);

    [Fact]
    public void PicksOfficialVideoOverLyricsLiveAndTopicUploads()
    {
        var official = Video("Rick Astley - Never Gonna Give You Up (Official Music Video)", "Rick Astley", 212, 1_500_000_000);
        var candidates = new[]
        {
            Video("Rick Astley - Never Gonna Give You Up (Lyrics)", "Lyrics Channel"),
            Video("Never Gonna Give You Up", "Rick Astley - Topic"),
            Video("Rick Astley - Never Gonna Give You Up (Live at Glastonbury)", "BBC Music", 240),
            Video("Never Gonna Give You Up - Rick Astley (Piano Cover)", "PianoGuy"),
            official,
        };

        var best = VideoMatcher.PickBest(Track, candidates, 60, allowLive: false, allowLyricVideos: false);

        Assert.NotNull(best);
        Assert.Same(official, best!.Candidate);
    }

    [Theory]
    [InlineData("Rick Astley - Never Gonna Give You Up (Lyrics)", "Some Channel", "lyric")]
    [InlineData("Never Gonna Give You Up", "Rick Astley - Topic", "audio-only")]
    [InlineData("Rick Astley - Never Gonna Give You Up (Official Audio)", "Rick Astley", "official audio")]
    [InlineData("Rick Astley - Never Gonna Give You Up [Nightcore]", "Rick Astley", "nightcore")]
    [InlineData("Rick Astley - Together Forever (Official Video)", "Rick Astley", "title words")]
    [InlineData("Never Gonna Give You Up (Official Video)", "Random Uploader", "artist")]
    public void RejectsWrongKindsOfVideo(string title, string channel, string expectedReason)
    {
        var result = VideoMatcher.Score(Track, Video(title, channel), allowLive: false, allowLyricVideos: false);

        Assert.Equal(0, result.Score);
        Assert.Contains(expectedReason, result.Reason, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void RejectsVideoMuchShorterOrLongerThanTrack()
    {
        var tooLong = Video("Rick Astley - Never Gonna Give You Up (Official Video)", "Rick Astley", 213 * 3);
        Assert.Equal(0, VideoMatcher.Score(Track, tooLong, false, false).Score);
    }

    [Fact]
    public void LyricVideosAllowedWhenEnabledButRankBelowOfficial()
    {
        var lyric = Video("Rick Astley - Never Gonna Give You Up (Official Lyric Video)", "Rick Astley");
        var official = Video("Rick Astley - Never Gonna Give You Up (Official Video)", "Rick Astley");

        var lyricScore = VideoMatcher.Score(Track, lyric, false, allowLyricVideos: true).Score;
        var officialScore = VideoMatcher.Score(Track, official, false, allowLyricVideos: true).Score;

        Assert.True(lyricScore > 0);
        Assert.True(officialScore > lyricScore);
    }

    [Fact]
    public void RemixIsAcceptedWhenTheTrackIsTheRemix()
    {
        var track = new TrackInfo("Daft Punk", "One More Time (Remix)", null, null, null);
        var video = Video("Daft Punk - One More Time (Remix) [Official Video]", "Daft Punk", 300);

        Assert.True(VideoMatcher.Score(track, video, false, false).Score >= 60);
    }

    [Fact]
    public void HandlesAccentsFeaturingAndRemasterTags()
    {
        var track = new TrackInfo("Beyoncé", "Crazy in Love (feat. Jay-Z) - 2003 Remaster", null, null, TimeSpan.FromSeconds(236));
        var video = Video("Beyonce - Crazy In Love ft. JAY Z (Official Video)", "BeyonceVEVO", 240, 900_000_000);

        var result = VideoMatcher.Score(track, video, false, false);

        Assert.True(result.Score >= 80, result.Reason);
    }

    [Theory]
    [InlineData("Song (feat. Someone)", "Song")]
    [InlineData("Song [Remastered 2011]", "Song")]
    [InlineData("Song - 2009 Remaster", "Song")]
    [InlineData("Song ft. Other", "Song")]
    [InlineData("Plain Title", "Plain Title")]
    public void StripDecorations(string input, string expected)
        => Assert.Equal(expected, VideoMatcher.StripDecorations(input));

    [Fact]
    public void NormalizeRemovesAccentsAndPunctuation()
        => Assert.Equal("sigur ros and friends hoppipolla", VideoMatcher.Normalize("Sigur Rós & Friends — Hoppípolla!"));
}
