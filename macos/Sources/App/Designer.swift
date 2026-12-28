import SwiftUI

/// Places and styles the date text on a real photo. Works on a copy until the user chooses Done.
@MainActor
final class DesignerModel: ObservableObject {
    let player = PreviewPlayer()
    @Published var look: StampStyle { didSet { if look != oldValue { lookChanged(oldValue) } } }
    @Published private var history: History<StampStyle>
    private var restoring = false, apart = false
    /// A handle is being dragged, which undo would disturb.
    @Published var dragging = false
    private var settings: TimelapseSettings

    init(_ model: Model) {
        settings = model.settings
        settings.showDate = true
        settings.showProgress = model.settings.showProgress
        look = settings.stamp
        history = History(settings.stamp)
        player.set(model.sequence, settings: settings)
        player.seek(image: model.player.index)
    }

    private func lookChanged(_ old: StampStyle) {
        settings.stamp = look
        player.apply(settings)
        guard !restoring else { return }
        let changes = differences(look, old), moved = Set(changes.split(separator: ",")).isSubset(of: ["x", "y"])
        history.record(look, kind: apart ? nil : moved ? "move" : changes)
    }

    /// Makes several changes with a single update of the screen. Apart means a step of its own to undo, however quick.
    func change(apart: Bool = false, _ change: (inout StampStyle) -> Void) {
        var new = look
        change(&new)
        self.apart = apart
        look = new
        self.apart = false
    }

    var canUndo: Bool { history.canUndo && !dragging }
    var canRedo: Bool { history.canRedo && !dragging }
    func undo() { if canUndo { restore(history.undo(look)) } }
    func redo() { if canRedo { restore(history.redo(look)) } }

    private func restore(_ state: StampStyle?) {
        guard let state else { return }
        restoring = true
        look = state
        restoring = false
    }
}

struct DesignerPage: View {
    @ObservedObject var model: Model
    @StateObject private var designer: DesignerModel

    init(model: Model) {
        self.model = model
        _designer = StateObject(wrappedValue: DesignerModel(model))
    }

    var body: some View {
        VStack(spacing: 10) {
            Text(L.designerHelp).font(.callout).foregroundStyle(.secondary).padding(.top, 12)
            PreviewView(player: designer.player)
                .overlay { DesignCanvas(designer: designer) }
                .padding(.horizontal, 4)
            PhotoStepper(player: designer.player)
        }
        .padding(.horizontal, 12).padding(.bottom, 12)
        .inspector(isPresented: .constant(true)) { DesignerOptions(designer: designer).inspectorColumnWidth(min: 290, ideal: 320, max: 420) }
        .onAppear { model.designer = designer }
        .toolbar {
            ToolbarItemGroup { UndoButtons(canUndo: designer.canUndo, canRedo: designer.canRedo, undo: designer.undo, redo: designer.redo) }
            ToolbarItem(placement: .cancellationAction) { Button(L.cancel, action: close).keyboardShortcut(.cancelAction) }
            ToolbarItem(placement: .confirmationAction) { Button(L.done, action: done).primaryAction().keyboardShortcut(.defaultAction) }
        }
    }

    private func done() {
        var new = model.settings
        new.stamp = designer.look
        new.stamp.repair()
        new.showDate = true
        model.settings = new
        model.player.seek(image: designer.player.index)
        close()
    }

    private func close() { if let project = model.project { model.page = .project(project.id) } else { model.page = .new } }
}

private struct PhotoStepper: View {
    @ObservedObject var player: PreviewPlayer
    var body: some View {
        HStack(spacing: 10) {
            Button { player.step(-1) } label: { Image(systemName: "chevron.backward") }.help(L.previous).accessibilityLabel(L.previous)
            Text("\(player.index + 1) / \(player.count)").monospacedDigit()
            Button { player.step(1) } label: { Image(systemName: "chevron.forward") }.help(L.next).accessibilityLabel(L.next)
        }
    }
}

private struct DesignerOptions: View {
    @ObservedObject var designer: DesignerModel
    private static let presets: [(StampStyle.Preset, () -> String)] = [(.classic, { L.styleClassic }), (.clean, { L.styleClean }), (.camera, { L.styleCamera }), (.bold, { L.styleBold })]

