import CoreText
import Foundation

/// Fonts keep the names of the Windows app in files. The ones that macOS does not have get its own counterpart.
enum Fonts {
    static let system = "Segoe UI", mono = "Consolas"
    static let families = (CTFontManagerCopyAvailableFontFamilyNames() as? [String] ?? []).filter { !$0.hasPrefix(".") }.sorted { $0.localizedStandardCompare($1) == .orderedAscending }
    private static let known = Set(families.map { $0.lowercased() })

    static func font(_ family: String, _ size: CGFloat, weight: CGFloat = 0, bold: Bool = false, italic: Bool = false) -> CTFont {
        var traits: CTFontSymbolicTraits = []
        if bold { traits.insert(.traitBold) }
        if italic { traits.insert(.traitItalic) }
        var font: CTFont
        if known.contains(family.lowercased()) || family == mono {
            let name = known.contains(family.lowercased()) ? family : "Menlo"
            font = CTFontCreateWithFontDescriptor(CTFontDescriptorCreateWithAttributes([kCTFontFamilyNameAttribute: name] as CFDictionary), size, nil)
        } else {
            font = CTFontCreateUIFontForLanguage(.system, size, nil)!
            if weight > 0 {
                let heavier = [kCTFontTraitsAttribute: [kCTFontWeightTrait: weight]] as CFDictionary
                font = CTFontCreateCopyWithAttributes(font, size, nil, CTFontDescriptorCreateWithAttributes(heavier))
            }
        }
        guard !traits.isEmpty else { return font }
        // A family without a slanted version is slanted by hand, as Windows does.
        if let styled = CTFontCreateCopyWithSymbolicTraits(font, size, nil, traits, traits) { return styled }
        if bold, let heavy = CTFontCreateCopyWithSymbolicTraits(font, size, nil, .traitBold, .traitBold) { font = heavy }
        guard italic else { return font }
        var slant = CGAffineTransform(a: 1, b: 0, c: 0.2, d: 1, tx: 0, ty: 0)
        return CTFontCreateCopyWithAttributes(font, size, &slant, nil)
    }
}

/// The date text, measured and placed on a picture. The designer uses the same measurements for dragging.
/// Everything is in frame units, measured from the top left.
struct Stamp {
    private struct Line { let text: CTLine, x: CGFloat, baseline: CGFloat }

    let picture: CGRect, center: CGPoint
    /// Size of the unrotated text box, before scaling.
    let width: CGFloat, height: CGFloat
    let scale: CGFloat, radians: CGFloat
    /// Size of the upright rectangle around the rotated text.
    let bounds: CGSize
    private let style: StampStyle, size: CGFloat, lines: [Line]

    init(frame: CGSize, picture: CGRect, style: StampStyle, text: String) {
        (self.style, self.picture) = (style, picture)
        // The size follows the frame, so it stays constant when pictures have different shapes.
        size = min(frame.width, frame.height) * style.size / 100
        let font = Fonts.font(style.fontFamily, size, bold: style.bold, italic: style.italic)
        var attributes: [CFString: Any] = [kCTFontAttributeName: font, kCTForegroundColorAttributeName: style.color.cg]
        if style.letterSpacing > 0 { attributes[kCTKernAttributeName] = size * style.letterSpacing / 100 }
        let measured = text.replacingOccurrences(of: "\r\n", with: "\n").components(separatedBy: CharacterSet(charactersIn: "\r\n")).map { part in
            let line = CTLineCreateWithAttributedString(CFAttributedStringCreate(nil, part as CFString, attributes as CFDictionary))
            return (line, CGFloat(CTLineGetTypographicBounds(line, nil, nil, nil)))
        }
        let ascent = CTFontGetAscent(font), lineHeight = ascent + CTFontGetDescent(font) + CTFontGetLeading(font)
        let longest = measured.map(\.1).max() ?? 0, padding = style.box ? size * style.boxPadding / 100 : 0
        width = longest + 2 * padding
        height = lineHeight * CGFloat(measured.count) + padding // The line height already contains space above and below.
        // Lines of different lengths line up with the side of the picture they are on.
        let side: CGFloat = style.x < 0.34 ? 0 : style.x > 0.66 ? 1 : 0.5
        lines = measured.enumerated().map { i, m in Line(text: m.0, x: padding + side * (longest - m.1), baseline: padding / 2 + CGFloat(i) * lineHeight + ascent) }

        radians = style.rotation * .pi / 180
        let c = abs(cos(radians)), s = abs(sin(radians)), w = width * c + height * s, h = width * s + height * c
        // A text that does not fit must shrink rather than run off the picture.
        scale = min(1, min(picture.width / max(w, 1e-6), picture.height / max(h, 1e-6)))
        bounds = CGSize(width: w * scale, height: h * scale)
        center = CGPoint(x: picture.minX + bounds.width / 2 + style.x * (picture.width - bounds.width),
                         y: picture.minY + bounds.height / 2 + style.y * (picture.height - bounds.height))
    }

