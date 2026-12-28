# Lyrics Spotify Widget

Виджет для рабочего стола Windows который выводит текст текущей песни из Spotify по буквам

![Uploading image.png…]()


- виджет находиться только на рабочем столе
- удобная настройка
- возможность переместить в любой угол 

## Запуск

1. скачать из релизов ласт версию виджета
2. открыть настройки и настроить под себя 
3. чтобы подключить spotify api, надо добавить в Redirect URI `http://127.0.0.1:8888/callback` в [spotify developer ](https://developer.spotify.com/dashboard)

## Сборка 

требуется .net 10 sdk

```powershell
dotnet build LyricsDesktopWidget.csproj -c Release
```

