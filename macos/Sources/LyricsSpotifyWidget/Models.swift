import Foundation

struct AppSettings: Codable {
    var windowX: Double = 80
    var windowY: Double = 120
    var windowWidth: Double = 560
    var windowHeight: Double = 136

    var backgroundOpacity: Double = 0.42
    var cornerRadius: Double = 14
    var textAlignment: String = "Left"
    var textShadow: Bool = true

    var lyricFontSize: Double = 26
    var metaFontSize: Double = 13
    var autoTypingSpeed: Bool = true
    var typingMsPerChar: Int = 32
    var syncOffsetMs: Int = 0
    var showCursor: Bool = false

    var lockPosition: Bool = false
    var launchAtLogin: Bool = false
}

struct TrackInfo: Equatable {
    let title: String
    let artist: String
    let album: String
    let durationMs: Int
    let progressMs: Int
    let isPlaying: Bool
    let capturedAt: Date

    var cacheKey: String {
        "\(artist.trimmingCharacters(in: .whitespacesAndNewlines).lowercased())||\(title.trimmingCharacters(in: .whitespacesAndNewlines).lowercased())"
    }

    var displayMeta: String {
        let raw = artist.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty
            ? title
            : "\(artist) - \(title)"
        return LrcParser.normalizeDashes(raw)
    }

    var estimatedProgressMs: Int {
        guard isPlaying else {
            return max(0, progressMs)
        }
        let elapsed = Int(Date().timeIntervalSince(capturedAt) * 1000.0)
        let total = progressMs + max(0, elapsed)
        return durationMs > 0 ? min(max(0, total), durationMs) : max(0, total)
    }
}

struct LyricLine: Equatable {
    let timeMs: Int
    let text: String
}

struct LyricsResult {
    let lines: [LyricLine]
    let isSynced: Bool
    let providerName: String
}

final class SettingsStore: ObservableObject {
    @Published var settings: AppSettings

    private let fileURL: URL

    init() {
        let appSupport = FileManager.default.urls(for: .applicationSupportDirectory, in: .userDomainMask).first!
        let dir = appSupport.appendingPathComponent("LyricsSpotifyWidget", isDirectory: true)
        try? FileManager.default.createDirectory(at: dir, withIntermediateDirectories: true)
        self.fileURL = dir.appendingPathComponent("settings.json")

        if let data = try? Data(contentsOf: fileURL),
           let decoded = try? JSONDecoder().decode(AppSettings.self, from: data) {
            self.settings = decoded
        } else {
            self.settings = AppSettings()
        }
    }

    func save() {
        let encoder = JSONEncoder()
        encoder.outputFormatting = .prettyPrinted
        if let data = try? encoder.encode(settings) {
            try? data.write(to: fileURL, options: .atomic)
        }
    }
}
