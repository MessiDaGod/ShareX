#!/bin/bash
# Starts the macOS build twice and stops it again: once as a first run, which has to reach the welcome window,
# and once with the welcome window switched off, which has to reach the main window.
# Each start leaves its log, a picture of the screen and the names of its windows under $RUNNER_TEMP/launch.
set -u

out="${RUNNER_TEMP:-/tmp}/launch"
app="ShareX/bin/Debug/osx-arm64/ShareX"
personal="$HOME/Library/Application Support/ShareX"
wait_seconds=90
failed=0

mkdir -p "$out"
if [ ! -x "$app" ]; then
    app="ShareX/bin/Debug/osx-x64/ShareX"
fi

# launch <name> <text the log must reach>
launch() {
    local name="$1" expect="$2" dir="$out/$1" pid started=0 ended=0 code=0
    mkdir -p "$dir"
    rm -f "$personal"/Logs/*.txt

    "$app" > "$dir/stdout.txt" 2> "$dir/stderr.txt" &
    pid=$!
    echo "===== $name: started $app as $pid"

    for _ in $(seq 1 "$wait_seconds"); do
        sleep 1
        if ! kill -0 "$pid" 2>/dev/null; then
            ended=1
            break
        fi
        if grep -qs "$expect" "$personal"/Logs/*.txt; then
            started=1
            break
        fi
    done

    if [ "$ended" = 1 ]; then
        wait "$pid"
        code=$?
        echo "The app ended by itself with exit code $code"
    else
        # Let the windows settle before the picture
        sleep 8
        screencapture -x "$dir/screen.png" || echo "No screen picture"
        osascript -e 'tell application "System Events" to get name of every window of (first process whose unix id is '"$pid"')' > "$dir/windows.txt" 2>&1 || true
        kill "$pid" 2>/dev/null
        for _ in 1 2 3 4 5 6 7 8 9 10; do
            kill -0 "$pid" 2>/dev/null || break
            sleep 1
        done
        kill -9 "$pid" 2>/dev/null
        wait "$pid" 2>/dev/null
    fi

    cp "$personal"/Logs/*.txt "$dir/" 2>/dev/null
    echo "----- standard output"
    cat "$dir/stdout.txt"
    echo "----- standard error"
    cat "$dir/stderr.txt"
    echo "----- log"
    cat "$dir"/ShareX-Log-*.txt 2>/dev/null
    echo "----- windows"
    cat "$dir/windows.txt" 2>/dev/null
    echo "-----"

    if [ "$ended" = 1 ]; then
        failed=1
    elif [ "$started" != 1 ]; then
        echo "$name: still running after $wait_seconds seconds, but the log never reached: $expect"
        failed=1
    else
        echo "$name: reached: $expect"
    fi
}

launch first-run "Start screen opening."

mkdir -p "$personal"
echo '{ "ShowStartScreen": false }' > "$personal/ApplicationConfig.json"
launch main-window "Startup time:"

ls "$HOME/Library/Logs/DiagnosticReports" 2>/dev/null | grep -i sharex | while read -r report; do
    cp "$HOME/Library/Logs/DiagnosticReports/$report" "$out/"
done

exit "$failed"
