import SwiftUI

/// The open project: preview, photos and all options of the timelapse.
struct ProjectPage: View {
    @ObservedObject var model: Model

    var body: some View {
        VStack(spacing: 0) {
            preview.padding(.horizontal, 16).padding(.top, 12)
            Transport(model: model, player: model.player).padding(.horizontal, 16).padding(.vertical, 8)
                .disabled(model.sequence.isEmpty)
            Divider()
            photos
        }
        .inspector(isPresented: Binding(get: { model.showsOptions }, set: { model.showsOptions = $0; model.objectWillChange.send() })) {
            OptionsView(model: model).inspectorColumnWidth(min: 290, ideal: 320, max: 420)
        }
    }

    private var preview: some View {
        let frame = model.settings.frameSize
        return ZStack {
            Color.clear
            if model.sequence.isEmpty && model.player.inspected == nil && !model.showsLeftOut {
                if model.busyText == nil { empty }
            } else {
                PreviewView(player: model.player)
                    .overlay { PlaybackArea(player: model.player) { model.fullScreen = true }.accessibilityLabel(L.preview) }
                    .aspectRatio(frame.width / frame.height, contentMode: .fit)
                    .clipShape(RoundedRectangle(cornerRadius: 10))
                    .shadow(color: .black.opacity(0.18), radius: 8, y: 2)
            }
        }
        .frame(maxWidth: .infinity, maxHeight: .infinity)
        .overlay(alignment: .top) {
            if let text = model.busyText {
                VStack(alignment: .leading, spacing: 8) {
                    Text(text).monospacedDigit()
                    ProgressView(value: model.busyFraction > 0 ? model.busyFraction : nil).progressViewStyle(.linear)
                }.frame(width: 260).padding(.horizontal, 18).padding(.vertical, 12).floatingControls().padding(14)
            }
        }
    }

    private var empty: some View {
        let missing = model.allMissing, noMatch = model.timeline?.images.isEmpty == false
        return ContentUnavailableView {
            Label(missing ? L.allMissingTitle : noMatch ? L.noMatchTitle : L.emptyProjectTitle, systemImage: missing ? "questionmark.folder" : "photo.on.rectangle.angled")
        } description: {
            Text(missing ? L.allMissingText : noMatch ? L.noMatchText : L.emptyProjectText)
        } actions: {
            if missing { Button(L.relink, action: model.findMoved) } else if !noMatch { Button(L.addFolder) { model.chooseFolder(new: false) } }
        }
    }

    private var photos: some View {
        VStack(spacing: 6) {
            HStack {
                Picker(L.images, selection: $model.showsLeftOut) {
                    Text(L.format(L.inTimelapse, model.sequence.count)).tag(false)
                    Text(L.format(L.leftOut, model.leftOut.count)).tag(true)
                }.pickerStyle(.segmented).labelsHidden().fixedSize()
                Spacer()
                Button(model.showsLeftOut ? L.include : L.exclude, action: model.moveSelection).disabled(model.selection.isEmpty)
            }.padding(.horizontal, 16)
            Filmstrip(model: model, revision: model.revision, leftOut: model.showsLeftOut).frame(height: Filmstrip.height)
        }.padding(.top, 10).padding(.bottom, 6)
        .onChange(of: model.showsLeftOut) { model.player.seek(model.player.time) } // Back to the timelapse when a left-out photo was showing.
    }
}

/// Playback controls; also floating over the picture in full screen.
struct Transport: View {
    @ObservedObject var model: Model
    @ObservedObject var player: PreviewPlayer

    var body: some View {
        HStack(spacing: 6) {
            button(L.previous, "backward.end.fill") { player.step(-1) }
            button(player.isPlaying ? L.pause : L.play, player.isPlaying ? "pause.fill" : "play.fill", player.togglePlay).font(.title2)
            button(L.next, "forward.end.fill") { player.step(1) }
            Slider(value: Binding(get: { player.time }, set: { player.seek($0) }), in: 0...max(0.01, player.duration)) { Text(L.position) }
                .labelsHidden().controlSize(.small).padding(.horizontal, 6)
            Text("\(clock(player.time)) / \(clock(player.duration))").monospacedDigit().foregroundStyle(.secondary)
            button(model.fullScreen ? L.exitFullScreen : L.fullScreen, model.fullScreen ? "arrow.down.right.and.arrow.up.left" : "arrow.up.left.and.arrow.down.right") {
                model.fullScreen.toggle()
            }
        }
    }

    private func button(_ title: String, _ icon: String, _ action: @escaping () -> Void) -> some View {
        Button(action: action) { Image(systemName: icon).frame(width: 30, height: 26).contentShape(Rectangle()) }
            .buttonStyle(.borderless).help(title).accessibilityLabel(title)
    }
}

/// Clicks and keys on the picture: a click plays or pauses, a double-click toggles full screen.
struct PlaybackArea: NSViewRepresentable {
    let player: PreviewPlayer
    var toggleFullScreen: () -> Void

