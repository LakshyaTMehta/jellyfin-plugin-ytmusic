namespace Jellyfin.Plugin.YtMusic.Models;

/// <summary>
/// Readiness of the plugin.
/// </summary>
/// <param name="YtDlpVersion">The yt-dlp version, if it runs.</param>
/// <param name="YtDlpError">Why yt-dlp doesn't run, if it doesn't.</param>
/// <param name="HasCookies">Whether cookies are stored.</param>
/// <param name="LibraryPath">The configured library folder.</param>
/// <param name="LibraryExists">Whether the folder exists.</param>
/// <param name="LibraryWritable">Whether Jellyfin can write to it.</param>
public sealed record StatusResponse(string? YtDlpVersion, string? YtDlpError, bool HasCookies, string LibraryPath, bool LibraryExists, bool LibraryWritable);
