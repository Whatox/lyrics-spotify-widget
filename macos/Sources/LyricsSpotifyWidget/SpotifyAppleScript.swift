import Foundation

final class SpotifyAppleScriptService {
    private let scriptSource = """
    if application "Spotify" is running then
        tell application "Spotify"
            set pState to player state as string
            if pState is "stopped" then
                return ""
            end if
            set tName to name of current track
            set tArtist to artist of current track
            set tAlbum to album of current track
            set tDur to duration of current track
            set tPos to player position
            return pState & "|||" & tName & "|||" & tArtist & "|||" & tAlbum & "|||" & (tDur as string) & "|||" & (tPos as string)
        end tell
    else
        return ""
    end if
    """

    func fetchCurrentTrack() -> TrackInfo? {
        var errorDict: NSDictionary?
        guard let appleScript = NSAppleScript(source: scriptSource) else {
            return nil
        }
        let result = appleScript.executeAndReturnError(&errorDict)
        guard errorDict == nil, let raw = result.stringValue, !raw.isEmpty else {
            return nil
        }

        let parts = raw.components(separatedBy: "|||")
        guard parts.count >= 6 else {
            return nil
        }

        let stateStr = parts[0].lowercased()
        let title = parts[1].trimmingCharacters(in: .whitespacesAndNewlines)
        let artist = parts[2].trimmingCharacters(in: .whitespacesAndNewlines)
        let album = parts[3].trimmingCharacters(in: .whitespacesAndNewlines)
        let durationMs = Int(Double(parts[4].replacingOccurrences(of: ",", with: ".")) ?? 0)
        let posSec = Double(parts[5].replacingOccurrences(of: ",", with: ".")) ?? 0
        let progressMs = Int(max(0, posSec * 1000.0))

        guard !title.isEmpty else {
            return nil
        }

        return TrackInfo(
            title: title,
            artist: artist,
            album: album,
            durationMs: durationMs,
            progressMs: progressMs,
            isPlaying: stateStr == "playing",
            capturedAt: Date()
        )
    }
}
