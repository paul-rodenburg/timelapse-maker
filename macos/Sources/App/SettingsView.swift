import SwiftUI

enum SettingsTab: CaseIterable {
    case general, photos, export, storage, updates

    // The sidebar separates these groups with a gap.
    static let groups: [[SettingsTab]] = [[.general, .updates], [.photos, .export, .storage]]

    var title: String {
        switch self {
        case .general: L.general
        case .photos: L.photosAndProjects
        case .export: L.exportTab
        case .storage: L.storage
        case .updates: L.updates
        }
    }

    var icon: String {
        switch self {
        case .general: "gear"
        case .photos: "photo.stack.fill"
        case .export: "square.and.arrow.up.fill"
        case .storage: "internaldrive.fill"
        case .updates: "arrow.triangle.2.circlepath"
        }
    }

    var color: Color {
        switch self {
        case .general: .gray
        case .photos: .indigo
        case .export: .orange
        case .storage: .green
        case .updates: .blue
        }
    }

    var summary: String {
        switch self {
        case .general: L.generalText
        case .photos: L.photosText
        case .export: L.exportText
        case .storage: L.storageText
        case .updates: L.updatesText
        }
    }

    /// What can be found here by searching.
    var names: [String] {
        switch self {
        case .general: [L.language, L.theme]
        case .photos: [L.includeSubfolders, L.checkOnOpen, L.watch, L.newProjectSettings]
        case .export: [L.askExport, L.exportFolder]
        case .storage: [L.storageLocation]
        case .updates: [L.checkForUpdates, L.autoUpdates, L.prereleases, L.releaseNotes, L.earlierVersions]
        }
    }
}

@MainActor
final class SettingsNavigation: ObservableObject {
    @Published var tab = SettingsTab.general
    @Published var notes = false
    @Published var versions = false
}

struct HostedSettings: View {
    @ObservedObject var navigation: SettingsNavigation
    @ObservedObject var model: Model
    let updates: Updates
    var body: some View {
        SettingsView(model: model, updates: updates, navigation: navigation, tab: $navigation.tab).id(L.dutch).environment(\.locale, L.locale)
    }
}

/// The rounded, colored icons that System Settings uses.
private struct SettingsIcon: View {
    let tab: SettingsTab
    var size = 20.0
    var body: some View {
        RoundedRectangle(cornerRadius: size * 0.25, style: .continuous).fill(tab.color.gradient)
            .overlay {
                RoundedRectangle(cornerRadius: size * 0.25, style: .continuous).strokeBorder(.white.opacity(0.18), lineWidth: size / 40)
                Image(systemName: tab.icon).font(.system(size: size * 0.56, weight: .medium)).foregroundStyle(.white)
            }
            .frame(width: size, height: size).accessibilityHidden(true)
    }
}

/// The small windows under Appearance in System Settings.
private struct ThemePicker: View {
    @Binding var theme: AppTheme

    var body: some View {
        LabeledContent {
            HStack(spacing: 14) {
                ForEach(AppTheme.allCases, id: \.self) { item in
                    Button { theme = item } label: {
                        VStack(spacing: 5) {
                            sample(item).clipShape(RoundedRectangle(cornerRadius: 7, style: .continuous))
                                .overlay { RoundedRectangle(cornerRadius: 7, style: .continuous).strokeBorder(.separator) }
                                .padding(3)
                                .overlay { if theme == item { RoundedRectangle(cornerRadius: 10, style: .continuous).strokeBorder(.tint, lineWidth: 3) } }
                            Text(L.themes[item.rawValue]).font(.callout).fontWeight(theme == item ? .semibold : .regular)
                        }
                    }
                    .buttonStyle(.plain).accessibilityLabel(L.themes[item.rawValue]).accessibilityAddTraits(theme == item ? .isSelected : [])
                }
            }
        } label: {
            Text(L.theme)
            Text(L.themeText)
        }.padding(.vertical, 4)
    }

    @ViewBuilder private func sample(_ item: AppTheme) -> some View {
        switch item {
        case .light: window(dark: false)
        case .dark: window(dark: true)
        case .system: window(dark: false).overlay { window(dark: true).mask(alignment: .trailing) { Rectangle().frame(width: 34) } }
        }
    }

