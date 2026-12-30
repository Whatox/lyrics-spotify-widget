import AppKit
import SwiftUI

final class WidgetViewModel: ObservableObject {
    @Published var displayedLyric: String = "Ожидание трека..."
    @Published var displayMeta: String = "Spotify"
    @Published var statusSummary: String = "Сейчас ничего не воспроизводится."
    @Published var isHovered: Bool = false

    let settingsStore: SettingsStore
    private let spotify = SpotifyAppleScriptService()
    private let lyricsService = LyricsService()

    private var currentTrack: TrackInfo?
    private var currentLyrics: LyricsResult?
    private var isLoadingLyrics = false
    private var fetchTask: Task<Void, Never>?

    private var activeLineIndex = -2
    private var activeLineText = ""
    private var activeLineStartMs = 0
    private var activeLineTypeDurationMs: Double = 1000
    private var manualStart = Date()

    private var pollTimer: Timer?
    private var syncTimer: Timer?

    init(settingsStore: SettingsStore) {
        self.settingsStore = settingsStore
        startTimers()
    }

    func startTimers() {
        pollTimer?.invalidate()
        pollTimer = Timer.scheduledTimer(withTimeInterval: 0.9, repeats: true) { [weak self] _ in
            self?.pollSpotify()
        }

        syncTimer?.invalidate()
        syncTimer = Timer.scheduledTimer(withTimeInterval: 0.025, repeats: true) { [weak self] _ in
            self?.syncTick()
        }
        pollSpotify()
    }

    func forceRefreshLyrics() {
        Task {
            await lyricsService.clearCache()
            await MainActor.run {
                self.currentLyrics = nil
                self.activeLineIndex = -2
                if let track = self.currentTrack {
                    self.startLyricsFetch(track)
                }
            }
        }
    }

    private func pollSpotify() {
        let track = spotify.fetchCurrentTrack()
        guard let track else {
            if currentTrack != nil {
                currentTrack = nil
                currentLyrics = nil
                activeLineIndex = -2
                displayedLyric = "Включите трек в Spotify"
                displayMeta = "Spotify"
                statusSummary = "Сейчас ничего не воспроизводится."
            }
            return
        }

        let isNew = currentTrack?.cacheKey != track.cacheKey
        currentTrack = track

        let baseMeta = track.displayMeta
        if !isNew, let lyr = currentLyrics, !lyr.isSynced {
            displayMeta = "\(baseMeta) (без синхр.)"
        } else {
            displayMeta = baseMeta
        }

        updateStatusSummary()

        if isNew {
            currentLyrics = nil
            activeLineIndex = -2
            displayedLyric = "..."
            startLyricsFetch(track)
        }
    }

    private func startLyricsFetch(_ track: TrackInfo) {
        fetchTask?.cancel()
        isLoadingLyrics = true
        updateStatusSummary()

        fetchTask = Task { [weak self] in
            guard let self else { return }
            let result = await self.lyricsService.getLyrics(for: track)
            if Task.isCancelled { return }
            await MainActor.run {
                self.isLoadingLyrics = false
                guard self.currentTrack?.cacheKey == track.cacheKey else { return }
                self.currentLyrics = result
                self.activeLineIndex = -2
                if let result, !result.lines.isEmpty {
                    if !result.isSynced {
                        self.displayMeta = "\(track.displayMeta) (без синхр.)"
                    }
                } else {
                    self.displayedLyric = "Текст не найден"
                }
                self.updateStatusSummary()
            }
        }
    }

    private func updateStatusSummary() {
        guard let track = currentTrack else {
            statusSummary = "Сейчас ничего не воспроизводится."
            return
        }
        let lyrStatus: String
        if isLoadingLyrics {
            lyrStatus = "поиск текста..."
        } else if let lyr = currentLyrics {
            lyrStatus = "\(lyr.providerName) (\(lyr.isSynced ? "синхр." : "обычный"))"
        } else {
            lyrStatus = "текст не найден"
        }
        statusSummary = "\(track.displayMeta) | Текст: \(lyrStatus)"
    }

