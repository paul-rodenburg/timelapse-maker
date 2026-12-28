// Draws the app icon in every size: the cards of the Windows icon on the rounded square of macOS. Usage: AppIcon output.iconset
import AppKit

func color(_ rgb: Int) -> NSColor { NSColor(srgbRed: CGFloat(rgb >> 16) / 255, green: CGFloat(rgb >> 8 & 255) / 255, blue: CGFloat(rgb & 255) / 255, alpha: 1) }

func draw(_ pixels: Int, to url: URL) throws {
    let page = NSBitmapImageRep(bitmapDataPlanes: nil, pixelsWide: pixels, pixelsHigh: pixels, bitsPerSample: 8, samplesPerPixel: 4, hasAlpha: true, isPlanar: false,
                                colorSpaceName: .calibratedRGB, bytesPerRow: 0, bitsPerPixel: 0)!.retagging(with: .sRGB)!
    NSGraphicsContext.saveGraphicsState()
    defer { NSGraphicsContext.restoreGraphicsState() }
    NSGraphicsContext.current = NSGraphicsContext(bitmapImageRep: page)
    // Everything below is measured on the 1024 grid of macOS icons.
    let scale = CGFloat(pixels) / 1024, move = NSAffineTransform()
    move.scale(by: scale)
    move.concat()

    let plate = NSBezierPath(roundedRect: NSRect(x: 100, y: 100, width: 824, height: 824), xRadius: 186, yRadius: 186)
    NSGraphicsContext.saveGraphicsState()
    let shadow = NSShadow()
    (shadow.shadowColor, shadow.shadowBlurRadius, shadow.shadowOffset) = (NSColor(white: 0, alpha: 0.3), 20 * scale, NSSize(width: 0, height: -10 * scale))
    shadow.set()
    NSColor.white.setFill()
    plate.fill()
    NSGraphicsContext.restoreGraphicsState()
    NSGradient(starting: .white, ending: color(0xE6EDFA))!.draw(in: plate, angle: -90)

    for (i, rgb) in [0x7AA9FF, 0x3D7DF5, 0x1753C7].enumerated() {
        let step = CGFloat(i) * 72
        color(rgb).setFill()
        NSBezierPath(roundedRect: NSRect(x: 216 + step, y: 360 - step, width: 448, height: 448), xRadius: 74, yRadius: 74).fill()
    }
    let play = NSBezierPath()
    play.move(to: NSPoint(x: 518, y: 552))
    play.line(to: NSPoint(x: 518, y: 328))
    play.line(to: NSPoint(x: 710, y: 440))
    play.close()
    (play.lineWidth, play.lineJoinStyle) = (18, .round)
    NSColor.white.set()
    play.fill()
    play.stroke()
    try page.representation(using: .png, properties: [:])!.write(to: url)
}

let folder = URL(fileURLWithPath: CommandLine.arguments[1])
try FileManager.default.createDirectory(at: folder, withIntermediateDirectories: true)
for size in [16, 32, 128, 256, 512] {
    try draw(size, to: folder.appendingPathComponent("icon_\(size)x\(size).png"))
    try draw(size * 2, to: folder.appendingPathComponent("icon_\(size)x\(size)@2x.png"))
}