    private var formats: [String] {
        // A day above 12 shows which part is the month.
        let year = Calendar.current.component(.year, from: Date())
        let sample = Calendar.current.date(from: DateComponents(year: year, month: 3, day: 31, hour: 14, minute: 5, second: 9))!
        return DateFormats.patterns.map { DateFormats.format(sample, $0, L.locale) } + [L.customFormat]
    }

    private var fonts: [String] {
        let known = [Fonts.system] + Fonts.families
        return known.contains(designer.look.fontFamily) ? known : [designer.look.fontFamily] + known
    }

    var body: some View {
        Form {
            Section(L.style) {
                LazyVGrid(columns: [GridItem(), GridItem()], spacing: 8) {
                    ForEach(Self.presets, id: \.0) { preset, name in
                        Button { designer.change(apart: true) { $0 = $0.applying(preset) } } label: { Text(name()).frame(maxWidth: .infinity) }
                    }
                }.controlSize(.large)
            }
            Section(L.text) {
                TemplateEditor(designer: designer).frame(height: 54).accessibilityLabel(L.text)
                HStack {
                    Button(L.insertDate) { TemplateEditor.insert("{date}") }
                    Button(L.insertDay) { TemplateEditor.insert("{day}") }
                }
                Help(L.textHelp)
                VStack(alignment: .leading, spacing: 5) {
                    Text(L.dateFormat)
                    Picker(L.dateFormat, selection: $designer.look.dateFormatIndex) {
                        ForEach(Array(formats.enumerated()), id: \.offset) { Text($1).tag($0) }
                    }.labelsHidden()
                }
                if designer.look.dateFormatIndex == DateFormats.customIndex {
                    TextField(L.customFormat, text: $designer.look.customDateFormat).labelsHidden().textFieldStyle(.roundedBorder)
                    Help(DateFormats.isValid(designer.look.customDateFormat) ? L.customFormatHelp : L.customFormatInvalid)
                }
                ToggleRow(L.uppercase, $designer.look.uppercase)
            }
            Section(L.placement) {
                PlacementGrid(designer: designer)
                SliderRow(L.rotation, $designer.look.rotation, -180...180, step: 1)
            }
            Section(L.font) {
                Picker(L.font, selection: $designer.look.fontFamily) {
                    ForEach(fonts, id: \.self) { Text($0 == Fonts.system ? L.systemFont : $0).tag($0) }
                }
                SliderRow(L.size, $designer.look.size, StampStyle.sizes, step: 0.5)
                ToggleRow(L.bold, $designer.look.bold)
                ToggleRow(L.italic, $designer.look.italic)
                SliderRow(L.letterSpacing, $designer.look.letterSpacing, 0...100, step: 1)
                ColorRow(L.textColor, $designer.look.color)
            }
            Section(L.box) {
                ToggleRow(L.box, $designer.look.box)
                if designer.look.box {
                    ColorRow(L.boxColor, $designer.look.boxColor)
                    SliderRow(L.boxPadding, $designer.look.boxPadding, 0...200, step: 5)
                    SliderRow(L.boxRadius, $designer.look.boxRadius, 0...100, step: 5)
                }
            }
            Section(L.outline) {
                ToggleRow(L.outline, $designer.look.outline)
                if designer.look.outline {
                    ColorRow(L.outlineColor, $designer.look.outlineColor)
                    SliderRow(L.outlineWidth, $designer.look.outlineWidth, 1...40, step: 1)
                }
            }
            Section(L.shadow) {
                ToggleRow(L.shadow, $designer.look.shadow)
                if designer.look.shadow { SliderRow(L.shadowStrength, $designer.look.shadowStrength, 0...100, step: 5) }
            }
        }.formStyle(.grouped)
    }
}

