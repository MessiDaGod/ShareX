#!/bin/bash
# Makes ShareX.app: a build that carries its own .NET, inside a bundle Finder can start, signed for the Mac it is
# made on. Run it on a Mac.
# usage: bash .github/scripts/macos-app.sh [arm64|x64] [output folder] [check]
#   The processor is this Mac's own unless given. The folder is artifacts/macos unless given.
#   "check" starts the app from the bundle once, waits for it to finish starting, and stops it again.
set -euo pipefail

here="$(cd "$(dirname "$0")" && pwd)"
root="$(cd "$here/../.." && pwd)"
arch="${1:-}"
out="${2:-$root/artifacts/macos}"
check="${3:-}"

if [ -z "$arch" ]; then
    arch=$(uname -m)
fi
if [ "$arch" = "x86_64" ]; then
    arch=x64
fi
if [ "$arch" != "arm64" ] && [ "$arch" != "x64" ]; then
    echo "The processor is arm64 or x64, not $arch" >&2
    exit 2
fi

app="$out/ShareX.app"
version=$(sed -n 's:.*<Version>\(.*\)</Version>.*:\1:p' "$root/Directory.build.props" | head -1)
logo="$root/ShareX.HelpersLib/Resources/ShareX_Logo.png"

rm -rf "$app" "$out/publish" "$out/ShareX.iconset"
mkdir -p "$app/Contents/MacOS" "$app/Contents/Resources"

# The runtime alone does not reach the libraries the app is built from, so the system is named as well
dotnet publish "$root/ShareX/ShareX.csproj" --configuration Release --runtime "osx-$arch" --self-contained true \
    -p:ShareXTargetOS=macos --output "$out/publish" --nologo
cp -R "$out/publish/." "$app/Contents/MacOS/"
rm -rf "$out/publish"

# The icon, in every size macOS asks for, from the one logo the source has
mkdir -p "$out/ShareX.iconset"
for size in 16 32 128 256 512; do
    sips -z "$size" "$size" "$logo" --out "$out/ShareX.iconset/icon_${size}x${size}.png" > /dev/null
    sips -z "$((size * 2))" "$((size * 2))" "$logo" --out "$out/ShareX.iconset/icon_${size}x${size}@2x.png" > /dev/null
done
iconutil --convert icns "$out/ShareX.iconset" --output "$app/Contents/Resources/ShareX.icns"
rm -rf "$out/ShareX.iconset"

cat > "$app/Contents/Info.plist" <<PLIST
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0">
<dict>
    <key>CFBundleName</key>
    <string>ShareX</string>
    <key>CFBundleDisplayName</key>
    <string>ShareX</string>
    <key>CFBundleIdentifier</key>
    <string>com.getsharex.ShareX</string>
    <key>CFBundleExecutable</key>
    <string>ShareX</string>
    <key>CFBundleIconFile</key>
    <string>ShareX</string>
    <key>CFBundlePackageType</key>
    <string>APPL</string>
    <key>CFBundleInfoDictionaryVersion</key>
    <string>6.0</string>
    <key>CFBundleShortVersionString</key>
    <string>$version</string>
    <key>CFBundleVersion</key>
    <string>$version</string>
    <key>LSMinimumSystemVersion</key>
    <string>14.0</string>
    <key>LSApplicationCategoryType</key>
    <string>public.app-category.utilities</string>
    <key>NSHighResolutionCapable</key>
    <true/>
    <key>NSMicrophoneUsageDescription</key>
    <string>ShareX records sound from the input you choose when a screen recording is set to have sound.</string>
    <key>NSHumanReadableCopyright</key>
    <string>Copyright (c) 2007-2026 ShareX Team</string>
</dict>
</plist>
PLIST

# macOS ties what the user has allowed the app (Screen Recording, Accessibility) to its signature. Signed with the
# certificate macos-signing-identity.sh makes, a rebuilt app is still the same app. With none, each build is a new app
# and is asked again.
identity="${SHAREX_SIGN_IDENTITY:-ShareX Local}"
signed=""
if security find-identity -p codesigning 2>/dev/null | grep -q "\"$identity\""; then
    if codesign --force --deep --sign "$identity" "$app" && codesign --verify --deep --strict "$app"; then
        signed="$identity"
        echo "Signed with the certificate $identity"
    else
        echo "Signing with the certificate $identity failed" >&2
    fi
fi
if [ -z "$signed" ]; then
    codesign --force --deep --sign - "$app"
    codesign --verify --deep --strict "$app"
    echo "Signed with no certificate: macOS will ask again for Screen Recording after each build."
    echo "bash .github/scripts/macos-signing-identity.sh makes a certificate for this Mac, once."
fi

archive="$out/ShareX-$version-macos-$arch.zip"
rm -f "$archive"
ditto -c -k --keepParent "$app" "$archive"
echo "Made $app"
echo "Made $archive ($(du -h "$archive" | cut -f1))"

if [ "$check" = "check" ]; then
    logs="$HOME/Library/Application Support/ShareX/Logs"
    rm -f "$logs"/*.txt
    "$app/Contents/MacOS/ShareX" > "$out/check-stdout.txt" 2> "$out/check-stderr.txt" &
    pid=$!
    started=0
    for _ in $(seq 1 90); do
        sleep 1
        kill -0 "$pid" 2>/dev/null || break
        if grep -qs "Startup time:" "$logs"/*.txt; then
            started=1
            break
        fi
    done
    if kill -0 "$pid" 2>/dev/null; then
        kill "$pid" 2>/dev/null || true
        sleep 3
        kill -9 "$pid" 2>/dev/null || true
    fi
    wait "$pid" 2>/dev/null || true
    if [ "$started" = 1 ]; then
        echo "The app in the bundle started"
    else
        echo "The app in the bundle did not finish starting" >&2
        cat "$out/check-stderr.txt" >&2
        cat "$logs"/*.txt >&2 2>/dev/null || true
        exit 1
    fi
fi
