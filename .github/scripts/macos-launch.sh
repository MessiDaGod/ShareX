#!/bin/bash
# Starts the macOS build three times and stops it again:
#   first-run    a first run, which has to reach the welcome window
#   main-window  the welcome window switched off, which has to reach the main window
#   capture      started with -PrintScreen, then handed -ActiveWindow by a second start; each has to save a picture.
#                A hotkey is pressed, a region is dragged and recorded, a long text is captured while it scrolls and
#                the mouse highlighter is switched on as well, and what each did is reported
#   menu         started with -silent: a click on the Dock icon has to bring the main window up, the ShareX menu in the
#                menu bar has to hold About ShareX and Settings, and Quit in it has to end the app. Fails nothing yet
#   dock         with Show ShareX in the Dock off: the Dock has to be without it, and the main window has to come up
#                in front when asked for. Fails nothing yet
#   upload       with an upload among the tasks after a capture, to a custom uploader at a server on this Mac: the
#                server has to receive the picture, and its address has to end up on the clipboard. Fails nothing yet
#   print        with Print among the tasks after a capture: a capture has to bring up macOS's print panel, which
#                Escape closes. Fails nothing yet
#   noffmpeg     with FFmpeg's path set to one that is not there: a recording has to come out as a .mov file made
#                by the system's screencapture tool. Fails nothing yet
#   sound        a recording with the first sound input FFmpeg lists, where this Mac has one. Fails nothing yet
#   retina       beside a second display of two pixels to a point, made for this start alone. What the app makes of
#                it is reported and fails nothing yet
# Each start leaves its log, a picture of the screen and the names of its windows under $RUNNER_TEMP/launch.
set -u

here="$(dirname "$0")"
out="${RUNNER_TEMP:-/tmp}/launch"
app="ShareX/bin/Debug/osx-arm64/ShareX"
personal="$HOME/Library/Application Support/ShareX"
shots="$HOME/Pictures/ShareX"
wait_seconds=90
failed=0
check=""

mkdir -p "$out"
if [ ! -x "$app" ]; then
    app="ShareX/bin/Debug/osx-x64/ShareX"
fi

# Two helpers built once. The first finds an element of a window through the accessibility API; without it System Events
# is asked, which takes up to two minutes a look. The second is the mouse, which the script otherwise starts as source
ax="$out/macos-ax"
if ! swiftc -O "$here/macos-ax.swift" -o "$ax" > "$out/macos-ax-build.txt" 2>&1; then
    echo "The accessibility helper did not build: $(grep -m 5 "error" "$out/macos-ax-build.txt" | tr '\n' ' ' | cut -c1-600)"
    ax=""
fi
drag="$out/macos-drag"
if ! swiftc -O "$here/macos-drag.swift" -o "$drag" > "$out/macos-drag-build.txt" 2>&1; then
    drag=""
fi

count_shots() {
    find "$shots" -name '*.png' 2>/dev/null | wc -l | tr -d ' '
}

# wait_for_shots <how many> <seconds>
wait_for_shots() {
    for _ in $(seq 1 "$2"); do
        if [ "$(count_shots)" -ge "$1" ]; then
            # Let the file be finished
            sleep 2
            return 0
        fi
        sleep 1
    done
    return 1
}

size_of() {
    sips -g pixelWidth -g pixelHeight "$1" 2>/dev/null | awk '/pixel/ { printf "%s ", $2 }'
}

# newer_shot <marker file> <seconds>: waits for a picture written after the marker and prints its path
newer_shot() {
    local file
    for _ in $(seq 1 "$2"); do
        file=$(find "$shots" -name '*.png' -newer "$1" 2>/dev/null | head -1)
        if [ -n "$file" ]; then
            # Let the file be finished
            sleep 2
            echo "$file"
            return 0
        fi
        sleep 1
    done
    return 1
}

# hand_over <folder> <argument> [a file for it]: a second start hands the argument to the app that is running, and ends
hand_over() {
    local pid dir="$1"
    shift
    "$app" "$@" >> "$dir/second-stdout.txt" 2>> "$dir/second-stderr.txt" &
    pid=$!
    for _ in $(seq 1 30); do
        kill -0 "$pid" 2>/dev/null || break
        sleep 1
    done
    if kill -0 "$pid" 2>/dev/null; then
        echo "The start with $1 did not end by itself"
        kill -9 "$pid" 2>/dev/null
    fi
    wait "$pid" 2>/dev/null
}

# The name, the place and the size in points of each of the app's windows
window_places() {
    osascript -e 'tell application "System Events" to get {name, position, size} of every window of (first process whose name is "ShareX")' 2>&1 | head -c 500
}

# The names of the app's windows, as the system lists them
window_names() {
    osascript -e 'tell application "System Events" to get name of every window of (first process whose name is "ShareX")' 2>&1 | head -c 400
}

# Waits for the window a region is dragged in, for up to 30 seconds, and then a little longer for it to take the mouse.
# A drag that comes before the window selects nothing, and a slow Mac takes its time with it
wait_for_selection() {
    local tries=0

    while [ "$tries" -lt 30 ] && ! window_names | grep -q "Region capture"; do
        tries=$((tries + 1))
        sleep 1
    done
    sleep 5
}

# ui_element <click|find|locate> <window name, or "*"> <name, or a role and a number such as "AXButton 2">
# Looks through everything in a ShareX window for the element whose accessibility name, title, description, help or value
# is the one given, or for the given element of a role, counted in the window's order. Clicks it, says it is there or
# gives its middle in points. Prints "pressed", "found" or "<x> <y>". When there is none it says so, and every element's
# role, names and place go to ui-elements.txt. "*" for the window looks through all of the app's windows, which is how a
# menu that has opened is reached: it is a window without a name.
ui_element() {
    local answer code

    if [ -n "$ax" ]; then
        answer=$("$ax" "$(pgrep -o -x ShareX)" "$1" "$2" "$3" "$out/ui-elements.txt" 2>&1)
        code=$?
        # 3: the helper may not use accessibility here. Anything else is its answer
        if [ "$code" != 3 ]; then
            echo "$answer" | head -c 600
            return
        fi
        echo "The accessibility helper cannot be used here: $answer" >> "$out/ui-elements.txt"
        ax=""
    fi

    osascript - "$1" "$2" "$3" "$out/ui-elements.txt" <<'APPLESCRIPT' 2>&1 | head -c 600
on run argv
    set verb to item 1 of argv
    set windowName to item 2 of argv
    set wanted to item 3 of argv
    set dumpPath to item 4 of argv
    set wantedRole to ""
    set wantedIndex to 0
    if wanted starts with "AX" and wanted contains " " then
        set AppleScript's text item delimiters to " "
        set wantedRole to text item 1 of wanted
        set wantedIndex to (text item 2 of wanted) as integer
        set AppleScript's text item delimiters to ""
    end if
    set roleCount to 0
    set seen to {}
    set firstError to ""
    with timeout of 60 seconds
        tell application "System Events" to tell (first process whose name is "ShareX")
            if windowName is "*" then
                set everything to entire contents
            else
                set everything to entire contents of window windowName
            end if
            repeat with i from 1 to count of everything
                set e to item i of everything
                set r to ""
                set labels to {}
                try
                    set r to (value of attribute "AXRole" of e) as text
                on error message
                    if firstError is "" then set firstError to message
                end try
                repeat with k in {"AXTitle", "AXDescription", "AXHelp", "AXValue", "AXIdentifier"}
                    try
                        set end of labels to (value of attribute (contents of k) of e) as text
                    on error
                        set end of labels to ""
                    end try
                end repeat
                set hit to false
                if wantedRole is not "" then
                    if r is wantedRole then
                        set roleCount to roleCount + 1
                        if roleCount is wantedIndex then set hit to true
                    end if
                else if labels contains wanted then
                    set hit to true
                end if
                if hit then
                    if verb is "click" then
                        click e
                        return "pressed"
                    else if verb is "locate" then
                        set p to value of attribute "AXPosition" of e
                        set s to value of attribute "AXSize" of e
                        return ((((item 1 of p) + (item 1 of s) / 2) as integer) as text) & " " & ((((item 2 of p) + (item 2 of s) / 2) as integer) as text)
                    end if
                    return "found"
                end if
                set place to ""
                try
                    set p to value of attribute "AXPosition" of e
                    set s to value of attribute "AXSize" of e
                    set place to ((item 1 of p) as text) & "," & ((item 2 of p) as text) & " " & ((item 1 of s) as text) & "x" & ((item 2 of s) as text)
                end try
                set AppleScript's text item delimiters to "|"
                set end of seen to r & "|" & (labels as text) & "|" & place
                set AppleScript's text item delimiters to ""
            end repeat
        end tell
    end timeout
    set AppleScript's text item delimiters to linefeed
    set dump to "== " & windowName & ": " & wanted & linefeed & "first error: " & firstError & linefeed & (seen as text) & linefeed
    set AppleScript's text item delimiters to ""
    try
        set f to open for access (POSIX file dumpPath) with write permission
        write dump to f starting at eof
        close access f
    on error
        try
            close access (POSIX file dumpPath)
        end try
    end try
    return "no " & wanted & " among " & (count of seen) & " elements; see ui-elements.txt"
end run
APPLESCRIPT
}