    private func window(dark: Bool) -> some View {
        ZStack(alignment: .topLeading) {
            LinearGradient(colors: dark ? [.indigo, .black] : [.cyan.opacity(0.6), .blue.opacity(0.7)], startPoint: .top, endPoint: .bottom)
            VStack(alignment: .leading, spacing: 4) {
                HStack(spacing: 2) { ForEach([Color.red, .yellow, .green], id: \.self) { Circle().fill($0).frame(width: 4, height: 4) } }
                Capsule().fill(.tint).frame(width: 26, height: 4)
                Capsule().fill(Color.gray.opacity(0.5)).frame(width: 36, height: 3)
            }
            .padding(5).frame(width: 56, height: 36, alignment: .topLeading)
            .background(dark ? Color(white: 0.17) : .white, in: RoundedRectangle(cornerRadius: 4, style: .continuous))
            .offset(x: 12, y: 10)
        }.frame(width: 68, height: 44)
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
    @Binding var tab: SettingsTab
    @State private var query = ""
    @State private var visited: [SettingsTab] = []
    @State private var next: [SettingsTab] = []
    @State private var stepping = false

    private func found(_ tab: SettingsTab) -> [String] { tab.names.filter { $0.localizedCaseInsensitiveContains(query) } }
    private func matches(_ tab: SettingsTab) -> Bool { query.isEmpty || tab.title.localizedCaseInsensitiveContains(query) || !found(tab).isEmpty }

    var body: some View {
        NavigationSplitView(columnVisibility: .constant(.all)) {
            List(selection: Binding<SettingsTab?>(get: { tab }, set: { if let value = $0 { tab = value } })) {
                ForEach(SettingsTab.groups, id: \.self) { group in
                    let visible = group.filter(matches)
                    if !visible.isEmpty { Section { ForEach(visible, id: \.self) { row($0) } } }
                }
            }
            .searchable(text: $query, placement: .sidebar)
            .toolbar(removing: .sidebarToggle)
            .navigationSplitViewColumnWidth(230)
        } detail: {
            Form {
                Section { header }
                page
            }
            .formStyle(.grouped).id(tab)
            .navigationTitle(tab.title)
            .toolbar {
                ToolbarItemGroup(placement: .navigation) {
                    Button(L.back, systemImage: "chevron.backward") { step(from: &visited, to: &next) }.disabled(visited.isEmpty)
                    Button(L.t("Forward", "Vooruit"), systemImage: "chevron.forward") { step(from: &next, to: &visited) }.disabled(next.isEmpty)
                }
            }
        }
        .frame(minWidth: 760, minHeight: 480)
        .onChange(of: tab) { old, _ in
            if !stepping { visited.append(old); next = [] }
            stepping = false
            // A page opened from a menu may not match the search.
            if !matches(tab) { query = "" }
        }
        .onChange(of: query) { if !matches(tab), let first = SettingsTab.groups.joined().first(where: matches) { tab = first } }
        .sheet(isPresented: $navigation.notes) { ReleaseNotesView(update: updates.note) }
        .sheet(isPresented: $navigation.versions) { VersionBrowser(model: model, updates: updates) }
    }

    private func step(from source: inout [SettingsTab], to target: inout [SettingsTab]) {
        guard let destination = source.popLast() else { return }
        target.append(tab)
        stepping = true
        tab = destination
    }

    private func row(_ item: SettingsTab) -> some View {
        let names = query.isEmpty ? [] : found(item).prefix(3)
        return Label {
            VStack(alignment: .leading, spacing: 1) {
                Text(item.title)
                if !names.isEmpty { Text(names.joined(separator: ", ")).font(.caption).foregroundStyle(.secondary).lineLimit(2) }
            }
        } icon: { SettingsIcon(tab: item) }.tag(item)
    }

    private var header: some View {
        VStack(spacing: 6) {
            SettingsIcon(tab: tab, size: 52)
            Text(tab.title).font(.title2.bold())
            Text(tab.summary).font(.callout).foregroundStyle(.secondary).multilineTextAlignment(.center)
        }.frame(maxWidth: .infinity).padding(.vertical, 6).accessibilityElement(children: .combine)
    }

    private func toggle(_ title: String, _ detail: String, _ value: Binding<Bool>) -> some View {
        Toggle(isOn: value) {
            Text(title)
            Text(detail)
        }
    }

    @ViewBuilder private var page: some View {
        switch tab {
        case .general:
            Section {
                Picker(selection: $model.app.language) {
                    Text(L.systemLanguage).tag(AppLanguage.system)
                    Text(verbatim: "English").tag(AppLanguage.english)
                    Text(verbatim: "Nederlands").tag(AppLanguage.dutch)
                } label: {
                    Text(L.language)
                    Text(L.languageText)
                }
            }
            Section { ThemePicker(theme: $model.app.theme) }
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
                }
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
                }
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
                }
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
                Button(updates.button) { updates.advance() }.primaryAction().disabled(updates.working || model.isWorking)
            } label: {
                Text(verbatim: "\(AppData.name) \(VersionNote.current)")
                Text(updates.status)
            }
            if updates.working {
                ProgressView(value: updates.fraction).progressViewStyle(.linear)
                if updates.cancellable { Button(L.cancel) { updates.cancel() } }
            }
        }
        Section {
            toggle(L.autoUpdates, L.autoUpdatesText, Binding(get: { updates.automatic }, set: updates.setAutomatic)).disabled(!updates.supportsInstallation)
            toggle(L.prereleases, L.prereleasesText, $model.app.prereleases).disabled(updates.working)
        }
        Section {
            LabeledContent(L.releaseNotes) { Button(L.viewReleaseNotes) { navigation.notes = true } }
            LabeledContent {
                Button(L.chooseVersion) { navigation.versions = true }.disabled(model.isWorking || updates.working)
            } label: {
                Text(L.earlierVersions)
                Text(L.earlierVersionsText)
            }
            Link(L.sourceCode, destination: Updates.project)
            Link("GitHub Releases", destination: Updates.releases)
        }
    }
}

