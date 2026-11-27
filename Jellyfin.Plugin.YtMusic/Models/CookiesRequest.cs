namespace Jellyfin.Plugin.YtMusic.Models;

/// <summary>
/// The body of a cookies upload.
/// </summary>
public sealed class CookiesRequest
{
    /// <summary>
    /// Gets or sets the cookies.txt contents.
    /// </summary>
    public string Cookies { get; set; } = string.Empty;
}
