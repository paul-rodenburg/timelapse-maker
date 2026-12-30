import Combine
import SwiftUI

/// The photos in the timelapse or the ones that were left out. An AppKit collection stays fast with thousands of them.
struct Filmstrip: NSViewRepresentable {
    static let height = 132.0 // A tile and a scroll bar.
    let model: Model
    let revision: Int, leftOut: Bool

    func makeCoordinator() -> Coordinator { Coordinator(model) }

    func makeNSView(context: Context) -> NSScrollView {
        let layout = NSCollectionViewFlowLayout()
        layout.scrollDirection = .horizontal
        layout.itemSize = NSSize(width: 160, height: 114)
        layout.minimumLineSpacing = 2
        layout.sectionInset = NSEdgeInsets(top: 0, left: 12, bottom: 0, right: 12)
        let strip = Strip(frame: NSRect(x: 0, y: 0, width: 600, height: 115))
        strip.collectionViewLayout = layout
        (strip.isSelectable, strip.allowsMultipleSelection, strip.allowsEmptySelection) = (true, true, true)
        strip.backgroundColors = [.clear]
        strip.register(FrameCell.self, forItemWithIdentifier: FrameCell.id)
        (strip.dataSource, strip.delegate, strip.coordinator) = (context.coordinator, context.coordinator, context.coordinator)
        strip.setAccessibilityLabel(L.images)
        let scroll = NSScrollView(frame: NSRect(x: 0, y: 0, width: 600, height: Self.height))
        scroll.documentView = strip
        (scroll.drawsBackground, scroll.hasHorizontalScroller, scroll.hasVerticalScroller) = (false, true, false)
        scroll.autohidesScrollers = true
        scroll.automaticallyAdjustsContentInsets = false
        context.coordinator.strip = strip
        return scroll
    }

    func updateNSView(_ view: NSScrollView, context: Context) { context.coordinator.update(revision, leftOut) }

    @MainActor
    final class Coordinator: NSObject, NSCollectionViewDataSource, NSCollectionViewDelegate {
        let model: Model
        weak var strip: Strip?
        private var items: [ImageItem] = [], shown = (-1, false), updating = false, watch: AnyCancellable?

        init(_ model: Model) {
            self.model = model
            super.init()
            // Published values arrive before they are set, so pass the new one on.
            watch = model.player.$index.removeDuplicates().sink { [weak self] index in DispatchQueue.main.async { self?.follow(index) } }
        }

        func update(_ revision: Int, _ leftOut: Bool) {
            guard shown != (revision, leftOut) else { return }
            shown = (revision, leftOut)
            items = leftOut ? model.leftOut : model.sequence
            updating = true
            strip?.reloadData()
            strip?.deselectAll(nil)
            updating = false
            if !model.selection.isEmpty { DispatchQueue.main.async { [model] in model.selection = [] } }
            DispatchQueue.main.async { [weak self] in
                guard let self else { return }
                follow(model.player.index)
                // The scroll bar otherwise keeps the size it had without photos.
                if let scroll = strip?.enclosingScrollView {
                    scroll.layoutSubtreeIfNeeded()
                    scroll.reflectScrolledClipView(scroll.contentView)
                }
            }
        }

        /// Selects the photo that is playing, unless the user has selected several.
        private func follow(_ index: Int) {
            guard let strip, !shown.1, items.indices.contains(index), strip.selectionIndexPaths.count <= 1 else { return }
            let path = IndexPath(item: index, section: 0)
            guard strip.selectionIndexPaths != [path] else { return }
            updating = true
            strip.selectionIndexPaths = [path]
            updating = false
            if model.selection != [items[index]] { model.selection = [items[index]] }
            if !model.fullScreen, let frame = strip.layoutAttributesForItem(at: path)?.frame { strip.scrollToVisible(frame.insetBy(dx: -60, dy: 0)) }
        }

        func collectionView(_ view: NSCollectionView, numberOfItemsInSection section: Int) -> Int { items.count }

        func collectionView(_ view: NSCollectionView, itemForRepresentedObjectAt path: IndexPath) -> NSCollectionViewItem {
            let cell = view.makeItem(withIdentifier: FrameCell.id, for: path) as! FrameCell
            let image = items[path.item]
            cell.show(image, source: model.settings.dateSource, isNew: model.timeline?.isNew(image) == true)
            return cell
        }

        func collectionView(_ view: NSCollectionView, didSelectItemsAt paths: Set<IndexPath>) { selected() }
        func collectionView(_ view: NSCollectionView, didDeselectItemsAt paths: Set<IndexPath>) { selected() }

        private func selected() {
            guard !updating, let strip else { return }
            let chosen = strip.selectionIndexPaths.map(\.item).sorted().filter(items.indices.contains)
            model.selection = chosen.map { items[$0] }
            guard chosen.count == 1, let only = chosen.first else { return }
            model.player.pause()
            if shown.1 { model.player.inspect(items[only]) } else if model.player.index != only || model.player.inspected != nil { model.player.seek(image: only) }
        }

