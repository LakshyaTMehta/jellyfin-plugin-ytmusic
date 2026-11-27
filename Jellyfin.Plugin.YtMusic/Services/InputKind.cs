namespace Jellyfin.Plugin.YtMusic.Services;

/// <summary>
/// What a search box input refers to.
/// </summary>
public enum InputKind
{
    /// <summary>
    /// Free text to search YouTube for.
    /// </summary>
    Search,

    /// <summary>
    /// A link to one video.
    /// </summary>
    Video,

    /// <summary>
    /// A link to a playlist or mix.
    /// </summary>
    Playlist
}