# check_recording <folder> <label> <job> <x1> <y1> <x2> <y2> <what the drag is in pixels>
# Starts a recording job, drags its area, lets it record, stops it and says what the file holds. Fails nothing yet.
check_recording() {
    local dir="$1" label="$2" job="$3" video="" name

    if ! command -v ffmpeg > /dev/null; then
        echo "$label: no FFmpeg here, so $job was not tried"
        return
    fi

    touch "$dir/record-mark"
    sleep 1
    hand_over "$dir" "-$job"
    wait_for_selection
    swift "$here/macos-drag.swift" "$4" "$5" "$6" "$7" > "$dir/$job-drag.txt" 2>&1
    sleep 10
    screencapture -x "$dir/$job-recording.png"
    echo "$label: $job: windows while recording: $(osascript -e 'tell application "System Events" to get name of every window of (first process whose name is "ShareX")' 2>&1 | head -c 300)"
    hand_over "$dir" -StopScreenRecording

    for _ in $(seq 1 60); do
        # A GIF is made from an .mp4 that is deleted once the GIF is written, so a GIF job waits for the GIF
        if [ "$job" = ScreenRecorderGIF ]; then
            video=$(find "$shots" -name '*.gif' -newer "$dir/record-mark" 2>/dev/null | head -1)
        else
            video=$(find "$shots" -name '*.mp4' -newer "$dir/record-mark" 2>/dev/null | head -1)
        fi
        # A recording that is still being written or encoded has FFmpeg running
        if [ -n "$video" ] && ! pgrep -x ffmpeg > /dev/null; then
            break
        fi
        sleep 1
    done

    if [ -n "$video" ]; then
        sleep 2
        name=$(basename "$video")
        echo "$label: $job wrote $name, $(wc -c < "$video" | tr -d ' ') bytes: width, height, frames, seconds: $(ffprobe -v error -select_streams v:0 -count_frames -show_entries stream=width,height,nb_read_frames,duration -of csv=p=0 "$video" 2>&1 | tr '\n' ' ')for a drag of $8"
        cp "$video" "$dir/$job-$name"
    else
        echo "$label: $job wrote no file"
        screencapture -x "$dir/$job-after.png"
        osascript -e 'tell application "System Events" to key code 53' 2>> "$dir/keys.txt"
    fi
}

# check_scrolling <folder> <label>
# check_pause <folder> <label>
# Records a region for about six seconds, pauses for eight, records about six more and stops. The video has to be
# about twelve seconds long, not twenty: the pause is left out. Fails nothing yet.
check_pause() {
    local dir="$1" label="$2" video=""

    if ! command -v ffmpeg > /dev/null; then
        echo "$label: no FFmpeg here, so a paused recording was not tried"
        return
    fi

    touch "$dir/record-mark"
    sleep 1
    hand_over "$dir" -ScreenRecorder
    wait_for_selection
    swift "$here/macos-drag.swift" 200 200 600 500 > "$dir/pause-drag.txt" 2>&1
    sleep 6
    hand_over "$dir" -PauseScreenRecording
    sleep 3
    screencapture -x "$dir/pause-paused.png"
    sleep 5
    hand_over "$dir" -PauseScreenRecording
    sleep 6
    screencapture -x "$dir/pause-resumed.png"
    hand_over "$dir" -StopScreenRecording

    for _ in $(seq 1 60); do
        video=$(find "$shots" -name '*.mp4' -newer "$dir/record-mark" 2>/dev/null | grep -v -E -- '-part[0-9]+\.mp4$|-joined\.mp4$' | head -1)
        if [ -n "$video" ] && ! pgrep -x ffmpeg > /dev/null; then
            break
        fi
        sleep 1
    done

    grep -hs -E "Screen recording paused|Screen recording resumed|parts joined|parts could not" "$personal"/Logs/*.txt | tail -4 | sed "s/^/$label: pause: /"
    if [ -n "$video" ]; then
        sleep 2
        echo "$label: pause: wrote $(basename "$video"), $(wc -c < "$video" | tr -d ' ') bytes: width, height, frames, seconds: $(ffprobe -v error -select_streams v:0 -count_frames -show_entries stream=width,height,nb_read_frames,duration -of csv=p=0 "$video" 2>&1 | tr '\n' ' ')for about 12 seconds recorded around a pause of 8"
        cp "$video" "$dir/pause-$(basename "$video")"
    else
        echo "$label: pause: no file was written"
        osascript -e 'tell application "System Events" to key code 53' 2>> "$dir/keys.txt"
    fi
    ls "$shots"/*/*-part*.mp4 2>/dev/null | sed "s/^/$label: pause: a part was left behind: /"
}

