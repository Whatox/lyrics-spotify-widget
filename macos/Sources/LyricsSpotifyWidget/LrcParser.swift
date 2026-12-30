import Foundation

enum LrcParser {
    private static let timestampRegex = try! NSRegularExpression(pattern: #"\[(\d{1,3}):(\d{2})(?:[.:](\d{1,3}))?\]"#)
    private static let inlineTagRegex = try! NSRegularExpression(pattern: #"<\d{1,3}:\d{2}(?:[.:]\d{1,3})?>"#)

    static func normalizeDashes(_ text: String) -> String {
        text
            .replacingOccurrences(of: "\u{2014}", with: "-")
            .replacingOccurrences(of: "\u{2013}", with: "-")
            .replacingOccurrences(of: "\u{2015}", with: "-")
            .replacingOccurrences(of: "\u{2212}", with: "-")
    }

    static func parseLrc(_ content: String) -> [LyricLine] {
        var result: [LyricLine] = []
        let rawLines = content.components(separatedBy: .newlines)

        for raw in rawLines {
            let line = raw.trimmingCharacters(in: .whitespacesAndNewlines)
            if line.isEmpty { continue }

            let nsLine = line as NSString
            let fullRange = NSRange(location: 0, length: nsLine.length)
            let matches = timestampRegex.matches(in: line, range: fullRange)
            if matches.isEmpty { continue }

            var text = timestampRegex.stringByReplacingMatches(in: line, range: fullRange, withTemplate: "")
            let textRange = NSRange(location: 0, length: (text as NSString).length)
            text = inlineTagRegex.stringByReplacingMatches(in: text, range: textRange, withTemplate: "")
            text = normalizeDashes(text.trimmingCharacters(in: .whitespacesAndNewlines))

            for match in matches {
                let minStr = nsLine.substring(with: match.range(at: 1))
                let secStr = nsLine.substring(with: match.range(at: 2))
                var millis = 0
                if match.range(at: 3).location != NSNotFound {
                    let frac = nsLine.substring(with: match.range(at: 3))
                    if frac.count == 1 { millis = (Int(frac) ?? 0) * 100 }
                    else if frac.count == 2 { millis = (Int(frac) ?? 0) * 10 }
                    else if frac.count >= 3 { millis = Int(frac.prefix(3)) ?? 0 }
                }
                let totalMs = ((Int(minStr) ?? 0) * 60 + (Int(secStr) ?? 0)) * 1000 + millis
                result.append(LyricLine(timeMs: totalMs, text: text))
            }
        }

        result.sort { $0.timeMs < $1.timeMs }
        return result
    }

    static func buildTimedFromPlain(_ plain: String, durationMs: Int) -> [LyricLine] {
        let lines = plain
            .components(separatedBy: .newlines)
            .map { $0.trimmingCharacters(in: .whitespacesAndNewlines) }
            .filter { !$0.isEmpty && !($0.hasPrefix("[") && $0.hasSuffix("]")) }

        guard !lines.isEmpty else { return [] }

        let safeDuration = durationMs > 20_000 ? durationMs : lines.count * 3500
        let introMs = min(8000, Int(Double(safeDuration) * 0.06))
        let outroMs = min(10000, Int(Double(safeDuration) * 0.07))
        let spanMs = max(lines.count * 1000, safeDuration - introMs - outroMs)
        let stepMs = Double(spanMs) / Double(lines.count)

        return lines.enumerated().map { idx, text in
            LyricLine(timeMs: introMs + Int(Double(idx) * stepMs), text: normalizeDashes(text))
        }
    }
}
