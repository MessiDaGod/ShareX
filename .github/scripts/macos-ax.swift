// Finds one element in the windows of a running app through the accessibility API, and presses it, says it is there or
// gives its middle. System Events can do the same, but it asks for one attribute of one element at a time: on a
// settings window that took up to two minutes a look. This asks for everything about an element in one call and stops
// at the element it wants.
//
// usage: macos-ax <pid> <click|find|locate> <window name, or "*"> <name, or a role and a number such as "AXButton 2">
//                 [<file that gets the list of elements when the one wanted is not there>]
//
// The name is compared with an element's title, description, help, value and identifier. A role and a number mean that
// element of the role, counted in the window's own order. "*" looks through every window of the app and its menu bar:
// a menu that has opened is a window without a name. Prints "pressed", "found", "<x> <y>" (the middle, in points from
// the top left corner of the main display), or a line that starts with "no ". Ends with 3 when the accessibility API
// cannot be used at all, so that whoever called can ask another way.
import ApplicationServices
import Foundation

setvbuf(stdout, nil, _IONBF, 0)

let arguments = CommandLine.arguments

guard arguments.count >= 5, let pid = Int32(arguments[1]) else {
    print("usage: macos-ax <pid> <click|find|locate> <window|*> <name|AXRole N> [<file>]")
    exit(2)
}

let verb = arguments[2]
let windowName = arguments[3]
let wanted = arguments[4]
let dumpPath = arguments.count > 5 ? arguments[5] : ""

var wantedRole = ""
var wantedIndex = 0
let words = wanted.split(separator: " ")

if wanted.hasPrefix("AX") && words.count == 2 {
    if let number = Int(words[1]) {
        wantedRole = String(words[0])
        wantedIndex = number
    }
}

let app = AXUIElementCreateApplication(pid)
AXUIElementSetMessagingTimeout(app, 5)

func attribute(_ element: AXUIElement, _ name: String) -> CFTypeRef? {
    var value: CFTypeRef?
    let result = AXUIElementCopyAttributeValue(element, name as CFString, &value)
    return result == .success ? value : nil
}

func elements(_ value: CFTypeRef?) -> [AXUIElement] {
    guard let value = value, CFGetTypeID(value) == CFArrayGetTypeID() else {
        return []
    }

    var list: [AXUIElement] = []

    for item in (value as! NSArray) {
        let object = item as CFTypeRef

        if CFGetTypeID(object) == AXUIElementGetTypeID() {
            list.append(object as! AXUIElement)
        }
    }

    return list
}

func string(_ value: CFTypeRef?) -> String {
    guard let value = value, CFGetTypeID(value) == CFStringGetTypeID() else {
        return ""
    }

    return (value as! NSString) as String
}

func point(_ value: CFTypeRef?) -> CGPoint? {
    guard let value = value, CFGetTypeID(value) == AXValueGetTypeID() else {
        return nil
    }

    var result = CGPoint.zero
    return AXValueGetValue(value as! AXValue, AXValueType.cgPoint, &result) ? result : nil
}

func size(_ value: CFTypeRef?) -> CGSize? {
    guard let value = value, CFGetTypeID(value) == AXValueGetTypeID() else {
        return nil
    }

    var result = CGSize.zero
    return AXValueGetValue(value as! AXValue, AXValueType.cgSize, &result) ? result : nil
}

let names: [String] = [
    kAXRoleAttribute as String, kAXTitleAttribute as String, kAXDescriptionAttribute as String,
    kAXHelpAttribute as String, kAXValueAttribute as String, kAXIdentifierAttribute as String,
    kAXPositionAttribute as String, kAXSizeAttribute as String, kAXChildrenAttribute as String
]

struct Seen {
    var role = ""
    var labels: [String] = []
    var place: CGPoint?
    var extent: CGSize?
    var children: [AXUIElement] = []
}

