{
  description = "Jellyfin plugin: search YouTube, play it embedded and download audio into your library";

  inputs.nixpkgs.url = "github:NixOS/nixpkgs/nixos-unstable";

  outputs = { self, nixpkgs }:
    let
      systems = [ "x86_64-linux" "aarch64-linux" ];
      forAllSystems = f: nixpkgs.lib.genAttrs systems (system: f nixpkgs.legacyPackages.${system});
      version = "1.0.0.0";
    in
    {
      packages = forAllSystems (pkgs: rec {
        # The plugin folder as Jellyfin expects it: <plugins>/YtMusic_<version>/{dll,meta.json}.
        jellyfin-plugin-ytmusic = pkgs.buildDotnetModule {
          pname = "jellyfin-plugin-ytmusic";
          inherit version;
          src = pkgs.lib.cleanSource ./.;
          projectFile = "Jellyfin.Plugin.YtMusic/Jellyfin.Plugin.YtMusic.csproj";
          nugetDeps = ./deps.json;
          dotnet-sdk = pkgs.dotnetCorePackages.sdk_10_0;
          dotnet-runtime = null;
          executables = [ ];
          dontDotnetFixup = true;

          installPhase = ''
            runHook preInstall
            dir=$out/YtMusic_${version}
            mkdir -p $dir
            cp Jellyfin.Plugin.YtMusic/bin/Release/net10.0/*/Jellyfin.Plugin.YtMusic.dll $dir/
            cat > $dir/meta.json <<EOF
            {
              "category": "General",
              "description": "Search YouTube, play it embedded and download audio into your library.",
              "guid": "7e846afc-8679-4ea4-802c-20adf1d6b7fd",
              "name": "YtMusic",
              "overview": "YouTube search, player and downloader",
              "owner": "LakshyaTMehta",
              "targetAbi": "12.4.0.0",
              "timestamp": "1970-01-01T00:00:00Z",
              "version": "${version}",
              "status": "Active",
              "autoUpdate": false,
              "assemblies": [ "Jellyfin.Plugin.YtMusic.dll" ]
            }
            EOF
            runHook postInstall
          '';

          meta = {
            description = "Jellyfin plugin to search, play and download YouTube audio";
            license = pkgs.lib.licenses.gpl3Only;
            platforms = pkgs.lib.platforms.linux;
          };
        };
        default = jellyfin-plugin-ytmusic;
      });

      devShells = forAllSystems (pkgs: {
        default = pkgs.mkShell {
          packages = with pkgs; [
            dotnetCorePackages.sdk_10_0
            yt-dlp
            ffmpeg
          ];
          DOTNET_CLI_TELEMETRY_OPTOUT = "1";
        };
      });
    };
}
