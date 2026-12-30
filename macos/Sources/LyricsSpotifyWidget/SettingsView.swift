import ServiceManagement
import SwiftUI

struct SettingsView: View {
    @ObservedObject var settingsStore: SettingsStore
    @ObservedObject var viewModel: WidgetViewModel
    let onApplyBounds: () -> Void
    let onApplyLock: () -> Void

    var body: some View {
        ScrollView {
            VStack(alignment: .leading, spacing: 20) {
                VStack(alignment: .leading, spacing: 4) {
                    Text("Настройки виджета")
                        .font(.title2.weight(.semibold))
                    Text(viewModel.statusSummary)
                        .font(.caption)
                        .foregroundColor(.secondary)
                        .lineLimit(2)
                }

                Divider()

                GroupBox("Внешний вид") {
                    VStack(alignment: .leading, spacing: 14) {
                        VStack(alignment: .leading, spacing: 4) {
                            HStack {
                                Text("Прозрачность фона")
                                Spacer()
                                Text("\(Int(round(settingsStore.settings.backgroundOpacity * 100)))%")
                                    .monospacedDigit()
                                    .foregroundColor(.secondary)
                            }
                            Slider(value: $settingsStore.settings.backgroundOpacity, in: 0...0.95)
                        }

                        VStack(alignment: .leading, spacing: 4) {
                            HStack {
                                Text("Скругление углов")
                                Spacer()
                                Text("\(Int(settingsStore.settings.cornerRadius)) px")
                                    .monospacedDigit()
                                    .foregroundColor(.secondary)
                            }
                            Slider(value: $settingsStore.settings.cornerRadius, in: 0...28, step: 1)
                        }

                        Picker("Выравнивание текста", selection: $settingsStore.settings.textAlignment) {
                            Text("По левому краю").tag("Left")
                            Text("По центру").tag("Center")
                            Text("По правому краю").tag("Right")
                        }

                        Toggle("Тень текста", isOn: $settingsStore.settings.textShadow)
                    }
                    .padding(8)
                }

                GroupBox("Текст и синхронизация") {
                    VStack(alignment: .leading, spacing: 14) {
                        VStack(alignment: .leading, spacing: 4) {
                            HStack {
                                Text("Размер строки песни")
                                Spacer()
                                Text("\(Int(settingsStore.settings.lyricFontSize)) px")
                                    .monospacedDigit()
                                    .foregroundColor(.secondary)
                            }
                            Slider(value: $settingsStore.settings.lyricFontSize, in: 16...56, step: 1)
                        }

                        VStack(alignment: .leading, spacing: 4) {
                            HStack {
                                Text("Размер подписи (артист - трек)")
                                Spacer()
                                Text("\(Int(settingsStore.settings.metaFontSize)) px")
                                    .monospacedDigit()
                                    .foregroundColor(.secondary)
                            }
                            Slider(value: $settingsStore.settings.metaFontSize, in: 10...24, step: 1)
                        }

                        Toggle("Автоподстройка скорости печати под темп строки", isOn: $settingsStore.settings.autoTypingSpeed)

                        if !settingsStore.settings.autoTypingSpeed {
                            VStack(alignment: .leading, spacing: 4) {
                                HStack {
                                    Text("Ручная скорость печати")
                                    Spacer()
                                    Text("\(settingsStore.settings.typingMsPerChar) мс/буква")
                                        .monospacedDigit()
                                        .foregroundColor(.secondary)
                                }
                                Slider(
                                    value: Binding(
                                        get: { Double(settingsStore.settings.typingMsPerChar) },
                                        set: { settingsStore.settings.typingMsPerChar = Int($0) }
                                    ),
                                    in: 12...80,
                                    step: 2
                                )
                            }
                        }

                        VStack(alignment: .leading, spacing: 4) {
                            HStack {
                                Text("Сдвиг синхронизации")
                                Spacer()
                                Text("\(settingsStore.settings.syncOffsetMs > 0 ? "+" : "")\(settingsStore.settings.syncOffsetMs) мс")
                                    .monospacedDigit()
                                    .foregroundColor(.secondary)
                                Button("Сброс") {
                                    settingsStore.settings.syncOffsetMs = 0
                                }
                                .controlSize(.small)
                            }
                            Slider(
                                value: Binding(
                                    get: { Double(settingsStore.settings.syncOffsetMs) },
                                    set: { settingsStore.settings.syncOffsetMs = Int($0) }
                                ),
                                in: -2500...2500,
                                step: 50
                            )
                        }

                        Toggle("Показывать курсор при печати", isOn: $settingsStore.settings.showCursor)
                        Toggle("Закрепить позицию и размер виджета", isOn: $settingsStore.settings.lockPosition)

                        VStack(alignment: .leading, spacing: 4) {
                            HStack {
                                Text("Ширина окна")
                                Spacer()
                                Text("\(Int(settingsStore.settings.windowWidth)) px")
                                    .monospacedDigit()
                                    .foregroundColor(.secondary)
                            }
                            Slider(value: $settingsStore.settings.windowWidth, in: 220...1400, step: 10)
                        }

                        VStack(alignment: .leading, spacing: 4) {
                            HStack {
                                Text("Высота окна")
                                Spacer()
                                Text("\(Int(settingsStore.settings.windowHeight)) px")
                                    .monospacedDigit()
                                    .foregroundColor(.secondary)
                            }
                            Slider(value: $settingsStore.settings.windowHeight, in: 80...420, step: 4)
                        }
                    }
                    .padding(8)
                }

                GroupBox("Система") {
                    VStack(alignment: .leading, spacing: 10) {
                        Toggle("Запускать при входе в macOS", isOn: Binding(
                            get: { settingsStore.settings.launchAtLogin },
                            set: { enabled in
                                settingsStore.settings.launchAtLogin = enabled
                                if #available(macOS 13.0, *) {
                                    if enabled {
                                        try? SMAppService.mainApp.register()
                                    } else {
                                        try? SMAppService.mainApp.unregister()
                                    }
                                }
                                settingsStore.save()
                            }
                        ))
                    }
                    .padding(8)
                }

                HStack {
                    Button("Обновить текст") {
                        viewModel.forceRefreshLyrics()
                    }
                    Spacer()
                    Link("Баги и идеи", destination: URL(string: "https://github.com/Whatox/lyrics-spotify-widget/issues")!)
                        .font(.caption)
                    Link("lsw.legitplayer.club", destination: URL(string: "https://lsw.legitplayer.club")!)
                        .font(.caption)
                }
            }
            .padding(20)
        }
        .frame(width: 480, height: 600)
        .onChange(of: settingsStore.settings.backgroundOpacity) { _ in settingsStore.save() }
        .onChange(of: settingsStore.settings.cornerRadius) { _ in settingsStore.save() }
        .onChange(of: settingsStore.settings.textAlignment) { _ in settingsStore.save() }
        .onChange(of: settingsStore.settings.textShadow) { _ in settingsStore.save() }
        .onChange(of: settingsStore.settings.lyricFontSize) { _ in settingsStore.save() }
        .onChange(of: settingsStore.settings.metaFontSize) { _ in settingsStore.save() }
        .onChange(of: settingsStore.settings.autoTypingSpeed) { _ in settingsStore.save() }
        .onChange(of: settingsStore.settings.typingMsPerChar) { _ in settingsStore.save() }
        .onChange(of: settingsStore.settings.syncOffsetMs) { _ in settingsStore.save() }
        .onChange(of: settingsStore.settings.showCursor) { _ in settingsStore.save() }
        .onChange(of: settingsStore.settings.windowWidth) { _ in
            settingsStore.save()
            onApplyBounds()
        }
        .onChange(of: settingsStore.settings.windowHeight) { _ in
            settingsStore.save()
            onApplyBounds()
        }
        .onChange(of: settingsStore.settings.lockPosition) { _ in
            settingsStore.save()
            onApplyLock()
        }
        .onDisappear {
            onApplyBounds()
            settingsStore.save()
        }
    }
}
