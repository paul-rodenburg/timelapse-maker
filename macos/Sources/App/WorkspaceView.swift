import SwiftUI

private struct TimelineBounds: PreferenceKey {
    static var defaultValue: [ProjectTimeline: CGRect] { [:] }
    static func reduce(value: inout [ProjectTimeline: CGRect], nextValue: () -> [ProjectTimeline: CGRect]) {
        value.merge(nextValue(), uniquingKeysWith: { _, latest in latest })
    }
}

extension View {
    @ViewBuilder func floatingControls() -> some View {
        if #available(macOS 26, *) { glassEffect(.regular, in: .rect(cornerRadius: 22)) }
        else { background(.regularMaterial, in: RoundedRectangle(cornerRadius: 16)) }
    }

    @ViewBuilder func primaryAction() -> some View {
        if #available(macOS 26, *) { buttonStyle(.glassProminent) }
        else { buttonStyle(.borderedProminent) }
    }
}

/// The main window. Creating everything again is what applies another language everywhere.
struct WorkspaceView: View {
    @ObservedObject var model: Model
    var body: some View {
        Workspace(model: model).id(L.dutch).environment(\.locale, L.locale)
    }
}

private struct Workspace: View {
    @ObservedObject var model: Model
    @State private var dropping = false
    @State private var visibility = NavigationSplitViewVisibility.all
    @State private var showProjects = true
    @State private var name = ""
    @State private var multiple = Set<ProjectTimeline>()
    @State private var bounds: [ProjectTimeline: CGRect] = [:]
    @GestureState private var dropTarget: ProjectTimeline?

    private enum Row: Hashable { case page(Model.Page), timeline(ProjectTimeline) }
    private var onProject: Bool { if case .project = model.page { model.project != nil } else { false } }

    var body: some View {
        NavigationSplitView(columnVisibility: $visibility) {
            sidebar.navigationSplitViewColumnWidth(min: 185, ideal: 220, max: 360)
        } detail: {
            VStack(spacing: 0) {
                if let message = model.message, model.page != .designer { NoticeBar(model: model, message: message) }
                Group {
                    switch model.page {
                    case .new: WelcomePage(model: model, dropping: dropping)
                    case .projects: ProjectsPage(model: model)
                    case .overview: if let project = model.project { ProjectOverview(model: model, project: project).id(project.id) }
                    case .project: if model.project != nil { ProjectPage(model: model) }
                    case .designer: DesignerPage(model: model)
                    }
                }
                .frame(maxWidth: .infinity, maxHeight: .infinity)
            }
            .navigationTitle(title)
            .navigationSubtitle(subtitle)
            .toolbar { toolbar }
        }
        .frame(minWidth: 900, minHeight: 600)
        .onDrop(of: [.fileURL], isTargeted: $dropping, perform: acceptDrop)
        .overlay {
            if dropping && model.job == nil && model.page != .designer {
                RoundedRectangle(cornerRadius: 18).strokeBorder(Color.accentColor, lineWidth: 3)
                    .padding(6).allowsHitTesting(false)
                    .overlay(alignment: .top) {
                        Label(onProject ? L.addPhotos : L.navNew, systemImage: "photo.badge.plus").font(.headline)
                            .padding(12).floatingControls().padding(24)
                    }
            }
        }
        // Quitting closes the sheet first, which must not make the app forget the work it still has to stop.
        .sheet(item: Binding(get: { model.job }, set: { _ in })) { JobSheet(job: $0) }
        .onChange(of: model.page) { multiple.removeAll() }
        .onChange(of: model.project?.timelines) { multiple.removeAll() }
        .sheet(item: $model.merging) { plan in
            if let project = model.project { MergeSheet(model: model, project: project, plan: plan) }
        }
        .sheet(item: $model.choosing) { ModeSheet(model: model, new: $0) }
        .alert(L.renameTimeline, isPresented: presents($model.renamingTimeline), presenting: model.renamingTimeline) { item in
            TextField(L.timeline, text: $name)
            Button(L.save) { model.rename(item, to: name) }
            Button(L.cancel, role: .cancel) {}
        }
        .onChange(of: model.renamingTimeline) { if let item = model.renamingTimeline { name = model.project?.title(item) ?? "" } }
        .alert(L.rename, isPresented: presents($model.renaming), presenting: model.renaming) { item in
            TextField(L.projectName, text: $name)
            Button(L.save) { model.rename(item, to: name) }
            Button(L.cancel, role: .cancel) {}
        }
        .onChange(of: model.renaming) { if let item = model.renaming { name = item.name } }
        .alert(L.format(L.deleteTitle, model.deleting?.name ?? ""), isPresented: presents($model.deleting), presenting: model.deleting) { item in
            Button(L.delete, role: .destructive) { model.delete(item) }
            Button(L.cancel, role: .cancel) {}
        } message: { _ in Text(L.deleteText) }
    }

