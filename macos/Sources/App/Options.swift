import SwiftUI

// ---- Controls shared by the options and the text designer ----

/// A list of names in the order of an enum.
struct ChoicePicker<C: Choice>: View {
    let title: String, names: [String]
    @Binding var value: C
    init(_ title: String, _ names: [String], _ value: Binding<C>) { (self.title, self.names, _value) = (title, names, value) }

    var body: some View {
        VStack(alignment: .leading, spacing: 5) {
            Text(title)
            Picker(title, selection: $value) {
                ForEach(Array(C.allCases), id: \.self) { Text(names[$0.rawValue]).tag($0) }
            }.labelsHidden()
        }
    }
}

/// A number to type, with a stepper.
struct NumberRow: View {
    let title: String, range: ClosedRange<Double>, step: Double
    @Binding var value: Double
    init(_ title: String, _ value: Binding<Double>, _ range: ClosedRange<Double>, step: Double) { (self.title, _value, self.range, self.step) = (title, value, range, step) }

    var body: some View {
        let limited = Binding(get: { value }, set: { if $0.isFinite { value = (min(max($0, range.lowerBound), range.upperBound) * 100).rounded() / 100 } })
        LabeledContent(title) {
            HStack(spacing: 4) {
                TextField(title, value: limited, format: .number.precision(.fractionLength(0...2)).locale(L.locale))
                    .labelsHidden().textFieldStyle(.roundedBorder).multilineTextAlignment(.trailing).frame(width: 58)
                Stepper(title, value: limited, in: range, step: step).labelsHidden()
            }
        }
    }
}

/// A slider whose title shows the value.
struct SliderRow: View {
    let template: String, range: ClosedRange<Double>, step: Double
    @Binding var value: Double
    init(_ template: String, _ value: Binding<Double>, _ range: ClosedRange<Double>, step: Double) { (self.template, _value, self.range, self.step) = (template, value, range, step) }

    var body: some View {
        let title = L.format(template, L.number(value))
        VStack(alignment: .leading, spacing: 4) {
            Text(title).monospacedDigit()
            // Rounded here, because a slider with steps draws a mark for each of them.
            Slider(value: Binding(get: { value }, set: { value = min(max(($0 / step).rounded() * step, range.lowerBound), range.upperBound) }), in: range) { Text(title) }
                .labelsHidden().controlSize(.small)
                .accessibilityAdjustableAction { value = min(max(value + ($0 == .increment ? step : -step), range.lowerBound), range.upperBound) }
        }
    }
}

struct ColorRow: View {
    let title: String
    @Binding var value: RGBA
    init(_ title: String, _ value: Binding<RGBA>) { (self.title, _value) = (title, value) }
    var body: some View {
        ColorPicker(title, selection: Binding(get: { value.cg }, set: { let new = RGBA($0); if new != value { value = new } }), supportsOpacity: true)
    }
}

/// A switch with an explanation.
struct ToggleRow: View {
    let title: String, detail: String?
    @Binding var value: Bool
    init(_ title: String, _ value: Binding<Bool>, detail: String? = nil) { (self.title, _value, self.detail) = (title, value, detail) }
    var body: some View {
        Toggle(isOn: $value) {
            Text(title)
            if let detail { Text(detail) }
        }.toggleStyle(.switch).controlSize(.small)
    }
}

struct Help: View {
    let text: String
    init(_ text: String) { self.text = text }
    var body: some View { Text(text).font(.caption).foregroundStyle(.secondary).fixedSize(horizontal: false, vertical: true) }
}

/// All options of the timelapse. Only those that currently have an effect are shown.
struct OptionsView: View {
    @ObservedObject var model: Model
    @State private var threshold = 0.0
    @State private var delay: Task<Void, Never>?
    // Remembered between projects.
    @AppStorage("section.images") private var images = true
    @AppStorage("section.similar") private var similar = true
    @AppStorage("section.playback") private var playback = true
    @AppStorage("section.date") private var date = true
    @AppStorage("section.progress") private var progress = true
    @AppStorage("section.video") private var video = true

