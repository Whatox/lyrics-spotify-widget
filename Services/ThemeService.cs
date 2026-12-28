using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using Microsoft.Win32;

namespace LyricsDesktopWidget.Services;

public static class ThemeService
{
    private const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20;

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

    public static bool IsWindowsDarkTheme()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(
                @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize",
                writable: false);
            var value = key?.GetValue("AppsUseLightTheme");
            if (value is int intVal)
            {
                return intVal == 0;
            }
        }
        catch
        {
            // Default to dark if registry lookup fails.
        }

        return true;
    }

    public static bool ResolveIsDark(string appThemeSetting)
    {
        return appThemeSetting switch
        {
            "Light" => false,
            "Dark" => true,
            _ => IsWindowsDarkTheme()
        };
    }

    public static void ApplyAppTheme(string appThemeSetting)
    {
        var isDark = ResolveIsDark(appThemeSetting);
        var res = System.Windows.Application.Current.Resources;

        if (isDark)
        {
            SetBrush(res, "CleanSurfaceBrush", 0x0F, 0x11, 0x17);
            SetBrush(res, "CleanSurfaceMutedBrush", 0x17, 0x1B, 0x24);
            SetBrush(res, "CleanControlBgBrush", 0x12, 0x16, 0x20);
            SetBrush(res, "CleanHoverBgBrush", 0x22, 0x28, 0x36);
            SetBrush(res, "CleanBorderBrush", 0x2A, 0x32, 0x42);
            SetBrush(res, "CleanTextBrush", 0xF3, 0xF4, 0xF6);
            SetBrush(res, "CleanTextMutedBrush", 0x9C, 0xA3, 0xAF);
        }
        else
        {
            SetBrush(res, "CleanSurfaceBrush", 0xFF, 0xFF, 0xFF);
            SetBrush(res, "CleanSurfaceMutedBrush", 0xF8, 0xFA, 0xFC);
            SetBrush(res, "CleanControlBgBrush", 0xFF, 0xFF, 0xFF);
            SetBrush(res, "CleanHoverBgBrush", 0xF1, 0xF5, 0xF9);
            SetBrush(res, "CleanBorderBrush", 0xE5, 0xE7, 0xEB);
            SetBrush(res, "CleanTextBrush", 0x11, 0x18, 0x27);
            SetBrush(res, "CleanTextMutedBrush", 0x6B, 0x72, 0x80);
        }
    }

    public static void ApplyWindowTitleBarTheme(Window window, string appThemeSetting)
    {
        var hwnd = new WindowInteropHelper(window).Handle;
        if (hwnd == IntPtr.Zero)
        {
            return;
        }

        var useDark = ResolveIsDark(appThemeSetting) ? 1 : 0;
        _ = DwmSetWindowAttribute(hwnd, DWMWA_USE_IMMERSIVE_DARK_MODE, ref useDark, sizeof(int));
    }

    private static void SetBrush(ResourceDictionary res, string key, byte r, byte g, byte b)
    {
        res[key] = new SolidColorBrush(System.Windows.Media.Color.FromRgb(r, g, b));
    }
}
