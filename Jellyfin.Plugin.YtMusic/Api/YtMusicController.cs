using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.IO;
using System.Linq;
using System.Net.Mime;
using System.Threading;
using System.Threading.Tasks;
using Jellyfin.Plugin.YtMusic.Models;
using Jellyfin.Plugin.YtMusic.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Jellyfin.Plugin.YtMusic.Api;

/// <summary>
/// The YouTube page's API. Every endpoint needs an administrator, matching
/// Jellyfin's web client, which only shows plugin pages to administrators.
/// </summary>
[ApiController]
[Route("YtMusic")]
[Authorize(Policy = "RequiresElevation")]
[Produces(MediaTypeNames.Application.Json)]
public sealed class YtMusicController : ControllerBase
{
    private readonly YtDlpClient _client;
    private readonly DownloadManager _downloads;
    private readonly LibraryIndex _index;
    private readonly CookieStore _cookies;

    /// <summary>
    /// Initializes a new instance of the <see cref="YtMusicController"/> class.
    /// </summary>
    /// <param name="client">The yt-dlp client.</param>
    /// <param name="downloads">The download manager.</param>
    /// <param name="index">The library index.</param>
    /// <param name="cookies">The cookie store.</param>
    public YtMusicController(YtDlpClient client, DownloadManager downloads, LibraryIndex index, CookieStore cookies)
    {
        _client = client;
        _downloads = downloads;
        _index = index;
        _cookies = cookies;
    }

    private static string LibraryPath => Plugin.Instance?.Configuration.LibraryPath ?? string.Empty;

