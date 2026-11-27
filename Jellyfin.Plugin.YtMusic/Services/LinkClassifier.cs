using System;
using System.Text.RegularExpressions;
using System.Web;

namespace Jellyfin.Plugin.YtMusic.Services;

/// <summary>
/// Tells YouTube links from search text and validates ids.
/// Only ids that pass validation are ever turned into URLs for yt-dlp,
/// so user input can't smuggle options or arbitrary sites into it.
/// </summary>
public static partial class LinkClassifier
{
    /// <summary>
    /// Classifies search box input.
    /// </summary>
    /// <param name="input">The raw input.</param>
    /// <returns>The classified input.</returns>
    public static ClassifiedInput Classify(string input)
    {
        var text = input.Trim();
        if (!TryParseUri(text, out var uri))
        {
            return new ClassifiedInput(InputKind.Search, text);
        }

        var host = uri.Host.ToUpperInvariant();
        var query = HttpUtility.ParseQueryString(uri.Query);
        var segments = uri.AbsolutePath.Trim('/').Split('/', StringSplitOptions.RemoveEmptyEntries);

        if (host == "YOUTU.BE" && segments.Length >= 1 && IsVideoId(segments[0]))
        {
            return new ClassifiedInput(InputKind.Video, segments[0]);
        }

        if (host is "YOUTUBE.COM" or "WWW.YOUTUBE.COM" or "M.YOUTUBE.COM" or "MUSIC.YOUTUBE.COM")
        {
            // A video inside a playlist (watch?v=..&list=..) means that one video.
            var v = query["v"];
            if (v is not null && IsVideoId(v))
            {
                return new ClassifiedInput(InputKind.Video, v);
            }

            if (segments.Length >= 2 && segments[0] is "shorts" or "embed" or "live" && IsVideoId(segments[1]))
            {
                return new ClassifiedInput(InputKind.Video, segments[1]);
            }

            var list = query["list"];
            if (list is not null && IsPlaylistId(list))
            {
                return new ClassifiedInput(InputKind.Playlist, list);
            }
        }

        // A URL we don't recognise is searched as text rather than handed to yt-dlp.
        return new ClassifiedInput(InputKind.Search, text);
    }

    /// <summary>
    /// Checks whether a string is a YouTube video id.
    /// </summary>
    /// <param name="value">The value to check.</param>
    /// <returns><c>true</c> if it is an 11-character video id.</returns>
    public static bool IsVideoId(string value) => VideoIdRegex().IsMatch(value);

    /// <summary>
    /// Checks whether a string is a YouTube playlist id.
    /// </summary>
    /// <param name="value">The value to check.</param>
    /// <returns><c>true</c> if it looks like a playlist or mix id.</returns>
    public static bool IsPlaylistId(string value) => PlaylistIdRegex().IsMatch(value);

    /// <summary>
    /// Builds the watch URL for a validated video id.
    /// </summary>
    /// <param name="videoId">The video id.</param>
    /// <returns>The URL.</returns>
    public static Uri VideoUrl(string videoId)
    {
        if (!IsVideoId(videoId))
        {
            throw new ArgumentException("Not a YouTube video id.", nameof(videoId));
        }

        return new Uri("https://www.youtube.com/watch?v=" + videoId);
    }

    /// <summary>
    /// Builds the playlist URL for a validated playlist id.
    /// </summary>
    /// <param name="playlistId">The playlist id.</param>
    /// <returns>The URL.</returns>
    public static Uri PlaylistUrl(string playlistId)
    {
        if (!IsPlaylistId(playlistId))
        {
            throw new ArgumentException("Not a YouTube playlist id.", nameof(playlistId));
        }

        return new Uri("https://www.youtube.com/playlist?list=" + playlistId);
    }

    /// <summary>
    /// The fallback thumbnail URL for a video.
    /// </summary>
    /// <param name="videoId">The video id.</param>
    /// <returns>The thumbnail URL.</returns>
    public static string ThumbnailUrl(string videoId) => "https://i.ytimg.com/vi/" + videoId + "/mqdefault.jpg";

    private static bool TryParseUri(string text, out Uri uri)
    {
        var candidate = text.Contains("://", StringComparison.Ordinal) ? text : "https://" + text;
        if (!text.Contains(' ', StringComparison.Ordinal)
            && text.Contains('.', StringComparison.Ordinal)
            && Uri.TryCreate(candidate, UriKind.Absolute, out var parsed)
            && (parsed.Scheme == Uri.UriSchemeHttps || parsed.Scheme == Uri.UriSchemeHttp))
        {
            uri = parsed;
            return true;
        }

        uri = null!;
        return false;
    }

    [GeneratedRegex("^[A-Za-z0-9_-]{11}$")]
    private static partial Regex VideoIdRegex();

    [GeneratedRegex("^[A-Za-z0-9_-]{12,64}$")]
    private static partial Regex PlaylistIdRegex();
}