    private func presents<T>(_ value: Binding<T?>) -> Binding<Bool> { Binding(get: { value.wrappedValue != nil }, set: { if !$0 { value.wrappedValue = nil } }) }

    private var title: String {
        switch model.page {
        case .new: L.navNew
        case .projects: L.navProjects
        case .project, .overview: model.project?.name ?? AppData.name
        case .designer: L.designerTitle
        }
    }

    private var subtitle: String {
        if case .overview = model.page { return L.timelines }
        let timeline = model.hasTimelines ? model.timeline.flatMap { model.project?.title($0) } : nil
        if model.page == .designer { return [model.project?.name, timeline].compactMap { $0 }.joined(separator: " · ") }
        guard onProject, let images = model.timeline?.images, !images.isEmpty else { return timeline ?? "" }
        let status = L.format(L.statusCount, L.number(model.sequence.count), L.number(images.count), clock(model.player.duration))
        return timeline.map { "\($0) · \(status)" } ?? status
    }

    private var selection: Set<Row> {
        if multiple.count > 1 { return Set(multiple.map(Row.timeline)) }
        if let current = model.timeline, onProject || model.page == .designer { return [.timeline(current)] }
        return [.page(model.page)]
    }

    private func select(_ rows: Set<Row>) {
        let timelines = Set(rows.compactMap { row -> ProjectTimeline? in
            if case .timeline(let t) = row { return t }
            return nil
        })
        if timelines.count > 1 { multiple = timelines; return }
        multiple.removeAll()
        if let timeline = timelines.first { model.show(timeline) }
        else if case .page(let page) = rows.first {
            if case .overview(let id) = page { model.openProject(id, overview: true) }
            else { model.page = page }
        }
    }

    private var sidebar: some View {
        List(selection: Binding(get: { selection }, set: select)) {
            Label(L.navNew, systemImage: "plus.circle").tag(Row.page(.new))
            Label(L.navProjects, systemImage: "square.stack").badge(model.projects.count).tag(Row.page(.projects))
            if !recent.isEmpty {
                Section(isExpanded: $showProjects) {
                    ForEach(recent) { item in
                        Label(item.name, systemImage: item.id == model.project?.id ? "film.fill" : "film").lineLimit(1).help(item.name)
                            .tag(Row.page(.overview(item.id)))
                            .contextMenu { ProjectMenu(model: model, item: item) }
                        if let project = model.project, project.id == item.id {
                            ForEach(project.timelines) { row($0, project) }
                        }
                    }
                } header: { Text(L.openProject) }
            }
        }
        .listStyle(.sidebar)
        .onPreferenceChange(TimelineBounds.self) { bounds = $0 }
        .simultaneousGesture(DragGesture(minimumDistance: 5, coordinateSpace: .global)
            .updating($dropTarget) { drag, target, _ in target = dragPair(drag)?.target }
            .onEnded { drag in
                guard let pair = dragPair(drag) else { return }
                model.beginMerge(into: pair.target, including: [pair.source])
            })
        .safeAreaInset(edge: .bottom) {
            VStack(alignment: .leading, spacing: 12) {
                if model.updateReady {
                    Button(L.updateReady, systemImage: "arrow.down.circle.fill") { model.showUpdate() }.buttonStyle(.plain).foregroundStyle(.tint)
                }
                Button(L.navSettings, systemImage: "gearshape") { model.openSettings() }.buttonStyle(.plain)
            }.padding().frame(maxWidth: .infinity, alignment: .leading)
        }
    }

