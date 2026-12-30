import Foundation

/// Read-only values, including options that are currently switched off.
func settingsPreview(_ s: TimelapseSettings) -> [(title: String, rows: [(String, String)])] {
    func flag(_ value: Bool) -> String { L.watchOptions[value ? 1 : 2] }
    func number(_ value: Double) -> String { value.formatted(.number.precision(.fractionLength(0...4)).locale(L.locale)) }
    func color(_ c: RGBA) -> String { String(format: "#%02X%02X%02X%02X", c.a, c.r, c.g, c.b) }
    func label(_ template: String) -> String { String(template.prefix { $0 != ":" }) }

    return [
        (L.sectionImages, [
            (L.order, L.orders[s.order.rawValue]),
            (L.dateSource, L.dateSources[s.dateSource.rawValue]),
            (L.thinning, L.thinnings[s.thinning.rawValue]),
            (L.fromDate, s.fromDate.map(L.day) ?? L.pickDate),
            (L.toDate, s.toDate.map(L.day) ?? L.pickDate)
        ]),
        (L.sectionSimilar, [
            (label(L.threshold), number(s.similarityThreshold) + "%"),
            (L.matchMode, L.matchModes[s.matchMode.rawValue]),
            (L.useLocation, flag(s.useLocation))
        ]),
        (L.mergeAlignment, [
            (L.mergeAlignment, flag(s.autoAlign)),
            (label(L.alignZoom), number(s.alignZoom) + "%"),
            (L.alignEdges, L.alignEdgeChoices[s.alignEdges.rawValue])
        ]),
        (L.mergePlayback, [
            (L.secondsPerImage, number(s.secondsPerImage)),
            (L.transition, L.transitions[s.transition.rawValue]),
            (L.transitionSeconds, number(s.transitionSeconds)),
            (L.endHold, number(s.endHoldSeconds)),
            (L.loop, flag(s.loop)),
            (L.dateTiming, flag(s.dateTiming)),
            (L.longestGap, number(s.longestGap)),
            (L.fit, L.fits[s.fitMode.rawValue]),
            (L.background, L.backgrounds[s.background.rawValue])
        ]),
        (L.sectionDate, [
            (L.showDate, flag(s.showDate)),
            (L.text, s.stamp.template),
            (L.dateFormat, DateFormats.patterns.indices.contains(s.stamp.dateFormatIndex) ? DateFormats.patterns[s.stamp.dateFormatIndex] : L.customFormat),
            (L.customFormat, s.stamp.customDateFormat),
            (L.uppercase, flag(s.stamp.uppercase)),
            ("X", number(s.stamp.x * 100) + "%"),
            ("Y", number(s.stamp.y * 100) + "%"),
            (label(L.rotation), number(s.stamp.rotation) + "°"),
            (L.font, s.stamp.fontFamily),
            (label(L.size), number(s.stamp.size) + "%"),
            (L.bold, flag(s.stamp.bold)),
            (L.italic, flag(s.stamp.italic)),
            (label(L.letterSpacing), number(s.stamp.letterSpacing) + "%"),
            (L.textColor, color(s.stamp.color)),
            (L.box, flag(s.stamp.box)),
            (L.boxColor, color(s.stamp.boxColor)),
            (label(L.boxPadding), number(s.stamp.boxPadding) + "%"),
            (label(L.boxRadius), number(s.stamp.boxRadius) + "%"),
            (L.outline, flag(s.stamp.outline)),
            (L.outlineColor, color(s.stamp.outlineColor)),
            (label(L.outlineWidth), number(s.stamp.outlineWidth) + "%"),
            (L.shadow, flag(s.stamp.shadow)),
            (label(L.shadowStrength), number(s.stamp.shadowStrength) + "%")
        ]),
        (L.sectionProgress, [
            (L.showProgress, flag(s.showProgress)),
            (L.progressLook, L.progressLooks[s.progressLook.rawValue]),
            (L.progressPlace, L.progressPlaces[s.progressPlace.rawValue]),
            (L.progressFollows, L.progressFollowChoices[s.progressFollows.rawValue]),
            (L.progressDates, flag(s.progressDates)),
            (label(L.progressThickness), number(s.progressThickness) + "%"),
            (label(L.progressWidth), number(s.progressWidth) + "%"),
            (label(L.progressMargin), number(s.progressMargin) + "%"),
            (L.progressColor, color(s.progressColor)),
            (L.progressTrackColor, color(s.progressTrackColor))
        ]),
        (L.sectionVideo, [
            (L.aspectRatio, L.aspectRatios[s.aspectRatio.rawValue]),
            (L.resolution, ["720p", "1080p", "1440p", "2160p"][s.resolution.rawValue]),
            (L.frameRate, L.format(L.framesPerSecond, s.fps)),
            (L.quality, L.qualities[s.quality.rawValue]),
            ("Codec", L.codecs[s.codec.rawValue])
        ])
    ]
}
