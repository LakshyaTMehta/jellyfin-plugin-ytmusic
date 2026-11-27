using System;

namespace Jellyfin.Plugin.YtMusic.Models;

/// <summary>
/// The state of a download job.
/// </summary>
public enum JobState
{
    /// <summary>
    /// Waiting for the worker.
    /// </summary>
    Queued,

    /// <summary>
    /// Downloading; see <see cref="DownloadJob.Percent"/>.
    /// </summary>
    Downloading,

    /// <summary>
    /// Converting audio and embedding tags.
    /// </summary>
    Processing,

    /// <summary>
    /// Saved; adding the song to Jellyfin's library.
    /// </summary>
    Adding,

    /// <summary>
    /// Saved into the library.
    /// </summary>
    Done,

    /// <summary>
    /// Failed; see <see cref="DownloadJob.Error"/>.
    /// </summary>
    Failed
}

/// <summary>
/// A queued or finished download.
/// </summary>
public sealed class DownloadJob
{
    /// <summary>
    /// Initializes a new instance of the <see cref="DownloadJob"/> class.
    /// </summary>
    /// <param name="videoId">The YouTube video id.</param>
    /// <param name="title">The title shown while queued.</param>
    /// <param name="thumbnailUrl">The thumbnail image URL.</param>
    public DownloadJob(string videoId, string title, string thumbnailUrl)
    {
        Id = Guid.NewGuid();
        VideoId = videoId;
        Title = title;
        ThumbnailUrl = thumbnailUrl;
        CreatedAt = DateTimeOffset.UtcNow;
    }

    /// <summary>
    /// Gets the job id.
    /// </summary>
    public Guid Id { get; }

    /// <summary>
    /// Gets the YouTube video id.
    /// </summary>
    public string VideoId { get; }

    /// <summary>
    /// Gets the title.
    /// </summary>
    public string Title { get; }

    /// <summary>
    /// Gets the thumbnail image URL.
    /// </summary>
    public string ThumbnailUrl { get; }

    /// <summary>
    /// Gets when the job was queued.
    /// </summary>
    public DateTimeOffset CreatedAt { get; }

    /// <summary>
    /// Gets or sets the state.
    /// </summary>
    public JobState State { get; set; } = JobState.Queued;

    /// <summary>
    /// Gets or sets the download progress from 0 to 100.
    /// </summary>
    public double Percent { get; set; }

    /// <summary>
    /// Gets or sets the saved file path once done.
    /// </summary>
    public string? FilePath { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the song is in Jellyfin's library yet.
    /// When <c>false</c> after <see cref="JobState.Done"/>, Jellyfin picks it up on its next scan.
    /// </summary>
    public bool InJellyfin { get; set; }

    /// <summary>
    /// Gets or sets the error message if the job failed.
    /// </summary>
    public string? Error { get; set; }
}