    /// A sidebar List handles native drops as insertions between rows. A merge targets the row under the pointer.
    private func dragPair(_ drag: DragGesture.Value) -> (source: ProjectTimeline, target: ProjectTimeline)? {
        guard model.canMerge, let source = bounds.first(where: { $0.value.contains(drag.startLocation) })?.key,
              let target = bounds.first(where: { $0.value.contains(drag.location) })?.key, source != target else { return nil }
        return (source, target)
    }

    private func row(_ timeline: ProjectTimeline, _ project: Project) -> some View {
        let title = project.title(timeline)
        return Label { Text(title).lineLimit(1) } icon: {
            Thumbnail(path: timeline.cover).frame(width: 27, height: 18).clipShape(RoundedRectangle(cornerRadius: 3))
        }
        .badge(timeline.sequence().count).padding(.leading, 18).help(title).tag(Row.timeline(timeline))
        .contentShape(Rectangle())
        .background(dropTarget == timeline ? Color.accentColor.opacity(0.25) : .clear, in: RoundedRectangle(cornerRadius: 4))
        .background {
            GeometryReader { area in
                Color.clear.preference(key: TimelineBounds.self, value: [timeline: area.frame(in: .global).insetBy(dx: -8, dy: -5)])
            }
        }
        .contextMenu {
            let group = multiple.contains(timeline) ? Array(multiple) : []
            Button(group.count > 1 ? L.mergeTimelines + "…" : L.mergeWith) {
                model.beginMerge(into: timeline, including: group)
            }.disabled(!model.canMerge)
            Divider()
            Button(L.renameTimeline + "…") { model.renamingTimeline = timeline }
            Button(L.deleteTimeline, role: .destructive) { model.delete(timeline) }.disabled(model.adding || !model.hasTimelines)
        }
    }

    /// The latest projects, always including the open one, also before it is saved for the first time.
    private var recent: [ProjectSummary] {
        var list = Array(model.projects.prefix(8))
        if let open = model.project, !list.contains(where: { $0.id == open.id }) { list.insert(model.projects.first { $0.id == open.id } ?? ProjectSummary(open), at: 0) }
        return list
    }

