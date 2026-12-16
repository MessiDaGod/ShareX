#!/bin/bash
# Puts ffmpeg and ffprobe on a CI Mac, for the recording check. A Mac does not come with them.
set -u

if command -v ffmpeg > /dev/null && command -v ffprobe > /dev/null; then
    exit 0
fi

if [ "$(uname -m)" = "x86_64" ]; then
    # Homebrew no longer has FFmpeg ready made for an Intel Mac and builds it and all it needs from source, which takes
    # longer than the rest of the check. A program built for Intel is downloaded instead. It is an older FFmpeg than
    # Homebrew's, so the recording is tried against both.
    release="https://github.com/eugeneware/ffmpeg-static/releases/download/b6.1.1"
    tmp=$(mktemp -d)
    for tool in ffmpeg ffprobe; do
        if curl -fsSL --retry 2 --max-time 240 "$release/$tool-darwin-x64.gz" -o "$tmp/$tool.gz" &&
            gunzip -f "$tmp/$tool.gz" && [ -f "$tmp/$tool" ]; then
            chmod +x "$tmp/$tool"
            sudo mkdir -p /usr/local/bin
            sudo cp "$tmp/$tool" /usr/local/bin/
        else
            echo "Could not download $tool"
        fi
    done
    if command -v ffmpeg > /dev/null; then
        ffmpeg -version | head -1
    else
        echo "No FFmpeg for this Mac, so the recording is not tried on it"
    fi
    exit 0
fi

HOMEBREW_NO_AUTO_UPDATE=1 HOMEBREW_NO_INSTALL_CLEANUP=1 brew install ffmpeg
ffmpeg -version | head -1
