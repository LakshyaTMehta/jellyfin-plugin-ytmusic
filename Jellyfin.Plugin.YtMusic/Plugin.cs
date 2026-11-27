using System;
using System.Collections.Generic;
using Jellyfin.Plugin.YtMusic.Configuration;
using MediaBrowser.Common.Configuration;
using MediaBrowser.Common.Plugins;
using MediaBrowser.Model.Plugins;
using MediaBrowser.Model.Serialization;

namespace Jellyfin.Plugin.YtMusic;

/// <summary>
/// The YtMusic plugin.
/// </summary>
public class Plugin : BasePlugin<PluginConfiguration>, IHasWebPages
{
    /// <summary>
    /// Initializes a new instance of the <see cref="Plugin"/> class.
    /// </summary>
    /// <param name="applicationPaths">Instance of the <see cref="IApplicationPaths"/> interface.</param>
    /// <param name="xmlSerializer">Instance of the <see cref="IXmlSerializer"/> interface.</param>
    public Plugin(IApplicationPaths applicationPaths, IXmlSerializer xmlSerializer)
        : base(applicationPaths, xmlSerializer)
    {
        Instance = this;
    }

    /// <inheritdoc />
    public override string Name => "YtMusic";

    /// <inheritdoc />
    public override Guid Id => Guid.Parse("7e846afc-8679-4ea4-802c-20adf1d6b7fd");

    /// <inheritdoc />
    public override string Description => "Search YouTube, play it embedded and download audio into your library.";

    /// <summary>
    /// Gets the current plugin instance.
    /// </summary>
    public static Plugin? Instance { get; private set; }

    /// <inheritdoc />
    public IEnumerable<PluginPageInfo> GetPages()
    {
        var prefix = GetType().Namespace + ".Web.";
        return
        [
            // One page for search, downloads and settings: Jellyfin opens the
            // menu page when the plugin's Settings is clicked as well.
            new PluginPageInfo
            {
                Name = "YouTube",
                DisplayName = "YouTube",
                EmbeddedResourcePath = prefix + "youtube.html",
                EnableInMainMenu = true,
                MenuIcon = "smart_display"
            },
            new PluginPageInfo
            {
                Name = "ytmusic.js",
                EmbeddedResourcePath = prefix + "youtube.js"
            }
        ];
    }
}