private struct PlacementGrid: View {
    @ObservedObject var designer: DesignerModel
    var body: some View {
        let names = [L.topLeft, L.topCenter, L.topRight, L.middleLeft, L.center, L.middleRight, L.bottomLeft, L.bottomCenter, L.bottomRight]
        let sides: [HorizontalAlignment] = [.leading, .center, .trailing], heights: [VerticalAlignment] = [.top, .center, .bottom]
        Grid(horizontalSpacing: 6, verticalSpacing: 6) {
            ForEach(0..<3, id: \.self) { row in
                GridRow {
                    ForEach(0..<3, id: \.self) { column in
                        let x = [0.03, 0.5, 0.97][column], y = [0.04, 0.5, 0.96][row], active = designer.look.x == x && designer.look.y == y
                        Button { designer.change(apart: true) { ($0.x, $0.y) = (x, y) } } label: {
                            Capsule().fill(active ? AnyShapeStyle(.white) : AnyShapeStyle(.primary)).frame(width: 18, height: 4).padding(7)
                                .frame(maxWidth: .infinity, minHeight: 32, maxHeight: 32, alignment: Alignment(horizontal: sides[column], vertical: heights[row]))
                                .background(active ? AnyShapeStyle(.tint) : AnyShapeStyle(.quaternary), in: RoundedRectangle(cornerRadius: 7)).contentShape(Rectangle())
                        }.buttonStyle(.plain).help(names[row * 3 + column]).accessibilityLabel(names[row * 3 + column])
                    }
                }
            }
        }
    }
}

/// A plain text box, so that the date can be inserted at the cursor.
private struct TemplateEditor: NSViewRepresentable {
    @ObservedObject var designer: DesignerModel
    private static weak var current: NSTextView?

    static func insert(_ text: String) {
        guard let view = current else { return }
        view.insertText(text, replacementRange: view.selectedRange())
        view.window?.makeFirstResponder(view)
    }

    final class Coordinator: NSObject, NSTextViewDelegate {
        let designer: DesignerModel
        init(_ designer: DesignerModel) { self.designer = designer }
        func textDidChange(_ note: Notification) { if let view = note.object as? NSTextView { MainActor.assumeIsolated { designer.look.template = view.string } } }
    }

    func makeCoordinator() -> Coordinator { Coordinator(designer) }

    func makeNSView(context: Context) -> NSScrollView {
        let scroll = NSTextView.scrollablePlainDocumentContentTextView(), view = scroll.documentView as! NSTextView
        (view.font, view.isRichText, view.allowsUndo) = (.systemFont(ofSize: NSFont.systemFontSize), false, true)
        (view.isAutomaticQuoteSubstitutionEnabled, view.isAutomaticDashSubstitutionEnabled, view.isAutomaticTextReplacementEnabled) = (false, false, false)
        view.textContainerInset = NSSize(width: 2, height: 5)
        view.delegate = context.coordinator
        view.string = designer.look.template
        scroll.borderType = .bezelBorder
        scroll.autohidesScrollers = true
        Self.current = view
        return scroll
    }

    func updateNSView(_ scroll: NSScrollView, context: Context) {
        // Setting the same text would move the cursor.
        if let view = scroll.documentView as? NSTextView, view.string != designer.look.template {
            view.string = designer.look.template
            view.undoManager?.removeAllActions() // They are about the previous text.
        }
    }
}

/// The handles around the text: drag to move, a corner to resize, the round one to rotate.
private struct DesignCanvas: NSViewRepresentable {
    let designer: DesignerModel
    func makeNSView(context: Context) -> Canvas { Canvas(designer) }
    func updateNSView(_ view: Canvas, context: Context) {}

    final class Canvas: NSView {
        private enum Grip { case move, resize, rotate }
        private struct Handles { let corners: [CGPoint], anchor: CGPoint, rotate: CGPoint }

        // In points, so that the handles stay the same size at any zoom.
        private static let handleRadius = 6.0, hitRadius = 14.0, rotateDistance = 30.0, snapDistance = 8.0
        private static let snapX = [0, 0.03, 0.5, 0.97, 1], snapY = [0, 0.04, 0.5, 0.96, 1]

        private let designer: DesignerModel
        private var stamp: Stamp?, grip: Grip?, guideX: Double?, guideY: Double?
        private var grabOffset = CGPoint.zero, grabCenter = CGPoint.zero, grabDistance = 1.0, grabSize = 1.0

        init(_ designer: DesignerModel) {
            self.designer = designer
            super.init(frame: .zero)
            setAccessibilityElement(true)
            setAccessibilityRole(.layoutArea)
            setAccessibilityLabel(L.designerCanvas)
            designer.player.changed = { [weak self] in self?.needsDisplay = true }
        }

