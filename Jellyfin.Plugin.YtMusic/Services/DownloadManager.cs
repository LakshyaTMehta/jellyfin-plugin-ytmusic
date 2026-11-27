using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;
using Jellyfin.Plugin.YtMusic.Models;
using MediaBrowser.Common.Configuration;
using MediaBrowser.Controller.Library;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.YtMusic.Services;

/// <summary>
/// Downloads queued videos one at a time and tells Jellyfin about new files.
/// </summary>
public sealed class DownloadManager : BackgroundService
{
    private const int MaxJobsKept = 200;

    private readonly Channel<DownloadJob> _channel = Channel.CreateUnbounded<DownloadJob>(new UnboundedChannelOptions { SingleReader = true });
    private readonly ConcurrentDictionary<Guid, DownloadJob> _jobs = new();
    private readonly YtDlpClient _client;
    private readonly LibraryIndex _index;
    private readonly LibraryRefresher _refresher;
    private readonly ILibraryMonitor _libraryMonitor;
    private readonly IApplicationPaths _paths;
    private readonly ILogger<DownloadManager> _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="DownloadManager"/> class.
    /// </summary>
    /// <param name="client">The yt-dlp client.</param>
    /// <param name="index">The library index.</param>
    /// <param name="refresher">Adds downloads to Jellyfin.</param>
    /// <param name="libraryMonitor">Jellyfin's library monitor.</param>
    /// <param name="paths">The application paths.</param>
    /// <param name="logger">The logger.</param>
    public DownloadManager(YtDlpClient client, LibraryIndex index, LibraryRefresher refresher, ILibraryMonitor libraryMonitor, IApplicationPaths paths, ILogger<DownloadManager> logger)
    {
        _client = client;
        _index = index;
        _refresher = refresher;
        _libraryMonitor = libraryMonitor;
        _paths = paths;
        _logger = logger;
    }

    /// <summary>
    /// Gets recent jobs, newest first.
    /// </summary>
    public IReadOnlyList<DownloadJob> Jobs => _jobs.Values.OrderByDescending(j => j.CreatedAt).ToList();

    /// <summary>
    /// Queues a video, unless it's already queued or running.
    /// </summary>
    /// <param name="videoId">The validated video id.</param>
    /// <param name="title">The title to show while queued.</param>
    /// <param name="thumbnailUrl">The thumbnail URL to show.</param>
    /// <returns>The new or existing job.</returns>
    public DownloadJob Enqueue(string videoId, string title, string thumbnailUrl)
    {
        if (!LinkClassifier.IsVideoId(videoId))
        {
            throw new ArgumentException("Not a YouTube video id.", nameof(videoId));
        }

        var active = _jobs.Values.FirstOrDefault(j => j.VideoId == videoId && j.State is JobState.Queued or JobState.Downloading or JobState.Processing or JobState.Adding);
        if (active is not null)
        {
            return active;
        }

        var job = new DownloadJob(videoId, title, thumbnailUrl);
        _jobs[job.Id] = job;
        Trim();
        _channel.Writer.TryWrite(job);
        return job;
    }

    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await foreach (var job in _channel.Reader.ReadAllAsync(stoppingToken).ConfigureAwait(false))
        {
            await RunJobAsync(job, stoppingToken).ConfigureAwait(false);
        }
    }

    private async Task RunJobAsync(DownloadJob job, CancellationToken cancellationToken)
    {
        var libraryPath = Plugin.Instance?.Configuration.LibraryPath ?? string.Empty;
        if (string.IsNullOrWhiteSpace(libraryPath))
        {
            Fail(job, "No library folder is set. Choose one in the Settings tab.");
            return;
        }

        if (_index.Contains(libraryPath, job.VideoId))
        {
            job.State = JobState.Done;
            job.Percent = 100;
            return;
        }

        var tempPath = Path.Combine(_paths.TempDirectory, "ytmusic");
        try
        {
            Directory.CreateDirectory(libraryPath);
            Directory.CreateDirectory(tempPath);
            job.State = JobState.Downloading;
            // Reported synchronously, so no late update can overwrite Done.
            var progress = new InlineProgress(p =>
            {
                job.Percent = p;
                if (p >= 100)
                {
                    job.State = JobState.Processing;
                }
            });

            var file = await _client.DownloadAsync(job.VideoId, libraryPath, tempPath, progress, cancellationToken).ConfigureAwait(false);
            job.FilePath = file;
            job.Percent = 100;
            _index.Add(job.VideoId);
            _logger.LogInformation("Downloaded {VideoId} to {Path}", job.VideoId, file);

            job.State = JobState.Adding;
            job.InJellyfin = await AddToJellyfinAsync(file, cancellationToken).ConfigureAwait(false);
            job.State = JobState.Done;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            Fail(job, "Cancelled because Jellyfin is shutting down.");
        }
        catch (YtDlpException ex)
        {
            Fail(job, ex.Message);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Fail(job, "Can't write to the library folder: " + ex.Message);
        }
    }

    /// <summary>
    /// Adds a finished download to Jellyfin again, for the Downloads tab's "Refresh in Jellyfin".
    /// </summary>
    /// <param name="jobId">The job id.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The job, or <c>null</c> if there's no finished job with a file for that id.</returns>
    public async Task<DownloadJob?> RefreshAsync(Guid jobId, CancellationToken cancellationToken)
    {
        if (!_jobs.TryGetValue(jobId, out var job) || job.State != JobState.Done || job.FilePath is null || !File.Exists(job.FilePath))
        {
            return null;
        }

        job.State = JobState.Adding;
        try
        {
            job.InJellyfin = await AddToJellyfinAsync(job.FilePath, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            job.State = JobState.Done;
        }

        return job;
    }

    private async Task<bool> AddToJellyfinAsync(string file, CancellationToken cancellationToken)
    {
        try
        {
            if (await _refresher.AddAsync(file, cancellationToken).ConfigureAwait(false))
            {
                return true;
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // A failed refresh must not lose the download; the monitor fallback below still runs.
            _logger.LogWarning(ex, "Couldn't add {Path} to Jellyfin directly", file);
        }

        // Fall back to the library monitor, which picks the file up after its delay.
        _libraryMonitor.ReportFileSystemChanged(file);
        return false;
    }

    private void Fail(DownloadJob job, string message)
    {
        job.State = JobState.Failed;
        job.Error = message;
        _logger.LogWarning("Download of {VideoId} failed: {Message}", job.VideoId, message);
    }

    private void Trim()
    {
        foreach (var old in _jobs.Values
            .Where(j => j.State is JobState.Done or JobState.Failed)
            .OrderByDescending(j => j.CreatedAt)
            .Skip(MaxJobsKept))
        {
            _jobs.TryRemove(old.Id, out _);
        }
    }

    private sealed class InlineProgress(Action<double> report) : IProgress<double>
    {
        public void Report(double value) => report(value);
    }
}