    @ToolbarContentBuilder private var toolbar: some ToolbarContent {
        if model.page == .projects {
            ToolbarItem {
                Button(L.backupRestore + "…", systemImage: "arrow.counterclockwise", action: model.chooseBackup).labelStyle(.titleAndIcon)
            }
            ToolbarItem { Button(L.navNew, systemImage: "plus") { model.page = .new }.help(L.navNew) }
        }
        if model.onProject {
            if model.saveState != .none {
                if #available(macOS 26, *) { ToolbarItem { SaveIndicator(state: model.saveState) }.sharedBackgroundVisibility(.hidden) }
                else { ToolbarItem { SaveIndicator(state: model.saveState) } }
            }
            ToolbarItemGroup { UndoButtons(canUndo: model.canUndo, canRedo: model.canRedo, undo: model.undo, redo: model.redo) }
            if #available(macOS 26, *) { ToolbarSpacer(.fixed) }
            ToolbarItemGroup {
                if model.hasFolders {
                    Button(L.checkForNew, systemImage: "arrow.clockwise") { Task { await model.checkForNew() } }.help(L.checkForNew).disabled(model.adding)
                }
                Menu(L.add, systemImage: "plus") {
                    if onProject {
                        Button(L.addPhotos, systemImage: "photo") { model.choosePhotos(new: false) }
                        Button(L.addFolder, systemImage: "folder") { model.chooseFolder(new: false) }
                        Divider()
                    }
                    Button(L.newTimelinePhotos + "…", systemImage: "photo.stack") { model.chooseTimeline(folder: false) }
                    Button(L.newTimelineFolder + "…", systemImage: "folder.badge.plus") { model.chooseTimeline(folder: true) }
                }.help(L.add).disabled(model.adding)
                Menu(L.moreOptions, systemImage: "ellipsis.circle") {
                    Button(L.rename, systemImage: "pencil") { model.renaming = model.project.map(ProjectSummary.init) }
                    Button(L.duplicate, systemImage: "plus.square.on.square") { model.duplicate() }.disabled(!model.canDuplicate())
                    Button(L.backup, systemImage: "archivebox") { model.backUp() }
                    Button(L.relink, systemImage: "link") { model.findMoved() }
                    if onProject, model.hasTimelines, let timeline = model.timeline {
                        Divider()
                        Button(L.renameTimeline + "…", systemImage: "character.cursor.ibeam") { model.renamingTimeline = timeline }
                        Button(L.deleteTimeline, systemImage: "trash", role: .destructive) { model.delete(timeline) }.disabled(model.adding)
                    }
                }.help(L.moreOptions)
            }
        }
        if onProject {
            ToolbarItem {
                ExportButton().disabled(!model.canExport)
            }
            ToolbarItem {
                Button(L.toggleOptions, systemImage: "sidebar.trailing") { model.showsOptions.toggle(); model.objectWillChange.send() }.help(L.toggleOptions)
            }
        }
    }

    private func acceptDrop(_ providers: [NSItemProvider]) -> Bool {
        guard model.job == nil, model.page != .designer, !providers.isEmpty else { return false }
        Task {
            var urls: [URL] = []
            for provider in providers {
                let url: URL? = await withCheckedContinuation { continuation in
                    _ = provider.loadObject(ofClass: URL.self) { url, _ in continuation.resume(returning: url?.isFileURL == true ? url : nil) }
                }
                if let url { urls.append(url) }
            }
            model.open(urls, intoProject: onProject)
        }
        return true
    }
}

struct UndoButtons: View {
    let canUndo: Bool, canRedo: Bool, undo: () -> Void, redo: () -> Void
    var body: some View {
        Button(L.undo, systemImage: "arrow.uturn.backward", action: undo).help("\(L.undo) (⌘Z)").disabled(!canUndo)
        Button(L.redo, systemImage: "arrow.uturn.forward", action: redo).help("\(L.redo) (⇧⌘Z)").disabled(!canRedo)
    }
}

/// Shows that changes are saved automatically.
struct SaveIndicator: View {
    let state: SaveState
    @Environment(\.accessibilityReduceMotion) private var reduceMotion

    private func title(_ state: SaveState) -> String { state == .saving ? L.saving : state == .failed ? L.notSaved : L.saved }

    var body: some View {
        HStack(spacing: 6) {
            ZStack {
                switch state {
                case .saving: ProgressView().controlSize(.small).scaleEffect(0.8)
                case .failed: Image(systemName: "exclamationmark.circle.fill").foregroundStyle(.red)
                default: Image(systemName: "checkmark.circle.fill").foregroundStyle(.white, .green).transition(.scale(scale: 0.4).combined(with: .opacity))
                }
            }.frame(width: 16, height: 16)
            // As wide as the widest text, so that nothing moves.
            ZStack(alignment: .leading) {
                ForEach(SaveState.allCases, id: \.self) { Text(title($0)).hidden() }
                Text(title(state)).foregroundStyle(.secondary)
            }.font(.callout).fixedSize()
        }
        .padding(.horizontal, 6)
        .animation(reduceMotion ? nil : .bouncy(duration: 0.35), value: state)
        .help(state == .failed ? L.notSavedHelp : L.savedHelp)
        .accessibilityElement(children: .ignore).accessibilityLabel(title(state))
    }
}

