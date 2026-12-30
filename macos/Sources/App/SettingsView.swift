import SwiftUI

enum SettingsTab: CaseIterable, Identifiable {
    case general, updates, photos, export, storage
    var id: Self { self }

    var title: String {
        switch self {
        case .general: L.general
        case .updates: L.updates
        case .photos: L.photosAndProjects
        case .export: L.exportTab
        case .storage: L.storage
        }
    }

    var icon: String {
        switch self {
        case .general: "gear"
        case .updates: "arrow.triangle.2.circlepath"
        case .photos: "photo.stack.fill"
        case .export: "square.and.arrow.up.fill"
        case .storage: "internaldrive.fill"
        }
    }

    /// The part of the square that the icon fills. Round icons can be larger than wide ones, as in System Settings.
    var fill: Double { self == .general ? 0.75 : self == .updates ? 0.68 : 0.65 }

    var color: Color {
        switch self {
        case .general: .gray
        case .updates: .blue
        case .photos: .purple
        case .export: .orange
        case .storage: .green
        }
    }

    var summary: String {
        switch self {
        case .general: L.generalText
        case .updates: L.updatesText
        case .photos: L.photosText
        case .export: L.exportText
        case .storage: L.storageText
        }
    }
}

/// A setting that the search field can find. The title is also the ID of its row.
struct SettingsItem: Identifiable {
    let tab: SettingsTab, title: String
    /// Other texts in the same row.
    var more: [String] = []
    var id: String { title }

    static var all: [SettingsItem] {
        [
            .init(tab: .general, title: L.language, more: [L.languageText, "English", "Nederlands"]),
            .init(tab: .general, title: L.theme, more: L.themes),
            .init(tab: .updates, title: L.softwareUpdate, more: [L.checkForUpdates]),
            .init(tab: .updates, title: L.autoUpdates, more: [L.autoUpdatesText]),
            .init(tab: .updates, title: L.prereleases, more: [L.prereleasesText]),
            .init(tab: .updates, title: L.releaseNotes),
            .init(tab: .updates, title: L.earlierVersions, more: [L.earlierVersionsText, "GitHub Releases"]),
            .init(tab: .photos, title: L.includeSubfolders, more: [L.subfoldersText]),
            .init(tab: .photos, title: L.checkOnOpen, more: [L.checkOnOpenText]),
            .init(tab: .photos, title: L.watch, more: [L.watchText]),
            .init(tab: .photos, title: L.newProjectSettings, more: [L.newProjectSettingsText]),
            .init(tab: .export, title: L.askExport, more: [L.askExportText]),
            .init(tab: .export, title: L.exportFolder),
            .init(tab: .storage, title: L.storageLocation)
        ]
    }

    /// Every word has to be somewhere in the texts of the setting or in the name of its page.
    static func find(_ text: String) -> [SettingsItem] {
        let words = text.split(separator: " ")
        return all.filter { item in
            let texts = [item.title, item.tab.title] + item.more
            return words.allSatisfy { word in texts.contains { $0.localizedStandardContains(word) } }
        }
    }
}

@MainActor
final class SettingsNavigation: ObservableObject {
    @Published var notes = false
    @Published var versions = false
    /// The search result that is pointed out on its page.
    @Published private(set) var found: String?
    @Published private var current = SettingsTab.general
    @Published private var earlier: [SettingsTab] = []
    @Published private var later: [SettingsTab] = []

    /// Each new page goes into the history, like in System Settings.
    var tab: SettingsTab {
        get { current }
        set {
            found = nil
            guard newValue != current else { return }
            earlier.append(current)
            later = []
            current = newValue
        }
    }
    var canGoBack: Bool { !earlier.isEmpty }
    var canGoForward: Bool { !later.isEmpty }

    func back() {
        guard let page = earlier.popLast() else { return }
        later.append(current)
        (current, found) = (page, nil)
    }

    func forward() {
        guard let page = later.popLast() else { return }
        earlier.append(current)
        (current, found) = (page, nil)
    }

    func show(_ item: SettingsItem) {
        tab = item.tab
        found = item.id
    }
}

struct HostedSettings: View {
    @ObservedObject var navigation: SettingsNavigation
    @ObservedObject var model: Model
    let updates: Updates
    var body: some View {
        SettingsView(model: model, updates: updates, navigation: navigation).id(L.dutch).environment(\.locale, L.locale).environmentObject(navigation)
    }
}

private extension View {
    /// Lets the search scroll to this row and point it out.
    func setting(_ title: String) -> some View { modifier(SettingRow(title: title)) }