    private func syncTick() {
        guard let track = currentTrack, let lyrics = currentLyrics, !lyrics.lines.isEmpty else {
            return
        }

        let s = settingsStore.settings
        let progressMs = track.estimatedProgressMs + s.syncOffsetMs
        let lines = lyrics.lines

        var activeIdx = -1
        for (i, line) in lines.enumerated() {
            if line.timeMs <= progressMs {
                activeIdx = i
            } else {
                break
            }
        }

        if activeIdx != activeLineIndex {
            activeLineIndex = activeIdx
            if activeIdx < 0 {
                displayedLyric = "..."
                activeLineText = ""
                return
            }

            let text = lines[activeIdx].text.isEmpty ? "..." : lines[activeIdx].text
            activeLineText = text
            activeLineStartMs = lines[activeIdx].timeMs
            manualStart = Date()

            let availableMs: Int
            if activeIdx + 1 < lines.count {
                availableMs = max(250, lines[activeIdx + 1].timeMs - activeLineStartMs)
            } else if track.durationMs > activeLineStartMs {
                availableMs = min(4500, max(800, track.durationMs - activeLineStartMs))
            } else {
                availableMs = 2600
            }

            if s.autoTypingSpeed {
                let naturalMs = min(4200.0, max(420.0, Double(text.count) * 62.0))
                let windowCap = max(180.0, Double(availableMs) * 0.78)
                activeLineTypeDurationMs = min(naturalMs, windowCap)
            } else {
                let manualMs = Double(text.count * max(10, min(90, s.typingMsPerChar)))
                activeLineTypeDurationMs = min(manualMs, max(180.0, Double(availableMs) * 0.90))
            }
        }

        guard activeLineIndex >= 0, !activeLineText.isEmpty else { return }

        let elapsedMs: Double = s.autoTypingSpeed
            ? Double(max(0, progressMs - activeLineStartMs))
            : max(0, Date().timeIntervalSince(manualStart) * 1000.0)

        let ratio = activeLineTypeDurationMs <= 1 ? 1.0 : min(1.0, max(0.0, elapsedMs / activeLineTypeDurationMs))
        let count = max(1, min(activeLineText.count, Int(ceil(ratio * Double(activeLineText.count)))))
        let slice = String(activeLineText.prefix(count))
        let nextDisplay = (s.showCursor && count < activeLineText.count) ? (slice + "|") : slice

        if displayedLyric != nextDisplay {
            displayedLyric = nextDisplay
        }
    }
}

struct WidgetContentView: View {
    @ObservedObject var viewModel: WidgetViewModel
    @ObservedObject var settingsStore: SettingsStore

    private var alignment: HorizontalAlignment {
        switch settingsStore.settings.textAlignment {
        case "Center": return .center
        case "Right": return .trailing
        default: return .leading
        }
    }

    private var textAlignment: TextAlignment {
        switch settingsStore.settings.textAlignment {
        case "Center": return .center
        case "Right": return .trailing
        default: return .leading
        }
    }

    var body: some View {
        let s = settingsStore.settings
        let minAlpha = s.lockPosition ? 0.0 : 0.015
        let bgAlpha = max(minAlpha, min(0.95, s.backgroundOpacity))
        let borderColor: Color = (viewModel.isHovered && !s.lockPosition)
            ? Color(red: 0.23, green: 0.51, blue: 0.96, opacity: 0.65)
            : (s.backgroundOpacity <= 0.02 ? .clear : Color.white.opacity(0.16))

        VStack(alignment: alignment, spacing: 8) {
            Text(viewModel.displayedLyric)
                .font(.system(size: s.lyricFontSize, weight: .semibold, design: .default))
                .foregroundColor(.white)
                .multilineTextAlignment(textAlignment)
                .shadow(color: s.textShadow ? Color.black.opacity(0.75) : .clear, radius: 6, x: 0, y: 1)
                .frame(maxWidth: .infinity, alignment: frameAlignment)

            Text(viewModel.displayMeta)
                .font(.system(size: s.metaFontSize, weight: .regular, design: .default))
                .foregroundColor(Color(white: 0.85, opacity: 0.85))
                .lineLimit(1)
                .truncationMode(.tail)
                .shadow(color: s.textShadow ? Color.black.opacity(0.7) : .clear, radius: 4, x: 0, y: 1)
                .frame(maxWidth: .infinity, alignment: frameAlignment)
        }
        .padding(.horizontal, 24)
        .padding(.vertical, 16)
        .frame(maxWidth: .infinity, maxHeight: .infinity, alignment: frameAlignment)
        .background(
            RoundedRectangle(cornerRadius: s.cornerRadius, style: .continuous)
                .fill(Color(red: 0.07, green: 0.09, blue: 0.15, opacity: bgAlpha))
        )
        .overlay(
            RoundedRectangle(cornerRadius: s.cornerRadius, style: .continuous)
                .stroke(borderColor, lineWidth: 1)
        )
        .overlay(alignment: .bottomTrailing) {
            if viewModel.isHovered && !s.lockPosition {
                ResizeGripView()
                    .frame(width: 18, height: 18)
                    .padding(6)
            }
        }
        .onHover { hovering in
            viewModel.isHovered = hovering
        }
    }

