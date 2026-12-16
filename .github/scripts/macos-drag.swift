// Moves the mouse, or drags with it the way a person does: press the left button at one place, move to another, let go.
// usage: swift macos-drag.swift <x> <y>                  moves the mouse there
//        swift macos-drag.swift <x> <y> <seconds>        presses there, holds for that long and lets go
//        swift macos-drag.swift <x1> <y1> <x2> <y2>      drags from the first place to the second
// The places are in points from the top left corner of the main display.
import CoreGraphics
import Foundation

let numbers = CommandLine.arguments.dropFirst().compactMap { Double($0) }
guard numbers.count >= 2 && numbers.count <= 4 else {
    fputs("usage: swift macos-drag.swift <x1> <y1> [<seconds> | <x2> <y2>]\n", stderr)
    exit(2)
}

let from = CGPoint(x: numbers[0], y: numbers[1])
let source = CGEventSource(stateID: .hidSystemState)

func post(_ type: CGEventType, _ place: CGPoint) {
    guard let event = CGEvent(mouseEventSource: source, mouseType: type, mouseCursorPosition: place, mouseButton: .left) else {
        fputs("The system gave no mouse event\n", stderr)
        exit(1)
    }
    event.post(tap: .cghidEventTap)
    usleep(40_000)
}

print("May post events: \(CGPreflightPostEventAccess())")
CGWarpMouseCursorPosition(from)
post(.mouseMoved, from)

if numbers.count == 2 {
    print("Moved to \(from)")
    exit(0)
}

if numbers.count == 3 {
    usleep(400_000)
    post(.leftMouseDown, from)
    // Whoever waits for the press reads this from a file, so it is written out at once
    print("Pressed at \(from)")
    fflush(stdout)
    usleep(UInt32(numbers[2] * 1_000_000))
    post(.leftMouseUp, from)
    print("Let go after \(numbers[2]) seconds")
    exit(0)
}

let to = CGPoint(x: numbers[2], y: numbers[3])
usleep(400_000)
post(.leftMouseDown, from)
let steps = 20
for step in 1...steps {
    let part = Double(step) / Double(steps)
    post(.leftMouseDragged, CGPoint(x: from.x + (to.x - from.x) * part, y: from.y + (to.y - from.y) * part))
}
usleep(300_000)
post(.leftMouseUp, to)
print("Dragged from \(from) to \(to)")