    /// macOS 14 always shows the title in the toolbar.
    @ViewBuilder func hidesTitle(_ hidden: Bool) -> some View {
        if #available(macOS 15, *) { toolbar(removing: hidden ? .title : nil) } else { self }
    }
}

private struct SettingRow: ViewModifier {
    let title: String
    @EnvironmentObject private var navigation: SettingsNavigation
    @State private var lit = false

    func body(content: Content) -> some View {
        content
            .background { RoundedRectangle(cornerRadius: 8).fill(Color.accentColor.opacity(lit ? 0.3 : 0)).padding(.horizontal, -6).padding(.vertical, -4) }
            .id(title)
            .task(id: navigation.found) {
                guard navigation.found == title else { return lit = false }
                withAnimation(.easeIn(duration: 0.2)) { lit = true }
                try? await Task.sleep(for: .seconds(1.6))
                withAnimation(.easeOut(duration: 0.6)) { lit = false }
            }
    }
}

private struct SettingsIcon: View {
    let tab: SettingsTab
    var size = 20.0

    private var top: Color { if #available(macOS 15, *) { tab.color.mix(with: .white, by: 0.1) } else { tab.color.opacity(0.9) } }

    var body: some View {
        RoundedRectangle(cornerRadius: size * 0.25, style: .continuous).fill(LinearGradient(colors: [top, tab.color], startPoint: .top, endPoint: .bottom))
            .overlay { Image(systemName: tab.icon).resizable().fontWeight(.medium).scaledToFit().frame(width: size * tab.fill, height: size * tab.fill).foregroundStyle(.white) }
            .frame(width: size, height: size)
            .shadow(color: .black.opacity(0.22), radius: size * 0.03, y: size * 0.02)
            .accessibilityHidden(true)
    }
}

/// Dragging the divider must not hide the sidebar. SwiftUI allows it again whenever it updates the split view.
@MainActor final class SidebarLock {
    private var observers: [NSKeyValueObservation] = []

    init?(_ window: NSWindow) {
        func split(in view: NSView?) -> NSSplitView? { view as? NSSplitView ?? view?.subviews.lazy.compactMap { split(in: $0) }.first }
        guard let item = (split(in: window.contentView)?.delegate as? NSSplitViewController)?.splitViewItems.first else { return nil }
        observers = [item.observe(\.canCollapse, options: .initial) { item, _ in if item.canCollapse { item.canCollapse = false } },
                     item.observe(\.isCollapsed, options: .initial) { item, _ in if item.isCollapsed { item.isCollapsed = false } }]
    }
}

struct SettingsView: View {
    @ObservedObject var model: Model
    @ObservedObject var updates: Updates
    @ObservedObject var navigation: SettingsNavigation
    @State private var search = ""
    @State private var scrolled = false

    var body: some View {
        NavigationSplitView(columnVisibility: .constant(.all)) {
            sidebar
                .searchable(text: $search, placement: .sidebar, prompt: Text(L.search))
                .toolbar(removing: .sidebarToggle)
                .navigationSplitViewColumnWidth(220)
        } detail: {
            ScrollViewReader { scroll in
                Form {
                    Section {
                        VStack(spacing: 2) {
                            SettingsIcon(tab: navigation.tab, size: 48).padding(.bottom, 10)
                            Text(navigation.tab.title).font(.title.bold())
                                // The toolbar takes over the title once this one is behind it.
                                .onGeometryChange(for: Bool.self) { $0.frame(in: .global).maxY < 52 } action: { scrolled = $0 }
                            Text(navigation.tab.summary).foregroundStyle(.secondary).multilineTextAlignment(.center)
                        }.frame(maxWidth: .infinity).padding(.top, 16).padding(.bottom, 10).accessibilityElement(children: .combine)
                    }
                    page
                }
                .formStyle(.grouped).id(navigation.tab)
                .task(id: navigation.found) {
                    guard let found = navigation.found else { return }
                    // A new page needs a moment before it can scroll.
                    try? await Task.sleep(for: .milliseconds(100))
                    withAnimation { scroll.scrollTo(found, anchor: .center) }
                }
            }
            .navigationTitle(navigation.tab.title)
            .hidesTitle(!scrolled)
            .toolbar {
                ToolbarItemGroup(placement: .navigation) {
                    Button(L.back, systemImage: "chevron.backward") { navigation.back() }.disabled(!navigation.canGoBack).keyboardShortcut("[").help(L.back)
                    Button(L.forward, systemImage: "chevron.forward") { navigation.forward() }.disabled(!navigation.canGoForward).keyboardShortcut("]").help(L.forward)
                }
            }
            .onChange(of: navigation.tab) { scrolled = false }
        }
        .frame(minWidth: 700, minHeight: 480)
        .sheet(isPresented: $navigation.notes) { ReleaseNotesView(update: updates.note) }
        .sheet(isPresented: $navigation.versions) { VersionBrowser(model: model, updates: updates) }
    }