struct ReleaseNotesView: View {
    @Environment(\.dismiss) private var dismiss
    @State private var selected: String
    let update: VersionNote?, history: [VersionNote]

    init(update: VersionNote?) {
        self.update = update
        var history = VersionNote.history()
        if !history.contains(where: { $0.version == VersionNote.current }) { history.insert(VersionNote(version: VersionNote.current, markdown: ""), at: 0) }
        self.history = history
        _selected = State(initialValue: update?.version ?? VersionNote.current)
    }

    private var notes: [VersionNote] {
        guard let update else { return history }
        return [update] + history.filter { $0.version != update.version }
    }

    var body: some View {
        VStack(alignment: .leading, spacing: 15) {
            Text(L.releaseNotes).font(.title2.weight(.semibold))
            Picker(L.format(L.version, ""), selection: $selected) { ForEach(notes) { Text(L.format(L.version, $0.version)).tag($0.version) } }.labelsHidden()
            ScrollView { NotesText(markdown: notes.first { $0.version == selected }?.markdown ?? "") }.id(selected)
            HStack {
                Spacer()
                Button(L.done) { dismiss() }.keyboardShortcut(.defaultAction)
            }
        }
        .padding(22).frame(width: 520, height: 428)
    }
}

/// Release notes, rendered here rather than in a web view. Links keep their text only.
struct NotesText: View {
    let markdown: String

    var body: some View {
        if markdown.isEmpty { Text(L.noReleaseNotes).foregroundStyle(.secondary).frame(maxWidth: .infinity, alignment: .leading) } else {
            VStack(alignment: .leading, spacing: 5) {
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
            Text(inline(String(line.drop { $0 == "#" || $0 == " " }))).font(.headline).padding(.top, 5)
        } else if line.hasPrefix("- ") || line.hasPrefix("* ") {
            HStack(alignment: .firstTextBaseline, spacing: 6) {
                Text("•")
                Text(inline(String(line.dropFirst(2))))
            }
        } else if line.isEmpty { Spacer().frame(height: 4) } else { Text(inline(line)) }
    }

    private func inline(_ line: String) -> AttributedString {
        let safe = line.replacingOccurrences(of: #"!?\[([^\]]*)\]\([^)]*\)"#, with: "$1", options: .regularExpression)
        var rendered = (try? AttributedString(markdown: safe, options: .init(interpretedSyntax: .inlineOnlyPreservingWhitespace))) ?? AttributedString(safe)
        rendered.link = nil
        return rendered
    }
}