    /// Maps the unrotated text box, from (0, 0) to (width, height), to the frame.
    var transform: CGAffineTransform {
        CGAffineTransform(translationX: center.x, y: center.y).rotated(by: radians).scaledBy(x: scale, y: scale).translatedBy(x: -width / 2, y: -height / 2)
    }

    /// The style position that puts the center of the text at the given point of the frame.
    func position(for point: CGPoint) -> (x: Double, y: Double) {
        func fraction(_ offset: Double, _ free: Double) -> Double { free < 0.5 ? 0.5 : min(max(offset / free, 0), 1) }
        return (fraction(point.x - picture.minX - bounds.width / 2, picture.width - bounds.width),
                fraction(point.y - picture.minY - bounds.height / 2, picture.height - bounds.height))
    }

    /// The part of the frame that is drawn on, including outline and shadow.
    var area: CGRect {
        let extra = size * scale * (0.5 + (style.outline ? style.outlineWidth / 100 : 0)) + 2
        return CGRect(x: center.x - bounds.width / 2, y: center.y - bounds.height / 2, width: bounds.width, height: bounds.height).insetBy(dx: -extra, dy: -extra)
    }

    /// Draws in a bitmap whose y axis was turned to point down.
    func draw(_ c: CGContext) {
        c.saveGState()
        defer { c.restoreGState() }
        c.concatenate(transform)
        if style.box, style.boxColor.a > 0 {
            let radius = min(width, height) / 2 * style.boxRadius / 100
            c.setFillColor(style.boxColor.cg)
            c.addPath(CGPath(roundedRect: CGRect(x: 0, y: 0, width: width, height: height), cornerWidth: radius, cornerHeight: radius, transform: nil))
            c.fillPath()
        }
        let shadow = style.shadow && style.shadowStrength > 0
        if shadow {
            // Core Graphics measures shadows in pixels, with y pointing up, whatever the transform is.
            let dx = size * scale * 0.05, dy = size * scale * 0.06
            c.setShadow(offset: CGSize(width: dx * cos(radians) - dy * sin(radians), height: -(dx * sin(radians) + dy * cos(radians))),
                        blur: max(1, size * scale * 0.16), color: CGColor(colorSpace: .srgb, components: [0, 0, 0, style.shadowStrength / 100])!)
            c.beginTransparencyLayer(auxiliaryInfo: nil)
        }
        if style.outline {
            c.setStrokeColor(style.outlineColor.cg)
            c.setLineWidth(size * style.outlineWidth / 50) // Half of the line falls behind the letters.
            c.setLineJoin(.round)
            for line in lines { c.addPath(Self.path(line)) }
            c.strokePath()
        }
        for line in lines {
            c.textMatrix = CGAffineTransform(scaleX: 1, y: -1)
            c.textPosition = CGPoint(x: line.x, y: line.baseline)
            CTLineDraw(line.text, c)
        }
        if shadow { c.endTransparencyLayer() }
    }

    private static func path(_ line: Line) -> CGPath {
        let result = CGMutablePath()
        for run in CTLineGetGlyphRuns(line.text) as! [CTRun] {
            let n = CTRunGetGlyphCount(run), font = (CTRunGetAttributes(run) as NSDictionary)[kCTFontAttributeName] as! CTFont
            var glyphs = [CGGlyph](repeating: 0, count: n), places = [CGPoint](repeating: .zero, count: n)
            CTRunGetGlyphs(run, CFRange(), &glyphs)
            CTRunGetPositions(run, CFRange(), &places)
            for (glyph, place) in zip(glyphs, places) {
                if let shape = CTFontCreatePathForGlyph(font, glyph, nil) {
                    result.addPath(shape, transform: CGAffineTransform(a: 1, b: 0, c: 0, d: -1, tx: line.x + place.x, ty: line.baseline - place.y))
                }
            }
        }
        return result
    }
}