    private var s: TimelapseSettings { model.settings }

    var body: some View {
        Form {
            Section(L.sectionImages, isExpanded: $images) { imageOptions }
            Section(L.sectionSimilar, isExpanded: $similar) { similarOptions }
            Section(L.sectionPlayback, isExpanded: $playback) { playbackOptions }
            Section(L.sectionDate, isExpanded: $date) {
                ToggleRow(L.showDate, $model.settings.showDate)
                Button(L.designText, systemImage: "textformat") { model.page = .designer }.disabled(model.sequence.isEmpty)
            }
            Section(L.sectionProgress, isExpanded: $progress) { progressOptions }
            Section(L.sectionVideo, isExpanded: $video) { videoOptions }
            Section { Button(L.saveDefaults, action: model.saveDefaults).buttonStyle(.link) }
        }
        .formStyle(.grouped)
        .onAppear { threshold = s.similarityThreshold }
        .onChange(of: model.restored) { delay?.cancel(); threshold = s.similarityThreshold }
        .onChange(of: s.similarityThreshold) { threshold = s.similarityThreshold }
    }

    @ViewBuilder private var imageOptions: some View {
        ChoicePicker(L.order, L.orders, $model.settings.order)
        VStack(alignment: .leading, spacing: 5) {
            ChoicePicker(L.dateSource, L.dateSources, $model.settings.dateSource)
            Help(L.dateSourceHelp)
        }
        ChoicePicker(L.thinning, L.thinnings, $model.settings.thinning)
        day(L.fromDate, \.fromDate, last: false)
        day(L.toDate, \.toDate, last: true)
        if s.fromDate != nil || s.toDate != nil {
            Button(L.allDates) { var new = s; (new.fromDate, new.toDate) = (nil, nil); model.settings = new }
        }
        if model.manualCount > 0 { Button(L.format(L.undoManual, model.manualCount), action: model.clearManual) }
    }

    private func day(_ title: String, _ path: WritableKeyPath<TimelapseSettings, Date?>, last: Bool) -> some View {
        LabeledContent(title) {
            if let date = s[keyPath: path] {
                DatePicker(title, selection: Binding(get: { date }, set: { model.settings[keyPath: path] = $0 }), displayedComponents: .date).labelsHidden()
            } else {
                Button(L.pickDate) {
                    // Starts at the first or last photo, so that choosing begins with everything included.
                    let dates = (model.project?.images ?? []).map { $0.date(s.dateSource) }
                    model.settings[keyPath: path] = (last ? dates.max() : dates.min()) ?? Date()
                }
            }
        }
    }

    @ViewBuilder private var similarOptions: some View {
        Help(L.similarHelp)
        Button(L.addReference, systemImage: "photo.badge.plus", action: model.chooseReferences)
        if !model.references.isEmpty {
            LazyVGrid(columns: [GridItem(.adaptive(minimum: 78), spacing: 8)], spacing: 8) {
                ForEach(model.references) { item in
                    Thumbnail(path: item.path).frame(height: 60).clipShape(RoundedRectangle(cornerRadius: 6)).help(item.name)
                        .overlay(alignment: .topTrailing) {
                            Button { model.removeReference(item) } label: {
                                Image(systemName: "xmark.circle.fill").symbolRenderingMode(.palette).foregroundStyle(.white, .black.opacity(0.6)).font(.title3)
                            }.buttonStyle(.plain).padding(3).help(L.removeReference).accessibilityLabel(L.removeReference + " " + item.name)
                        }
                }
            }
            Button(L.removeAllReferences) { model.removeReference(nil) }
            if let locked = model.project?.lockedCount, locked > 0 {
                Label { Help(L.format(L.locked, locked)) } icon: { Image(systemName: "lock") }
                Button(L.reanalyze) { Task { await model.reanalyze() } }.disabled(model.busyText != nil).help(L.reanalyzeText)
            }
            VStack(alignment: .leading, spacing: 5) {
                // Judging thousands of photos again waits until the slider rests for a moment.
                SliderRow(L.threshold, Binding(get: { threshold }, set: { new in
                    guard new != threshold else { return }
                    threshold = new
                    delay?.cancel()
                    delay = Task { try? await Task.sleep(for: .milliseconds(120)); if !Task.isCancelled { model.settings.similarityThreshold = new } }
                }), 0...100, step: 1)
                Help(L.thresholdHelp)
            }
            ChoicePicker(L.matchMode, L.matchModes, $model.settings.matchMode)
            ToggleRow(L.useLocation, $model.settings.useLocation, detail: L.useLocationHelp)
        }
    }

