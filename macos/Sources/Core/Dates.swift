import Foundation

/// A moment as shown by a clock on the wall in the current time zone. Much faster than Calendar for thousands of photos.
struct WallTime: Equatable {
    var year: Int, month: Int, day: Int, hour = 0, minute = 0, second = 0

    init(_ year: Int, _ month: Int, _ day: Int, _ hour: Int = 0, _ minute: Int = 0, _ second: Int = 0) {
        (self.year, self.month, self.day, self.hour, self.minute, self.second) = (year, month, day, hour, minute, second)
    }

    init(_ date: Date) {
        let local = Int((date.timeIntervalSince1970 + Double(TimeZone.current.secondsFromGMT(for: date))).rounded(.down))
        let days = Int((Double(local) / 86400).rounded(.down)), rest = local - days * 86400
        // Days to a civil date, counting years from March.
        let z = days + 719468, era = (z >= 0 ? z : z - 146096) / 146097, doe = z - era * 146097
        let yoe = (doe - doe / 1460 + doe / 36524 - doe / 146096) / 365, doy = doe - (365 * yoe + yoe / 4 - yoe / 100), mp = (5 * doy + 2) / 153
        month = mp < 10 ? mp + 3 : mp - 9
        day = doy - (153 * mp + 2) / 5 + 1
        year = yoe + era * 400 + (month <= 2 ? 1 : 0)
        (hour, minute, second) = (rest / 3600, rest / 60 % 60, rest % 60)
    }

    /// Whole days since 1970.
    var dayNumber: Int {
        let y = month <= 2 ? year - 1 : year, era = (y >= 0 ? y : y - 399) / 400, yoe = y - era * 400
        let doy = (153 * (month > 2 ? month - 3 : month + 9) + 2) / 5 + day - 1
        return era * 146097 + yoe * 365 + yoe / 4 - yoe / 100 + doy - 719468
    }

    /// 0 is Monday.
    var weekday: Int { ((dayNumber + 3) % 7 + 7) % 7 }

    var utc: Date { Date(timeIntervalSince1970: Double(dayNumber * 86400 + hour * 3600 + minute * 60 + second)) }

    var date: Date {
        let zone = TimeZone.current, utc = utc
        let first = utc.addingTimeInterval(-Double(zone.secondsFromGMT(for: utc)))
        return utc.addingTimeInterval(-Double(zone.secondsFromGMT(for: first)))
    }

    static func daysIn(_ year: Int, _ month: Int) -> Int {
        month == 2 ? (year % 4 == 0 && (year % 100 != 0 || year % 400 == 0) ? 29 : 28) : [4, 6, 9, 11].contains(month) ? 30 : 31
    }

    var isValid: Bool {
        (1...9999).contains(year) && (1...12).contains(month) && day >= 1 && day <= Self.daysIn(year, month)
            && (0..<24).contains(hour) && (0..<60).contains(minute) && (0..<60).contains(second)
    }
}

/// A date in the notation of the Windows app: 2024-01-31T14:25:30.1234567, followed by a time zone or nothing for local time.
struct NetDate: Codable {
    let date: Date
    var zone = true

    init(_ date: Date, zone: Bool = true) { (self.date, self.zone) = (date, zone) }

    init(from decoder: Decoder) throws {
        let c = try decoder.singleValueContainer()
        let text = try c.decode(String.self)
        guard let date = Self.parse(text) else { throw DecodingError.dataCorruptedError(in: c, debugDescription: "Not a date: \(text)") }
        self.date = date
    }

    func encode(to encoder: Encoder) throws {
        var c = encoder.singleValueContainer()
        try c.encode(text)
    }

    static func parse(_ text: String) -> Date? {
        let u = Array(text.utf8)
        func number(_ from: Int, _ count: Int) -> Int? {
            guard from + count <= u.count else { return nil }
            var n = 0
            for b in u[from..<from + count] { guard (48...57).contains(b) else { return nil }; n = n * 10 + Int(b) - 48 }
            return n
        }
        guard let y = number(0, 4), let mo = number(5, 2), let d = number(8, 2) else { return nil }
        var at = 10, time = WallTime(y, mo, d), fraction = 0.0
        if u.count > 10 {
            guard let h = number(11, 2), let i = number(14, 2) else { return nil }
            (time.hour, time.minute, at) = (h, i, 16)
            if at < u.count, u[at] == UInt8(ascii: ":") { guard let s = number(17, 2) else { return nil }; time.second = s; at = 19 }
            if at < u.count, u[at] == UInt8(ascii: ".") {
                at += 1
                var unit = 0.1
                while at < u.count, let digit = number(at, 1) { fraction += Double(digit) * unit; unit /= 10; at += 1 }
            }
        }
        guard time.isValid else { return nil }
        if at == u.count { return time.date.addingTimeInterval(fraction) }
        if u[at] == UInt8(ascii: "Z") { return time.utc.addingTimeInterval(fraction) }
        guard let h = number(at + 1, 2), let m = number(at + 4, 2) else { return nil }
        return time.utc.addingTimeInterval(fraction - Double(h * 3600 + m * 60) * (u[at] == UInt8(ascii: "-") ? -1 : 1))
    }

