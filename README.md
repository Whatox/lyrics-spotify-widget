# Lyrics Spotify Widget

Виджет для рабочего стола, который выводит текст текущей песни из spotify с эффектом написания 

![](https://github.com/Whatox/lyrics-spotify-widget/blob/main/xb1nffm.png?raw=true)

## Запуск

1. скачать последнюю версию виджета из раздела [Releases](https://github.com/Whatox/lyrics-spotify-widget/releases).
2. открыть настройки левым кликом по иконке в трее.
3. чтобы подключить spotifty api, `http://127.0.0.1:8888/callback` надо ссылку эту добавить в Redirect URIs в [Spotify Developer Dashboard](https://developer.spotify.com/dashboard) 

## Сборка

требуется .net 10 sdk

```powershell
dotnet build LyricsDesktopWidget.csproj -c Release
```

Если нашли ошибку или есть идея [Issues](https://github.com/Whatox/lyrics-spotify-widget/issues).

- Для некоторых песен нету тексов,
- но их можно добавить на сайте [lsw.legitplayer.club](https://lsw.legitplayer.club/)
