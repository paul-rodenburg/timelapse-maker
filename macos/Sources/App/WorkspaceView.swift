import SwiftUI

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
        .alert(L.rename, isPresented: presents($model.renaming), presenting: model.renaming) { item in
            TextField(L.projectName, text: $name)
            Button(L.save) { model.rename(item, to: name) }
            Button(L.cancel, role: .cancel) {}
        }
        .onChange(of: model.renaming) { name = model.renaming?.name ?? "" }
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
        case .project: model.project?.name ?? AppData.name
        case .designer: L.designerTitle
        }
    }

    private var subtitle: String {
        guard onProject, let project = model.project, !project.images.isEmpty else { return model.page == .designer ? model.project?.name ?? "" : "" }
        return L.format(L.statusCount, L.number(model.sequence.count), L.number(project.images.count), clock(model.player.duration))
    }

    private var sidebar: some View {
        List(selection: Binding<Model.Page?>(get: { model.page == .designer ? model.project.map { .project($0.id) } : model.page }, set: { page in
            guard let page else { return }
            if case let .project(id) = page { model.openProject(id) } else { model.page = page }
        })) {
            Label(L.navNew, systemImage: "plus.circle").tag(Model.Page.new)
            Label(L.navProjects, systemImage: "square.stack").badge(model.projects.count).tag(Model.Page.projects)
            if !recent.isEmpty {
                Section(isExpanded: $showProjects) {
                    ForEach(recent) { item in
                        Label(item.name, systemImage: item.id == model.project?.id ? "film.fill" : "film").lineLimit(1).help(item.name)
                            .tag(Model.Page.project(item.id))
                            .contextMenu { ProjectMenu(model: model, item: item) }
                    }
                } header: { Text(L.openProject) }
            }
        }
        .listStyle(.sidebar)
        .safeAreaInset(edge: .bottom) {
            VStack(alignment: .leading, spacing: 12) {
                if model.updateReady {
                    Button(L.updateReady, systemImage: "arrow.down.circle.fill") { model.showUpdate() }.buttonStyle(.plain).foregroundStyle(.tint)
                }
                Button(L.navSettings, systemImage: "gearshape") { model.openSettings() }.buttonStyle(.plain)
            }.padding().frame(maxWidth: .infinity, alignment: .leading)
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
        if onProject {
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
                    Button(L.addPhotos, systemImage: "photo") { model.choosePhotos(new: false) }
                    Button(L.addFolder, systemImage: "folder") { model.chooseFolder(new: false) }
                }.help(L.add).disabled(model.adding)
                Menu(L.moreOptions, systemImage: "ellipsis.circle") {
                    Button(L.rename, systemImage: "pencil") { model.renaming = model.project.map(ProjectSummary.init) }
                    Button(L.duplicate, systemImage: "plus.square.on.square") { model.duplicate() }.disabled(!model.canDuplicate())
                    Button(L.backup, systemImage: "archivebox") { model.backUp() }
                    Button(L.relink, systemImage: "link") { model.findMoved() }
                }.help(L.moreOptions)
            }
            ToolbarItem {
                Button(action: model.export) { Label(L.export, systemImage: "square.and.arrow.up").labelStyle(.titleAndIcon) }
                    .primaryAction().disabled(!model.canExport)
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
            if let video = message.video {
                Button(L.playVideo) { NSWorkspace.shared.open(video) }
                Button(L.showInFolder) { NSWorkspace.shared.activateFileViewerSelecting([video]) }
            }
            if message.offersRelink { Button(L.relink, action: model.findMoved) }
            Button { model.message = nil } label: { Image(systemName: "xmark") }.buttonStyle(.borderless).help(L.close).accessibilityLabel(L.close)
        }
        .padding(.horizontal, 14).padding(.vertical, 9)
        .background(look.color.opacity(0.1), in: RoundedRectangle(cornerRadius: 10))
        .padding(.horizontal, 16).padding(.top, 10)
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
        let count = L.format(L.projectCount, item.selected, item.total)
        guard let from = item.from, let to = item.to else { return count }
        return "\(count) · \(L.day(from)) – \(L.day(to))"
    }
}
