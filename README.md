# Lyrics Spotify Widget

Виджет для рабочего стола Windows, который выводит текст текущей песни из Spotify по буквам.

- Работает только на рабочем столе (позади всех окон, не мешает приложениям и не сворачивается по Win+D).
- Перемещается в любое место экрана и меняет размер за любой край или угол.
- Скорость печати автоматически подстраивается под темп строки, есть сдвиг синхронизации.
- Берет тексты из Spotify (через `sp_dc`), LRCLIB, NetEase и Lyrics.ovh.
- Открывается и настраивается из системного трея.

## Запуск

1. Скачайте последнюю версию виджета из раздела [Releases](https://github.com/Whatox/lyrics-spotify-widget/releases).
2. Откройте настройки левым кликом по иконке в трее.
3. Чтобы подключить Spotify API, добавьте `http://127.0.0.1:8888/callback` в Redirect URIs в [Spotify Developer Dashboard](https://developer.spotify.com/dashboard) и нажмите "Подключить".

## Сборка

Требуется .NET 10 SDK:

```powershell
dotnet build LyricsDesktopWidget.csproj -c Release
```

## Баги и предложения

Если нашли ошибку или есть идея, откройте [Issues](https://github.com/Whatox/lyrics-spotify-widget/issues).

Автор: [Whatox](https://github.com/Whatox/)