// Everything about one element in one call. What an element does not have comes back as an error value in its place
func read(_ element: AXUIElement) -> Seen {
    var seen = Seen()
    var values: CFArray?
    let result = AXUIElementCopyMultipleAttributeValues(element, names as CFArray, AXCopyMultipleAttributeOptions(rawValue: 0), &values)

    if result == .success, let values = values, CFArrayGetCount(values) == names.count {
        let items = values as NSArray
        seen.role = string(items[0] as CFTypeRef)

        for index in 1...5 {
            seen.labels.append(string(items[index] as CFTypeRef))
        }

        seen.place = point(items[6] as CFTypeRef)
        seen.extent = size(items[7] as CFTypeRef)
        seen.children = elements(items[8] as CFTypeRef)
    } else {
        seen.role = string(attribute(element, names[0]))

        for index in 1...5 {
            seen.labels.append(string(attribute(element, names[index])))
        }

        seen.place = point(attribute(element, names[6]))
        seen.extent = size(attribute(element, names[7]))
        seen.children = elements(attribute(element, names[8]))
    }

    return seen
}

var roots: [AXUIElement] = []
var visitRoots = false

if windowName == "*" {
    roots = elements(attribute(app, kAXChildrenAttribute as String))
    visitRoots = true

    if roots.isEmpty {
        print("no windows: the app \(pid) gave nothing (may use accessibility: \(AXIsProcessTrusted()))")
        exit(AXIsProcessTrusted() ? 1 : 3)
    }
} else {
    let windows = elements(attribute(app, kAXWindowsAttribute as String))
    var titles: [String] = []

    for window in windows {
        let title = string(attribute(window, kAXTitleAttribute as String))
        titles.append(title)

        if title == windowName && roots.isEmpty {
            roots.append(window)
        }
    }

    if roots.isEmpty {
        print("no window named \(windowName) among \(titles) (may use accessibility: \(AXIsProcessTrusted()))")
        exit(windows.isEmpty && !AXIsProcessTrusted() ? 3 : 1)
    }
}

// The window's own order: an element, then everything inside it, then the next
var pending: [AXUIElement] = []

if visitRoots {
    pending = roots.reversed()
} else {
    for root in roots {
        pending.append(contentsOf: elements(attribute(root, kAXChildrenAttribute as String)).reversed())
    }
}

var count = 0
var roleCount = 0
var lines: [String] = []

while let element = pending.popLast() {
    if count >= 20000 {
        break
    }

    count += 1
    let seen = read(element)
    var hit = false

    if !wantedRole.isEmpty {
        if seen.role == wantedRole {
            roleCount += 1
            hit = roleCount == wantedIndex
        }
    } else {
        hit = seen.labels.contains(wanted)
    }

    if hit {
        if verb == "click" {
            let result = AXUIElementPerformAction(element, kAXPressAction as CFString)
            print(result == .success ? "pressed" : "no press: the element does not take one (error \(result.rawValue))")
        } else if verb == "locate" {
            if let place = seen.place, let extent = seen.extent {
                print("\(Int(place.x + extent.width / 2)) \(Int(place.y + extent.height / 2))")
            } else {
                print("no place: the element has no position")
            }
        } else {
            print("found")
        }

        exit(0)
    }

    var where_ = ""

    if let place = seen.place, let extent = seen.extent {
        where_ = "\(Int(place.x)),\(Int(place.y)) \(Int(extent.width))x\(Int(extent.height))"
    }

    lines.append(seen.role + "|" + seen.labels.joined(separator: "|") + "|" + where_)
    pending.append(contentsOf: seen.children.reversed())
}

if !dumpPath.isEmpty {
    let text = "== \(windowName): \(wanted)\n" + lines.joined(separator: "\n") + "\n"

    if let handle = FileHandle(forWritingAtPath: dumpPath) {
        handle.seekToEndOfFile()
        handle.write(text.data(using: .utf8) ?? Data())
        handle.closeFile()
    } else {
        FileManager.default.createFile(atPath: dumpPath, contents: text.data(using: .utf8))
    }
}

print("no \(wanted) among \(count) elements; see ui-elements.txt")
exit(1)