struct NoticeBar: View {
    @ObservedObject var model: Model
    let message: AppMessage

    private var look: (icon: String, color: Color) {
        switch message.kind {
        case .info: ("info.circle.fill", .blue)
        case .success: ("checkmark.circle.fill", .green)
        case .error: ("exclamationmark.triangle.fill", .orange)
        }
    }

    var body: some View {
        HStack(spacing: 10) {
            Image(systemName: look.icon).foregroundStyle(look.color).accessibilityHidden(true)
            Text(message.text).lineLimit(3).textSelection(.enabled).help(message.text)
            Spacer(minLength: 8)
            if let file = message.exported {
                if file.pathExtension.lowercased() == "mp4" { Button(L.playVideo) { NSWorkspace.shared.open(file) } }
                Button(L.showInFolder) { NSWorkspace.shared.activateFileViewerSelecting([file]) }
            }
            if message.offersRelink { Button(L.relink, action: model.findMoved) }
            Button { model.message = nil } label: { Image(systemName: "xmark") }.buttonStyle(.borderless).help(L.close).accessibilityLabel(L.close)
        }
        .padding(.horizontal, 14).padding(.vertical, 9)
        .background(look.color.opacity(0.1), in: RoundedRectangle(cornerRadius: 10))
        .padding(.horizontal, 16).padding(.top, 10)
    }
}

/// A menu in the toolbar cannot be blue, so this is a button that opens one.
private struct ExportButton: View {
    @State private var anchor = NSView()

    var body: some View {
        Button {
            let menu = NSMenu(), view = anchor
            (NSApp.delegate as? Application)?.addExports(to: menu)
            DispatchQueue.main.async { menu.popUp(positioning: nil, at: NSPoint(x: 0, y: view.isFlipped ? view.bounds.maxY + 6 : -6), in: view) }
        } label: {
            HStack(spacing: 6) {
                Image(systemName: "square.and.arrow.up")
                Text(L.export)
                Image(systemName: "chevron.down").font(.caption2.weight(.bold)).accessibilityHidden(true)
            }
        }
        .primaryAction()
        .background(Anchor(view: anchor))
    }

    private struct Anchor: NSViewRepresentable {
        let view: NSView
        func makeNSView(context: Context) -> NSView { view }
        func updateNSView(_ view: NSView, context: Context) {}
    }
}

/// Asks whether all photos go in one timeline, or the app looks for photos that look alike.
private struct ModeSheet: View {
    @ObservedObject var model: Model
    let new: NewTimelines
    @State private var automatic: Bool
    @State private var minimum: Int

    init(model: Model, new: NewTimelines) {
        (self.model, self.new) = (model, new)
        _automatic = State(initialValue: model.app.findSimilar)
        _minimum = State(initialValue: model.app.minimumSimilar)
    }

    var body: some View {
        VStack(alignment: .leading, spacing: 14) {
            Text(L.modeTitle).font(.title3.bold())
            choice(false, L.modeManual, L.modeManualText, "hand.tap")
            choice(true, L.modeAutomatic, L.modeAutomaticText, "wand.and.stars")
            // Only there when it has an effect.
            if automatic {
                LabeledContent {
                    TextField(L.minimumSimilar, value: Binding(get: { minimum }, set: { minimum = min(max($0, Grouping.minimums.lowerBound), Grouping.minimums.upperBound) }), format: .number)
                        .labelsHidden().multilineTextAlignment(.trailing).frame(width: 56)
                    Stepper(L.minimumSimilar, value: $minimum, in: Grouping.minimums).labelsHidden()
                } label: {
                    Text(L.minimumSimilar)
                    Text(L.minimumSimilarHelp).font(.callout).foregroundStyle(.secondary)
                }.padding(.horizontal, 4)
            }
            HStack {
                Spacer()
                Button(L.cancel, role: .cancel) { model.choosing = nil }.keyboardShortcut(.cancelAction)
                Button(L.continueText) { model.start(new, minimum: automatic ? minimum : nil) }.keyboardShortcut(.defaultAction)
            }.padding(.top, 4)
        }.padding(20).frame(width: 460)
    }