    private var frameAlignment: Alignment {
        switch settingsStore.settings.textAlignment {
        case "Center": return .center
        case "Right": return .trailing
        default: return .leading
        }
    }
}

struct ResizeGripView: NSViewRepresentable {
    func makeNSView(context: Context) -> ResizeGripNSView {
        ResizeGripNSView()
    }
    func updateNSView(_ nsView: ResizeGripNSView, context: Context) {}
}

final class ResizeGripNSView: NSView {
    private var startMouse: NSPoint = .zero
    private var startFrame: NSRect = .zero

    override var mouseDownCanMoveWindow: Bool { false }

    override func draw(_ dirtyRect: NSRect) {
        NSColor.white.withAlphaComponent(0.65).setStroke()
        let path = NSBezierPath()
        path.lineWidth = 1.4
        path.move(to: NSPoint(x: bounds.maxX - 3, y: bounds.minY + 11))
        path.line(to: NSPoint(x: bounds.maxX - 11, y: bounds.minY + 3))
        path.move(to: NSPoint(x: bounds.maxX - 3, y: bounds.minY + 6))
        path.line(to: NSPoint(x: bounds.maxX - 6, y: bounds.minY + 3))
        path.stroke()
    }

    override func resetCursorRects() {
        addCursorRect(bounds, cursor: .crosshair)
    }

    override func mouseDown(with event: NSEvent) {
        guard let win = window else { return }
        startMouse = NSEvent.mouseLocation
        startFrame = win.frame
    }

    override func mouseDragged(with event: NSEvent) {
        guard let win = window else { return }
        let cur = NSEvent.mouseLocation
        let dx = cur.x - startMouse.x
        let dy = startMouse.y - cur.y
        let newW = max(220, startFrame.width + dx)
        let newH = max(80, startFrame.height + dy)
        let newY = startFrame.maxY - newH
        win.setFrame(NSRect(x: startFrame.origin.x, y: newY, width: newW, height: newH), display: true)
    }
}

final class DraggableHostingView<Content: View>: NSHostingView<Content> {
    var canDragWindow: () -> Bool = { true }

    override var mouseDownCanMoveWindow: Bool { canDragWindow() }

    override func mouseDown(with event: NSEvent) {
        if canDragWindow(), let win = window {
            win.performDrag(with: event)
            return
        }
        super.mouseDown(with: event)
    }
}

final class DesktopWidgetWindow: NSWindow {
    private var isLocked: Bool = false

    override var canBecomeKey: Bool { !isLocked }
    override var canBecomeMain: Bool { false }

    init(settingsStore: SettingsStore, viewModel: WidgetViewModel) {
        let s = settingsStore.settings
        let rect = NSRect(x: s.windowX, y: s.windowY, width: max(220, s.windowWidth), height: max(80, s.windowHeight))

        super.init(
            contentRect: rect,
            styleMask: s.lockPosition ? [.borderless] : [.borderless, .resizable],
            backing: .buffered,
            defer: false
        )

        self.isLocked = s.lockPosition
        self.isOpaque = false
        self.backgroundColor = .clear
        self.hasShadow = false
        self.level = NSWindow.Level(rawValue: Int(CGWindowLevelForKey(.desktopIconWindow)) + 1)
        self.collectionBehavior = [.canJoinAllSpaces, .stationary, .ignoresCycle]
        self.minSize = NSSize(width: 220, height: 80)
        self.isMovableByWindowBackground = !s.lockPosition
        self.ignoresMouseEvents = s.lockPosition
        self.acceptsMouseMovedEvents = true

        let host = DraggableHostingView(rootView: WidgetContentView(viewModel: viewModel, settingsStore: settingsStore))
        host.canDragWindow = { [weak self] in !(self?.isLocked ?? true) }
        host.wantsLayer = true
        host.layer?.backgroundColor = NSColor.clear.cgColor
        self.contentView = host
    }

    func applyLock(_ locked: Bool) {
        self.isLocked = locked
        self.isMovableByWindowBackground = !locked
        self.ignoresMouseEvents = locked
        if locked {
            self.styleMask.remove(.resizable)
        } else {
            self.styleMask.insert(.resizable)
        }
    }
}