    @ViewBuilder private var sidebar: some View {
        let text = search.trimmingCharacters(in: .whitespaces)
        if text.isEmpty {
            List(SettingsTab.allCases, selection: Binding<SettingsTab?>(get: { navigation.tab }, set: { if let value = $0 { navigation.tab = value } })) { row($0).tag($0) }
        } else {
            let items = SettingsItem.find(text)
            List(selection: Binding<String?>(get: { navigation.found }, set: { id in if let item = items.first(where: { $0.id == id }) { navigation.show(item) } })) {
                ForEach(SettingsTab.allCases.filter { tab in items.contains { $0.tab == tab } }) { tab in
                    row(tab).selectionDisabled()
                    ForEach(items.filter { $0.tab == tab }) { Text($0.title).lineLimit(2).padding(.leading, 28).tag($0.id) }
                }
            }
            .overlay { if items.isEmpty { Text(L.format(L.noResults, text)).foregroundStyle(.secondary).multilineTextAlignment(.center).padding() } }
        }
    }

    // The list doesn't always make the selected row bold when another part of the app opens a page.
    private func row(_ tab: SettingsTab) -> some View { Label { Text(tab.title).fontWeight(navigation.tab == tab ? .semibold : .regular) } icon: { SettingsIcon(tab: tab) } }

    private func toggle(_ title: String, _ detail: String, _ value: Binding<Bool>) -> some View {
        Toggle(isOn: value) {
            Text(title)
            Text(detail)
        }.setting(title)
    }

    @ViewBuilder private var page: some View {
        switch navigation.tab {
        case .general:
            Section {
                Picker(selection: $model.app.language) {
                    Text(L.systemLanguage).tag(AppLanguage.system)
                    Divider()
                    Text(verbatim: "English").tag(AppLanguage.english)
                    Text(verbatim: "Nederlands").tag(AppLanguage.dutch)
                } label: {
                    Text(L.language)
                    Text(L.languageText)
                }.setting(L.language)
                Picker(L.theme, selection: $model.app.theme) { ForEach(AppTheme.allCases, id: \.self) { Text(L.themes[$0.rawValue]).tag($0) } }.setting(L.theme)
            }
        case .photos:
            Section {
                toggle(L.includeSubfolders, L.subfoldersText, $model.app.includeSubfolders)
                toggle(L.checkOnOpen, L.checkOnOpenText, $model.app.checkForNewOnOpen)
                toggle(L.watch, L.watchText, $model.app.watchFolders)
            }
            Section {
                LabeledContent {
                    Button(L.reset) { model.app.defaults = TimelapseSettings() }.disabled(model.app.defaults == TimelapseSettings())
                } label: {
                    Text(L.newProjectSettings)
                    Text(L.newProjectSettingsText)
                }.setting(L.newProjectSettings)
            }
        case .export:
            Section {
                toggle(L.askExport, L.askExportText, $model.app.askExportLocation)
                LabeledContent {
                    if model.app.exportFolder != nil { Button(L.reset) { model.app.exportFolder = nil } }
                    Button(L.change, action: chooseExportFolder)
                } label: {
                    Text(L.exportFolder)
                    Text(model.app.exportFolder ?? L.exportFolderDefault).textSelection(.enabled)
                }.setting(L.exportFolder)
            }
        case .storage:
            Section {
                LabeledContent {
                    Button(L.openLocation) {
                        try? FileManager.default.createDirectory(at: model.store.root, withIntermediateDirectories: true)
                        NSWorkspace.shared.open(model.store.root)
                    }
                } label: {
                    Text(L.storageLocation)
                    Text(model.store.root.path(percentEncoded: false)).textSelection(.enabled)
                }.setting(L.storageLocation)
            }
        case .updates: updatePage
        }
    }

    private func chooseExportFolder() {
        let panel = NSOpenPanel()
        (panel.canChooseDirectories, panel.canChooseFiles, panel.canCreateDirectories) = (true, false, true)
        panel.directoryURL = model.app.exportFolder.map { URL(filePath: $0) } ?? .moviesDirectory
        if panel.runModal() == .OK, let url = panel.url { model.app.exportFolder = url.path(percentEncoded: false) }
    }

