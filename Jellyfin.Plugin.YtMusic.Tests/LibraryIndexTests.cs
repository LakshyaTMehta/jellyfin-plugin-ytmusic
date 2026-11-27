using System;
using System.IO;
using Jellyfin.Plugin.YtMusic.Services;
using Xunit;

namespace Jellyfin.Plugin.YtMusic.Tests;

public sealed class LibraryIndexTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "ytmusic-tests-" + Guid.NewGuid().ToString("N"));

    public LibraryIndexTests()
    {
        Directory.CreateDirectory(Path.Combine(_root, "Rick Astley"));
    }

    public void Dispose() => Directory.Delete(_root, recursive: true);

    [Theory]
    [InlineData("Never Gonna Give You Up [dQw4w9WgXcQ].opus", "dQw4w9WgXcQ")]
    [InlineData("/music/A/B [x_y-z123456].m4a", "x_y-z123456")]
    [InlineData("Song [live] [aaaaaaaaaaa].mp3", "aaaaaaaaaaa")]
    [InlineData("Song [aaaaaaaaaaa].opus.part", null)]
    [InlineData("Song [short].mp3", null)]
    [InlineData("Song.mp3", null)]
    public void ExtractsIdFromFileName(string name, string? expected)
    {
        Assert.Equal(expected, LibraryIndex.ExtractVideoId(name));
    }

    [Fact]
    public void FindsDownloadsRecursivelyAndCachesUntilExpiry()
    {
        var now = DateTimeOffset.UnixEpoch;
        var index = new LibraryIndex(() => now);
        File.WriteAllText(Path.Combine(_root, "Rick Astley", "Never [dQw4w9WgXcQ].opus"), string.Empty);

        Assert.True(index.Contains(_root, "dQw4w9WgXcQ"));
        Assert.False(index.Contains(_root, "aaaaaaaaaaa"));

        // A file appearing behind the cache's back isn't seen until it expires…
        File.WriteAllText(Path.Combine(_root, "New [aaaaaaaaaaa].mp3"), string.Empty);
        Assert.False(index.Contains(_root, "aaaaaaaaaaa"));

        now += TimeSpan.FromMinutes(1);
        Assert.True(index.Contains(_root, "aaaaaaaaaaa"));

        // …but downloads recorded with Add are seen at once.
        index.Add("bbbbbbbbbbb");
        Assert.True(index.Contains(_root, "bbbbbbbbbbb"));
    }

    [Fact]
    public void MissingFolderIsEmpty()
    {
        Assert.False(new LibraryIndex().Contains(Path.Combine(_root, "nope"), "dQw4w9WgXcQ"));
        Assert.False(new LibraryIndex().Contains(string.Empty, "dQw4w9WgXcQ"));
    }
}
