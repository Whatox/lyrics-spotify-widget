using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using Microsoft.Win32;
using Forms = System.Windows.Forms;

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

    public static void ApplyTrayMenuTheme(Forms.ContextMenuStrip? menu, string appThemeSetting)
    {
        if (menu is null)
        {
            return;
        }

        var isDark = ResolveIsDark(appThemeSetting);
        var bg = isDark ? System.Drawing.Color.FromArgb(0x17, 0x1B, 0x24) : System.Drawing.Color.FromArgb(0xFF, 0xFF, 0xFF);
        var fg = isDark ? System.Drawing.Color.FromArgb(0xF3, 0xF4, 0xF6) : System.Drawing.Color.FromArgb(0x11, 0x18, 0x27);
        var border = isDark ? System.Drawing.Color.FromArgb(0x2A, 0x32, 0x42) : System.Drawing.Color.FromArgb(0xE5, 0xE7, 0xEB);
        var hover = isDark ? System.Drawing.Color.FromArgb(0x22, 0x28, 0x36) : System.Drawing.Color.FromArgb(0xF1, 0xF5, 0xF9);

        menu.Renderer = new CleanTrayRenderer(new CleanTrayColorTable(bg, border, hover));
        menu.BackColor = bg;
        menu.ForeColor = fg;
        menu.ShowImageMargin = false;
        menu.Font = new Font("Segoe UI", 9.5f);

        ApplyItemsTheme(menu.Items, bg, fg);
    }

    private static void ApplyItemsTheme(Forms.ToolStripItemCollection items, System.Drawing.Color bg, System.Drawing.Color fg)
    {
        foreach (Forms.ToolStripItem item in items)
        {
            item.BackColor = bg;
            item.ForeColor = fg;
            if (item is Forms.ToolStripMenuItem dropItem && dropItem.HasDropDownItems)
            {
                if (dropItem.DropDown is Forms.ToolStripDropDownMenu dropMenu)
                {
                    dropMenu.ShowImageMargin = false;
                    dropMenu.BackColor = bg;
                    dropMenu.ForeColor = fg;
                }
                ApplyItemsTheme(dropItem.DropDownItems, bg, fg);
            }
        }
    }

    private sealed class CleanTrayRenderer : Forms.ToolStripProfessionalRenderer
    {
        private readonly System.Drawing.Color _arrowColor;

        public CleanTrayRenderer(CleanTrayColorTable table) : base(table)
        {
            RoundedEdges = false;
            _arrowColor = table.IsDark
                ? System.Drawing.Color.FromArgb(0x9C, 0xA3, 0xAF)
                : System.Drawing.Color.FromArgb(0x6B, 0x72, 0x80);
        }

        protected override void OnRenderArrow(Forms.ToolStripArrowRenderEventArgs e)
        {
            e.ArrowColor = _arrowColor;
            base.OnRenderArrow(e);
        }
    }

    private sealed class CleanTrayColorTable : Forms.ProfessionalColorTable
    {
        private readonly System.Drawing.Color _bg;
        private readonly System.Drawing.Color _border;
        private readonly System.Drawing.Color _hover;

        public bool IsDark { get; }

        public CleanTrayColorTable(System.Drawing.Color bg, System.Drawing.Color border, System.Drawing.Color hover)
        {
            _bg = bg;
            _border = border;
            _hover = hover;
            IsDark = bg.R < 128;
        }

        public override System.Drawing.Color ToolStripDropDownBackground => _bg;
        public override System.Drawing.Color MenuBorder => _border;
        public override System.Drawing.Color MenuItemBorder => _hover;
        public override System.Drawing.Color MenuItemSelected => _hover;
        public override System.Drawing.Color MenuItemSelectedGradientBegin => _hover;
        public override System.Drawing.Color MenuItemSelectedGradientEnd => _hover;
        public override System.Drawing.Color MenuItemPressedGradientBegin => _hover;
        public override System.Drawing.Color MenuItemPressedGradientEnd => _hover;
        public override System.Drawing.Color ImageMarginGradientBegin => _bg;
        public override System.Drawing.Color ImageMarginGradientMiddle => _bg;
        public override System.Drawing.Color ImageMarginGradientEnd => _bg;
        public override System.Drawing.Color SeparatorDark => _border;
        public override System.Drawing.Color SeparatorLight => _bg;
    }

    private static void SetBrush(ResourceDictionary res, string key, byte r, byte g, byte b)
    {
        res[key] = new SolidColorBrush(System.Windows.Media.Color.FromRgb(r, g, b));
    }
}
