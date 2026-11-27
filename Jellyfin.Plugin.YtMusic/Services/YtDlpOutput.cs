using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;
using Jellyfin.Plugin.YtMusic.Models;

namespace Jellyfin.Plugin.YtMusic.Services;

/// <summary>
/// Parses yt-dlp's JSON and progress output.
/// </summary>
public static partial class YtDlpOutput
{
    /// <summary>
    /// The prefix of progress lines produced by <see cref="YtDlpClient"/>'s progress template.
    /// </summary>
    public const string ProgressPrefix = "[ytmusic-progress]";

    /// <summary>
    /// The prefix of the line carrying the final file path.
    /// </summary>
    public const string FilePrefix = "[ytmusic-file]";

    /// <summary>
    /// Parses the entries of a flat search (<c>ytsearch</c>) result.
    /// </summary>
    /// <param name="json">The <c>-J</c> output.</param>
    /// <param name="inLibrary">Returns whether a video id is already in the library.</param>
    /// <returns>The video cards, in order.</returns>
    public static IReadOnlyList<SearchResult> ParseSearch(string json, Func<string, bool> inLibrary)
    {
        using var doc = JsonDocument.Parse(json);
        return ParseEntries(doc.RootElement, inLibrary);
    }

    /// <summary>
    /// Parses a single video's <c>-J</c> output.
    /// </summary>
    /// <param name="json">The <c>-J</c> output.</param>
    /// <param name="inLibrary">Returns whether a video id is already in the library.</param>
    /// <returns>The video card, or <c>null</c> if the output isn't a video.</returns>
    public static SearchResult? ParseVideo(string json, Func<string, bool> inLibrary)
    {
        using var doc = JsonDocument.Parse(json);
        return ParseVideoElement(doc.RootElement, inLibrary);
    }

    /// <summary>
    /// Parses a flat playlist's <c>-J</c> output.
    /// </summary>
    /// <param name="json">The <c>-J</c> output.</param>
    /// <param name="inLibrary">Returns whether a video id is already in the library.</param>
    /// <returns>The playlist and its entries.</returns>
    public static PlaylistInfo ParsePlaylist(string json, Func<string, bool> inLibrary)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        var entries = ParseEntries(root, inLibrary);
        var id = GetString(root, "id") ?? string.Empty;
        var count = GetInt(root, "playlist_count") ?? entries.Count;
        var thumbnail = BestThumbnail(root) ?? entries.FirstOrDefault()?.ThumbnailUrl ?? string.Empty;
        var playlist = new SearchResult(
            id,
            ResultKind.Playlist,
            GetString(root, "title") ?? id,
            GetString(root, "channel") ?? GetString(root, "uploader"),
            null,
            thumbnail,
            count,
            entries.Count > 0 && entries.All(e => e.InLibrary));
        return new PlaylistInfo(playlist, entries);
    }

    /// <summary>
    /// Parses one line of download output.
    /// </summary>
    /// <param name="line">The output line.</param>
    /// <param name="percent">The progress percentage, for progress lines.</param>
    /// <param name="filePath">The final file path, for the file line.</param>
    /// <returns><c>true</c> if the line was a progress or file line.</returns>
    public static bool TryParseLine(string line, out double? percent, out string? filePath)
    {
        percent = null;
        filePath = null;
        if (line.StartsWith(ProgressPrefix, StringComparison.Ordinal))
        {
            var match = PercentRegex().Match(line, ProgressPrefix.Length);
            if (match.Success && double.TryParse(match.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var p))
            {
                percent = Math.Clamp(p, 0, 100);
                return true;
            }

            return false;
        }

        if (line.StartsWith(FilePrefix, StringComparison.Ordinal))
        {
            var path = line[FilePrefix.Length..].Trim();
            if (path.Length > 0)
            {
                filePath = path;
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Turns yt-dlp's stderr into a short message for the UI.
    /// </summary>
    /// <param name="stderr">The captured stderr.</param>
    /// <returns>The message.</returns>
    public static string SummarizeError(string stderr)
    {
        var lines = stderr.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var error = lines.LastOrDefault(l => l.StartsWith("ERROR:", StringComparison.Ordinal)) ?? lines.LastOrDefault() ?? "yt-dlp failed.";
        if (error.Contains("Sign in to confirm", StringComparison.OrdinalIgnoreCase)
            || error.Contains("cookies", StringComparison.OrdinalIgnoreCase))
        {
            return "YouTube wants a signed-in session: add or refresh your cookies in Settings. (" + error + ")";
        }

        return error;
    }

    private static List<SearchResult> ParseEntries(JsonElement root, Func<string, bool> inLibrary)
    {
        var results = new List<SearchResult>();
        if (!root.TryGetProperty("entries", out var entries) || entries.ValueKind != JsonValueKind.Array)
        {
            return results;
        }

        foreach (var entry in entries.EnumerateArray())
        {
            var video = ParseVideoElement(entry, inLibrary);
            if (video is not null)
            {
                results.Add(video);
            }
        }

        return results;
    }

    private static SearchResult? ParseVideoElement(JsonElement e, Func<string, bool> inLibrary)
    {
        var id = GetString(e, "id");
        if (id is null || !LinkClassifier.IsVideoId(id))
        {
            // Channels and other non-video entries in search results are skipped.
            return null;
        }

        return new SearchResult(
            id,
            ResultKind.Video,
            GetString(e, "title") ?? id,
            GetString(e, "artist") ?? GetString(e, "channel") ?? GetString(e, "uploader"),
            GetDouble(e, "duration"),
            BestThumbnail(e) ?? LinkClassifier.ThumbnailUrl(id),
            null,
            inLibrary(id));
    }

    private static string? BestThumbnail(JsonElement e)
    {
        if (e.TryGetProperty("thumbnails", out var thumbs) && thumbs.ValueKind == JsonValueKind.Array)
        {
            // Pick the smallest thumbnail at least 300px wide (card size), else the largest.
            var all = thumbs.EnumerateArray()
                .Select(t => (Url: GetString(t, "url"), Width: GetInt(t, "width") ?? 0))
                .Where(t => t.Url is not null && t.Url.StartsWith("https://", StringComparison.Ordinal))
                .ToList();
            var pick = all.Where(t => t.Width >= 300).OrderBy(t => t.Width).FirstOrDefault();
            if (pick.Url is null && all.Count > 0)
            {
                pick = all.OrderByDescending(t => t.Width).First();
            }

            if (pick.Url is not null)
            {
                return pick.Url;
            }
        }

        var single = GetString(e, "thumbnail");
        return single is not null && single.StartsWith("https://", StringComparison.Ordinal) ? single : null;
    }

    private static string? GetString(JsonElement e, string name)
        => e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    private static int? GetInt(JsonElement e, string name)
        => e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out var i) ? i : null;

    private static double? GetDouble(JsonElement e, string name)
        => e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetDouble() : null;

    [GeneratedRegex(@"([0-9]+(?:\.[0-9]+)?)\s*%")]
    private static partial Regex PercentRegex();
}
