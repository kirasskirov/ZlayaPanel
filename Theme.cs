using System.Globalization;
using System.Windows;
using System.Windows.Media;

namespace ZlayaPanel;

/// <summary>Набор цветов, подобранный по одному акценту.</summary>
public sealed record Theme(
    Color Bg, Color Panel, Color Surface, Color Line,
    Color Text, Color Muted, Color Accent, Color OnAccent, bool Light);

public static class ColorUtil
{
    public static Color Parse(string? hex, Color fallback)
    {
        if (string.IsNullOrWhiteSpace(hex)) return fallback;
        hex = hex.Trim().TrimStart('#');
        if (hex.Length != 6 || !int.TryParse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out int v))
            return fallback;
        return Color.FromRgb((byte)(v >> 16), (byte)(v >> 8), (byte)v);
    }

    public static string ToHex(Color c) => $"#{c.R:X2}{c.G:X2}{c.B:X2}";

    public static Color WithAlpha(Color c, double alpha) =>
        Color.FromArgb((byte)Math.Round(Math.Clamp(alpha, 0, 1) * 255), c.R, c.G, c.B);

    public static Color Mix(Color a, Color b, double t) => Color.FromRgb(
        (byte)Math.Round(a.R + (b.R - a.R) * t),
        (byte)Math.Round(a.G + (b.G - a.G) * t),
        (byte)Math.Round(a.B + (b.B - a.B) * t));

    public static (double h, double s, double v) ToHsv(Color c)
    {
        double r = c.R / 255.0, g = c.G / 255.0, b = c.B / 255.0;
        double max = Math.Max(r, Math.Max(g, b));
        double min = Math.Min(r, Math.Min(g, b));
        double d = max - min;
        double h = 0;
        if (d > 0)
        {
            if (max == r) h = 60 * (((g - b) / d) % 6);
            else if (max == g) h = 60 * ((b - r) / d + 2);
            else h = 60 * ((r - g) / d + 4);
        }
        if (h < 0) h += 360;
        double s = max == 0 ? 0 : d / max;
        return (h, s, max);
    }

    public static Color FromHsv(double h, double s, double v)
    {
        h = ((h % 360) + 360) % 360;
        s = Math.Clamp(s, 0, 1);
        v = Math.Clamp(v, 0, 1);
        double c = v * s;
        double x = c * (1 - Math.Abs((h / 60) % 2 - 1));
        double m = v - c;
        double r, g, b;
        if (h < 60) { r = c; g = x; b = 0; }
        else if (h < 120) { r = x; g = c; b = 0; }
        else if (h < 180) { r = 0; g = c; b = x; }
        else if (h < 240) { r = 0; g = x; b = c; }
        else if (h < 300) { r = x; g = 0; b = c; }
        else { r = c; g = 0; b = x; }
        return Color.FromRgb(
            (byte)Math.Round((r + m) * 255),
            (byte)Math.Round((g + m) * 255),
            (byte)Math.Round((b + m) * 255));
    }

    private static double Lin(byte v)
    {
        double c = v / 255.0;
        return c <= 0.03928 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);
    }

    public static double Luminance(Color c) => 0.2126 * Lin(c.R) + 0.7152 * Lin(c.G) + 0.0722 * Lin(c.B);

    public static double Contrast(Color a, Color b)
    {
        double l1 = Luminance(a), l2 = Luminance(b);
        if (l1 < l2) { double t = l1; l1 = l2; l2 = t; }
        return (l1 + 0.05) / (l2 + 0.05);
    }

    /// <summary>Подправляет цвет, чтобы он читался на фоне (контраст не ниже min).</summary>
    public static Color EnsureContrast(Color fg, Color bg, double min)
    {
        if (Contrast(fg, bg) >= min) return fg;
        var (h, s, v) = ToHsv(fg);
        bool bgDark = Luminance(bg) < 0.4;
        for (int i = 0; i < 80; i++)
        {
            if (bgDark)
            {
                if (v < 1) v = Math.Min(1, v + 0.02);
                else s = Math.Max(0, s - 0.02);
            }
            else
            {
                v = Math.Max(0, v - 0.02);
            }
            var c = FromHsv(h, s, v);
            if (Contrast(c, bg) >= min) return c;
        }
        return FromHsv(h, s, v);
    }
}

