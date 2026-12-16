// Presses the left mouse button at one place, moves to another and lets go, the way a person drags.
// usage: swift macos-drag.swift <x1> <y1> <x2> <y2>   in points from the top left corner of the main display
import CoreGraphics
import Foundation

let numbers = CommandLine.arguments.dropFirst().compactMap { Double($0) }
guard numbers.count == 4 else {
    fputs("usage: swift macos-drag.swift <x1> <y1> <x2> <y2>\n", stderr)
    exit(2)
}

let from = CGPoint(x: numbers[0], y: numbers[1])
let to = CGPoint(x: numbers[2], y: numbers[3])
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
post(.mouseMoved, from)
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