        required init?(coder: NSCoder) { fatalError() }
        override var isFlipped: Bool { true }
        override var acceptsFirstResponder: Bool { true }
        override var mouseDownCanMoveWindow: Bool { false }
        override var focusRingType: NSFocusRingType { get { .none } set {} }
        override func viewDidMoveToWindow() { if let window { DispatchQueue.main.async { window.makeFirstResponder(self) } } }

        /// From frame units to this view.
        private var view: (scale: Double, offset: CGPoint) {
            let frame = designer.player.settings.frameSize, fit = PreviewCanvas.fit(frame, in: bounds.size)
            return (max(fit.width / frame.width, 1e-6), fit.origin)
        }

        private func toFrame(_ event: NSEvent) -> CGPoint {
            let p = convert(event.locationInWindow, from: nil), (scale, offset) = view
            return CGPoint(x: (p.x - offset.x) / scale, y: (p.y - offset.y) / scale)
        }

        /// The corners of the text box in frame units, and the rotate handle above or, near the top edge, below it.
        private func handles(_ s: Stamp) -> Handles {
            let corners = [CGPoint(x: 0, y: 0), CGPoint(x: s.width, y: 0), CGPoint(x: s.width, y: s.height), CGPoint(x: 0, y: s.height)].map { $0.applying(s.transform) }
            func middle(_ a: CGPoint, _ b: CGPoint) -> CGPoint { CGPoint(x: (a.x + b.x) / 2, y: (a.y + b.y) / 2) }
            let top = middle(corners[0], corners[1]), bottom = middle(corners[2], corners[3]), scale = view.scale
            let length = max(hypot(top.x - bottom.x, top.y - bottom.y), 1e-6), reach = Self.rotateDistance / scale / length
            let up = CGPoint(x: (top.x - bottom.x) * reach, y: (top.y - bottom.y) * reach)
            return top.y + up.y < Self.handleRadius / scale
                ? Handles(corners: corners, anchor: bottom, rotate: CGPoint(x: bottom.x - up.x, y: bottom.y - up.y))
                : Handles(corners: corners, anchor: top, rotate: CGPoint(x: top.x + up.x, y: top.y + up.y))
        }

        private func grip(at p: CGPoint) -> Grip? {
            guard let stamp else { return nil }
            let h = handles(stamp), reach = Self.hitRadius / view.scale
            if hypot(p.x - h.rotate.x, p.y - h.rotate.y) < reach { return .rotate }
            if h.corners.contains(where: { hypot(p.x - $0.x, p.y - $0.y) < reach }) { return .resize }
            return CGRect(x: 0, y: 0, width: stamp.width, height: stamp.height).contains(p.applying(stamp.transform.inverted())) ? .move : nil
        }

        override func mouseDown(with event: NSEvent) {
            window?.makeFirstResponder(self)
            let p = toFrame(event)
            stamp = designer.player.stamp()
            grip = grip(at: p)
            guard grip != nil, let stamp else { return }
            designer.dragging = true
            grabCenter = stamp.center
            grabOffset = CGPoint(x: p.x - grabCenter.x, y: p.y - grabCenter.y)
            grabDistance = max(1, hypot(grabOffset.x, grabOffset.y))
            grabSize = designer.look.size * stamp.scale // What is visible, when a large text had to shrink.
        }

        override func mouseDragged(with event: NSEvent) {
            guard let grip, let s = designer.player.stamp() else { return }
            let p = toFrame(event), free = event.modifierFlags.contains(.shift) // Shift switches snapping off.
            switch grip {
            case .move:
                var (x, y) = s.position(for: CGPoint(x: p.x - grabOffset.x, y: p.y - grabOffset.y))
                let scale = view.scale
                guideX = free ? nil : Self.snap(&x, Self.snapX, (s.picture.width - s.bounds.width) * scale)
                guideY = free ? nil : Self.snap(&y, Self.snapY, (s.picture.height - s.bounds.height) * scale)
                designer.change { ($0.x, $0.y) = (x, y) }
                needsDisplay = true
            case .resize:
                var size = grabSize * hypot(p.x - grabCenter.x, p.y - grabCenter.y) / grabDistance
                if s.scale < 1 { size = min(size, designer.look.size * s.scale) } // It already fills the picture.
                designer.look.size = (min(max(size, StampStyle.sizes.lowerBound), StampStyle.sizes.upperBound) * 10).rounded() / 10
            case .rotate:
                // Turn by the angle between the handle as drawn and the pointer.
                let from = handles(s).rotate, c = s.center
                let turn = (atan2(p.y - c.y, p.x - c.x) - atan2(from.y - c.y, from.x - c.x)) * 180 / .pi
                let angle = (s.radians * 180 / .pi + turn).remainder(dividingBy: 360), near = (angle / 15).rounded() * 15
                designer.look.rotation = !free && abs(angle - near) < 3 ? near : angle.rounded()
            }
        }