    /// <summary>
    /// Searches all of YouTube, or resolves a pasted video or playlist link.
    /// </summary>
    /// <param name="q">Search text or a YouTube link.</param>
    /// <param name="page">The 1-based page, for text searches.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The results.</returns>
    [HttpGet("Search")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status502BadGateway)]
    public async Task<ActionResult<SearchResponse>> Search([FromQuery, Required] string q, [FromQuery] int page = 1, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(q) || q.Length > 500)
        {
            return BadRequest("Enter something to search for.");
        }

        page = Math.Clamp(page, 1, 50);
        var pageSize = Math.Clamp(Plugin.Instance?.Configuration.ResultsPerPage ?? 20, 5, 50);
        var root = LibraryPath;
        bool InLibrary(string id) => _index.Contains(root, id);

        try
        {
            var input = LinkClassifier.Classify(q);
            switch (input.Kind)
            {
                case InputKind.Video:
                    var video = await _client.GetVideoAsync(input.Value, InLibrary, cancellationToken).ConfigureAwait(false);
                    return new SearchResponse(video is null ? [] : [video], false);
                case InputKind.Playlist:
                    var playlist = await _client.GetPlaylistAsync(input.Value, InLibrary, cancellationToken).ConfigureAwait(false);
                    return new SearchResponse([playlist.Playlist, .. playlist.Entries], false);
                default:
                    var results = await _client.SearchAsync(input.Value, page, pageSize, InLibrary, cancellationToken).ConfigureAwait(false);
                    return new SearchResponse(results, results.Count >= pageSize);
            }
        }
        catch (YtDlpException ex)
        {
            return StatusCode(StatusCodes.Status502BadGateway, ex.Message);
        }
    }

    /// <summary>
    /// Queues one video for download into the library.
    /// </summary>
    /// <param name="videoId">The YouTube video id.</param>
    /// <param name="title">The title to show while queued.</param>
    /// <returns>The job.</returns>
    [HttpPost("Download/{videoId}")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public ActionResult<DownloadJob> Download([FromRoute] string videoId, [FromQuery] string? title)
    {
        if (!LinkClassifier.IsVideoId(videoId))
        {
            return BadRequest("Not a YouTube video id.");
        }

        return _downloads.Enqueue(videoId, Shorten(title) ?? videoId, LinkClassifier.ThumbnailUrl(videoId));
    }

    /// <summary>
    /// Queues every entry of a playlist that isn't in the library yet.
    /// </summary>
    /// <param name="playlistId">The YouTube playlist id.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The queued jobs.</returns>
    [HttpPost("DownloadPlaylist/{playlistId}")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status502BadGateway)]
    public async Task<ActionResult<IReadOnlyList<DownloadJob>>> DownloadPlaylist([FromRoute] string playlistId, CancellationToken cancellationToken)
    {
        if (!LinkClassifier.IsPlaylistId(playlistId))
        {
            return BadRequest("Not a YouTube playlist id.");
        }

        var root = LibraryPath;
        try
        {
            var playlist = await _client.GetPlaylistAsync(playlistId, id => _index.Contains(root, id), cancellationToken).ConfigureAwait(false);
            return playlist.Entries
                .Where(e => !e.InLibrary)
                .Select(e => _downloads.Enqueue(e.Id, e.Title, e.ThumbnailUrl))
                .ToList();
        }
        catch (YtDlpException ex)
        {
            return StatusCode(StatusCodes.Status502BadGateway, ex.Message);
        }
    }

    /// <summary>
    /// Lists recent download jobs, newest first.
    /// </summary>
    /// <returns>The jobs.</returns>
    [HttpGet("Jobs")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public ActionResult<IReadOnlyList<DownloadJob>> Jobs() => Ok(_downloads.Jobs);

    /// <summary>
    /// Adds a finished download to Jellyfin's library now, refreshing only its folder.
    /// </summary>
    /// <param name="jobId">The job id.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The job.</returns>
    [HttpPost("Jobs/{jobId}/Refresh")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<DownloadJob>> RefreshJob([FromRoute] Guid jobId, CancellationToken cancellationToken)
    {
        var job = await _downloads.RefreshAsync(jobId, cancellationToken).ConfigureAwait(false);
        return job is null ? NotFound("No finished download with a file for that job.") : job;
    }

    /// <summary>
    /// Reports whether yt-dlp, the library folder and cookies are ready.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The status.</returns>
    [HttpGet("Status")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public async Task<ActionResult<StatusResponse>> Status(CancellationToken cancellationToken)
    {
        string? version = null;
        string? error = null;
        try
        {
            version = await _client.GetVersionAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (YtDlpException ex)
        {
            error = ex.Message;
        }

        var root = LibraryPath;
        return new StatusResponse(version, error, _cookies.Exists, root, !string.IsNullOrEmpty(root) && Directory.Exists(root), IsWritable(root));
    }

    /// <summary>
    /// Stores YouTube cookies (Netscape cookies.txt format).
    /// </summary>
    /// <param name="body">The cookies.</param>
    /// <returns>No content.</returns>
    [HttpPut("Cookies")]
    [Consumes(MediaTypeNames.Application.Json)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public ActionResult SaveCookies([FromBody, Required] CookiesRequest body)
    {
        ArgumentNullException.ThrowIfNull(body);
        if (string.IsNullOrWhiteSpace(body.Cookies) || body.Cookies.Length > 1_000_000 || !CookieStore.LooksValid(body.Cookies))
        {
            return BadRequest("That doesn't look like a cookies.txt export with youtube.com cookies.");
        }

        _cookies.Save(body.Cookies);
        return NoContent();
    }

    /// <summary>
    /// Deletes the stored cookies.
    /// </summary>
    /// <returns>No content.</returns>
    [HttpDelete("Cookies")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public ActionResult DeleteCookies()
    {
        _cookies.Delete();
        return NoContent();
    }

    private static string? Shorten(string? title)
        => string.IsNullOrWhiteSpace(title) ? null : (title.Length > 300 ? title[..300] : title);

    private static bool IsWritable(string root)
    {
        if (string.IsNullOrEmpty(root) || !Directory.Exists(root))
        {
            return false;
        }

        try
        {
            var probe = Path.Combine(root, ".ytmusic-write-test");
            using (System.IO.File.Create(probe, 1, FileOptions.DeleteOnClose))
            {
            }

            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }
}
