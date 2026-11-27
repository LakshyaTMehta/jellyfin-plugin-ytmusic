namespace Jellyfin.Plugin.YtMusic.Models;

/// <summary>
/// The kind of a search result.
/// </summary>
public enum ResultKind
{
    /// <summary>
    /// A single video.
    /// </summary>
    Video,

    /// <summary>
    /// A playlist or mix.
    /// </summary>
    Playlist
}

/// <summary>
/// One YouTube video or playlist shown as a card.
/// </summary>
/// <param name="Id">The YouTube video or playlist id.</param>
/// <param name="Kind">Whether this is a video or a playlist.</param>
/// <param name="Title">The title.</param>
/// <param name="Channel">The artist, channel or uploader.</param>
/// <param name="DurationSeconds">The duration in seconds, if known.</param>
/// <param name="ThumbnailUrl">The thumbnail image URL.</param>
/// <param name="EntryCount">The number of entries, for playlists.</param>
/// <param name="InLibrary">Whether the video is already in the library.</param>
public sealed record SearchResult(
    string Id,
    ResultKind Kind,
    string Title,
    string? Channel,
    double? DurationSeconds,
    string ThumbnailUrl,
    int? EntryCount,
    bool InLibrary);
