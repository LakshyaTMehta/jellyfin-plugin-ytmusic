using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Library;
using MediaBrowser.Controller.Providers;
using MediaBrowser.Model.IO;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.YtMusic.Services;

/// <summary>
/// Adds a downloaded file to Jellyfin right away by refreshing only the folders
/// on its path, instead of waiting for the library monitor or scanning a library.
/// </summary>
public sealed class LibraryRefresher
{
    private readonly ILibraryManager _libraryManager;
    private readonly IFileSystem _fileSystem;
    private readonly ILogger<LibraryRefresher> _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="LibraryRefresher"/> class.
    /// </summary>
    /// <param name="libraryManager">The library manager.</param>
    /// <param name="fileSystem">The file system.</param>
    /// <param name="logger">The logger.</param>
    public LibraryRefresher(ILibraryManager libraryManager, IFileSystem fileSystem, ILogger<LibraryRefresher> logger)
    {
        _libraryManager = libraryManager;
        _fileSystem = fileSystem;
        _logger = logger;
    }

    /// <summary>
    /// Lists the folders to refresh for a file: from the nearest folder Jellyfin
    /// already knows down to the file's own folder.
    /// </summary>
    /// <param name="filePath">The downloaded file.</param>
    /// <param name="isKnownFolder">Returns whether Jellyfin already has an item for a folder.</param>
    /// <returns>The folders, outermost first; empty if no ancestor is in a library.</returns>
    internal static IReadOnlyList<string> FoldersToRefresh(string filePath, Func<string, bool> isKnownFolder)
    {
        var chain = new List<string>();
        for (var dir = Path.GetDirectoryName(filePath); !string.IsNullOrEmpty(dir); dir = Path.GetDirectoryName(dir))
        {
            chain.Add(dir);
            if (isKnownFolder(dir))
            {
                chain.Reverse();
                return chain;
            }
        }

        return [];
    }

    /// <summary>
    /// Adds a downloaded file to the library.
    /// </summary>
    /// <param name="filePath">The downloaded file.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns><c>true</c> if the file's folder is in a library and was refreshed.</returns>
    public async Task<bool> AddAsync(string filePath, CancellationToken cancellationToken)
    {
        var folders = FoldersToRefresh(filePath, dir => FindFolder(dir) is not null);
        if (folders.Count == 0)
        {
            _logger.LogWarning("{Path} is not inside any Jellyfin library; add its folder to a Music library", filePath);
            return false;
        }

        // Each pass is non-recursive: it picks up the next new subfolder (or the
        // file itself) and reads its metadata, without walking anything else.
        foreach (var dir in folders)
        {
            var folder = FindFolder(dir);
            if (folder is null)
            {
                _logger.LogWarning("Jellyfin didn't pick up {Folder}; it will appear after the next scan", dir);
                return false;
            }

            var options = new MetadataRefreshOptions(new DirectoryService(_fileSystem));
            await folder.ValidateChildren(new Progress<double>(), options, recursive: false, allowRemoveRoot: false, cancellationToken).ConfigureAwait(false);
        }

        var added = _libraryManager.FindByPath(filePath, false) is not null;
        if (!added)
        {
            _logger.LogWarning("Refreshed {Folder} but Jellyfin has no item for {Path}", folders[^1], filePath);
        }

        return added;
    }

    private Folder? FindFolder(string dir) => _libraryManager.FindByPath(dir, true) as Folder;
}
