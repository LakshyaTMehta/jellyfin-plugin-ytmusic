using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Jellyfin.Plugin.YtMusic.Configuration;
using Jellyfin.Plugin.YtMusic.Models;
using MediaBrowser.Controller.MediaEncoding;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.YtMusic.Services;

/// <summary>
/// Runs yt-dlp. Arguments are always passed as a list, never through a shell.
/// </summary>
public sealed class YtDlpClient
{
    private static readonly TimeSpan _queryTimeout = TimeSpan.FromSeconds(60);
    private static readonly TimeSpan _downloadTimeout = TimeSpan.FromMinutes(30);

    private readonly CookieStore _cookies;
    private readonly IMediaEncoder _mediaEncoder;
    private readonly ILogger<YtDlpClient> _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="YtDlpClient"/> class.
    /// </summary>
    /// <param name="cookies">The cookie store.</param>
    /// <param name="mediaEncoder">Jellyfin's media encoder, for its ffmpeg path.</param>
    /// <param name="logger">The logger.</param>
    public YtDlpClient(CookieStore cookies, IMediaEncoder mediaEncoder, ILogger<YtDlpClient> logger)
    {
        _cookies = cookies;
        _mediaEncoder = mediaEncoder;
        _logger = logger;
    }

    private static PluginConfiguration Config => Plugin.Instance?.Configuration ?? new PluginConfiguration();

    /// <summary>
    /// Searches all of YouTube.
    /// </summary>
    /// <param name="query">The search text.</param>
    /// <param name="page">The 1-based page.</param>
    /// <param name="pageSize">Results per page.</param>
    /// <param name="inLibrary">Returns whether a video id is already in the library.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The video cards.</returns>
    public async Task<IReadOnlyList<SearchResult>> SearchAsync(string query, int page, int pageSize, Func<string, bool> inLibrary, CancellationToken cancellationToken)
    {
        var start = ((page - 1) * pageSize) + 1;
        var end = page * pageSize;
        var json = await RunJsonAsync(
            [
                "--flat-playlist",
                "--playlist-start", start.ToString(CultureInfo.InvariantCulture),
                "--playlist-end", end.ToString(CultureInfo.InvariantCulture),
                "ytsearch" + end.ToString(CultureInfo.InvariantCulture) + ":" + query
            ],
            cancellationToken).ConfigureAwait(false);
        return YtDlpOutput.ParseSearch(json, inLibrary);
    }

    /// <summary>
    /// Looks up one video.
    /// </summary>
    /// <param name="videoId">The validated video id.</param>
    /// <param name="inLibrary">Returns whether a video id is already in the library.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The video card, or <c>null</c>.</returns>
    public async Task<SearchResult?> GetVideoAsync(string videoId, Func<string, bool> inLibrary, CancellationToken cancellationToken)
    {
        var json = await RunJsonAsync(["--no-playlist", LinkClassifier.VideoUrl(videoId).ToString()], cancellationToken).ConfigureAwait(false);
        return YtDlpOutput.ParseVideo(json, inLibrary);
    }

    /// <summary>
    /// Lists a playlist's entries.
    /// </summary>
    /// <param name="playlistId">The validated playlist id.</param>
    /// <param name="inLibrary">Returns whether a video id is already in the library.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The playlist and its entries.</returns>
    public async Task<PlaylistInfo> GetPlaylistAsync(string playlistId, Func<string, bool> inLibrary, CancellationToken cancellationToken)
    {
        var json = await RunJsonAsync(["--flat-playlist", LinkClassifier.PlaylistUrl(playlistId).ToString()], cancellationToken).ConfigureAwait(false);
        return YtDlpOutput.ParsePlaylist(json, inLibrary);
    }

    /// <summary>
    /// Gets the yt-dlp version.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The version string.</returns>
    public async Task<string> GetVersionAsync(CancellationToken cancellationToken)
    {
        var result = await RunAsync(["--version"], TimeSpan.FromSeconds(15), null, cancellationToken).ConfigureAwait(false);
        return result.Stdout.Trim();
    }

    /// <summary>
    /// Downloads a video's audio into the library folder.
    /// </summary>
    /// <param name="videoId">The validated video id.</param>
    /// <param name="libraryPath">The library folder.</param>
    /// <param name="tempPath">A folder for partial files, outside the library.</param>
    /// <param name="progress">Receives progress percentages, and 100 once processing starts.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The saved file path.</returns>
    public async Task<string> DownloadAsync(string videoId, string libraryPath, string tempPath, IProgress<double> progress, CancellationToken cancellationToken)
    {
        string? filePath = null;
        var args = BuildDownloadArguments(videoId, libraryPath, tempPath, Config.AudioFormat, _mediaEncoder.EncoderPath);
        await RunAsync(
            args,
            _downloadTimeout,
            line =>
            {
                if (YtDlpOutput.TryParseLine(line, out var percent, out var path))
                {
                    if (percent is not null)
                    {
                        progress.Report(percent.Value);
                    }

                    filePath ??= path;
                }
            },
            cancellationToken).ConfigureAwait(false);

        return filePath ?? throw new YtDlpException("yt-dlp finished without reporting the saved file.");
    }

