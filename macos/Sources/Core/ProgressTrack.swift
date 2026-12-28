import CoreText
import Foundation

/// The progress bar on the video: where it is at any moment, and how it is drawn.
struct ProgressTrack {
    private let s: TimelapseSettings, timeline: Timeline, dates: [Date]
    private var marks: [Double] = [], from = "", to = ""

    init(_ dates: [Date], _ timeline: Timeline, _ settings: TimelapseSettings, locale: Locale) {
        (s, self.timeline, self.dates) = (settings, timeline, dates)
        guard let first = dates.first, let last = dates.last else { return }
        marks = dates.indices.map { at(timeline.start(of: $0)) }
        // Dates on the same day would be the same text twice.
        let format = WallTime(first).dayNumber == WallTime(last).dayNumber ? "t" : "d MMM yyyy"
        (from, to) = (DateFormats.format(first, format, locale), DateFormats.format(last, format, locale))
    }

    /// The filled part of the bar, from 0 to 1.
    func at(_ seconds: Double) -> Double {
        guard let first = dates.first, let last = dates.last else { return 0 }
        if s.progressFollows == .dates && first != last {
            let index = timeline.at(seconds).index
            var date = dates[index]
            if index < dates.count - 1 { date += dates[index + 1].timeIntervalSince(date) * timeline.within(index, seconds) }
            return min(max(date.timeIntervalSince(first) / last.timeIntervalSince(first), 0), 1)
        }
        return min(max(seconds / timeline.end, 0), 1)
    }

    /// Where things are for a frame size.
    private struct Layout {
        let side, thickness, reach, y, x, length, label: CGFloat, top: Bool

        init(_ s: TimelapseSettings, _ frame: CGSize) {
            side = min(frame.width, frame.height)
            thickness = side * s.progressThickness / 100
            // Marks and the marker stick out, and must stay in the frame.
            reach = s.progressLook == .bar ? thickness / 2 : thickness * 1.5
            top = s.progressPlace == .top
            let margin = side * s.progressMargin / 100, wide = frame.width * s.progressWidth / 100
            y = top ? margin + reach : frame.height - margin - reach
            x = s.progressLook == .bar ? (frame.width - wide) / 2 : max((frame.width - wide) / 2, reach)
            length = s.progressLook == .bar ? wide : min(wide, frame.width - 2 * reach)
            label = side * 0.028
        }
    }

    /// The strip of the frame that is drawn on.
    func area(_ frame: CGSize) -> CGRect {
        let l = Layout(s, frame), text = s.progressDates ? l.label * 2.2 : 0, reach = l.reach + 2
        return CGRect(x: 0, y: l.y - reach - (l.top ? 0 : text), width: frame.width, height: 2 * reach + text)
    }

    /// Draws in a context whose y axis points down.
    func draw(_ c: CGContext, _ frame: CGSize, _ value: Double) {
        let l = Layout(s, frame), filled = l.length * value
        // A bar across the full width looks better with square ends.
        let radius = s.progressWidth >= 100 && s.progressLook == .bar ? 0 : min(l.thickness, l.length) / 2
        let bar = CGPath(roundedRect: CGRect(x: l.x, y: l.y - l.thickness / 2, width: l.length, height: l.thickness), cornerWidth: radius, cornerHeight: radius, transform: nil)
        c.setFillColor(s.progressTrackColor.cg)
        c.addPath(bar)
        c.fillPath()
        if s.progressLook == .timeline {
            let line = max(1, l.thickness * 0.3)
            var last = -CGFloat.infinity
            for mark in marks {
                let at = l.x + l.length * mark
                if at - last < line * 2 { continue } // Photos close together would become one block.
                last = at
                c.setFillColor(mark <= value ? s.progressColor.cg : s.progressTrackColor.cg)
                c.fill(CGRect(x: at - line / 2, y: l.y - l.thickness * 1.3, width: line, height: l.thickness * 2.6))
            }
        }
        c.setFillColor(s.progressColor.cg)
        if filled > 0 {
            // Clipping, rather than a shorter rounded bar, keeps the left end the same shape from the start.
            c.saveGState()
            c.clip(to: CGRect(x: l.x, y: 0, width: filled, height: frame.height))
            c.addPath(bar)
            c.fillPath()
            c.restoreGState()
        }
        if s.progressLook != .bar { c.fillEllipse(in: CGRect(x: l.x + filled, y: l.y, width: 0, height: 0).insetBy(dx: -l.thickness * 1.5, dy: -l.thickness * 1.5)) }
        guard s.progressDates else { return }

        let font = Fonts.font(Fonts.system, l.label, weight: 0.3), inset = max(l.x, l.label * 0.8), gap = l.label * 0.5
        let baseline = l.top ? l.y + l.reach + gap + CTFontGetAscent(font) : l.y - l.reach - gap - CTFontGetDescent(font)
        for (text, right) in [(from, false), (to, true)] {
            // Readable on both light and dark pictures.
            for (color, offset) in [(RGBA(0xBE00_0000), l.label * 0.06), (RGBA(0xFFFF_FFFF), 0)] {
                let attributes = [kCTFontAttributeName: font, kCTForegroundColorAttributeName: color.cg] as CFDictionary
                let line = CTLineCreateWithAttributedString(CFAttributedStringCreate(nil, text as CFString, attributes))
                let x = right ? frame.width - inset - CTLineGetTypographicBounds(line, nil, nil, nil) : inset
                c.textMatrix = CGAffineTransform(scaleX: 1, y: -1)
                c.textPosition = CGPoint(x: x + offset, y: baseline + offset)
                CTLineDraw(line, c)
            }
        }
    }
}