    @ViewBuilder private var playbackOptions: some View {
        NumberRow(L.secondsPerImage, $model.settings.secondsPerImage, TimelapseSettings.imageSeconds, step: 0.1)
        ChoicePicker(L.transition, L.transitions, $model.settings.transition)
        if s.transition != .none { NumberRow(L.transitionSeconds, $model.settings.transitionSeconds, 0...10, step: 0.1) }
        NumberRow(L.endHold, $model.settings.endHoldSeconds, 0...30, step: 0.5)
        ToggleRow(L.dateTiming, $model.settings.dateTiming, detail: L.dateTimingHelp)
        if s.dateTiming { NumberRow(L.longestGap, $model.settings.longestGap, 1.5...50, step: 1) }
        ToggleRow(L.align, $model.settings.autoAlign, detail: alignText)
        if s.autoAlign {
            SliderRow(L.alignZoom, $model.settings.alignZoom, 100...200, step: 1)
            ChoicePicker(L.alignEdges, L.alignEdgeChoices, $model.settings.alignEdges)
        }
        ChoicePicker(L.fit, L.fits, $model.settings.fitMode)
        if s.fitMode == .fit || (s.autoAlign && s.alignEdges == .background) { ChoicePicker(L.background, L.backgrounds, $model.settings.background) }
        ToggleRow(L.loop, $model.settings.loop)
    }

    private var alignText: String {
        let aligned = model.alignedCount, total = model.sequence.count
        if !s.autoAlign || total == 0 { return L.alignHelp }
        return model.alignPending ? L.aligning : aligned == total ? L.format(L.alignAll, aligned) : L.format(L.alignResult, aligned, total)
    }

    @ViewBuilder private var progressOptions: some View {
        ToggleRow(L.showProgress, $model.settings.showProgress)
        if s.showProgress {
            ChoicePicker(L.progressLook, L.progressLooks, $model.settings.progressLook)
            ChoicePicker(L.progressPlace, L.progressPlaces, $model.settings.progressPlace)
            ChoicePicker(L.progressFollows, L.progressFollowChoices, $model.settings.progressFollows)
            ToggleRow(L.progressDates, $model.settings.progressDates)
            SliderRow(L.progressThickness, $model.settings.progressThickness, 0.2...5, step: 0.1)
            SliderRow(L.progressWidth, $model.settings.progressWidth, 20...100, step: 1)
            SliderRow(L.progressMargin, $model.settings.progressMargin, 0...20, step: 0.5)
            ColorRow(L.progressColor, $model.settings.progressColor)
            ColorRow(L.progressTrackColor, $model.settings.progressTrackColor)
        }
    }

    @ViewBuilder private var videoOptions: some View {
        ChoicePicker(L.aspectRatio, L.aspectRatios, $model.settings.aspectRatio)
        ChoicePicker(L.resolution, ["720p (HD)", "1080p (Full HD)", "1440p (QHD)", "2160p (4K)"], $model.settings.resolution)
        ChoicePicker(L.frameRate, [24, 25, 30, 60].map { L.format(L.framesPerSecond, $0) }, $model.settings.frameRate)
        ChoicePicker(L.quality, L.qualities, $model.settings.quality)
        ChoicePicker(L.codec, L.codecs, $model.settings.codec)
        if model.player.duration > 0 {
            let megabytes = Double(s.bitrate) / 8 * model.player.duration / 1_000_000
            Help(L.format(L.estimatedSize, L.number(max(1, Int(megabytes.rounded(.up))))))
        }
    }
}
