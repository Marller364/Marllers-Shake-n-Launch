using System;
using System.Windows;
using System.Windows.Media;

namespace MarllersShakeNLaunch;

// Applied only when the theme changes. A custom accent is adjusted when the chosen
// color would make labels unreadable; the user's original preference stays intact.
internal static class PublicPalette
{
    internal static bool IsHex(string? value)
    {
        if (value is null || value.Length != 7 || value[0] != '#') return false;
        for (int i = 1; i < value.Length; i++)
            if (!Uri.IsHexDigit(value[i])) return false;
        return true;
    }

    internal static bool TryApply(FrameworkElement element, string? theme,
        string? background, string? accent)
    {
        var colors = Create(theme, background, accent);
        if (colors == null) return false;
        var r = element.Resources;
        foreach (var pair in colors) r[pair.Key] = Brush(pair.Value);
        r[SystemColors.WindowBrushKey] = r["Surface"]; r[SystemColors.WindowTextBrushKey] = r["Ink"];
        r[SystemColors.ControlBrushKey] = r["Surface"]; r[SystemColors.ControlTextBrushKey] = r["Ink"];
        return true;
    }

    internal static System.Collections.Generic.IReadOnlyDictionary<string, Color>? Create(
        string? theme, string? background, string? accent)
    {
        Color panel, intent;
        switch (theme)
        {
            case "ocean": panel = Rgb("#13283E"); intent = Rgb("#85CEFA"); break;
            case "sage": panel = Rgb("#EDF3E7"); intent = Rgb("#376348"); break;
            case "custom":
                panel = Rgb(IsHex(background) ? background! : "#13283E");
                intent = Rgb(IsHex(accent) ? accent! : "#85CEFA");
                break;
            default: return null;
        }
        var ink = Contrast(panel, Colors.Black) >= Contrast(panel, Colors.White) ? Colors.Black : Colors.White;
        var surface = Fill(panel, ink, ink, .045);
        var hover = StateFill(panel, intent, ink, .18);
        var selected = StateFill(panel, intent, ink, .30);
        Color[] fills = [panel, surface, hover, selected];
        var muted = Readable(Mix(panel, ink, .68), ink, fills);
        var accentInk = Readable(intent, ink, fills);
        return new System.Collections.Generic.Dictionary<string, Color> {
            ["Panel"] = panel, ["Surface"] = surface, ["Hover"] = hover, ["Selected"] = selected,
            ["Line"] = Mix(panel, ink, .40), ["Ink"] = ink, ["Muted"] = muted, ["Accent"] = accentInk
        };
    }

    private static Color Rgb(string value) => Color.FromRgb(Convert.ToByte(value.Substring(1,2),16),
        Convert.ToByte(value.Substring(3,2),16), Convert.ToByte(value.Substring(5,2),16));

    private static SolidColorBrush Brush(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }

    private static Color Mix(Color a, Color b, double t)
    {
        byte Channel(byte x, byte y) => (byte)Math.Round(x + (y - x) * t);
        return Color.FromRgb(Channel(a.R,b.R),Channel(a.G,b.G),Channel(a.B,b.B));
    }

    private static double Luminance(Color color)
    {
        static double Linear(byte c)
        {
            double v = c / 255d;
            return v <= .04045 ? v / 12.92 : Math.Pow((v + .055) / 1.055, 2.4);
        }
        return .2126 * Linear(color.R) + .7152 * Linear(color.G) + .0722 * Linear(color.B);
    }

    private static double Contrast(Color a, Color b)
    {
        double x = Luminance(a), y = Luminance(b);
        return (Math.Max(x,y) + .05) / (Math.Min(x,y) + .05);
    }

    private static Color Fill(Color panel, Color tint, Color ink, double amount)
    {
        for (int step = 16; step > 0; step--)
        {
            var candidate = Mix(panel, tint, amount * step / 16);
            if (Contrast(candidate, ink) >= 4.5) return candidate;
        }
        return panel;
    }

    private static Color StateFill(Color panel, Color tint, Color ink, double amount)
    {
        Color color = Fill(panel, tint, ink, amount);
        if (Contrast(color, panel) >= 1.15) return color;
        // If background and accent match, fall back to a neutral shade.
        // Test both directions: mid-gray colors can be close to the text AA threshold.
        Color dark = Fill(panel, Colors.Black, ink, amount);
        Color light = Fill(panel, Colors.White, ink, amount);
        return Contrast(dark, panel) >= Contrast(light, panel) ? dark : light;
    }

    private static Color Readable(Color preferred, Color ink, Color[] backgrounds)
    {
        for (int step = 0; step <= 32; step++)
        {
            Color candidate = Mix(preferred, ink, step / 32d);
            bool good = true;
            foreach (Color fill in backgrounds)
                if (Contrast(candidate, fill) < 4.5) { good = false; break; }
            if (good) return candidate;
        }
        return ink;
    }
}

