using System.Collections.Generic;
using Jellyfin.Plugin.YtMusic.Services;
using Xunit;

namespace Jellyfin.Plugin.YtMusic.Tests;

public class LibraryRefresherTests
{
    private const string File = "/music/YouTube/New Artist/Song [aaaaaaaaaaa].opus";

    [Fact]
    public void KnownArtistFolderRefreshesOnlyThatFolder()
    {
        var known = new HashSet<string> { "/music", "/music/YouTube", "/music/YouTube/New Artist" };
        Assert.Equal(new[] { "/music/YouTube/New Artist" }, LibraryRefresher.FoldersToRefresh(File, known.Contains));
    }

    [Fact]
    public void NewArtistFolderStartsAtNearestKnownFolder()
    {
        var known = new HashSet<string> { "/music", "/music/YouTube" };
        Assert.Equal(new[] { "/music/YouTube", "/music/YouTube/New Artist" }, LibraryRefresher.FoldersToRefresh(File, known.Contains));
    }

    [Fact]
    public void NewYouTubeFolderStartsAtLibraryRoot()
    {
        var known = new HashSet<string> { "/music" };
        Assert.Equal(new[] { "/music", "/music/YouTube", "/music/YouTube/New Artist" }, LibraryRefresher.FoldersToRefresh(File, known.Contains));
    }

    [Fact]
    public void OutsideAnyLibraryIsEmpty()
    {
        Assert.Empty(LibraryRefresher.FoldersToRefresh(File, _ => false));
    }
}
