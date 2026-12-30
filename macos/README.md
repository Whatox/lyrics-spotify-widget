# Lyrics Spotify Widget (macOS 13+)

Нативный порт виджета на Swift (AppKit + SwiftUI) для macOS 13 Ventura и новее (Apple Silicon и Intel).

## Возможности

- Закреплен строго на рабочем столе (`CGWindowLevelForKey(.desktopWindow) + 1`), скрыт из Dock и `Cmd+Tab`.
- Перемещается в любое место и меняет размер за края и углы, позицию можно закрепить.
- Читает текущий трек и позицию напрямую из приложения Spotify через AppleScript (без настройки OAuth).
- Загружает тексты из LRCLIB, NetEase, Lyrics.ovh и резервной базы `https://lsw.legitplayer.club/api/text/...`.
- Печать по буквам с автоподстройкой скорости под темп строки, сдвиг синхронизации и замена длинных тире на `-`.
- Управление из Menu Bar, настройки прозрачности, шрифтов, выравнивания и автозапуск при входе в macOS.

## Сборка на MacBook

Требуются Xcode Command Line Tools (`xcode-select --install`):

```bash
cd LyricsSpotifyWidget-macOS
chmod +x build_app.sh
./build_app.sh
```

Готовое приложение появится в `dist/Lyrics Spotify Widget.app`. Его можно перенести в `/Applications` и запустить двойным кликом. При первом запуске macOS попросит разрешить доступ к Spotify (Automation) — нажмите **OK**.
