using Jellyfin.Plugin.YtMusic.Services;
using MediaBrowser.Controller;
using MediaBrowser.Controller.Plugins;
using Microsoft.Extensions.DependencyInjection;

namespace Jellyfin.Plugin.YtMusic;

/// <summary>
/// Registers the plugin's services.
/// </summary>
public class PluginServiceRegistrator : IPluginServiceRegistrator
{
    /// <inheritdoc />
    public void RegisterServices(IServiceCollection serviceCollection, IServerApplicationHost applicationHost)
    {
        serviceCollection.AddSingleton<CookieStore>();
        serviceCollection.AddSingleton<LibraryIndex>();
        serviceCollection.AddSingleton<LibraryRefresher>();
        serviceCollection.AddSingleton<YtDlpClient>();
        serviceCollection.AddSingleton<DownloadManager>();
        serviceCollection.AddHostedService(sp => sp.GetRequiredService<DownloadManager>());
    }
}