    /// <summary>
    /// Builds the download arguments (without the shared ones).
    /// </summary>
    /// <param name="videoId">The validated video id.</param>
    /// <param name="libraryPath">The library folder.</param>
    /// <param name="tempPath">A folder for partial files.</param>
    /// <param name="format">The audio format.</param>
    /// <param name="ffmpegPath">Jellyfin's ffmpeg, or empty to use yt-dlp's default.</param>
    /// <returns>The arguments.</returns>
    internal static List<string> BuildDownloadArguments(string videoId, string libraryPath, string tempPath, AudioFormat format, string? ffmpegPath)
    {
        var args = new List<string>
        {
            "--no-playlist",
            "--no-overwrites",
            "--no-simulate",
            "--newline",
            "--progress",
            "--progress-template", "download:" + YtDlpOutput.ProgressPrefix + " %(progress._percent_str)s",
            "--print", "after_move:" + YtDlpOutput.FilePrefix + " %(filepath)s",
            "-P", "home:" + libraryPath,
            "-P", "temp:" + tempPath,
            "-o", "%(artist,uploader,channel|Unknown Artist)s/%(track,title)s [%(id)s].%(ext)s",
            "--format", "bestaudio/best",
            "--extract-audio",
            "--audio-format", format.ToString().ToLowerInvariant(),
            "--audio-quality", "0",
            "--embed-metadata",
            "--embed-thumbnail",
            // Converting to PNG always runs the converter (a JPEG thumbnail
            // would skip it), so the 16:9 thumbnail is cropped to square cover art.
            "--convert-thumbnails", "png",
            "--ppa", "ThumbnailsConvertor:-vf crop=ih:ih"
        };

        if (!string.IsNullOrEmpty(ffmpegPath))
        {
            args.Add("--ffmpeg-location");
            args.Add(ffmpegPath);
        }

        args.Add(LinkClassifier.VideoUrl(videoId).ToString());
        return args;
    }

    private async Task<string> RunJsonAsync(List<string> args, CancellationToken cancellationToken)
    {
        args.Insert(0, "-J");
        var result = await RunAsync(args, _queryTimeout, null, cancellationToken).ConfigureAwait(false);
        return result.Stdout;
    }

    private async Task<(string Stdout, string Stderr)> RunAsync(IReadOnlyList<string> args, TimeSpan timeout, Action<string>? onLine, CancellationToken cancellationToken)
    {
        var psi = new ProcessStartInfo
        {
            FileName = string.IsNullOrWhiteSpace(Config.YtDlpPath) ? "yt-dlp" : Config.YtDlpPath,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
        };
        psi.ArgumentList.Add("--ignore-config");
        psi.ArgumentList.Add("--no-color");
        if (_cookies.Exists)
        {
            psi.ArgumentList.Add("--cookies");
            psi.ArgumentList.Add(_cookies.FilePath);
        }

        foreach (var arg in args)
        {
            psi.ArgumentList.Add(arg);
        }

        using var process = new Process { StartInfo = psi };
        try
        {
            process.Start();
        }
        catch (Win32Exception ex)
        {
            throw new YtDlpException("Couldn't start yt-dlp (" + psi.FileName + "). Is it installed and on Jellyfin's PATH?", ex);
        }

        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutCts.CancelAfter(timeout);
        var stdout = new StringBuilder();
        var stderr = new StringBuilder();
        var readOut = ReadLinesAsync(process.StandardOutput, line =>
        {
            onLine?.Invoke(line);
            stdout.AppendLine(line);
        });
        // With --print, yt-dlp is quiet and may write progress to stderr, so both streams are parsed.
        var readErr = ReadLinesAsync(process.StandardError, line =>
        {
            onLine?.Invoke(line);
            stderr.AppendLine(line);
        });

        try
        {
            await process.WaitForExitAsync(timeoutCts.Token).ConfigureAwait(false);
            await Task.WhenAll(readOut, readErr).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            process.Kill(entireProcessTree: true);
            if (cancellationToken.IsCancellationRequested)
            {
                throw;
            }

            throw new YtDlpException("yt-dlp timed out after " + timeout.TotalSeconds.ToString(CultureInfo.InvariantCulture) + " s.");
        }

        if (process.ExitCode != 0)
        {
            var message = YtDlpOutput.SummarizeError(stderr.ToString());
            _logger.LogWarning("yt-dlp exited with {ExitCode}: {Message}", process.ExitCode, message);
            throw new YtDlpException(message);
        }

        return (stdout.ToString(), stderr.ToString());
    }

    private static async Task ReadLinesAsync(StreamReader reader, Action<string> onLine)
    {
        string? line;
        while ((line = await reader.ReadLineAsync().ConfigureAwait(false)) is not null)
        {
            onLine(line);
        }
    }
}
