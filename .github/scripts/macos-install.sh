#!/bin/bash
# Builds ShareX.app with macos-app.sh and puts it in /Applications, in place of the one there, then opens it.
# Run it on a Mac, with ShareX not running: its files cannot be replaced under it, and this script quits nothing.
# usage: bash .github/scripts/macos-install.sh [arm64|x64]
set -euo pipefail

here="$(cd "$(dirname "$0")" && pwd)"
root="$(cd "$here/../.." && pwd)"
target="/Applications/ShareX.app"

if pgrep -x ShareX > /dev/null; then
    echo "ShareX is running: quit it (menu bar icon, Exit) and run this again" >&2
    exit 1
fi

bash "$here/macos-app.sh" "${1:-}"

if pgrep -x ShareX > /dev/null; then
    echo "ShareX was started meanwhile: quit it and run this again" >&2
    exit 1
fi

rm -rf "$target"
ditto "$root/artifacts/macos/ShareX.app" "$target"
codesign --verify --deep --strict "$target"
echo "Installed $target"
open "$target"
