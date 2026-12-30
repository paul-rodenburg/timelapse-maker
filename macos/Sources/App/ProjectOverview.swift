import SwiftUI

struct ProjectOverview: View {
    @ObservedObject var model: Model
    let project: Project
    @State private var selected = Set<ProjectTimeline>()

    var body: some View {
        Form {
            Section(L.projectSettings) {
                LabeledContent(L.projectName) {
                    Text(project.name).lineLimit(1).help(project.name)
                    Button(L.rename) { model.renaming = ProjectSummary(project) }
                }
                Picker(L.watch, selection: Binding(get: { project.watchFolders }, set: model.setWatchFolders)) {
                    Text(L.watchOptions[0]).tag(nil as Bool?)
                    Text(L.watchOptions[1]).tag(true as Bool?)
                    Text(L.watchOptions[2]).tag(false as Bool?)
                }.disabled(!model.canEditProject)
                if let search = project.automatic {
                    LabeledContent {
                        let minimum = Binding(get: { search.minimum }, set: model.setMinimum)
                        TextField(L.minimumSimilar, value: minimum, format: .number)
                            .labelsHidden().multilineTextAlignment(.trailing).frame(width: 60)
                        Stepper(L.minimumSimilar, value: minimum, in: Grouping.minimums).labelsHidden()
                    } label: {
                        Text(L.minimumSimilar)
                        Text(L.minimumSimilarHelp).font(.callout).foregroundStyle(.secondary)
                    }.disabled(!model.canEditProject)
                }
            }
            Section {
                ForEach(project.timelines) { timeline in
                    HStack(spacing: 12) {
                        if model.hasTimelines {
                            Toggle(project.title(timeline), isOn: Binding(get: { selected.contains(timeline) }, set: {
                                if $0 { selected.insert(timeline) } else { selected.remove(timeline) }
                            })).toggleStyle(.checkbox).labelsHidden()
                        }
                        Button { model.show(timeline) } label: {
                            HStack(spacing: 12) {
                                Thumbnail(path: timeline.cover).frame(width: 80, height: 48).clipShape(RoundedRectangle(cornerRadius: 6))
                                VStack(alignment: .leading, spacing: 3) {
                                    Text(project.title(timeline)).font(.headline).lineLimit(1)
                                    Text(L.format(L.projectCount, timeline.sequence().count, timeline.images.count)).foregroundStyle(.secondary)
                                }
                                Spacer()
                                Image(systemName: "chevron.right").foregroundStyle(.secondary)
                            }.contentShape(Rectangle())
                        }.buttonStyle(.plain)
                    }
                }
            } header: {
                HStack {
                    Text(L.timelines)
                    Spacer()
                    Button(L.mergeTimelines + "…", systemImage: "arrow.triangle.merge") {
                        let checked = project.timelines.filter(selected.contains)
                        model.beginMerge(into: checked.first ?? project.current, including: checked)
                    }.primaryAction().disabled(!model.canMerge)
                }
            }
        }
        .formStyle(.grouped)
        .onChange(of: project.timelines) { selected.formIntersection(project.timelines) }
    }
}

struct MergeSheet: View {
    @ObservedObject var model: Model
    let project: Project
    @State var plan: TimelineMerge

    private var inputs: [ProjectTimeline] { project.timelines.filter(plan.selected.contains) }

    var body: some View {
        VStack(alignment: .leading, spacing: 14) {
            Text(L.mergeTimelines).font(.title2.bold())
            Text(L.mergeHelp).foregroundStyle(.secondary).fixedSize(horizontal: false, vertical: true)
            ScrollView {
                LazyVStack(alignment: .leading, spacing: 10) {
                    ForEach(project.timelines) { timeline in
                        MergeRow(title: project.title(timeline), timeline: timeline, plan: $plan)
                    }
                }.padding(12)
            }
            .frame(height: 282)
            .background(.quaternary.opacity(0.5), in: RoundedRectangle(cornerRadius: 8))
            Grid(alignment: .leading, horizontalSpacing: 18, verticalSpacing: 10) {
                GridRow {
                    Text(L.mergeSettings)
                    Picker(L.mergeSettings, selection: Binding(get: { plan.settingsSource }, set: { plan.copySettings(from: $0) })) {
                        ForEach(inputs) { timeline in Text(project.title(timeline)).tag(timeline) }
                    }.labelsHidden().disabled(inputs.count < 2)
                }
                GridRow {
                    Text(L.mergeName)
                    TextField(L.mergeName, text: $plan.name).labelsHidden()
                }
            }
            HStack {
                Spacer()
                Button(L.cancel, role: .cancel) { model.merging = nil }.keyboardShortcut(.cancelAction)
                Button(L.merge) { model.merge(plan) }.keyboardShortcut(.defaultAction)
                    .disabled(!plan.valid(in: project) || !model.canMerge)
            }
        }.padding(20).frame(width: 550)
    }
}

private struct MergeRow: View {
    let title: String, timeline: ProjectTimeline
    @Binding var plan: TimelineMerge
    @State private var expanded = false

    var body: some View {
        DisclosureGroup(isExpanded: $expanded) {
            if expanded {
                VStack(alignment: .leading, spacing: 6) {
                    ForEach(settingsPreview(timeline.settings), id: \.title) { section in
                        Text(section.title).font(.headline).padding(.top, 8)
                        ForEach(section.rows, id: \.0) { label, value in
                            HStack(alignment: .firstTextBaseline, spacing: 16) {
                                Text(label).foregroundStyle(.secondary).frame(width: 205, alignment: .leading)
                                Text(value).multilineTextAlignment(.trailing).frame(maxWidth: .infinity, alignment: .trailing)
                            }.font(.callout).fixedSize(horizontal: false, vertical: true)
                        }
                    }
                }.padding(.bottom, 8).textSelection(.enabled)
            }
        } label: {
            HStack {
                Toggle(title, isOn: Binding(get: { plan.selected.contains(timeline) }, set: { plan.select(timeline, $0) }))
                    .toggleStyle(.checkbox).labelsHidden().disabled(timeline == plan.destination)
                Thumbnail(path: timeline.cover).frame(width: 44, height: 28).clipShape(RoundedRectangle(cornerRadius: 4))
                Text(title).lineLimit(1).help(title)
                Spacer()
                Text(L.format(L.projectCount, timeline.sequence().count, timeline.images.count)).foregroundStyle(.secondary)
            }
        }
    }
}
