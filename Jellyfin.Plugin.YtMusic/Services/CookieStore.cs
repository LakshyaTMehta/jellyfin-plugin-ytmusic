using System;
using System.IO;
using MediaBrowser.Common.Configuration;

namespace Jellyfin.Plugin.YtMusic.Services;

/// <summary>
/// Stores the optional YouTube cookies file outside the plugin's XML configuration.
/// </summary>
public sealed class CookieStore
{
    /// <summary>
    /// Initializes a new instance of the <see cref="CookieStore"/> class.
    /// </summary>
    /// <param name="paths">The application paths.</param>
    public CookieStore(IApplicationPaths paths)
    {
        ArgumentNullException.ThrowIfNull(paths);
        Directory = Path.Combine(paths.DataPath, "ytmusic");
        FilePath = Path.Combine(Directory, "cookies.txt");
    }

    /// <summary>
    /// Gets the plugin's data folder.
    /// </summary>
    public string Directory { get; }

    /// <summary>
    /// Gets the cookies file path.
    /// </summary>
    public string FilePath { get; }

    /// <summary>
    /// Gets a value indicating whether cookies are stored.
    /// </summary>
    public bool Exists => File.Exists(FilePath);

    /// <summary>
    /// Checks that text looks like a Netscape-format cookies file.
    /// </summary>
    /// <param name="text">The pasted text.</param>
    /// <returns><c>true</c> if it looks valid.</returns>
    public static bool LooksValid(string text)
    {
        foreach (var raw in text.Split('\n'))
        {
            var line = raw.Trim();
            if (line.Length == 0 || line.StartsWith('#'))
            {
                continue;
            }

            // domain, include-subdomains, path, secure, expiry, name, value
            if (line.Split('\t').Length >= 7 && line.Contains("youtube.com", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Saves the cookies, readable only by the Jellyfin user.
    /// </summary>
    /// <param name="text">The cookies file contents.</param>
    public void Save(string text)
    {
        System.IO.Directory.CreateDirectory(Directory);
        var normalized = text.Replace("\r\n", "\n", StringComparison.Ordinal);
        if (!normalized.StartsWith("# Netscape HTTP Cookie File", StringComparison.Ordinal))
        {
            // yt-dlp requires the header line.
            normalized = "# Netscape HTTP Cookie File\n" + normalized;
        }

        var temp = FilePath + ".tmp";
        var options = new FileStreamOptions { Mode = FileMode.Create, Access = FileAccess.Write };
        if (!OperatingSystem.IsWindows())
        {
            options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
        }

        using (var stream = new FileStream(temp, options))
        using (var writer = new StreamWriter(stream))
        {
            writer.Write(normalized.EndsWith('\n') ? normalized : normalized + "\n");
        }

        File.Move(temp, FilePath, overwrite: true);
    }

    /// <summary>
    /// Deletes the stored cookies.
    /// </summary>
    public void Delete()
    {
        if (Exists)
        {
            File.Delete(FilePath);
        }
    }
}