    final class Area: NSView {
        var player: PreviewPlayer!
        var toggleFullScreen: () -> Void = {}
        override var acceptsFirstResponder: Bool { true }
        override var mouseDownCanMoveWindow: Bool { false }
        override var focusRingMaskBounds: NSRect { bounds }
        override func drawFocusRingMask() { NSBezierPath(roundedRect: bounds, xRadius: 10, yRadius: 10).fill() }
        override func acceptsFirstMouse(for event: NSEvent?) -> Bool { false }

        override func viewDidMoveToWindow() {
            // Space works right away, without a click first.
            if let window { DispatchQueue.main.async { window.makeFirstResponder(self) } }
        }

        override func mouseDown(with event: NSEvent) {
            window?.makeFirstResponder(self)
            if event.clickCount <= 2 { player.togglePlay() } // The second click undoes what the first one did.
            if event.clickCount == 2 { toggleFullScreen() }
        }

        override func keyDown(with event: NSEvent) { if !Self.handle(event, player) { super.keyDown(with: event) } }

        static func handle(_ event: NSEvent, _ player: PreviewPlayer) -> Bool {
            guard event.modifierFlags.isDisjoint(with: [.command, .control, .option]) else { return false }
            switch event.specialKey {
            case .leftArrow: player.step(-1)
            case .rightArrow: player.step(1)
            case .home: player.seek(0)
            case .end: player.seek(player.duration)
            default:
                guard event.charactersIgnoringModifiers == " " else { return false }
                if !event.isARepeat { player.togglePlay() }
            }
            return true
        }
    }

    func makeNSView(context: Context) -> Area { let view = Area(); updateNSView(view, context: context); return view }
    func updateNSView(_ view: Area, context: Context) { (view.player, view.toggleFullScreen) = (player, toggleFullScreen) }
}

/// Plays on the whole screen, in a window of its own. Controls and pointer hide after a moment without movement.
@MainActor
final class FullScreen {
    private final class Window: NSWindow {
        var moved: () -> Void = {}, close_: () -> Void = {}
        var player: PreviewPlayer!
        override var canBecomeKey: Bool { true }
        override var canBecomeMain: Bool { true }
        override func cancelOperation(_ sender: Any?) { close_() }
        override func sendEvent(_ event: NSEvent) {
            switch event.type {
            case .mouseMoved, .leftMouseDown, .leftMouseDragged: moved()
            case .keyDown:
                if event.keyCode == 53 { return close_() }
                if PlaybackArea.Area.handle(event, player) { return }
            default: break
            }
            super.sendEvent(event)
        }
    }

    private final class Controls: ObservableObject { @Published var visible = true }

    private struct Content: View {
        @ObservedObject var model: Model
        @ObservedObject var controls: Controls
        var body: some View {
            ZStack(alignment: .bottom) {
                Color.black
                PreviewView(player: model.player)
                PlaybackArea(player: model.player) { model.fullScreen = false }
                if controls.visible {
                    Transport(model: model, player: model.player).padding(.horizontal, 14).padding(.vertical, 10).floatingControls()
                        .frame(maxWidth: 900).padding(28).transition(.opacity)
                }
            }.ignoresSafeArea().environment(\.colorScheme, .dark).animation(.easeInOut(duration: 0.2), value: controls.visible)
        }
    }

    private var window: Window?, controls = Controls(), timer: Timer?
    private unowned let model: Model
    init(_ model: Model) { self.model = model }

    func show(_ show: Bool) { if show { open() } else { close() } }

    private func open() {
        guard window == nil else { return }
        guard !model.sequence.isEmpty, let screen = model.window?.screen ?? .main else { model.fullScreen = false; return }
        let window = Window(contentRect: screen.frame, styleMask: [.borderless], backing: .buffered, defer: false)
        window.isReleasedWhenClosed = false
        window.backgroundColor = .black
        window.appearance = NSAppearance(named: .darkAqua)
        window.collectionBehavior = [.fullScreenAuxiliary, .moveToActiveSpace]
        window.acceptsMouseMovedEvents = true
        window.player = model.player
        window.close_ = { [weak self] in self?.model.fullScreen = false }
        window.moved = { [weak self] in self?.showControls() }
        window.contentView = NSHostingView(rootView: Content(model: model, controls: controls))
        window.setFrame(screen.frame, display: true)
        self.window = window
        NSApp.presentationOptions = [.hideDock, .hideMenuBar]
        window.makeKeyAndOrderFront(nil)
        showControls()
        DispatchQueue.main.async { [model] in model.player.play() }
    }

    private func close() {
        guard let window else { return }
        self.window = nil
        timer?.invalidate()
        NSCursor.setHiddenUntilMouseMoves(false)
        NSApp.presentationOptions = []
        window.contentView = nil
        window.close()
        model.window?.makeKeyAndOrderFront(nil)
    }

    private func showControls() {
        if !controls.visible { controls.visible = true }
        timer?.invalidate()
        timer = Timer.scheduledTimer(withTimeInterval: 2.5, repeats: false) { [weak self] _ in
            MainActor.assumeIsolated {
                guard let self, self.window != nil else { return }
                self.controls.visible = false
                NSCursor.setHiddenUntilMouseMoves(true)
            }
        }
    }
}
