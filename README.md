# Jellyfin YtMusic Plugin

Search all of YouTube from inside Jellyfin, play results in an embedded player, and download their audio straight into a music library, where it shows up on every Jellyfin client (web, Android, Finamp, …).

## Features

- **Search YouTube**: anything, not only music. Results are thumbnail cards with title, channel and duration, with "Load more" for further pages.
- **Paste a link**: a video (`youtube.com/watch`, `youtu.be`, `music.youtube.com`, Shorts) or a playlist. Playlists get a **Download all** button.
- **Embedded player**: click a card to play it with YouTube's privacy-enhanced embed (`youtube-nocookie.com`).
- **Download to library**: the audio is extracted with [yt-dlp](https://github.com/yt-dlp/yt-dlp), tagged (title, artist, date), given square cover art and saved as `Artist/Title [videoId].opus` (or m4a/mp3). The plugin then refreshes only that song's folder, so it appears in Jellyfin within a second, without a library scan.
- **Downloads tab**: live progress and clear error messages. Videos already downloaded are marked **In library**.

## Requirements

- Jellyfin **12.4** or newer.
- `yt-dlp` on the Jellyfin server's `PATH`, or a full path set in Settings. ffmpeg comes from Jellyfin's own configured encoder.
- A **Music** library that contains the download folder, with real-time monitoring on (the default) so new files appear without a manual scan.
- The download folder must be writable by the user Jellyfin runs as.

## Using it

The plugin adds a **YouTube** entry with a ▶ icon to the side menu of Jellyfin's **Dashboard**. The page is also linked from Dashboard → Plugins → YtMusic, and can be bookmarked as `…/web/#/configurationpage?name=YouTube`.

Jellyfin's web client only shows plugin pages to **administrators**, so the page and its API are admin-only.

1. Open the **Settings** tab and set **Library folder**, for example `/media/music/YouTube`. The status list at the top confirms that yt-dlp runs and that the folder is writable.
2. In **Search**, type anything or paste a link and press Enter.
3. Click a thumbnail to play it, or **Download to library** to save it.

### Cookies (optional)

YouTube sometimes blocks servers ("Sign in to confirm you're not a bot") or needs a login for age-restricted videos. In that case, export your youtube.com cookies in Netscape `cookies.txt` format from a browser where you're signed in, then paste them into **Settings → YouTube cookies**.

Cookies are stored in Jellyfin's data folder (`<data>/ytmusic/cookies.txt`, mode 600). They are never kept in the plugin's XML configuration and never sent to the browser.

## Install

### From the plugin repository (recommended)

1. In Jellyfin, open **Dashboard → Plugins → Repositories** (or the **Repositories** tab in **Catalog**) and add a repository:
   - **Name:** `YtMusic`
   - **URL:** `https://raw.githubusercontent.com/LakshyaTMehta/jellyfin-plugin-ytmusic/master/manifest.json`
2. Open **Catalog**, find **YtMusic** under *General* and install it.
3. Restart Jellyfin. New versions then show up as updates in the same catalog.

Each version in the repository is built from a tagged commit by this repo's [release workflow](.github/workflows/release.yaml), and is downloaded from its [GitHub release](https://github.com/LakshyaTMehta/jellyfin-plugin-ytmusic/releases) with a checksum.

### From a release zip

Download `ytmusic_<version>.zip` from [Releases](https://github.com/LakshyaTMehta/jellyfin-plugin-ytmusic/releases), unzip it into `<jellyfin-data>/plugins/YtMusic_<version>/`, and restart Jellyfin.

### From a build

```sh
dotnet build -c Release Jellyfin.Plugin.YtMusic
mkdir -p <jellyfin-data>/plugins/YtMusic_1.1.0.0
cp Jellyfin.Plugin.YtMusic/bin/Release/net10.0/Jellyfin.Plugin.YtMusic.dll <jellyfin-data>/plugins/YtMusic_1.1.0.0/
```

Then restart Jellyfin.

### NixOS

The flake builds the plugin folder as Jellyfin expects it:

```nix
# flake input
inputs.jellyfin-plugin-ytmusic.url = "github:LakshyaTMehta/jellyfin-plugin-ytmusic";

# in a NixOS module
{ config, inputs, lib, pkgs, ... }:
let
  plugin = inputs.jellyfin-plugin-ytmusic.packages.${pkgs.stdenv.hostPlatform.system}.default;
  dir = "YtMusic_${plugin.version}";
in {
  systemd.services.jellyfin = {
    path = [ pkgs.yt-dlp ];
    # Copied rather than symlinked: Jellyfin writes to the plugin's meta.json.
    preStart = lib.mkAfter ''
      plugins='${config.services.jellyfin.dataDir}/plugins'
      mkdir -p "$plugins"
      rm -rf "$plugins"/YtMusic_*
      cp -r --no-preserve=mode,ownership '${plugin}/${dir}' "$plugins/${dir}"
    '';
  };
}
```

## Development

```sh
nix develop          # .NET 10 SDK, yt-dlp, ffmpeg (or install them yourself)
dotnet build -c Release
dotnet test
```

- After changing NuGet dependencies, refresh the Nix lock file with `nix build .#default.fetch-deps && ./result deps.json`.
- The build treats warnings as errors and runs the StyleCop, Serilog and multithreading analyzers that Jellyfin uses. Please keep it warning-free.
- Unit tests cover link classification, yt-dlp output parsing, the in-library check, the folders refreshed for new downloads, and the download arguments.

### Releasing

1. Bump `version` and write the `changelog` in `build.yaml`, and bump `version` in `flake.nix` to match. Commit and push.
2. Tag the commit with the same version and push the tag:
   ```sh
   git tag -a v1.2.0.0 -m "1.2.0.0" && git push origin v1.2.0.0
   ```
3. The **Release Plugin** workflow checks that the tag matches `build.yaml`, runs the tests and builds the zip with [jprm](https://github.com/oddstr13/jellyfin-plugin-repository-manager). It then creates the GitHub release and commits the new version to `manifest.json`, so it appears in every Jellyfin server that added the repository.

### Layout

| Path | Purpose |
|---|---|
| `Api/YtMusicController.cs` | REST API under `/YtMusic` (search, download, jobs, status, cookies) |
| `Services/YtDlpClient.cs` | Runs yt-dlp (argument list, no shell, timeouts) |
| `Services/LinkClassifier.cs` | Tells links from search text; validates every id before it reaches yt-dlp |
| `Services/DownloadManager.cs` | Background download queue |
| `Services/LibraryRefresher.cs` | Adds each download to Jellyfin by refreshing only the folders on its path |
| `Services/LibraryIndex.cs` | "Already in library" check from `[videoId]` file names |
| `Web/youtube.html`, `Web/youtube.js` | The page (plain DOM, no frameworks) |

## License

GPL-3.0, like Jellyfin. See [LICENSE](LICENSE).

This plugin uses yt-dlp to download from YouTube. Make sure your use complies with YouTube's Terms of Service and the copyright of what you download.
