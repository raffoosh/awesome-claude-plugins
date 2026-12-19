#!/usr/bin/env bash
# Builds the plugin and puts a ready-to-install folder and zip in ./dist
#   ./build.sh            -> Jellyfin 12.x
#   ./build.sh 10.11.11   -> Jellyfin 10.11.x
set -euo pipefail
cd "$(dirname "$0")"

JELLYFIN_VERSION="${1:-12.4.0}"
PLUGIN_DIR="dist/MusicVideoFinder_1.0.0.0"

rm -rf dist
dotnet publish Jellyfin.Plugin.MusicVideoFinder -c Release -p:JellyfinVersion="$JELLYFIN_VERSION" -o dist/publish
mkdir -p "$PLUGIN_DIR"
cp dist/publish/Jellyfin.Plugin.MusicVideoFinder.dll "$PLUGIN_DIR/"
(cd dist && zip -qr "music-video-finder_1.0.0.0_jellyfin-${JELLYFIN_VERSION}.zip" "$(basename "$PLUGIN_DIR")")
rm -rf dist/publish
echo "Built $PLUGIN_DIR and dist/music-video-finder_1.0.0.0_jellyfin-${JELLYFIN_VERSION}.zip"
