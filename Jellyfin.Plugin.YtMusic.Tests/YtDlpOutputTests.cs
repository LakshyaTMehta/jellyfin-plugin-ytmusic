using System.Linq;
using Jellyfin.Plugin.YtMusic.Configuration;
using Jellyfin.Plugin.YtMusic.Models;
using Jellyfin.Plugin.YtMusic.Services;
using Xunit;

namespace Jellyfin.Plugin.YtMusic.Tests;

public class YtDlpOutputTests
{
    // Trimmed real-world shape of `yt-dlp -J --flat-playlist ytsearch2:...`.
    private const string SearchJson = """
        {
          "_type": "playlist", "id": "lofi", "title": "lofi",
          "entries": [
            {
              "_type": "url", "ie_key": "Youtube", "id": "jfKfPfyJRdk",
              "url": "https://www.youtube.com/watch?v=jfKfPfyJRdk",
              "title": "lofi hip hop radio", "duration": null, "channel": "Lofi Girl",
              "thumbnails": [
                { "url": "https://i.ytimg.com/vi/jfKfPfyJRdk/hq720.jpg?a", "width": 720, "height": 404 },
                { "url": "https://i.ytimg.com/vi/jfKfPfyJRdk/hqdefault.jpg", "width": 480, "height": 360 },
                { "url": "https://i.ytimg.com/vi/jfKfPfyJRdk/default.jpg", "width": 120, "height": 90 }
              ]
            },
            { "_type": "url", "id": "UCSJ4gkVC6NrvII8umztf0Ow", "title": "Lofi Girl (channel)" },
            { "_type": "url", "id": "dQw4w9WgXcQ", "title": "Never Gonna Give You Up", "duration": 212.0, "uploader": "Rick Astley" }
          ]
        }
        """;

    private const string PlaylistJson = """
        {
          "_type": "playlist", "id": "PLFgquLnL59alCl_2TQvOiD5Vgm1hCaGSI", "title": "Top hits",
          "channel": "Some Channel", "playlist_count": 3,
          "entries": [
            { "id": "aaaaaaaaaaa", "title": "One", "duration": 100 },
            { "id": "bbbbbbbbbbb", "title": "Two", "duration": 200 }
          ]
        }
        """;

    [Fact]
    public void SearchSkipsNonVideosAndPicksCardSizedThumbnail()
    {
        var results = YtDlpOutput.ParseSearch(SearchJson, id => id == "dQw4w9WgXcQ");

        Assert.Equal(new[] { "jfKfPfyJRdk", "dQw4w9WgXcQ" }, results.Select(r => r.Id));
        var lofi = results[0];
        Assert.Equal(ResultKind.Video, lofi.Kind);
        Assert.Equal("Lofi Girl", lofi.Channel);
        Assert.Null(lofi.DurationSeconds);
        Assert.Equal("https://i.ytimg.com/vi/jfKfPfyJRdk/hqdefault.jpg", lofi.ThumbnailUrl);
        Assert.False(lofi.InLibrary);

        var rick = results[1];
        Assert.Equal("Rick Astley", rick.Channel);
        Assert.Equal(212.0, rick.DurationSeconds);
        Assert.Equal("https://i.ytimg.com/vi/dQw4w9WgXcQ/mqdefault.jpg", rick.ThumbnailUrl);
        Assert.True(rick.InLibrary);
    }

    [Fact]
    public void PlaylistHasCountAndEntries()
    {
        var info = YtDlpOutput.ParsePlaylist(PlaylistJson, id => id == "aaaaaaaaaaa");

        Assert.Equal(ResultKind.Playlist, info.Playlist.Kind);
        Assert.Equal("Top hits", info.Playlist.Title);
        Assert.Equal(3, info.Playlist.EntryCount);
        Assert.False(info.Playlist.InLibrary);
        Assert.Equal("https://i.ytimg.com/vi/aaaaaaaaaaa/mqdefault.jpg", info.Playlist.ThumbnailUrl);
        Assert.Equal(new[] { true, false }, info.Entries.Select(e => e.InLibrary));
    }

    [Theory]
    [InlineData("[ytmusic-progress]  42.7%", 42.7)]
    [InlineData("[ytmusic-progress] 100.0%", 100.0)]
    [InlineData("[ytmusic-progress]   3%", 3.0)]
    public void ProgressLines(string line, double expected)
    {
        Assert.True(YtDlpOutput.TryParseLine(line, out var percent, out var file));
        Assert.Equal(expected, percent);
        Assert.Null(file);
    }

    [Fact]
    public void FileLineAndNoise()
    {
        Assert.True(YtDlpOutput.TryParseLine("[ytmusic-file] /music/YouTube/Rick Astley/Never [dQw4w9WgXcQ].opus", out var percent, out var file));
        Assert.Null(percent);
        Assert.Equal("/music/YouTube/Rick Astley/Never [dQw4w9WgXcQ].opus", file);

        Assert.False(YtDlpOutput.TryParseLine("[ExtractAudio] Destination: x.opus", out _, out _));
        Assert.False(YtDlpOutput.TryParseLine("[ytmusic-progress]    N/A", out _, out _));
    }

    [Fact]
    public void ErrorsAreSummarized()
    {
        const string stderr = "WARNING: something\nERROR: [youtube] abc: Sign in to confirm you're not a bot\n";
        var message = YtDlpOutput.SummarizeError(stderr);
        Assert.StartsWith("YouTube wants a signed-in session", message, System.StringComparison.Ordinal);

        Assert.Equal("ERROR: Video unavailable", YtDlpOutput.SummarizeError("ERROR: Video unavailable"));
    }

    [Fact]
    public void DownloadArgumentsEndWithBuiltUrlAndUseFormat()
    {
        var args = YtDlpClient.BuildDownloadArguments("dQw4w9WgXcQ", "/music/YouTube", "/tmp/ytmusic", AudioFormat.Mp3, "/usr/bin/ffmpeg");

        Assert.Equal("https://www.youtube.com/watch?v=dQw4w9WgXcQ", args[^1]);
        Assert.Equal("mp3", args[args.IndexOf("--audio-format") + 1]);
        Assert.Equal("/usr/bin/ffmpeg", args[args.IndexOf("--ffmpeg-location") + 1]);
        Assert.Contains("home:/music/YouTube", args);
        Assert.Contains("temp:/tmp/ytmusic", args);
        Assert.Contains("%(artist,uploader,channel|Unknown Artist)s/%(track,title)s [%(id)s].%(ext)s", args);
        Assert.Equal("png", args[args.IndexOf("--convert-thumbnails") + 1]);
        Assert.Equal("ThumbnailsConvertor:-vf crop=ih:ih", args[args.IndexOf("--ppa") + 1]);

        var noFfmpeg = YtDlpClient.BuildDownloadArguments("dQw4w9WgXcQ", "/m", "/t", AudioFormat.Opus, null);
        Assert.DoesNotContain("--ffmpeg-location", noFfmpeg);
        Assert.Equal("opus", noFfmpeg[noFfmpeg.IndexOf("--audio-format") + 1]);
    }
}
