import AppKit
import SwiftUI

final class AppDelegate: NSObject, NSApplicationDelegate, NSWindowDelegate {
    private let settingsStore = SettingsStore()
    private var viewModel: WidgetViewModel!
    private var widgetWindow: DesktopWidgetWindow!
    private var settingsWindow: NSWindow?
    private var statusItem: NSStatusItem!
    private var lockMenuItem: NSMenuItem?

    func applicationDidFinishLaunching(_ notification: Notification) {
        NSApp.setActivationPolicy(.accessory)

        viewModel = WidgetViewModel(settingsStore: settingsStore)
        widgetWindow = DesktopWidgetWindow(settingsStore: settingsStore, viewModel: viewModel)
        widgetWindow.delegate = self
        widgetWindow.orderFrontRegardless()

        setupMenuBar()
    }

    private func setupMenuBar() {
        statusItem = NSStatusBar.system.statusItem(withLength: NSStatusItem.squareLength)
        if let btn = statusItem.button {
            btn.image = NSImage(systemSymbolName: "music.note.list", accessibilityDescription: "Lyrics Spotify Widget")
            btn.toolTip = "Lyrics Spotify Widget"
        }

        let menu = NSMenu()
        menu.addItem(NSMenuItem(title: "Открыть настройки", action: #selector(openSettings), keyEquivalent: ","))

        let opacityItem = NSMenuItem(title: "Прозрачность фона", action: nil, keyEquivalent: "")
        let opacitySub = NSMenu()
        for (title, val) in [("0% (прозрачный)", 0.0), ("25%", 0.25), ("50%", 0.50), ("75%", 0.75)] {
            let item = NSMenuItem(title: title, action: #selector(setQuickOpacity(_:)), keyEquivalent: "")
            item.representedObject = val
            opacitySub.addItem(item)
        }
        opacityItem.submenu = opacitySub
        menu.addItem(opacityItem)

        let lockItem = NSMenuItem(title: "Закрепить позицию", action: #selector(toggleLock), keyEquivalent: "l")
        lockItem.state = settingsStore.settings.lockPosition ? .on : .off
        self.lockMenuItem = lockItem
        menu.addItem(lockItem)

        menu.addItem(NSMenuItem(title: "Обновить текст", action: #selector(refreshLyrics), keyEquivalent: "r"))
        menu.addItem(NSMenuItem(title: "Сбросить позицию", action: #selector(resetPosition), keyEquivalent: ""))
        menu.addItem(NSMenuItem.separator())
        menu.addItem(NSMenuItem(title: "Выход", action: #selector(quitApp), keyEquivalent: "q"))

        statusItem.menu = menu
    }

    @objc private func openSettings() {
        if let win = settingsWindow {
            win.makeKeyAndOrderFront(nil)
            NSApp.activate(ignoringOtherApps: true)
            return
        }

        let view = SettingsView(
            settingsStore: settingsStore,
            viewModel: viewModel,
            onApplyBounds: { [weak self] in
                guard let self else { return }
                let s = self.settingsStore.settings
                var f = self.widgetWindow.frame
                f.size.width = max(220, s.windowWidth)
                f.size.height = max(80, s.windowHeight)
                self.widgetWindow.setFrame(f, display: true)
                self.saveWindowFrame()
            },
            onApplyLock: { [weak self] in
                guard let self else { return }
                self.widgetWindow.applyLock(self.settingsStore.settings.lockPosition)
                self.lockMenuItem?.state = self.settingsStore.settings.lockPosition ? .on : .off
            }
        )

        let win = NSWindow(
            contentRect: NSRect(x: 0, y: 0, width: 480, height: 600),
            styleMask: [.titled, .closable, .miniaturizable],
            backing: .buffered,
            defer: false
        )
        win.title = "Lyrics Spotify Widget"
        win.center()
        win.isReleasedWhenClosed = false
        win.contentView = NSHostingView(rootView: view)
        self.settingsWindow = win

        win.makeKeyAndOrderFront(nil)
        NSApp.activate(ignoringOtherApps: true)
    }

    @objc private func setQuickOpacity(_ sender: NSMenuItem) {
        guard let val = sender.representedObject as? Double else { return }
        settingsStore.settings.backgroundOpacity = val
        settingsStore.save()
    }

    @objc private func toggleLock() {
        settingsStore.settings.lockPosition.toggle()
        settingsStore.save()
        widgetWindow.applyLock(settingsStore.settings.lockPosition)
        lockMenuItem?.state = settingsStore.settings.lockPosition ? .on : .off
    }

    @objc private func refreshLyrics() {
        viewModel.forceRefreshLyrics()
    }

    @objc private func resetPosition() {
        let frame = NSRect(x: 80, y: 120, width: 560, height: 136)
        widgetWindow.setFrame(frame, display: true)
        saveWindowFrame()
    }

    @objc private func quitApp() {
        saveWindowFrame()
        NSApp.terminate(nil)
    }

    func windowDidMove(_ notification: Notification) {
        saveWindowFrame()
    }

    func windowDidResize(_ notification: Notification) {
        saveWindowFrame()
    }

    private func saveWindowFrame() {
        let f = widgetWindow.frame
        settingsStore.settings.windowX = Double(f.origin.x)
        settingsStore.settings.windowY = Double(f.origin.y)
        settingsStore.settings.windowWidth = Double(f.size.width)
        settingsStore.settings.windowHeight = Double(f.size.height)
        settingsStore.save()
    }
}

@main
struct LyricsSpotifyWidgetApp {
    static func main() {
        let app = NSApplication.shared
        let delegate = AppDelegate()
        app.delegate = delegate
        app.run()
    }
}
