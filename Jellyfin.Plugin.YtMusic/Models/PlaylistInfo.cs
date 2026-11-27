using System.Collections.Generic;

namespace Jellyfin.Plugin.YtMusic.Models;

/// <summary>
/// A playlist returned by yt-dlp, with its entries.
/// </summary>
/// <param name="Playlist">The playlist card.</param>
/// <param name="Entries">The entries as video cards.</param>
public sealed record PlaylistInfo(SearchResult Playlist, IReadOnlyList<SearchResult> Entries);