    @ViewBuilder private var updatePage: some View {
        Section {
            LabeledContent {
                if updates.cancellable { Button(L.cancel) { updates.cancel() } } else { Button(updates.button) { updates.advance() }.disabled(updates.working || model.isWorking) }
            } label: {
                Text(verbatim: "\(AppData.name) \(VersionNote.current)")
                Text(updates.status)
            }.setting(L.softwareUpdate)
            if updates.working { ProgressView(value: updates.fraction).progressViewStyle(.linear) }
            toggle(L.autoUpdates, L.autoUpdatesText, Binding(get: { updates.automatic }, set: updates.setAutomatic)).disabled(!updates.supportsInstallation)
            toggle(L.prereleases, L.prereleasesText, $model.app.prereleases).disabled(updates.working)
        }
        if let note = updates.note {
            Section(L.releaseNotes) {
                VStack(alignment: .leading, spacing: 8) {
                    Text(L.format(L.version, note.version)).font(.title3.bold())
                    NotesText(markdown: note.markdown)
                }.frame(maxWidth: .infinity, alignment: .leading).padding(.vertical, 4)
            }
        }
        Section {
            LabeledContent(L.releaseNotes) { Button(L.viewNotes) { navigation.notes = true } }.setting(L.releaseNotes)
            LabeledContent {
                Button(L.chooseVersion) { navigation.versions = true }.disabled(model.isWorking || updates.working)
            } label: {
                Text(L.earlierVersions)
                Text(L.earlierVersionsText)
            }.setting(L.earlierVersions)
            Link("GitHub Releases", destination: Updates.releases)
            Link(L.sourceCode, destination: Updates.project)
        }
    }
}

struct ReleaseNotesView: View {
    @Environment(\.dismiss) private var dismiss
    @State private var selection: String
    private let update: VersionNote?, all: [VersionNote]

    init(update: VersionNote?) {
        var history = VersionNote.history()
        if !history.contains(where: { $0.version == VersionNote.current }) { history.insert(VersionNote(version: VersionNote.current, markdown: ""), at: 0) }
        self.update = update
        all = (update.map { [$0] } ?? []) + history.filter { $0.version != update?.version }
        _selection = State(initialValue: update?.version ?? VersionNote.current)
    }

    var body: some View {
        VStack(alignment: .leading, spacing: 14) {
            Picker(L.versionTitle, selection: $selection) { ForEach(all) { Text($0.version + ($0.version == update?.version ? " (\(L.available))" : "")).tag($0.version) } }.fixedSize()
            ScrollView { NotesText(markdown: all.first { $0.version == selection }?.markdown ?? "") }.id(selection)
            HStack { Spacer(); Button(L.done) { dismiss() }.keyboardShortcut(.defaultAction) }
        }
        .padding(22).frame(width: 500, height: 440)
    }
}

/// Release notes, rendered here rather than in a web view. Links keep their text only.
struct NotesText: View {
    let markdown: String

    var body: some View {
        if markdown.isEmpty { Text(L.noReleaseNotes).foregroundStyle(.secondary).frame(maxWidth: .infinity, alignment: .leading) } else {
            VStack(alignment: .leading, spacing: 7) {
                ForEach(Array(paragraphs.enumerated()), id: \.offset) { line($1) }
            }.frame(maxWidth: .infinity, alignment: .leading).textSelection(.enabled)
        }
    }

    /// The file wraps long lines, which belong together.
    private var paragraphs: [String] {
        var result: [String] = []
        for line in markdown.components(separatedBy: .newlines) {
            if line.hasPrefix("  "), let last = result.last, !last.isEmpty { result[result.count - 1] = last + " " + line.trimmingCharacters(in: .whitespaces) } else { result.append(line) }
        }
        return result
    }

    @ViewBuilder private func line(_ line: String) -> some View {
        if line.hasPrefix("#") {
            Text(inline(String(line.drop { $0 == "#" || $0 == " " }))).font(.headline).padding(.top, 6)
        } else if line.hasPrefix("- ") || line.hasPrefix("* ") {
            HStack(alignment: .firstTextBaseline, spacing: 8) {
                Text("•").foregroundStyle(.secondary)
                Text(inline(String(line.dropFirst(2))))
            }
        } else if line.isEmpty { EmptyView() } else { Text(inline(line)) }
    }

    private func inline(_ line: String) -> AttributedString {
        let safe = line.replacingOccurrences(of: #"!?\[([^\]]*)\]\([^)]*\)"#, with: "$1", options: .regularExpression)
        var rendered = (try? AttributedString(markdown: safe, options: .init(interpretedSyntax: .inlineOnlyPreservingWhitespace))) ?? AttributedString(safe)
        rendered.link = nil
        return rendered
    }
}