        func menu(at point: NSPoint) -> NSMenu? {
            guard let strip, let path = strip.indexPathForItem(at: point) else { return nil }
            // Right-clicking a photo that is not selected acts on that photo.
            if !strip.selectionIndexPaths.contains(path) { strip.selectionIndexPaths = [path]; selected() }
            let menu = NSMenu()
            for (title, action) in [(L.useAsReference, #selector(reference)), (shown.1 ? L.include : L.exclude, #selector(move)), (L.showInFolder, #selector(reveal))] {
                menu.addItem(withTitle: title, action: action, keyEquivalent: "").target = self
            }
            return menu
        }

        @objc private func reference() { let paths = model.selection.map(\.path); Task { await model.addReferences(paths) } }
        @objc fileprivate func move() { if !model.selection.isEmpty { model.moveSelection() } }
        @objc private func reveal() { NSWorkspace.shared.activateFileViewerSelecting(model.selection.map { URL(filePath: $0.path) }) }
    }

    final class Strip: NSCollectionView {
        weak var coordinator: Coordinator?
        override func menu(for event: NSEvent) -> NSMenu? { coordinator?.menu(at: convert(event.locationInWindow, from: nil)) }

        override func keyDown(with event: NSEvent) {
            if event.charactersIgnoringModifiers == " " { coordinator?.model.player.togglePlay() }
            else if event.specialKey == .delete || event.specialKey == .backspace { coordinator?.move() }
            else { super.keyDown(with: event) }
        }

        // A mouse wheel only turns up and down.
        override func scrollWheel(with event: NSEvent) {
            guard !event.hasPreciseScrollingDeltas, event.scrollingDeltaX == 0, let scroll = enclosingScrollView else { return super.scrollWheel(with: event) }
            let clip = scroll.contentView, limit = max(0, frame.width - clip.bounds.width)
            clip.scroll(to: NSPoint(x: min(max(clip.bounds.minX - event.scrollingDeltaY * 40, 0), limit), y: 0))
            scroll.reflectScrolledClipView(clip)
        }
    }
}

private final class FrameCell: NSCollectionViewItem {
    static let id = NSUserInterfaceItemIdentifier("frame")

    private final class Tile: NSView {
        let picture = CALayer()
        var selected = false { didSet { needsDisplay = true } }
        override var isFlipped: Bool { true }
        override var wantsUpdateLayer: Bool { true }
        override func updateLayer() {
            effectiveAppearance.performAsCurrentDrawingAppearance {
                layer?.backgroundColor = selected ? NSColor.controlAccentColor.withAlphaComponent(0.28).cgColor : nil
                picture.backgroundColor = NSColor.quaternaryLabelColor.cgColor
            }
        }
    }

    private let date = NSTextField(labelWithString: ""), score = NSTextField(labelWithString: ""), badge = NSTextField(labelWithString: "")
    private var request: Thumbnails.Request?
    private var tile: Tile { view as! Tile }

    override func loadView() {
        let view = Tile(frame: NSRect(x: 0, y: 0, width: 160, height: 114))
        view.wantsLayer = true
        view.layer?.cornerRadius = 9
        let picture = NSView(frame: NSRect(x: 5, y: 5, width: 150, height: 84))
        picture.wantsLayer = true
        view.picture.frame = picture.bounds
        (view.picture.contentsGravity, view.picture.masksToBounds, view.picture.cornerRadius) = (.resizeAspectFill, true, 6)
        picture.layer?.addSublayer(view.picture)
        view.addSubview(picture)
        for label in [date, score] {
            label.font = .monospacedDigitSystemFont(ofSize: 10.5, weight: .regular)
            label.lineBreakMode = .byTruncatingTail
            view.addSubview(label)
        }
        date.textColor = .secondaryLabelColor
        score.textColor = .controlAccentColor
        score.alignment = .right
        badge.font = .systemFont(ofSize: 10, weight: .semibold)
        badge.textColor = .white
        badge.wantsLayer = true
        badge.alignment = .center
        badge.layer?.cornerRadius = 4
        badge.layer?.backgroundColor = NSColor.controlAccentColor.cgColor
        view.addSubview(badge)
        self.view = view
    }

    override var isSelected: Bool { didSet { tile.selected = isSelected } }

    func show(_ image: ImageItem, source: DateSource, isNew: Bool) {
        request?.cancel()
        date.stringValue = L.dateTime(image.date(source))
        score.stringValue = image.similarity.map(L.percent) ?? ""
        let width = score.stringValue.isEmpty ? 0 : 36.0
        date.frame = NSRect(x: 5, y: 93, width: 150 - width, height: 15)
        score.frame = NSRect(x: 155 - width, y: 93, width: width, height: 15)
        badge.isHidden = !isNew
        badge.stringValue = L.new
        badge.sizeToFit()
        badge.frame = NSRect(x: 10, y: 10, width: badge.frame.width + 8, height: 15)
        let text = [image.name, date.stringValue, score.stringValue].filter { !$0.isEmpty }.joined(separator: "\n")
        view.toolTip = text
        view.setAccessibilityLabel(text)
        set(Thumbnails.shared.cached(image.path))
        if tile.picture.contents == nil { request = Thumbnails.shared.request(image.path) { [weak self] in self?.set($0) } }
    }

    private func set(_ image: NSImage?) {
        CATransaction.begin()
        CATransaction.setDisableActions(true)
        tile.picture.contents = image?.cgImage(forProposedRect: nil, context: nil, hints: nil)
        CATransaction.commit()
    }

    override func prepareForReuse() {
        super.prepareForReuse()
        request?.cancel()
    }
}
