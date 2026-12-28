using System.Text.RegularExpressions;
using LyricsDesktopWidget.Models;

namespace LyricsDesktopWidget.Services;

public static partial class LrcParser
{
    [GeneratedRegex(@"\[(\d{1,3}):(\d{2})(?:[.:](\d{1,3}))?\]")]
    private static partial Regex TimestampRegex();

    [GeneratedRegex(@"<\d{1,3}:\d{2}(?:[.:]\d{1,3})?>")]
    private static partial Regex InlineTagRegex();

    public static string NormalizeDashes(string text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return text;
        }

        return text
            .Replace('\u2014', '-') // em dash —
            .Replace('\u2013', '-') // en dash –
            .Replace('\u2015', '-') // horizontal bar ―
            .Replace('\u2212', '-'); // minus sign −
    }

    public static List<LyricLine> ParseLrc(string lrcContent)
    {
        var result = new List<LyricLine>();
        if (string.IsNullOrWhiteSpace(lrcContent))
        {
            return result;
        }

        var rawLines = lrcContent.Split('\n', StringSplitOptions.RemoveEmptyEntries);
        foreach (var raw in rawLines)
        {
            var line = raw.Trim();
            var matches = TimestampRegex().Matches(line);
            if (matches.Count == 0)
            {
                continue;
            }

            var text = TimestampRegex().Replace(line, string.Empty);
            text = NormalizeDashes(InlineTagRegex().Replace(text, string.Empty).Trim());

            foreach (Match match in matches)
            {
                var minutes = int.Parse(match.Groups[1].Value);
                var seconds = int.Parse(match.Groups[2].Value);
                var fracRaw = match.Groups[3].Value;
                var millis = 0;

                if (fracRaw.Length == 1)
                {
                    millis = int.Parse(fracRaw) * 100;
                }
                else if (fracRaw.Length == 2)
                {
                    millis = int.Parse(fracRaw) * 10;
                }
                else if (fracRaw.Length == 3)
                {
                    millis = int.Parse(fracRaw);
                }

                var totalMs = (minutes * 60 + seconds) * 1000 + millis;
                result.Add(new LyricLine(totalMs, text));
            }
        }

        result.Sort((a, b) => a.TimeMs.CompareTo(b.TimeMs));
        return result;
    }

    public static List<LyricLine> BuildTimedFromPlain(string plainLyrics, int durationMs)
    {
        var lines = plainLyrics
            .Split('\n', StringSplitOptions.RemoveEmptyEntries)
            .Select(l => l.Trim())
            .Where(l => !string.IsNullOrWhiteSpace(l) && !(l.StartsWith('[') && l.EndsWith(']')))
            .ToList();

        var result = new List<LyricLine>();
        if (lines.Count == 0)
        {
            return result;
        }

        var safeDuration = durationMs > 20_000 ? durationMs : lines.Count * 3500;
        var introMs = Math.Min(8000, (int)(safeDuration * 0.06));
        var outroMs = Math.Min(10000, (int)(safeDuration * 0.07));
        var spanMs = Math.Max(lines.Count * 1000, safeDuration - introMs - outroMs);
        var stepMs = spanMs / (double)lines.Count;

        for (var i = 0; i < lines.Count; i++)
        {
            var timeMs = introMs + (int)(i * stepMs);
            result.Add(new LyricLine(timeMs, NormalizeDashes(lines[i])));
        }

        return result;
    }
}