        private static func snap(_ value: inout Double, _ targets: [Double], _ free: Double) -> Double? {
            for target in targets where abs(value - target) * free < snapDistance { value = target; return target }
            return nil
        }

        override func mouseUp(with event: NSEvent) {
            (grip, guideX, guideY) = (nil, nil, nil)
            designer.dragging = false
            needsDisplay = true
        }

        override func updateTrackingAreas() {
            trackingAreas.forEach(removeTrackingArea)
            addTrackingArea(NSTrackingArea(rect: .zero, options: [.mouseMoved, .activeInKeyWindow, .inVisibleRect, .cursorUpdate], owner: self))
        }

        override func cursorUpdate(with event: NSEvent) { mouseMoved(with: event) }
        override func mouseMoved(with event: NSEvent) {
            switch grip(at: toFrame(event)) {
            case .move: NSCursor.openHand.set()
            case .resize: NSCursor.crosshair.set()
            case .rotate: NSCursor.pointingHand.set()
            case nil: NSCursor.arrow.set()
            }
        }

        override func keyDown(with event: NSEvent) {
            guard event.modifierFlags.isDisjoint(with: [.command, .control, .option]) else { return super.keyDown(with: event) }
            let step = 0.01, sizes = StampStyle.sizes
            switch event.specialKey {
            case .leftArrow: designer.look.x = max(0, designer.look.x - step)
            case .rightArrow: designer.look.x = min(1, designer.look.x + step)
            case .upArrow: designer.look.y = max(0, designer.look.y - step)
            case .downArrow: designer.look.y = min(1, designer.look.y + step)
            default:
                switch event.characters {
                case "+", "=": designer.look.size = min(sizes.upperBound, designer.look.size + 0.5)
                case "-", "_": designer.look.size = max(sizes.lowerBound, designer.look.size - 0.5)
                default: super.keyDown(with: event)
                }
            }
        }

        override func draw(_ dirty: NSRect) {
            stamp = designer.player.stamp()
            guard let stamp else { return }
            let (scale, offset) = view, accent = NSColor.controlAccentColor
            func at(_ p: CGPoint) -> CGPoint { CGPoint(x: p.x * scale + offset.x, y: p.y * scale + offset.y) }
            func line(_ a: CGPoint, _ b: CGPoint) {
                let path = NSBezierPath()
                path.move(to: at(a)); path.line(to: at(b))
                path.lineWidth = 1.5
                accent.setStroke()
                path.stroke()
            }
            // At the edges the guide follows the side of the text; in the middle its center.
            func side(_ guide: Double) -> CGFloat { guide < 0.4 ? -1 : guide > 0.6 ? 1 : 0 }
            if let guideX {
                let x = stamp.center.x + side(guideX) * stamp.bounds.width / 2
                line(CGPoint(x: x, y: stamp.picture.minY), CGPoint(x: x, y: stamp.picture.maxY))
            }
            if let guideY {
                let y = stamp.center.y + side(guideY) * stamp.bounds.height / 2
                line(CGPoint(x: stamp.picture.minX, y: y), CGPoint(x: stamp.picture.maxX, y: y))
            }
            let h = handles(stamp)
            for i in 0..<4 { line(h.corners[i], h.corners[(i + 1) % 4]) }
            line(h.anchor, h.rotate)
            for p in h.corners + [h.rotate] {
                let c = at(p), dot = NSBezierPath(ovalIn: CGRect(x: c.x - Self.handleRadius, y: c.y - Self.handleRadius, width: 2 * Self.handleRadius, height: 2 * Self.handleRadius))
                NSColor.white.setFill()
                dot.fill()
                dot.lineWidth = 1.5
                accent.setStroke()
                dot.stroke()
            }
        }
    }
}