    private func choice(_ value: Bool, _ title: String, _ detail: String, _ icon: String) -> some View {
        let chosen = automatic == value
        return Button { automatic = value } label: {
            HStack(spacing: 14) {
                Image(systemName: icon).font(.title2).foregroundStyle(chosen ? AnyShapeStyle(.tint) : AnyShapeStyle(.secondary)).frame(width: 30)
                VStack(alignment: .leading, spacing: 2) {
                    Text(title).font(.headline)
                    Text(detail).font(.callout).foregroundStyle(.secondary).fixedSize(horizontal: false, vertical: true)
                }
                Spacer(minLength: 0)
                Image(systemName: chosen ? "checkmark.circle.fill" : "circle").font(.title3).foregroundStyle(chosen ? AnyShapeStyle(.tint) : AnyShapeStyle(.tertiary))
            }
            .padding(12).contentShape(Rectangle())
            .background(chosen ? AnyShapeStyle(Color.accentColor.opacity(0.1)) : AnyShapeStyle(.quaternary.opacity(0.5)), in: RoundedRectangle(cornerRadius: 12))
            .overlay { RoundedRectangle(cornerRadius: 12).strokeBorder(chosen ? AnyShapeStyle(.tint) : AnyShapeStyle(.clear), lineWidth: 1.5) }
        }
        .buttonStyle(.plain).accessibilityLabel("\(title). \(detail)").accessibilityAddTraits(chosen ? .isSelected : [])
    }
}

struct JobSheet: View {
    @ObservedObject var job: Job
    var body: some View {
        VStack(alignment: .leading, spacing: 12) {
            Text(job.title).font(.headline)
            ProgressView(value: job.fraction).progressViewStyle(.linear)
            HStack {
                Text(job.detail.isEmpty ? " " : job.detail).monospacedDigit().foregroundStyle(.secondary)
                Spacer()
                Button(L.cancel, action: job.cancel).keyboardShortcut(.cancelAction).disabled(job.stopping)
            }
        }
        .padding(20).frame(width: 420).interactiveDismissDisabled()
    }
}

private struct WelcomePage: View {
    @ObservedObject var model: Model
    let dropping: Bool

    var body: some View {
        GeometryReader { area in
            ScrollView {
                VStack(spacing: 22) {
                    VStack(spacing: 7) {
                        Text(L.newTitle).font(.largeTitle.bold())
                        Text(L.newText).foregroundStyle(.secondary)
                    }
                    VStack(spacing: 14) {
                        Image(systemName: "photo.stack.fill").font(.system(size: 52, weight: .medium)).foregroundStyle(.tint)
                            .symbolRenderingMode(.hierarchical).accessibilityHidden(true)
                        Text(L.dropTitle).font(.title3.weight(.semibold))
                        Text(L.dropText).font(.callout).foregroundStyle(.secondary).multilineTextAlignment(.center)
                        HStack(spacing: 12) {
                            Button(L.selectFolder, systemImage: "folder") { model.chooseFolder(new: true) }.primaryAction()
                            Button(L.selectPhotos, systemImage: "photo.on.rectangle") { model.choosePhotos(new: true) }
                        }.controlSize(.large)
                    }
                    .padding(28).frame(maxWidth: 560)
                    .background(Color.accentColor.opacity(dropping ? 0.12 : 0.04), in: RoundedRectangle(cornerRadius: 20))
                    .overlay { RoundedRectangle(cornerRadius: 20).strokeBorder(Color.accentColor.opacity(0.45), style: StrokeStyle(lineWidth: 1.5, dash: [7, 5])) }
                    Text(L.newSteps).font(.callout.weight(.medium)).foregroundStyle(.secondary)
                    if !model.projects.isEmpty {
                        VStack(alignment: .leading, spacing: 4) {
                            Text(L.recentProjects).font(.headline).padding(.bottom, 4)
                            ForEach(model.projects.prefix(3)) { item in
                                Button { model.openProject(item.id) } label: {
                                    HStack(spacing: 10) {
                                        Thumbnail(path: item.cover).frame(width: 48, height: 32).clipShape(RoundedRectangle(cornerRadius: 5))
                                        Text(item.name).lineLimit(1)
                                        Spacer()
                                        Text(L.format(L.projectCount, item.selected, item.total)).foregroundStyle(.secondary)
                                    }.padding(.vertical, 3).contentShape(Rectangle())
                                }.buttonStyle(.plain)
                            }
                        }.frame(maxWidth: 560)
                    }
                    Label(L.privacy, systemImage: "lock").font(.caption).foregroundStyle(.secondary)
                }
                .padding(.vertical, 30).padding(.horizontal, 22).frame(maxWidth: .infinity, minHeight: area.size.height)
            }
        }
    }
}

