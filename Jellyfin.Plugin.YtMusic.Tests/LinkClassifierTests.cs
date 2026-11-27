using System;
using Jellyfin.Plugin.YtMusic.Services;
using Xunit;

namespace Jellyfin.Plugin.YtMusic.Tests;

public class LinkClassifierTests
{
    [Theory]
    [InlineData("https://www.youtube.com/watch?v=dQw4w9WgXcQ", "dQw4w9WgXcQ")]
    [InlineData("youtube.com/watch?v=dQw4w9WgXcQ&t=42", "dQw4w9WgXcQ")]
    [InlineData("https://m.youtube.com/watch?v=dQw4w9WgXcQ", "dQw4w9WgXcQ")]
    [InlineData("https://music.youtube.com/watch?v=dQw4w9WgXcQ&list=RDAMVMdQw4w9WgXcQ", "dQw4w9WgXcQ")]
    [InlineData("https://youtu.be/dQw4w9WgXcQ?si=abc", "dQw4w9WgXcQ")]
    [InlineData("https://www.youtube.com/shorts/dQw4w9WgXcQ", "dQw4w9WgXcQ")]
    [InlineData("https://www.youtube.com/embed/dQw4w9WgXcQ", "dQw4w9WgXcQ")]
    [InlineData("  https://www.youtube.com/live/dQw4w9WgXcQ  ", "dQw4w9WgXcQ")]
    public void VideoLinks(string input, string id)
    {
        Assert.Equal(new ClassifiedInput(InputKind.Video, id), LinkClassifier.Classify(input));
    }

    [Theory]
    [InlineData("https://www.youtube.com/playlist?list=PLFgquLnL59alCl_2TQvOiD5Vgm1hCaGSI", "PLFgquLnL59alCl_2TQvOiD5Vgm1hCaGSI")]
    [InlineData("https://music.youtube.com/playlist?list=OLAK5uy_kpA0bJb8hB_jMj6zY9uK3m8Q1x2y3z4w5", "OLAK5uy_kpA0bJb8hB_jMj6zY9uK3m8Q1x2y3z4w5")]
    public void PlaylistLinks(string input, string id)
    {
        Assert.Equal(new ClassifiedInput(InputKind.Playlist, id), LinkClassifier.Classify(input));
    }

    [Theory]
    [InlineData("lofi hip hop")]
    [InlineData("how do jet engines work?")]
    [InlineData("--exec rm -rf /")]
    [InlineData("https://example.com/watch?v=dQw4w9WgXcQ")]
    [InlineData("https://www.youtube.com/watch?v=not-an-id")]
    [InlineData("file:///etc/passwd")]
    public void EverythingElseIsSearchText(string input)
    {
        Assert.Equal(InputKind.Search, LinkClassifier.Classify(input).Kind);
    }

    [Fact]
    public void UrlBuildersRejectInvalidIds()
    {
        Assert.Throws<ArgumentException>(() => LinkClassifier.VideoUrl("--version"));
        Assert.Throws<ArgumentException>(() => LinkClassifier.PlaylistUrl("x"));
        Assert.Equal("https://www.youtube.com/watch?v=dQw4w9WgXcQ", LinkClassifier.VideoUrl("dQw4w9WgXcQ").ToString());
    }
}
