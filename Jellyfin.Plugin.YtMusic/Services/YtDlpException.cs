using System;

namespace Jellyfin.Plugin.YtMusic.Services;

/// <summary>
/// Thrown when yt-dlp fails or can't be started.
/// </summary>
public sealed class YtDlpException : Exception
{
    /// <summary>
    /// Initializes a new instance of the <see cref="YtDlpException"/> class.
    /// </summary>
    public YtDlpException()
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="YtDlpException"/> class.
    /// </summary>
    /// <param name="message">A message for the UI.</param>
    public YtDlpException(string message)
        : base(message)
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="YtDlpException"/> class.
    /// </summary>
    /// <param name="message">A message for the UI.</param>
    /// <param name="inner">The underlying exception.</param>
    public YtDlpException(string message, Exception inner)
        : base(message, inner)
    {
    }
}
