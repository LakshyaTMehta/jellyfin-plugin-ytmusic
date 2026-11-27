using System.Collections.Generic;

namespace Jellyfin.Plugin.YtMusic.Models;

/// <summary>
/// Search results.
/// </summary>
/// <param name="Results">The cards.</param>
/// <param name="HasMore">Whether another page may exist.</param>
public sealed record SearchResponse(IReadOnlyList<SearchResult> Results, bool HasMore);
