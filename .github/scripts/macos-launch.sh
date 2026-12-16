#!/bin/bash
# Starts the macOS build, waits for the start-up line in its log, takes a picture of the screen and stops it.
# Fails when the app ends by itself or never finishes starting.
set -u

out="${RUNNER_TEMP:-/tmp}/launch"
app="ShareX/bin/Debug/osx-arm64/ShareX"
wait_seconds=90

find_logs() {
    find "$HOME/Library/Application Support/ShareX" "$HOME/Documents/ShareX" "$HOME/.config/ShareX" \
        -name 'ShareX-Log-*.txt' 2>/dev/null
}

mkdir -p "$out"
if [ ! -x "$app" ]; then
    app="ShareX/bin/Debug/osx-x64/ShareX"
fi

"$app" > "$out/stdout.txt" 2> "$out/stderr.txt" &
pid=$!
echo "Started $app as $pid"

started=0
ended=0
for _ in $(seq 1 "$wait_seconds"); do
    sleep 1
    if ! kill -0 "$pid" 2>/dev/null; then
        ended=1
        break
    fi
    if find_logs | tr '\n' '\0' | xargs -0 grep -qs "Startup time:"; then
        started=1
        break
    fi
done

code=0
if [ "$ended" = 1 ]; then
    wait "$pid"
    code=$?
    echo "The app ended by itself with exit code $code"
else
    # Let the first windows settle before the picture
    sleep 8
    screencapture -x "$out/screen.png" || echo "No screen picture"
    osascript -e 'tell application "System Events" to get name of every window of (first process whose unix id is '"$pid"')' > "$out/windows.txt" 2>&1 || true
    kill "$pid" 2>/dev/null
    for _ in 1 2 3 4 5 6 7 8 9 10; do
        kill -0 "$pid" 2>/dev/null || break
        sleep 1
    done
    kill -9 "$pid" 2>/dev/null
fi

mkdir -p "$out/Logs"
find_logs | while read -r log; do
    cp "$log" "$out/Logs/"
done
ls "$HOME/Library/Logs/DiagnosticReports" 2>/dev/null | grep -i sharex | while read -r report; do
    cp "$HOME/Library/Logs/DiagnosticReports/$report" "$out/"
done

echo "----- standard output"
cat "$out/stdout.txt"
echo "----- standard error"
cat "$out/stderr.txt"
echo "----- log"
cat "$out"/Logs/*.txt 2>/dev/null
echo "----- windows"
cat "$out/windows.txt" 2>/dev/null
echo "-----"

if [ "$ended" = 1 ]; then
    exit 1
fi
if [ "$started" != 1 ]; then
    echo "The app was still running after $wait_seconds seconds but never logged its start-up time"
    exit 1
fi
echo "The app started"
