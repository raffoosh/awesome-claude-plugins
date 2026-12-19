using System.Xml.Linq;
using Jellyfin.Plugin.MusicVideoFinder.Services;
using Xunit;

namespace Jellyfin.Plugin.MusicVideoFinder.Tests;

public class FilesAndParsingTests
{
    [Fact]
    public void ParsesFlatPlaylistSearchOutput()
    {
        const string json = """
        {"_type":"playlist","id":"query","entries":[
          {"_type":"url","id":"dQw4w9WgXcQ","url":"https://www.youtube.com/watch?v=dQw4w9WgXcQ","title":"Rick Astley - Never Gonna Give You Up (Official Music Video)","channel":"Rick Astley","duration":213.0,"view_count":1600000000},
          {"_type":"url","id":"abc","url":"abc","title":"Other","uploader":"Someone","duration":null},
          {"_type":"url","title":"no id"}
        ]}
        """;

        var results = YtDlpClient.ParseSearchResults(json);

        Assert.Equal(2, results.Count);
        Assert.Equal("dQw4w9WgXcQ", results[0].Id);
        Assert.Equal(TimeSpan.FromSeconds(213), results[0].Duration);
        Assert.Equal(1_600_000_000, results[0].ViewCount);
        Assert.Equal("Someone", results[1].Channel);
        Assert.Equal("https://www.youtube.com/watch?v=abc", results[1].Url);
        Assert.Null(results[1].Duration);
    }

    [Fact]
    public void TargetPathIsArtistFolderThenVideoFolder()
    {
        var track = new TrackInfo("AC/DC", "Thunderstruck?", null, null, null);
        var path = MusicVideoFiles.GetTargetPathWithoutExtension("/videos", track);

        Assert.Equal(Path.Combine("/videos", "AC_DC", "AC_DC - Thunderstruck_", "AC_DC - Thunderstruck_"), path);
    }

    [Fact]
    public void NfoContainsArtistAlbumTitleAndYoutubeId()
    {
        var track = new TrackInfo("Queen", "Bohemian Rhapsody", "A Night at the Opera", 1975, TimeSpan.FromSeconds(355));
        var video = new VideoCandidate("fJ9rUzIMcZQ", "Queen – Bohemian Rhapsody (Official Video Remastered)", "Queen Official", "https://www.youtube.com/watch?v=fJ9rUzIMcZQ", TimeSpan.FromSeconds(359), null);

        var doc = XDocument.Parse(MusicVideoFiles.BuildNfo(track, video));
        var root = doc.Root!;

        Assert.Equal("musicvideo", root.Name.LocalName);
        Assert.Equal("Bohemian Rhapsody", root.Element("title")!.Value);
        Assert.Equal("Queen", root.Element("artist")!.Value);
        Assert.Equal("A Night at the Opera", root.Element("album")!.Value);
        Assert.Equal("1975", root.Element("year")!.Value);
        Assert.Equal("6", root.Element("runtime")!.Value);
        Assert.Equal("fJ9rUzIMcZQ", root.Element("uniqueid")!.Value);
    }

    [Fact]
    public void HistoryRetriesNotFoundOnlyAfterWaitingAndNeverRedownloads()
    {
        var file = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".json");
        try
        {
            var store = SearchHistoryStore.Load(file);
            var now = DateTime.UtcNow;
            store.Record("a|b", new SearchHistoryEntry { Outcome = SearchOutcome.NotFound, SearchedAtUtc = now.AddDays(-5) });
            store.Record("c|d", new SearchHistoryEntry { Outcome = SearchOutcome.Downloaded, SearchedAtUtc = now.AddDays(-400) });
            store.Save();

            var reloaded = SearchHistoryStore.Load(file);
            Assert.False(reloaded.ShouldSearch("a|b", TimeSpan.FromDays(30), now));
            Assert.True(reloaded.ShouldSearch("a|b", TimeSpan.FromDays(3), now));
            Assert.False(reloaded.ShouldSearch("c|d", TimeSpan.Zero, now));
            Assert.True(reloaded.ShouldSearch("new|song", TimeSpan.FromDays(30), now));
        }
        finally
        {
            File.Delete(file);
        }
    }

    [Fact]
    public void SameSongOnDifferentAlbumsSharesAKey()
        => Assert.Equal(
            SearchHistoryStore.KeyFor("Queen", "Bohemian Rhapsody"),
            SearchHistoryStore.KeyFor("QUEEN", "Bohemian Rhapsody - 2011 Remaster"));
}