# check_restart <folder> <label>
# Records for about six seconds, presses Restart on the recording bar through its accessibility name, records about five
# more and stops: the video should hold only the five. Fails nothing yet.
check_restart() {
    local dir="$1" label="$2" video="" pressed

    if ! command -v ffmpeg > /dev/null; then
        echo "$label: no FFmpeg here, so Restart was not tried"
        return
    fi

    touch "$dir/restart-mark"
    sleep 1
    hand_over "$dir" -ScreenRecorder
    wait_for_selection
    swift "$here/macos-drag.swift" 200 200 600 500 > "$dir/restart-drag.txt" 2>&1
    sleep 6
    # By its name, else as the bar's second button: Pause, Restart, Stop, Abort
    pressed=$(click_element "ShareX - Screen recording" Restart)
    case "$pressed" in
        clicked*) ;;
        *) pressed="$(click_element "ShareX - Screen recording" "AXButton 2") as the second button; by its name: $pressed" ;;
    esac
    echo "$label: restart: the Restart button: $pressed"
    sleep 7
    screencapture -x "$dir/restart-after.png"
    hand_over "$dir" -StopScreenRecording

    for _ in $(seq 1 60); do
        video=$(find "$shots" -name '*.mp4' -newer "$dir/restart-mark" 2>/dev/null | grep -v -E -- '-part[0-9]+\.mp4$|-joined\.mp4$' | head -1)
        if [ -n "$video" ] && ! pgrep -x ffmpeg > /dev/null; then
            break
        fi
        sleep 1
    done

    grep -hs "Screen recording restarted" "$personal"/Logs/*.txt | tail -1 | sed "s/^/$label: restart: /"
    if [ -n "$video" ]; then
        sleep 2
        echo "$label: restart: wrote $(basename "$video"): width, height, frames, seconds: $(ffprobe -v error -select_streams v:0 -count_frames -show_entries stream=width,height,nb_read_frames,duration -of csv=p=0 "$video" 2>&1 | tr '\n' ' ')for about 5 seconds after a restart at 6"
    else
        echo "$label: restart: no file was written"
        osascript -e 'tell application "System Events" to key code 53' 2>> "$dir/keys.txt"
    fi
}

# check_noffmpeg <folder>
# Records a region for about eight seconds with FFmpeg's path set to one that is not there, so the system's screencapture
# tool records it into a .mov file. Says how it went and what came out. Fails nothing yet.
check_noffmpeg() {
    local dir="$1" label=noffmpeg video=""

    touch "$dir/noffmpeg-mark"
    sleep 1
    hand_over "$dir" -ScreenRecorder
    wait_for_selection
    swift "$here/macos-drag.swift" 200 200 600 500 > "$dir/noffmpeg-drag.txt" 2>&1
    sleep 8
    screencapture -x "$dir/noffmpeg-recording.png"
    echo "$label: windows while recording: $(osascript -e 'tell application "System Events" to get name of every window of (first process whose name is "ShareX")' 2>&1 | head -c 300)"
    hand_over "$dir" -StopScreenRecording

    for _ in $(seq 1 40); do
        video=$(find "$shots" -name '*.mov' -newer "$dir/noffmpeg-mark" 2>/dev/null | head -1)
        if [ -n "$video" ] && ! pgrep -x screencapture > /dev/null; then
            break
        fi
        sleep 1
    done

    grep -hs -E "FFmpeg was not found|with screencapture|screencapture ended|screencapture went on|screencapture did not stop|Screen recording" "$personal"/Logs/*.txt | tail -6 | cut -c1-300 | sed "s/^/$label: /"
    if [ -n "$video" ]; then
        sleep 2
        echo "$label: wrote $(basename "$video"), $(wc -c < "$video" | tr -d ' ') bytes: width, height, frames, seconds: $(ffprobe -v error -select_streams v:0 -count_frames -show_entries stream=width,height,nb_read_frames,duration -of csv=p=0 "$video" 2>&1 | tr '\n' ' ')for a drag of 400 by 300 recorded about 8 seconds"
        cp "$video" "$dir/noffmpeg-$(basename "$video")"
    else
        echo "$label: no .mov file was written"
        screencapture -x "$dir/noffmpeg-after.png"
        osascript -e 'tell application "System Events" to key code 53' 2>> "$dir/keys.txt"
    fi
}

# Opens a long text in TextEdit, starts a scrolling capture, drags an area inside the text and says how tall the picture
# came out. The area is 300 by 500, so anything taller was joined from more than one picture. Fails nothing yet.
check_scrolling() {
    local dir="$1" label="$2" line editor

    # Numbers right across each line, and lines short enough not to wrap: lines that look alike inside the dragged
    # area cannot be told apart, and the capture then ends as failed, as it should
    seq 1 400 | awk '{ printf "%03d  %05d  %07d  %05d  %03d\n", $1, $1 * 7, $1 * 1013, $1 * 31, $1 }' > "$dir/long.txt"
    open -a TextEdit "$dir/long.txt"
    sleep 6
    # Through System Events: TextEdit itself does not answer a script here, and waiting for it takes two minutes
    osascript -e 'with timeout of 15 seconds' \
        -e 'tell application "System Events" to tell (first process whose name is "TextEdit")' \
        -e 'set position of window 1 to {0, 40}' -e 'set size of window 1 to {380, 660}' \
        -e 'end tell' -e 'end timeout' 2>> "$dir/keys.txt"
    sleep 2
    echo "$label: the long text's window is at: $(osascript -e 'tell application "System Events" to get {position, size} of window 1 of (first process whose name is "TextEdit")' 2>&1 | head -c 80)"
    hand_over "$dir" -ScrollingCapture
    sleep 8
    screencapture -x "$dir/scrolling-open.png"
    swift "$here/macos-drag.swift" 40 130 340 630 > "$dir/scrolling-drag.txt" 2>&1

    for _ in $(seq 1 120); do
        line=$(grep -hs "Scrolling capture ended" "$personal"/Logs/*.txt | tail -1)
        [ -n "$line" ] && break
        sleep 1
    done

    sleep 3
    screencapture -x "$dir/scrolling-done.png"
    if [ -n "$line" ]; then
        echo "$label: $line"
    else
        echo "$label: the scrolling capture did not end in two minutes"
        osascript -e 'tell application "System Events" to key code 53' 2>> "$dir/keys.txt"
    fi
    editor=$(osascript -e 'tell application "System Events" to get unix id of (first process whose name is "TextEdit")' 2>> "$dir/keys.txt")
    case "$editor" in
        ''|*[!0-9]*) ;;
        *) kill "$editor" 2>/dev/null ;;
    esac
}

# check_highlighter <folder> <label>
# Switches the mouse highlighter on, holds the left button down on the bare desktop and takes a picture of the screen
# while it is held, which has to show a ring around the mouse. Then the highlighter is switched off. Fails nothing yet.
check_highlighter() {
    local dir="$1" label="$2" hold

    # Finder is brought forward first: switching the highlighter on must not take the keyboard away from it
    osascript -e 'tell application "Finder" to activate' 2>> "$dir/keys.txt"
    sleep 2
    hand_over "$dir" -MouseHighlighter
    sleep 5
    echo "$label: highlighter on: in front: $(osascript -e 'tell application "System Events" to get name of first process whose frontmost is true' 2>&1 | head -c 80), windows: $(osascript -e 'tell application "System Events" to get name of every window of (first process whose name is "ShareX")' 2>&1 | head -c 300)"
    swift "$here/macos-drag.swift" 20 400 8 > "$dir/highlighter-hold.txt" 2>&1 &
    hold=$!
    for _ in $(seq 1 60); do
        grep -q Pressed "$dir/highlighter-hold.txt" 2>/dev/null && break
        sleep 1
    done
    sleep 2
    screencapture -x "$dir/highlighter-held.png"
    wait "$hold" 2>/dev/null
    echo "$label: highlighter: $(tr '\n' ' ' < "$dir/highlighter-hold.txt")"
    echo "$label: $(grep -hs "Mouse highlighter" "$personal"/Logs/*.txt | tail -3 | tr '\n' ' ')"
    hand_over "$dir" -MouseHighlighter
    sleep 3
    echo "$label: highlighter off: windows: $(osascript -e 'tell application "System Events" to get name of every window of (first process whose name is "ShareX")' 2>&1 | head -c 300)"
}

# check_tools <folder> <label>
# Opens the tools a person uses after a capture, one after another, and keeps a picture of the screen with each in front.
# The pictures are for a person to look at; what is reported is each tool's windows and what the log gained. The
# windows are left open, each over the last. Fails nothing.
check_tools() {
    local dir="$1" label="$2" picture gif job lines log

    log=$(ls "$personal"/Logs/*.txt 2>/dev/null | head -1)
    lines=$(wc -l < "$log" | tr -d ' ')
    picture=$(find "$shots" -name '*.png' -size +20k | head -1)
    echo "$label: tools are given $(basename "$picture")"

    for job in OCR ImageEditor PinToScreenFromFile; do
        hand_over "$dir" "-$job" "$picture"
        sleep 14
        screencapture -x "$dir/tool-$job.png"
        echo "$label: $job: windows: $(window_names)"
    done

    # The pinned picture is the whole screen and stays on top, so the tools after it would open out of sight
    hand_over "$dir" -PinToScreenCloseAll
    sleep 2

    for job in OpenHistory OpenImageHistory ColorPicker QRCode HashCheck ClipboardViewer VideoConverter ImageCombiner; do
        hand_over "$dir" "-$job"
        sleep 8
        screencapture -x "$dir/tool-$job.png"
        echo "$label: $job: windows: $(window_names)"
    done

    check_trimmer "$dir" "$label"

    # The rest of the tools, each with the picture or the GIF where it takes a file. The window named first is the one
    # in front. The two that fill the screen come last
    gif=$(find "$shots" -name '*.gif' | head -1)
    for job in PhotoEditor PixelEditor ImageBeautifier ImageEffects Metadata; do
        hand_over "$dir" "-$job" "$picture"
        sleep 8
        screencapture -x "$dir/tool-$job.png"
        echo "$label: $job: windows: $(window_names)"
    done
    if [ -n "$gif" ]; then
        hand_over "$dir" -AnimatedGifTrimmer "$gif"
        sleep 10
        screencapture -x "$dir/tool-AnimatedGifTrimmer.png"
        echo "$label: AnimatedGifTrimmer with $(basename "$gif"): windows: $(window_names)"
    fi
    for job in BackgroundRemover ImageComparer IconConverter ImageSplitter ImageResizer ImageConverter ImageWatermark ImageThumbnailer VideoThumbnailer AutoCapture NetworkMonitor ToggleActionsToolbar MonitorTest; do
        hand_over "$dir" "-$job"
        sleep 8
        screencapture -x "$dir/tool-$job.png"
        echo "$label: $job: windows: $(window_names)"
    done
    hand_over "$dir" -ImageViewer "$picture"
    sleep 8
    screencapture -x "$dir/tool-ImageViewer.png"
    echo "$label: ImageViewer: windows: $(window_names)"

    echo "$label: tools: the log gained $(tail -n +"$((lines + 1))" "$log" | grep -c "Exception") exceptions:"
    tail -n +"$((lines + 1))" "$log" | grep -A 4 "Exception" | cut -c1-300 | head -60
}

# check_trimmer <folder> <label>
# Opens the paused recording in the video trimmer, which plays it with AVFoundation and builds its filmstrip with FFmpeg,
# and presses its Play button through the accessibility names the app gives its buttons. A button that then reads Pause
# means the video is playing. Fails nothing yet.
check_trimmer() {
    local dir="$1" label="$2" video pressed

    video=$(ls "$dir"/pause-*.mp4 2>/dev/null | head -1)
    if [ -z "$video" ]; then
        echo "$label: trimmer: no recording to open, so the video trimmer was not tried"
        return
    fi

    hand_over "$dir" -VideoTrimmer "$video"
    sleep 12
    screencapture -x "$dir/tool-VideoTrimmer.png"
    echo "$label: trimmer: windows: $(window_names)"

    osascript -e 'tell application "System Events" to set frontmost of (first process whose name is "ShareX") to true' 2>> "$dir/keys.txt"
    sleep 1
    # By its name, else as the window's third button: Browse, Previous frame, Play
    pressed=$(click_element "ShareX - Video trimmer" Play)
    case "$pressed" in
        clicked*) ;;
        *) pressed="$(click_element "ShareX - Video trimmer" "AXButton 3") as the third button; by its name: $pressed" ;;
    esac
    echo "$label: trimmer: the Play button: $pressed"
    sleep 3
    screencapture -x "$dir/tool-VideoTrimmer-playing.png"
    if grep -qs "The video player started playing" "$personal"/Logs/*.txt; then
        echo "$label: trimmer: the log says the video started playing"
    else
        echo "$label: trimmer: the log does not say the video started playing: see tool-VideoTrimmer-playing.png"
    fi
    grep -hs -E "video player could not|video player st|VideoTrimmer|AVFoundation" "$personal"/Logs/*.txt | tail -4 | cut -c1-300 | sed "s/^/$label: trimmer: log: /"
}

# inside_window <window name> <x> <y>: whether the point is inside the window. An element scrolled out of sight still
# has a place, and a click there lands on whatever lies under it: on a small screen that was the Dock, which opened
# Messages. A window whose place cannot be read lets the click through
inside_window() {
    local frame
    frame=$(osascript -e "tell application \"System Events\" to get {position, size} of window \"$1\" of (first process whose name is \"ShareX\")" 2> /dev/null | tr -d ' ')
    awk -F, -v x="$2" -v y="$3" '{ if (NF != 4) exit 0; exit !(x >= $1 && x < $1 + $3 && y >= $2 && y < $2 + $4) }' <<< "$frame"
}

# click_element <window name> <name>: clicks the middle of an element with the mouse, for what takes a real click, such
# as a page in the settings list
click_element() {
    local place
    place=$(ui_element locate "$1" "$2")
    case "$place" in
        [0-9]*" "[0-9]*)
            # shellcheck disable=SC2086
            if [ "$1" != "*" ] && ! inside_window "$1" $place; then
                echo "not clicked: its place, $place, is outside the window"
                return
            fi
            # shellcheck disable=SC2086
            if [ -n "$drag" ]; then
                "$drag" $place 0.1 > /dev/null 2>&1
            else
                swift "$here/macos-drag.swift" $place 0.1 > /dev/null 2>&1
            fi
            echo "clicked at $place"
            ;;
        *)
            echo "$place"
            ;;
    esac
}

# check_startup <folder>: runs while the settings are open. Ticks "Open ShareX when you sign in to this Mac" on the
# Integration page, looks for the launch agent that writes, and unticks it. Fails nothing yet
check_startup() {
    local dir="$1" agent="$HOME/Library/LaunchAgents/com.getsharex.ShareX.plist" settings="ShareX - Application settings"
    local option="Open ShareX when you sign in to this Mac"

    echo "startup: the Integration page: $(click_element "$settings" Integration)"
    sleep 2
    # Pressed through accessibility first: a dialog of the system's may lie over the option, as on the CI Macs
    echo "startup: the sign-in option: $(ui_element click "$settings" "$option")"
    sleep 3
    if [ ! -f "$agent" ]; then
        echo "startup: the sign-in option, with the mouse: $(click_element "$settings" "$option")"
        sleep 3
    fi
    screencapture -x "$dir/menu-settings-startup.png"
    if [ -f "$agent" ]; then
        echo "startup: ticked: the launch agent was written: $(plutil -p "$agent" 2>&1 | tr -s ' \n' ' ' | cut -c1-400)"
        echo "startup: launchd knows it: $(launchctl print "gui/$(id -u)/com.getsharex.ShareX" 2>&1 | grep -E "state|path|program" | head -3 | tr -s ' \n' ' ' | cut -c1-300)"
    else
        echo "startup: ticked: no launch agent at $agent"
    fi
    echo "startup: the sign-in option again: $(ui_element click "$settings" "$option")"
    sleep 3
    if [ -f "$agent" ]; then
        echo "startup: the sign-in option again, with the mouse: $(click_element "$settings" "$option")"
        sleep 3
    fi
    if [ -f "$agent" ]; then
        echo "startup: unticked: the launch agent is still there"
        rm -f "$agent"
    else
        echo "startup: unticked: the launch agent was taken away"
    fi

    # A picture of every page of the settings, to look for what does not belong on a Mac
    local page
    for page in General Theme Integration Paths Settings "Main window" "Clipboard formats" Upload History Print Proxy Advanced; do
        echo "settings: the $page page: $(click_element "$settings" "$page")"
        sleep 2
        screencapture -x "$dir/settings-$(echo "$page" | tr -d ' ').png"
    done
}

# raise_window <window name>: brings one of the app's windows over its others, so a click with the mouse reaches it
raise_window() {
    osascript -e 'tell application "System Events" to tell (first process whose name is "ShareX")' -e 'set frontmost to true' -e "perform action \"AXRaise\" of window \"$1\"" -e 'end tell' > /dev/null 2>&1
    sleep 1
}

# print_diagnostics <folder> <label> <the main window's name>: opens Display diagnostics from the main window's Debug
# menu, has it copy its report and prints the report
print_diagnostics() {
    local dir="$1" label="$2" main="$3" diagnostics="ShareX - Display diagnostics"

    raise_window "$main"
    echo "$label: Debug: $(click_element "$main" Debug)"
    sleep 3
    screencapture -x "$dir/$label-debug-menu.png"
    echo "$label: Display diagnostics in its menu: $(click_element "*" "Display diagnostics...")"
    sleep 8
    echo "$label: after Display diagnostics: windows: $(window_names)"
    screencapture -x "$dir/$label-diagnostics.png"
    printf 'not copied' | pbcopy
    echo "$label: Copy to clipboard: $(ui_element click "$diagnostics" "Copy to clipboard")"
    sleep 3
    echo "$label: the report, $(pbpaste | wc -l | tr -d ' ') lines:"
    pbpaste | cut -c1-200 | head -120 | sed "s/^/$label: report: /"
}

# check_windows <folder>: runs while the main window is up. Opens Display diagnostics, Hotkey settings and Task settings
# from the main window's list and keeps a picture of each, the Task settings page by page, to look for what does not
# belong on a Mac. Display diagnostics is asked to copy its report, which is printed. Fails nothing
check_windows() {
    local dir="$1" main page log lines task="ShareX - Task settings"

    log=$(ls "$personal"/Logs/*.txt 2>/dev/null | head -1)
    lines=$(wc -l < "$log" | tr -d ' ')
    main=$(osascript -e 'tell application "System Events" to get name of first window of (first process whose name is "ShareX")' 2>&1 | head -c 100)
    echo "windows: the main window is named: $main"

    print_diagnostics "$dir" windows "$main"

    raise_window "$main"
    echo "windows: Hotkey settings: $(click_element "$main" "Hotkey settings...")"
    sleep 6
    echo "windows: after Hotkey settings: windows: $(window_names)"
    screencapture -x "$dir/windows-hotkeys.png"

    raise_window "$main"
    echo "windows: Task settings: $(click_element "$main" "Task settings...")"
    sleep 6
    echo "windows: after Task settings: windows: $(window_names)"
    for page in Notifications Image Effects Thumbnail Capture "Region capture" "Screen recorder" OCR "File naming" "Clipboard upload" "Uploader filters" Tools "Image editor" "Mouse highlighter" Actions "Watch folders" Advanced; do
        echo "windows: Task settings, the $page page: $(click_element "$task" "$page")"
        sleep 2
        screencapture -x "$dir/task-settings-$(echo "$page" | tr -d ' ').png"
    done

    echo "windows: the log gained $(tail -n +"$((lines + 1))" "$log" | grep -c "Exception") exceptions:"
    tail -n +"$((lines + 1))" "$log" | grep -A 4 "Exception" | cut -c1-300 | head -40
}

# check_secret <label>: says how the value the uploader settings keep encrypted stands in the file, and who may read the
# key it is encrypted with. A value the app could not decrypt is null to it, and is written back as nothing
check_secret() {
    local keys="$HOME/Library/Application Support/ShareX.Keys" value
    value=$(python3 -c 'import json, sys; print(json.load(open(sys.argv[1], encoding="utf-8-sig")).get("Paste_eeUserKey"))' "$personal/UploadersConfig.json" 2>&1 | tail -1 | cut -c1-200)
    case "$value" in
        '$MacOSEncrypted$'*) echo "$1: the secret is in the settings file encrypted, ${#value} characters" ;;
        *) echo "$1: the secret is in the settings file as: $value" ;;
    esac
    echo "$1: the key file: $(stat -f '%Sp, %z bytes' "$keys/settings.key" 2>&1 | cut -c1-120); its folder: $(stat -f '%Sp' "$keys" 2>&1 | cut -c1-120)"
}

# check_menu <folder>: runs while the app started with -silent is up, and ends it
check_menu() {
    local dir="$1" pid menu

    pid=$(osascript -e 'tell application "System Events" to get unix id of (first process whose name is "ShareX")' 2>> "$dir/keys.txt")
    menu='menu 1 of menu bar item 2 of menu bar 1 of (first process whose name is "ShareX")'
    echo "menu: started silent: windows: $(window_names)"

    # The Dock icon, which has to bring the main window up
    osascript -e 'tell application "System Events" to click UI element "ShareX" of list 1 of (first process whose name is "Dock")' >> "$dir/keys.txt" 2>&1
    sleep 5
    echo "menu: after a click on the Dock icon: windows: $(window_names)"

    osascript -e 'tell application "System Events" to set frontmost of (first process whose name is "ShareX") to true' 2>> "$dir/keys.txt"
    sleep 2
    echo "menu: the ShareX menu holds: $(osascript -e "tell application \"System Events\" to get name of every menu item of $menu" 2>&1 | head -c 400)"

    osascript -e "tell application \"System Events\" to click menu item 1 of $menu" >> "$dir/keys.txt" 2>&1
    sleep 5
    echo "menu: after the first item: windows: $(window_names)"
    screencapture -x "$dir/menu-about.png"

    osascript -e "tell application \"System Events\" to click menu item 3 of $menu" >> "$dir/keys.txt" 2>&1
    sleep 6
    echo "menu: after the third item: windows: $(window_names)"
    screencapture -x "$dir/menu-settings.png"
    check_startup "$dir"

    osascript -e "tell application \"System Events\" to click (last menu item of $menu)" >> "$dir/keys.txt" 2>&1
    case "$pid" in
        ''|*[!0-9]*)
            echo "menu: the app was not found, so Quit was not checked: $pid"
            return
            ;;
    esac
    for _ in $(seq 1 30); do
        kill -0 "$pid" 2>/dev/null || break
        sleep 1
    done
    if kill -0 "$pid" 2>/dev/null; then
        echo "menu: Quit left the app running: windows: $(window_names)"
    else
        echo "menu: Quit ended the app. Its log ends: $(tail -n 2 "$personal"/Logs/*.txt | tr '\n' ' ' | cut -c1-200)"
        echo "menu: the settings file was written: $(ls -l "$personal/ApplicationConfig.json" 2>&1 | cut -c1-160)"
        check_secret menu
    fi
}

# check_upload <folder>: runs while the app is up with an upload to the server on this Mac among the tasks after a capture
check_upload() {
    local dir="$1"

    pbcopy < /dev/null
    hand_over "$dir" -PrintScreen
    for _ in $(seq 1 40); do
        [ -s "$out/upload-server.txt" ] && break
        sleep 1
    done
    sleep 4
    if [ -s "$out/upload-server.txt" ]; then
        sed 's/^/upload: the server received: /' "$out/upload-server.txt"
    else
        echo "upload: the server received nothing"
    fi
    echo "upload: the clipboard holds: $(pbpaste | head -c 200)"
    grep -hs -E "Upload|upload" "$personal"/Logs/*.txt | grep -v -E "UploadersConfig|Arguments|CommandLine" | tail -5 | cut -c1-300 | sed "s/^/upload: log: /"
}

# check_print <folder>: runs while the app is up with Print among the tasks after a capture. A capture should bring up
# macOS's print panel, which the CI Macs show with no printer in it; Escape closes it again
check_print() {
    local dir="$1"

    hand_over "$dir" -PrintScreen
    sleep 12
    screencapture -x "$dir/print-panel.png"
    echo "print: after a capture: windows: $(window_names)"
    echo "print: sheets and dialogs: $(osascript -e 'tell application "System Events" to get {name, subrole} of every window of (first process whose name is "ShareX")' 2>&1 | head -c 300)"
    osascript -e 'tell application "System Events" to set frontmost of (first process whose name is "ShareX") to true' 2>> "$dir/keys.txt"
    sleep 1
    osascript -e 'tell application "System Events" to key code 53' 2>> "$dir/keys.txt"
    sleep 4
    echo "print: after Escape: windows: $(window_names)"
    grep -hs -E "printed|Printing was cancelled|Could not print|Printer not found" "$personal"/Logs/*.txt | tail -3 | cut -c1-300 | sed "s/^/print: log: /"
}

# Runs while the app is up with Show ShareX in the Dock off
check_dock() {
    local dir="$1"

    sleep 3
    echo "dock: the Dock holds: $(osascript -e 'tell application "System Events" to get name of every UI element of list 1 of (first process whose name is "Dock")' 2>&1 | head -c 400)"
    echo "dock: windows at the start: $(window_names)"
    osascript -e 'tell application "Finder" to activate' 2>> "$dir/keys.txt"
    sleep 2
    hand_over "$dir" -OpenMainWindow
    sleep 4
    echo "dock: after -OpenMainWindow: in front: $(osascript -e 'tell application "System Events" to get name of first process whose frontmost is true' 2>&1 | head -c 80), windows: $(window_names)"
    screencapture -x "$dir/dock-main.png"

    # This start read the secret the start before it wrote encrypted. Ending it writes the settings again: still
    # encrypted means it could be read
    local pid
    pid=$(osascript -e 'tell application "System Events" to get unix id of (first process whose name is "ShareX")' 2>> "$dir/keys.txt")
    hand_over "$dir" -ExitShareX
    case "$pid" in
        ''|*[!0-9]*)
            echo "dock: the app was not found, so -ExitShareX was not checked: $pid"
            return
            ;;
    esac
    for _ in $(seq 1 30); do
        kill -0 "$pid" 2>/dev/null || break
        sleep 1
    done
    if kill -0 "$pid" 2>/dev/null; then
        echo "dock: -ExitShareX left the app running"
    else
        echo "dock: -ExitShareX ended the app"
        check_secret dock
        echo "dock: the log on decrypting: $(grep -hs -c "Could not decrypt" "$personal"/Logs/*.txt | head -1) lines"
    fi
}

# Runs while the app is up with a sound input chosen for recordings
check_sound() {
    local dir="$1" file

    check_recording "$dir" sound ScreenRecorder 200 200 600 500 "400 by 300"
    for file in "$dir"/ScreenRecorder-*.mp4; do
        [ -f "$file" ] || continue
        echo "sound: the file's streams (kind, codec, channels): $(ffprobe -v error -show_entries stream=codec_type,codec_name,channels -of csv=p=0 "$file" 2>&1 | tr '\n' ' ')"
    done
    grep -hs "avfoundation" "$personal"/Logs/*.txt | tail -1 | cut -c1-400 | sed 's/^/sound: FFmpeg was started with: /'
}

# Runs while the app is up beside a second display of two pixels to a point
check_retina() {
    local dir="$1" second left top width height pixels_wide pixels_high shot region main ruler

    second=$(awk '$8 == "other" { print; exit }' "$out/retina-displays.txt")
    if [ -z "$second" ]; then
        echo "retina: the second display is not in the list"
        return
    fi
    read -r _ left top width height pixels_wide pixels_high _ <<< "$second"

    # What the app and Avalonia make of the two displays, and then its window is closed again
    main=$(osascript -e 'tell application "System Events" to get name of first window of (first process whose name is "ShareX")' 2>&1 | head -c 100)
    print_diagnostics "$dir" retina "$main"
    osascript -e 'tell application "System Events" to tell (first process whose name is "ShareX") to click (first button of window "ShareX - Display diagnostics" whose subrole is "AXCloseButton")' > /dev/null 2>&1
    sleep 2

    touch "$dir/mark"
    sleep 1
    hand_over "$dir" -PrintScreen
    if shot=$(newer_shot "$dir/mark" 40); then
        echo "retina: picture of the whole desktop is $(size_of "$shot")"
        cp "$shot" "$dir/desktop.png"
    else
        echo "retina: no picture of the whole desktop"
    fi

    swift "$here/macos-drag.swift" $((left + width / 2)) $((top + height / 2)) > "$dir/move.txt" 2>&1
    touch "$dir/mark"
    sleep 1
    hand_over "$dir" -ActiveMonitor
    if shot=$(newer_shot "$dir/mark" 40); then
        echo "retina: picture of the display under the mouse is $(size_of "$shot"), that display has $pixels_wide $pixels_high pixels"
        cp "$shot" "$dir/monitor.png"
    else
        echo "retina: no picture of the display under the mouse"
    fi

    touch "$dir/mark"
    sleep 1
    "$app" -RectangleRegion > "$dir/region-stdout.txt" 2> "$dir/region-stderr.txt" &
    region=$!
    sleep 10
    screencapture -C -x "$dir/region-main.png" "$dir/region-second.png"
    swift "$here/macos-drag.swift" $((left + 200)) $((top + 200)) $((left + 600)) $((top + 500)) > "$dir/drag.txt" 2>&1
    echo "retina: drag: $(tr '\n' ' ' < "$dir/drag.txt")"
    if shot=$(newer_shot "$dir/mark" 30); then
        echo "retina: region picture is $(size_of "$shot")for a drag of 400 by 300 points, which is 800 by 600 pixels there"
        cp "$shot" "$dir/region.png"
        # The toast that follows a capture, while it is up
        sleep 1
        screencapture -x "$dir/toast-main.png" "$dir/toast-second.png"
        echo "retina: after the capture: windows: $(window_places)"
    else
        echo "retina: the drag gave no region picture"
        screencapture -x "$dir/region-after-main.png" "$dir/region-after-second.png"
        osascript -e 'tell application "System Events" to key code 53' 2>> "$dir/keys.txt"
    fi
    kill -0 "$region" 2>/dev/null && kill -9 "$region" 2>/dev/null
    wait "$region" 2>/dev/null

    check_recording "$dir" retina ScreenRecorder $((left + 200)) $((top + 200)) $((left + 600)) $((top + 500)) "400 by 300 points, which is 800 by 600 pixels there"

    # A ruler covers the display the mouse is on and no more, so its window has to be that display's size in points
    swift "$here/macos-drag.swift" $((left + width / 2)) $((top + height / 2)) > /dev/null 2>&1
    for ruler in Ruler ClassicRuler; do
        hand_over "$dir" "-$ruler"
        sleep 6
        echo "retina: $ruler with the mouse on the second display, which is at $left $top and is $width by $height points: windows: $(window_places)"
        screencapture -x "$dir/$ruler-main.png" "$dir/$ruler-second.png"
        osascript -e 'tell application "System Events" to key code 53' 2>> "$dir/keys.txt"
        sleep 2
    done
    echo "retina: after the rulers: windows: $(window_names)"

    # The region picture pinned and in the editor, with the mouse on the Retina display. A picture of 800 by 600 pixels
    # taken there is 400 by 300 points on it. The pictures of the two displays are for a person to look at
    if [ -f "$dir/region.png" ]; then
        swift "$here/macos-drag.swift" $((left + width / 2)) $((top + height / 2)) > /dev/null 2>&1
        hand_over "$dir" -PinToScreenFromFile "$dir/region.png"
        sleep 6
        screencapture -x "$dir/pin-main.png" "$dir/pin-second.png"
        echo "retina: the region picture pinned: windows: $(window_places)"
        # The mouse over the pinned picture, in a picture that holds the cursor: the hand has to be the size it is on an
        # ordinary display, which is for a person to judge
        swift "$here/macos-drag.swift" $((left + width - 217)) $((top + height - 167)) > /dev/null 2>&1
        sleep 2
        screencapture -C -x "$dir/pin-cursor-main.png" "$dir/pin-cursor-second.png"
        hand_over "$dir" -PinToScreenCloseAll
        sleep 2
        hand_over "$dir" -ImageEditor "$dir/region.png"
        sleep 12
        screencapture -x "$dir/editor-main.png" "$dir/editor-second.png"
        echo "retina: the region picture in the editor: windows: $(window_places)"
    fi

    swift "$here/macos-drag.swift" 300 300 > /dev/null 2>&1
}

# Runs while the app started with -PrintScreen is up
check_capture() {
    local dir="$1" first reference second before region newest color ruler

    if wait_for_shots 1 60; then
        first=$(find "$shots" -name '*.png' | head -1)
        screencapture -x "$dir/reference.png"
        echo "capture: full screen picture is $(size_of "$first"), the system's own is $(size_of "$dir/reference.png")"
        echo "capture: the clipboard holds: $(osascript -e 'clipboard info' 2> /dev/null | head -c 200)"
        if [ "$(size_of "$first")" != "$(size_of "$dir/reference.png")" ]; then
            echo "capture: the full screen picture is not the size of the screen"
            failed=1
        fi
    else
        echo "capture: no full screen picture after 60 seconds"
        failed=1
    fi

    # A second start hands its command to the one that is running, and ends
    "$app" -ActiveWindow > "$dir/second-stdout.txt" 2> "$dir/second-stderr.txt" &
    second=$!
    for _ in $(seq 1 30); do
        kill -0 "$second" 2>/dev/null || break
        sleep 1
    done
    if kill -0 "$second" 2>/dev/null; then
        echo "capture: the second start did not end by itself"
        kill -9 "$second" 2>/dev/null
        failed=1
    fi
    wait "$second" 2>/dev/null

    if wait_for_shots 2 60; then
        echo "capture: active window picture written"
    else
        echo "capture: no active window picture after 60 seconds"
        failed=1
    fi

    # A hotkey: Control + Shift + 3 is the default for a picture of the whole screen
    if osascript -e 'tell application "System Events" to key code 20 using {control down, shift down}' 2> "$dir/keys.txt"; then
        if wait_for_shots 3 30; then
            echo "capture: hotkey picture written"
        else
            echo "capture: the keys were pressed but no picture came (not counted as a failure yet)"
        fi
    else
        echo "capture: could not press keys here: $(cat "$dir/keys.txt")"
    fi

    # Region capture: a second start opens the overlay, and a drag across it gives a picture of that part
    before=$(count_shots)
    "$app" -RectangleRegion > "$dir/region-stdout.txt" 2> "$dir/region-stderr.txt" &
    region=$!
    sleep 10
    screencapture -x "$dir/region-open.png"
    swift "$here/macos-drag.swift" 200 200 600 500 > "$dir/drag.txt" 2>&1
    echo "capture: drag: $(tr '\n' ' ' < "$dir/drag.txt")"
    if wait_for_shots $((before + 1)) 30; then
        newest=$(find "$shots" -name '*.png' -newer "$dir/region-open.png" | head -1)
        echo "capture: region picture is $(size_of "$newest")for a drag of 400 by 300"
    else
        echo "capture: the drag gave no region picture (not counted as a failure yet)"
        screencapture -x "$dir/region-after.png"
        osascript -e 'tell application "System Events" to key code 53' 2>> "$dir/keys.txt"
    fi
    kill -0 "$region" 2>/dev/null && kill -9 "$region" 2>/dev/null
    wait "$region" 2>/dev/null

    # The color picker: macOS shows its magnifier, and a click copies the color under it as text
    pbcopy < /dev/null
    "$app" -ScreenColorPicker > "$dir/color-stdout.txt" 2> "$dir/color-stderr.txt" &
    color=$!
    sleep 8
    screencapture -x "$dir/color-open.png"
    swift "$here/macos-drag.swift" 700 400 700 400 > "$dir/color-click.txt" 2>&1
    sleep 4
    echo "capture: the color picker copied: $(pbpaste | head -c 80) (not counted as a failure yet)"
    osascript -e 'tell application "System Events" to key code 53' 2>> "$dir/keys.txt"
    kill -0 "$color" 2>/dev/null && kill -9 "$color" 2>/dev/null
    wait "$color" 2>/dev/null

    # The two rulers: each is opened, dragged across and closed, and the pictures are for a person to look at
    for ruler in Ruler ClassicRuler; do
        hand_over "$dir" "-$ruler"
        sleep 6
        swift "$here/macos-drag.swift" 300 250 700 550 > "$dir/$ruler-drag.txt" 2>&1
        sleep 2
        screencapture -x "$dir/$ruler.png"
        osascript -e 'tell application "System Events" to key code 53' 2>> "$dir/keys.txt"
        sleep 2
    done
    echo "capture: the rulers were opened and closed; see Ruler.png and ClassicRuler.png"

    # Screen recording, as a video and as a GIF
    check_recording "$dir" capture ScreenRecorder 200 200 600 500 "400 by 300"
    check_recording "$dir" capture ScreenRecorderGIF 200 200 500 400 "300 by 200"
    check_pause "$dir" capture
    check_restart "$dir" capture

    check_scrolling "$dir" capture

    # After the rest, because a press on the desktop brings Finder forward
    check_highlighter "$dir" capture

    # Last, because it leaves its windows open
    check_tools "$dir" capture

    find "$shots" -name '*.png' | while read -r file; do
        echo "capture: $(basename "$file") is $(size_of "$file")"
        cp "$file" "$dir/"
    done
}

# launch <name> <text the log must reach> [arguments for the app]
launch() {
    local name="$1" expect="$2" dir="$out/$1" pid started=0 ended=0 code=0
    shift 2
    mkdir -p "$dir"
    rm -f "$personal"/Logs/*.txt

    "$app" "$@" > "$dir/stdout.txt" 2> "$dir/stderr.txt" &
    pid=$!
    echo "===== $name: started $app $* as $pid"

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
        if [ "$started" = 1 ] && [ -n "$check" ]; then
            "$check" "$dir"
        fi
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
echo '{ "ShowStartScreen": false, "ShowIconPackPrompt": false }' > "$personal/ApplicationConfig.json"
# The check in this start fails nothing itself, so a main window that does not come up still fails the run
check=check_windows
launch main-window "Startup time:"
check=""

rm -rf "$shots"
check=check_capture
launch capture "Startup time:" -PrintScreen
check=""

# Nothing in this start fails the check yet either. The uploader settings hold a value that is kept encrypted
echo '{ "Paste_eeUserKey": "a secret for the check" }' > "$personal/UploadersConfig.json"
failed_before=$failed
check=check_menu
launch menu "Startup time:" -silent
check=""
failed=$failed_before

echo '{ "ShowStartScreen": false, "ShowIconPackPrompt": false, "ShowInDock": false }' > "$personal/ApplicationConfig.json"
failed_before=$failed
check=check_dock
launch dock "Startup time:"
check=""
failed=$failed_before

# A server on this Mac that takes a picture as a form upload and answers with an address for it. Nothing leaves the Mac
cat > "$out/upload-server.py" <<'SERVER'
import json, sys
from email import policy
from email.parser import BytesParser
from http.server import BaseHTTPRequestHandler, HTTPServer

log = sys.argv[1]

class Handler(BaseHTTPRequestHandler):
    def do_POST(self):
        body = self.rfile.read(int(self.headers.get("Content-Length", 0)))
        # The form read as a mail message of many parts, which is what multipart/form-data is
        message = BytesParser(policy=policy.default).parsebytes(
            b"Content-Type: " + self.headers.get("Content-Type", "").encode() + b"\r\n\r\n" + body)
        name, data = "", b""
        for part in message.iter_parts() if message.is_multipart() else []:
            if part.get_param("name", header="content-disposition") == "file":
                name, data = part.get_filename() or "", part.get_payload(decode=True) or b""
        with open(log, "a") as out:
            out.write(f"{self.path}, a file named {name} of {len(data)} bytes, starting {data[:8].hex()}\n")
        body = json.dumps({"url": f"http://127.0.0.1:8765/i/{name}"}).encode()
        self.send_response(200)
        self.send_header("Content-Type", "application/json")
        self.send_header("Content-Length", str(len(body)))
        self.end_headers()
        self.wfile.write(body)

    def log_message(self, *args):
        pass

HTTPServer(("127.0.0.1", 8765), Handler).serve_forever()
SERVER
python3 "$out/upload-server.py" "$out/upload-server.txt" > "$out/upload-server-stderr.txt" 2>&1 &
server=$!
sleep 2
echo '{ "CustomUploadersList": [ { "Version": "22.5.0", "Name": "This Mac", "DestinationType": "ImageUploader", "RequestMethod": "POST", "RequestURL": "http://127.0.0.1:8765/upload", "Body": "MultipartFormData", "FileFormName": "file", "URL": "{json:url}" } ], "CustomImageUploaderSelected": 0 }' > "$personal/UploadersConfig.json"
echo '{ "ShowStartScreen": false, "ShowIconPackPrompt": false, "DefaultTaskSettings": { "AfterCaptureJob": "SaveImageToFile, UploadImageToHost", "AfterUploadJob": "CopyURLToClipboard", "ImageDestination": "CustomImageUploader" } }' > "$personal/ApplicationConfig.json"
failed_before=$failed
check=check_upload
launch upload "Startup time:"
check=""
failed=$failed_before
kill "$server" 2>/dev/null
wait "$server" 2>/dev/null
grep -s . "$out/upload-server-stderr.txt" | tail -5 | sed 's/^/upload: server: /'
rm -f "$personal/UploadersConfig.json"

echo '{ "ShowStartScreen": false, "ShowIconPackPrompt": false, "DefaultTaskSettings": { "AfterCaptureJob": "CopyImageToClipboard, SaveImageToFile, SendImageToPrinter" } }' > "$personal/ApplicationConfig.json"
failed_before=$failed
check=check_print
launch print "Startup time:"
check=""
failed=$failed_before

# A recording on a Mac without FFmpeg: its path is set to one that is not there
echo '{ "ShowStartScreen": false, "ShowIconPackPrompt": false, "DefaultTaskSettings": { "CaptureSettings": { "FFmpegOptions": { "OverrideCLIPath": true, "CLIPath": "/nonexistent/ffmpeg" } } } }' > "$personal/ApplicationConfig.json"
failed_before=$failed
check=check_noffmpeg
launch noffmpeg "Startup time:"
check=""
failed=$failed_before
echo '{ "ShowStartScreen": false, "ShowIconPackPrompt": false }' > "$personal/ApplicationConfig.json"

# A recording with sound. FFmpeg lists the sound inputs after the line "AVFoundation audio devices:"
if command -v ffmpeg > /dev/null; then
    ffmpeg -hide_banner -f avfoundation -list_devices true -i "" > "$out/sound-devices.txt" 2>&1
    grep -a "AVFoundation" "$out/sound-devices.txt" | cut -c1-200 | sed 's/^/sound: FFmpeg lists: /'
    sound=$(awk '/AVFoundation audio devices/ { audio = 1; next } audio && /\] \[[0-9]+\] / { sub(/^.*\] \[[0-9]+\] /, ""); sub(/ +\[uid:[^]]*\] *$/, ""); print; exit }' "$out/sound-devices.txt")
    if [ -n "$sound" ]; then
        SOUND="$sound" python3 -c 'import json, os; print(json.dumps({"ShowStartScreen": False, "ShowIconPackPrompt": False, "DefaultTaskSettings": {"CaptureSettings": {"FFmpegOptions": {"AudioSource": os.environ["SOUND"]}}}}))' > "$personal/ApplicationConfig.json"
        echo "sound: recording with: $sound"
        failed_before=$failed
        check=check_sound
        launch sound "Startup time:"
        check=""
        failed=$failed_before
        echo '{ "ShowStartScreen": false, "ShowIconPackPrompt": false }' > "$personal/ApplicationConfig.json"
    else
        echo "sound: this Mac has no sound input, so a recording with sound was not tried"
    fi
fi

# One more start beside a second display. Nothing in it fails the check yet: no person has seen the app on one.
helper="$out/virtual-display"
if clang -fobjc-arc -framework Cocoa -framework CoreGraphics "$here/macos-virtual-display.m" -o "$helper" 2> "$out/virtual-display-build.txt"; then
    "$helper" 1280 800 > "$out/virtual-display.txt" 2>&1 &
    display=$!
    sleep 6
    if kill -0 "$display" 2>/dev/null; then
        swift "$here/macos-displays.swift" > "$out/retina-displays.txt" 2>&1
        sed 's/^/retina: display /' "$out/retina-displays.txt"
        failed_before=$failed
        check=check_retina
        launch retina "Startup time:"
        check=""
        failed=$failed_before
        kill "$display" 2>/dev/null
        wait "$display" 2>/dev/null
    else
        echo "retina: no second display here: $(tr '\n' ' ' < "$out/virtual-display.txt")"
    fi
else
    echo "retina: the display helper did not build: $(head -5 "$out/virtual-display-build.txt" | tr '\n' ' ')"
fi

ls "$HOME/Library/Logs/DiagnosticReports" 2>/dev/null | grep -i sharex | while read -r report; do
    cp "$HOME/Library/Logs/DiagnosticReports/$report" "$out/"
done

exit "$failed"