public static class ThemeBuilder
{
    /// <summary>Из одного акцента строит фон, поверхности, линии и текст с хорошим контрастом.</summary>
    public static Theme Build(Color accent, bool light)
    {
        var (h, s, _) = ColorUtil.ToHsv(accent);
        double ts = Math.Min(0.45, s * 0.5);
        Color bg, panel, surface, line, text, muted;

        if (!light)
        {
            bg = ColorUtil.FromHsv(h, ts, 0.06);
            panel = ColorUtil.FromHsv(h, ts * 0.9, 0.085);
            surface = ColorUtil.FromHsv(h, ts * 0.85, 0.115);
            line = ColorUtil.FromHsv(h, ts * 0.6, 0.21);
            text = ColorUtil.FromHsv(h, Math.Min(ts, 0.06), 0.95);
            muted = ColorUtil.FromHsv(h, Math.Min(ts, 0.12), 0.68);
        }
        else
        {
            bg = ColorUtil.FromHsv(h, ts * 0.2, 0.97);
            panel = ColorUtil.FromHsv(h, ts * 0.25, 0.93);
            surface = ColorUtil.FromHsv(h, ts * 0.1, 1.0);
            line = ColorUtil.FromHsv(h, ts * 0.3, 0.84);
            text = ColorUtil.FromHsv(h, Math.Min(ts, 0.3), 0.14);
            muted = ColorUtil.FromHsv(h, Math.Min(ts, 0.25), 0.38);
        }

        var acc = ColorUtil.EnsureContrast(accent, bg, 3.5);
        var dark = Color.FromRgb(0x14, 0x0A, 0x0A);
        var onAcc = ColorUtil.Contrast(dark, acc) >= ColorUtil.Contrast(Colors.White, acc) ? dark : Colors.White;
        return new Theme(bg, panel, surface, line, text, muted, acc, onAcc, light);
    }
}

public static class ThemeService
{
    public static readonly Color BrandAccent = Color.FromRgb(0xFF, 0x5A, 0x4E);

    public static Color Accent(AppConfig c, StylePreset p, bool paint)
    {
        var def = ColorUtil.Parse(p.DefaultAccent, BrandAccent);
        return paint && !string.IsNullOrEmpty(c.CustomAccent) ? ColorUtil.Parse(c.CustomAccent, def) : def;
    }

    public static Theme PanelTheme(AppConfig c, StylePreset p) => ThemeBuilder.Build(Accent(c, p, c.PaintPanel), p.Light);

    public static Theme DockTheme(AppConfig c, StylePreset p) => ThemeBuilder.Build(Accent(c, p, c.PaintDock), p.Light);

    /// <summary>Интерфейс программы всегда тёмный; цвет — свой, если включено «Интерфейс».</summary>
    public static Theme UiTheme(AppConfig c)
    {
        var accent = c.PaintUi && !string.IsNullOrEmpty(c.CustomAccent)
            ? ColorUtil.Parse(c.CustomAccent, BrandAccent)
            : BrandAccent;
        return ThemeBuilder.Build(accent, false);
    }
}

public static class ThemeApplier
{
    /// <summary>Заменяет кисти в ресурсах приложения; все окна обновляются сразу.</summary>
    public static void Apply(Theme t) => Apply(t, Application.Current.Resources);

    /// <summary>То же для словаря ресурсов отдельного окна (у «Пуска», звука и предпросмотра своя тема).</summary>
    public static void Apply(Theme t, ResourceDictionary r)
    {

        void Set(object key, Color c)
        {
            var b = new SolidColorBrush(c);
            b.Freeze();
            r[key] = b;
        }

        Set("BgBrush", t.Bg);
        Set("PanelBrush", t.Panel);
        Set("CardBrush", t.Surface);
        Set("LineBrush", t.Line);
        Set("TextBrush", t.Text);
        Set("MutedBrush", t.Muted);
        Set("AccentBrush", t.Accent);
        Set("OnAccentBrush", t.OnAccent);
        r["AccentColor"] = t.Accent;

        Set(SystemColors.WindowBrushKey, t.Surface);
        Set(SystemColors.WindowTextBrushKey, t.Text);
        Set(SystemColors.ControlBrushKey, ColorUtil.Mix(t.Surface, t.Line, 0.4));
        Set(SystemColors.ControlLightBrushKey, t.Line);
        Set(SystemColors.ControlDarkBrushKey, t.Bg);
        Set(SystemColors.ControlTextBrushKey, t.Text);
        Set(SystemColors.HighlightBrushKey, t.Accent);
        Set(SystemColors.HighlightTextBrushKey, t.OnAccent);
        Set(SystemColors.GrayTextBrushKey, t.Muted);
        Set(SystemColors.MenuBrushKey, t.Surface);
        Set(SystemColors.MenuTextBrushKey, t.Text);
        Set(SystemColors.InfoBrushKey, t.Surface);
        Set(SystemColors.InfoTextBrushKey, t.Text);
    }
}
