#!/bin/bash
# Puts ffmpeg and ffprobe on a CI Mac, for the recording check. A Mac does not come with them.
set -u

if command -v ffmpeg > /dev/null && command -v ffprobe > /dev/null; then
    exit 0
fi

if [ "$(uname -m)" = "x86_64" ]; then
    # Homebrew has to build much of FFmpeg from source on an Intel Mac, which takes longer than the rest of the check
    tmp=$(mktemp -d)
    for tool in ffmpeg ffprobe; do
        if curl -fsSL --retry 2 --max-time 180 "https://evermeet.cx/ffmpeg/getrelease/$tool/zip" -o "$tmp/$tool.zip" &&
            unzip -oq "$tmp/$tool.zip" -d "$tmp" && [ -f "$tmp/$tool" ]; then
            chmod +x "$tmp/$tool"
            sudo mkdir -p /usr/local/bin
            sudo cp "$tmp/$tool" /usr/local/bin/
        else
            echo "Could not download $tool"
        fi
    done
    if command -v ffmpeg > /dev/null; then
        ffmpeg -version | head -1
        exit 0
    fi
fi

HOMEBREW_NO_AUTO_UPDATE=1 HOMEBREW_NO_INSTALL_CLEANUP=1 brew install ffmpeg
ffmpeg -version | head -1
