import Foundation

actor LyricsService {
    private var cache: [String: LyricsResult] = [:]
    private let session: URLSession

    private static let noiseBrackets = try! NSRegularExpression(
        pattern: #"\s*[\(\[](?:feat\.?|ft\.?|with|prod\.?|remaster|deluxe|explicit|version|radio edit)[^\)\]]*[\)\]]"#,
        options: [.caseInsensitive]
    )
    private static let noiseSuffix = try! NSRegularExpression(
        pattern: #"\s+-\s+(?:Remaster|Single|Radio Edit|Live|Deluxe|Explicit).*$"#,
        options: [.caseInsensitive]
    )

    init() {
        let cfg = URLSessionConfiguration.default
        cfg.timeoutIntervalForRequest = 4.5
        cfg.timeoutIntervalForResource = 5.0
        self.session = URLSession(configuration: cfg)
    }

    func clearCache() {
        cache.removeAll()
    }

    func getLyrics(for track: TrackInfo) async -> LyricsResult? {
        if let cached = cache[track.cacheKey] {
            return cached
        }

        let primaryArtist = Self.primaryArtist(track.artist)
        let cleanTitle = Self.cleanTitle(track.title)
        var plainFallback: LyricsResult?

        if let lrc = await tryLrclib(artist: primaryArtist, title: cleanTitle, durationMs: track.durationMs) {
            if lrc.isSynced {
                cache[track.cacheKey] = lrc
                return lrc
            }
            plainFallback = lrc
        }

        if let net = await tryNetEase(artist: primaryArtist, title: cleanTitle, durationMs: track.durationMs) {
            if net.isSynced {
                cache[track.cacheKey] = net
                return net
            }
            if plainFallback == nil { plainFallback = net }
        }

        if plainFallback == nil {
            plainFallback = await tryLyricsOvh(artist: primaryArtist, title: cleanTitle, durationMs: track.durationMs)
        }

        if let custom = await tryCustomHost(artist: primaryArtist, title: cleanTitle, durationMs: track.durationMs) {
            if custom.isSynced || plainFallback == nil {
                cache[track.cacheKey] = custom
                return custom
            }
        }

        if let plain = plainFallback {
            cache[track.cacheKey] = plain
        }
        return plainFallback
    }

    private func fetchJSON(_ urlString: String) async -> Any? {
        guard let url = URL(string: urlString) else { return nil }
        var req = URLRequest(url: url)
        req.setValue("LyricsSpotifyWidget-macOS/1.0", forHTTPHeaderField: "User-Agent")
        do {
            let (data, resp) = try await session.data(for: req)
            guard let http = resp as? HTTPURLResponse, (200..<300).contains(http.statusCode) else {
                return nil
            }
            return try JSONSerialization.jsonObject(with: data)
        } catch {
            return nil
        }
    }

    private func tryLrclib(artist: String, title: String, durationMs: Int) async -> LyricsResult? {
        let durSec = durationMs > 0 ? durationMs / 1000 : 0

        if !artist.isEmpty {
            let aEnc = Self.urlEncode(artist)
            let tEnc = Self.urlEncode(title)
            var url = "https://lrclib.net/api/get?artist_name=\(aEnc)&track_name=\(tEnc)"
            if durSec > 0 { url += "&duration=\(durSec)" }

            if let obj = await fetchJSON(url) as? [String: Any],
               let parsed = Self.parseLrclibDict(obj, durationMs: durationMs),
               parsed.isSynced {
                return parsed
            }
        }

        let query = artist.isEmpty ? title : "\(artist) \(title)"
        guard let arr = await fetchJSON("https://lrclib.net/api/search?q=\(Self.urlEncode(query))") as? [[String: Any]] else {
            return nil
        }

        let normA = Self.normalize(artist)
        let normT = Self.normalize(title)
        var bestSynced: [String: Any]?
        var bestSyncedPenalty = Double.greatestFiniteMagnitude
        var bestPlain: [String: Any]?
        var bestPlainPenalty = Double.greatestFiniteMagnitude

        for item in arr {
            let syncedStr = (item["syncedLyrics"] as? String)?.trimmingCharacters(in: .whitespacesAndNewlines) ?? ""
            let plainStr = (item["plainLyrics"] as? String)?.trimmingCharacters(in: .whitespacesAndNewlines) ?? ""
            if syncedStr.isEmpty && plainStr.isEmpty { continue }

            let itemA = Self.normalize(item["artistName"] as? String ?? "")
            let itemT = Self.normalize(item["trackName"] as? String ?? "")
            let itemDur = (item["duration"] as? Double) ?? 0
            let durDiff = durSec > 0 && itemDur > 0 ? abs(itemDur - Double(durSec)) : 0
            if durSec > 0 && durDiff > 25 { continue }

            var penalty = durDiff
            if !normA.isEmpty && !itemA.contains(normA) && !normA.contains(itemA) { penalty += 40 }
            if !normT.isEmpty && !itemT.contains(normT) && !normT.contains(itemT) { penalty += 50 }
            if penalty >= 80 { continue }

            if !syncedStr.isEmpty {
                if penalty < bestSyncedPenalty {
                    bestSyncedPenalty = penalty
                    bestSynced = item
                }
            } else if penalty < bestPlainPenalty {
                bestPlainPenalty = penalty
                bestPlain = item
            }
        }

        if let best = bestSynced { return Self.parseLrclibDict(best, durationMs: durationMs) }
        if let best = bestPlain { return Self.parseLrclibDict(best, durationMs: durationMs) }
        return nil
    }

    private static func parseLrclibDict(_ dict: [String: Any], durationMs: Int) -> LyricsResult? {
        if let synced = dict["syncedLyrics"] as? String, !synced.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty {
            let lines = LrcParser.parseLrc(synced)
            if !lines.isEmpty { return LyricsResult(lines: lines, isSynced: true, providerName: "LRCLIB") }
        }
        if let plain = dict["plainLyrics"] as? String, !plain.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty {
            let lines = LrcParser.buildTimedFromPlain(plain, durationMs: durationMs)
            if !lines.isEmpty { return LyricsResult(lines: lines, isSynced: false, providerName: "LRCLIB") }
        }
        return nil
    }

    private func tryNetEase(artist: String, title: String, durationMs: Int) async -> LyricsResult? {
        let query = artist.isEmpty ? title : "\(artist) \(title)"
        guard let root = await fetchJSON("https://music.163.com/api/search/get/web?s=\(Self.urlEncode(query))&type=1&limit=5") as? [String: Any],
              let result = root["result"] as? [String: Any],
              let songs = result["songs"] as? [[String: Any]] else {
            return nil
        }

        let normA = Self.normalize(artist)
        let normT = Self.normalize(title)
        var matchedId: Int64 = 0

        for song in songs {
            guard let id = (song["id"] as? NSNumber)?.int64Value else { continue }
            if durationMs > 0, let d = (song["duration"] as? NSNumber)?.intValue, abs(d - durationMs) > 20_000 {
                continue
            }
            let sTitle = Self.normalize(song["name"] as? String ?? "")
            if !normT.isEmpty && !sTitle.contains(normT) && !normT.contains(sTitle) { continue }

            if !normA.isEmpty, let artists = song["artists"] as? [[String: Any]] {
                let matched = artists.contains { a in
                    let an = Self.normalize(a["name"] as? String ?? "")
                    return !an.isEmpty && (an.contains(normA) || normA.contains(an))
                }
                if !matched { continue }
            }
            matchedId = id
            break
        }

        guard matchedId > 0,
              let lyrRoot = await fetchJSON("https://music.163.com/api/song/lyric?id=\(matchedId)&lv=1&tv=-1") as? [String: Any],
              let lrcObj = lyrRoot["lrc"] as? [String: Any],
              let lrcText = lrcObj["lyric"] as? String, !lrcText.isEmpty else {
            return nil
        }

        let synced = LrcParser.parseLrc(lrcText)
        if !synced.isEmpty { return LyricsResult(lines: synced, isSynced: true, providerName: "NetEase") }
        let plain = LrcParser.buildTimedFromPlain(lrcText, durationMs: durationMs)
        return plain.isEmpty ? nil : LyricsResult(lines: plain, isSynced: false, providerName: "NetEase")
    }

    private func tryLyricsOvh(artist: String, title: String, durationMs: Int) async -> LyricsResult? {
        guard !artist.isEmpty, !title.isEmpty else { return nil }
        let url = "https://api.lyrics.ovh/v1/\(Self.urlEncode(artist))/\(Self.urlEncode(title))"
        guard let root = await fetchJSON(url) as? [String: Any],
              let plain = root["lyrics"] as? String, !plain.isEmpty else {
            return nil
        }
        let lines = LrcParser.buildTimedFromPlain(plain, durationMs: durationMs)
        return lines.isEmpty ? nil : LyricsResult(lines: lines, isSynced: false, providerName: "Lyrics.ovh")
    }

    private func tryCustomHost(artist: String, title: String, durationMs: Int) async -> LyricsResult? {
        guard !title.isEmpty else { return nil }
        let q = artist.isEmpty ? "" : "?artist=\(Self.urlEncode(artist))"
        let url = "https://lsw.legitplayer.club/api/text/\(Self.urlEncode(title))\(q)"
        guard let root = await fetchJSON(url) as? [String: Any],
              let lrc = root["lrc"] as? String, !lrc.isEmpty else {
            return nil
        }
        let synced = LrcParser.parseLrc(lrc)
        if !synced.isEmpty { return LyricsResult(lines: synced, isSynced: true, providerName: "lsw.legitplayer.club") }
        let plain = LrcParser.buildTimedFromPlain(lrc, durationMs: durationMs)
        return plain.isEmpty ? nil : LyricsResult(lines: plain, isSynced: false, providerName: "lsw.legitplayer.club")
    }

    private static func primaryArtist(_ field: String) -> String {
        let parts = field.split { $0 == "," || $0 == ";" || $0 == "&" }
        return parts.first.map { String($0).trimmingCharacters(in: .whitespacesAndNewlines) } ?? field.trimmingCharacters(in: .whitespacesAndNewlines)
    }

    private static func cleanTitle(_ title: String) -> String {
        var s = title
        s = noiseBrackets.stringByReplacingMatches(in: s, range: NSRange(location: 0, length: (s as NSString).length), withTemplate: "")
        s = noiseSuffix.stringByReplacingMatches(in: s, range: NSRange(location: 0, length: (s as NSString).length), withTemplate: "")
        return s.trimmingCharacters(in: .whitespacesAndNewlines)
    }

    private static func normalize(_ text: String) -> String {
        text.lowercased().filter { $0.isLetter || $0.isNumber || $0.isWhitespace }.trimmingCharacters(in: .whitespacesAndNewlines)
    }

    private static func urlEncode(_ text: String) -> String {
        text.addingPercentEncoding(withAllowedCharacters: .urlQueryAllowed) ?? text
    }
}
