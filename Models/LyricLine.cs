namespace LyricsDesktopWidget.Models;

public sealed record LyricLine(int TimeMs, string Text);

public sealed record LyricsResult(
    IReadOnlyList<LyricLine> Lines,
    bool IsSynced,
    string ProviderName);