struct ProjectMenu: View {
    @ObservedObject var model: Model
    let item: ProjectSummary
    var body: some View {
        Button(L.open) { model.openProject(item.id) }
        Button(L.rename) { model.renaming = item }
        Button(L.duplicate) { model.duplicate(item) }.disabled(!model.canDuplicate(item))
        Button(L.backup) { model.backUp(item) }
        Divider()
        Button(L.delete, role: .destructive) { model.deleting = item }
    }
}

private struct ProjectsPage: View {
    @ObservedObject var model: Model

    var body: some View {
        ScrollView {
            LazyVStack(spacing: 10) {
                ForEach(model.projects) { row($0) }
            }.padding(18)
        }
        .overlay {
            if model.projects.isEmpty {
                ContentUnavailableView { Label(L.navProjects, systemImage: "square.stack") } description: { Text(L.noProjects) } actions: {
                    Button(L.navNew) { model.page = .new }.primaryAction()
                }
            }
        }
    }

    private func row(_ item: ProjectSummary) -> some View {
        HStack(spacing: 0) {
            Button { model.openProject(item.id) } label: {
                HStack(spacing: 16) {
                    Thumbnail(path: item.cover).frame(width: 128, height: 76).clipShape(RoundedRectangle(cornerRadius: 8))
                    VStack(alignment: .leading, spacing: 4) {
                        Text(item.name).font(.title3.weight(.semibold)).lineLimit(1)
                        Text(detail(item)).foregroundStyle(.secondary)
                        Text(L.format(L.lastOpened, L.dateTime(item.modified))).font(.caption).foregroundStyle(.secondary)
                    }
                    Spacer(minLength: 0)
                }.contentShape(Rectangle())
            }.buttonStyle(.plain).accessibilityLabel(item.name)
            Menu { ProjectMenu(model: model, item: item) } label: { Image(systemName: "ellipsis.circle").font(.title3) }
                .menuStyle(.borderlessButton).menuIndicator(.hidden).fixedSize().help(L.moreActions).accessibilityLabel(L.moreActions).padding(.horizontal, 8)
        }
        .padding(12)
        .background(.quaternary.opacity(0.5), in: RoundedRectangle(cornerRadius: 14))
        .contextMenu { ProjectMenu(model: model, item: item) }
    }

    private func detail(_ item: ProjectSummary) -> String {
        let photos = L.format(L.projectCount, item.selected, item.total)
        let count = item.timelines > 1 ? "\(L.format(L.timelineCount, item.timelines)) · \(photos)" : photos
        guard let from = item.from, let to = item.to else { return count }
        return "\(count) · \(L.day(from)) – \(L.day(to))"
    }
}
