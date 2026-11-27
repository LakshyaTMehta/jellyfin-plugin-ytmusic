using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;

namespace Jellyfin.Plugin.YtMusic.Services;

/// <summary>
/// Knows which YouTube videos are already in the library, from the
/// <c>[videoId]</c> that downloads carry in their file names.
/// </summary>
public sealed partial class LibraryIndex
{
    private static readonly TimeSpan _maxAge = TimeSpan.FromSeconds(30);

    private readonly object _lock = new();
    private readonly Func<DateTimeOffset> _clock;
    private HashSet<string> _ids = new(StringComparer.Ordinal);
    private string? _root;
    private DateTimeOffset _builtAt = DateTimeOffset.MinValue;

    /// <summary>
    /// Initializes a new instance of the <see cref="LibraryIndex"/> class.
    /// </summary>
    public LibraryIndex()
        : this(() => DateTimeOffset.UtcNow)
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="LibraryIndex"/> class with a custom clock.
    /// </summary>
    /// <param name="clock">Returns the current time.</param>
    internal LibraryIndex(Func<DateTimeOffset> clock)
    {
        _clock = clock;
    }

    /// <summary>
    /// Extracts the video id from a downloaded file name such as <c>Song [dQw4w9WgXcQ].opus</c>.
    /// </summary>
    /// <param name="fileName">The file name or path.</param>
    /// <returns>The video id, or <c>null</c> if the name has none.</returns>
    public static string? ExtractVideoId(string fileName)
    {
        var match = IdInNameRegex().Match(Path.GetFileName(fileName));
        return match.Success ? match.Groups[1].Value : null;
    }

    /// <summary>
    /// Checks whether a video is already in the library folder.
    /// </summary>
    /// <param name="root">The library folder.</param>
    /// <param name="videoId">The video id.</param>
    /// <returns><c>true</c> if a downloaded file for the video exists.</returns>
    public bool Contains(string root, string videoId)
    {
        lock (_lock)
        {
            if (!string.Equals(root, _root, StringComparison.Ordinal) || _clock() - _builtAt > _maxAge)
            {
                _ids = Scan(root);
                _root = root;
                _builtAt = _clock();
            }

            return _ids.Contains(videoId);
        }
    }

    /// <summary>
    /// Records a newly downloaded video without rescanning.
    /// </summary>
    /// <param name="videoId">The video id.</param>
    public void Add(string videoId)
    {
        lock (_lock)
        {
            _ids.Add(videoId);
        }
    }

    private static HashSet<string> Scan(string root)
    {
        var ids = new HashSet<string>(StringComparer.Ordinal);
        if (string.IsNullOrEmpty(root) || !Directory.Exists(root))
        {
            return ids;
        }

        var options = new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true };
        foreach (var file in Directory.EnumerateFiles(root, "*]*", options))
        {
            var id = ExtractVideoId(file);
            if (id is not null)
            {
                ids.Add(id);
            }
        }

        return ids;
    }

    [GeneratedRegex(@"\[([A-Za-z0-9_-]{11})\]\.[A-Za-z0-9]{2,5}$")]
    private static partial Regex IdInNameRegex();
}