    var text: String {
        // Rounded to the precision of the notation first, so that .99999999 does not become a second too little.
        let ticks = (date.timeIntervalSince1970 * 1e7).rounded(), whole = (ticks / 1e7).rounded(.down)
        let fraction = Int(ticks - whole * 1e7), moment = Date(timeIntervalSince1970: whole)
        var t = WallTime(moment)
        if t.year < 1 { t = WallTime(1, 1, 1) }
        var text = String(format: "%04d-%02d-%02dT%02d:%02d:%02d", t.year, t.month, t.day, t.hour, t.minute, t.second)
        if fraction > 0 { text += String(format: ".%07d", fraction) }
        guard zone else { return text }
        let offset = TimeZone.current.secondsFromGMT(for: moment) / 60
        return text + String(format: "%@%02d:%02d", offset < 0 ? "-" : "+", abs(offset) / 60, abs(offset) % 60)
    }
}

/// Dates written with the patterns of the Windows app, so that a project looks the same on both.
enum DateFormats {
    static let patterns = ["d MMMM yyyy", "dddd d MMMM yyyy", "d MMM yyyy HH':'mm", "dd-MM-yyyy", "dd-MM-yyyy HH':'mm", "dd'/'MM'/'yyyy", "MM'/'dd'/'yyyy",
                           "MM'/'dd'/'yyyy h':'mm tt", "yyyy-MM-dd", "yyyy-MM-dd HH':'mm':'ss", "MMMM yyyy", "yyyy", "HH':'mm"]
    /// Index that means "use the custom pattern".
    static var customIndex: Int { patterns.count }

    static func isValid(_ pattern: String) -> Bool { render(Date(timeIntervalSince1970: 0), pattern, Locale(identifier: "en_US")) != nil }

    static func format(_ date: Date, _ pattern: String, _ locale: Locale) -> String {
        render(date, pattern, locale) ?? render(date, patterns[0], locale)!
    }

    private struct Names { let months, shortMonths, days, shortDays: [String]; let am, pm: String }
    private static let names: [String: Names] = Dictionary(uniqueKeysWithValues: ["en", "nl"].map { code in
        var c = Calendar(identifier: .gregorian)
        c.locale = Locale(identifier: code)
        return (code, Names(months: c.monthSymbols, shortMonths: c.shortMonthSymbols, days: c.weekdaySymbols, shortDays: c.shortWeekdaySymbols, am: c.amSymbol, pm: c.pmSymbol))
    })

    private static func render(_ date: Date, _ pattern: String, _ locale: Locale) -> String? {
        guard !pattern.allSatisfy(\.isWhitespace) else { return nil }
        let dutch = locale.language.languageCode == "nl"
        var p = Array(pattern)
        if p.count == 1 { // A single letter stands for a complete notation.
            let day = dutch ? "d-M-yyyy" : "M'/'d'/'yyyy", long = dutch ? "dddd d MMMM yyyy" : "dddd, MMMM d, yyyy"
            let short = dutch ? "HH:mm" : "h:mm tt", full = dutch ? "HH:mm:ss" : "h:mm:ss tt"
            let known = ["d": day, "D": long, "t": short, "T": full, "g": "\(day) \(short)", "G": "\(day) \(full)", "f": "\(long) \(short)", "F": "\(long) \(full)",
                         "M": dutch ? "d MMMM" : "MMMM d", "m": dutch ? "d MMMM" : "MMMM d", "Y": "MMMM yyyy", "y": "MMMM yyyy", "s": "yyyy-MM-dd'T'HH:mm:ss"]
            guard let whole = known[pattern] else { return nil }
            p = Array(whole)
        }
        let t = WallTime(date), n = names[dutch ? "nl" : "en"]!
        func pad(_ v: Int, _ count: Int) -> String { let s = String(v); return String(repeating: "0", count: max(0, count - s.count)) + s }
        var out = "", i = 0
        while i < p.count {
            let c = p[i]
            var run = 1
            while i + run < p.count, p[i + run] == c { run += 1 }
            switch c {
            case "d": out += run <= 2 ? pad(t.day, run) : (run == 3 ? n.shortDays : n.days)[(t.weekday + 1) % 7]
            case "M": out += run <= 2 ? pad(t.month, run) : (run == 3 ? n.shortMonths : n.months)[t.month - 1]
            case "y": out += run <= 2 ? pad(t.year % 100, run) : pad(t.year, run)
            case "H": out += pad(t.hour, min(run, 2))
            case "h": out += pad((t.hour + 11) % 12 + 1, min(run, 2))
            case "m": out += pad(t.minute, min(run, 2))
            case "s": out += pad(t.second, min(run, 2))
            case "t": let half = t.hour < 12 ? n.am : n.pm; out += run == 1 ? String(half.prefix(1)) : half
            case "f", "F":
                guard run <= 7 else { return nil }
                let digits = Int((date.timeIntervalSince1970 - date.timeIntervalSince1970.rounded(.down)) * 1e7)
                out += c == "f" ? String(pad(digits, 7).prefix(run)) : ""
            case "z", "K":
                let offset = TimeZone.current.secondsFromGMT(for: date) / 60, sign = offset < 0 ? "-" : "+"
                out += sign + pad(abs(offset) / 60, c == "z" && run == 1 ? 1 : 2) + (c == "K" || run > 2 ? ":" + pad(abs(offset) % 60, 2) : "")
            case "g": out += "A.D."
            case "/": out += String(repeating: dutch ? "-" : "/", count: run)
            case "'", "\"":
                guard let end = p[(i + 1)...].firstIndex(of: c) else { return nil }
                out += String(p[(i + 1)..<end])
                run = end - i + 1
            case "\\":
                guard i + 1 < p.count else { return nil }
                out.append(p[i + 1])
                run = 2
            case "%":
                guard i + 1 < p.count, p[i + 1] != "%" else { return nil }
                run = 1
            default: out += String(repeating: c, count: run)
            }
            i += run
        }
        return out
    }
}
