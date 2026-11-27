using MediaBrowser.Model.Plugins;

namespace Jellyfin.Plugin.YtMusic.Configuration;

/// <summary>
/// The audio format downloads are converted to.
/// </summary>
public enum AudioFormat
{
    /// <summary>
    /// Opus in an Ogg container; best quality for its size.
    /// </summary>
    Opus,

    /// <summary>
    /// AAC in an MP4 container.
    /// </summary>
    M4a,

    /// <summary>
    /// MP3; most compatible.
    /// </summary>
    Mp3
}

/// <summary>
/// Plugin configuration.
/// </summary>
public class PluginConfiguration : BasePluginConfiguration
{
    /// <summary>
    /// Gets or sets the folder downloads are saved into. It should be inside a Jellyfin music library.
    /// </summary>
    public string LibraryPath { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the audio format downloads are converted to.
    /// </summary>
    public AudioFormat AudioFormat { get; set; } = AudioFormat.Opus;

    /// <summary>
    /// Gets or sets the number of search results per page.
    /// </summary>
    public int ResultsPerPage { get; set; } = 20;

    /// <summary>
    /// Gets or sets the yt-dlp executable; a bare name is looked up on PATH.
    /// </summary>
    public string YtDlpPath { get; set; } = "yt-dlp";
}
