// Lists the displays, one to a line: number, left, top, width and height in points, width and height in pixels,
// and "main" or "other".
import CoreGraphics

var ids = [CGDirectDisplayID](repeating: 0, count: 16)
var count: UInt32 = 0
CGGetActiveDisplayList(16, &ids, &count)

for id in ids.prefix(Int(count)) {
    let bounds = CGDisplayBounds(id)
    let mode = CGDisplayCopyDisplayMode(id)
    print(id, Int(bounds.origin.x), Int(bounds.origin.y), Int(bounds.width), Int(bounds.height),
          mode?.pixelWidth ?? 0, mode?.pixelHeight ?? 0, CGMainDisplayID() == id ? "main" : "other")
}
