using System;
using System.Globalization;

namespace MarllersShakeNLaunch;

internal static partial class I18n
{
    internal static readonly string[] Codes = ["ja", "en", "zh-Hans", "zh-Hant"];
    internal static string Code { get; private set; } = Normalize(CultureInfo.CurrentUICulture.Name) ?? "en";

    internal static string? Normalize(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        var c = value.Trim().ToLowerInvariant();
        if (c == "ja" || c.StartsWith("ja-", StringComparison.Ordinal)) return "ja";
        if (c == "en" || c.StartsWith("en-", StringComparison.Ordinal)) return "en";
        if (c == "zh-hant" || c.StartsWith("zh-hant-", StringComparison.Ordinal) || c is "zh-tw" or "zh-hk" or "zh-mo") return "zh-Hant";
        if (c == "zh" || c.StartsWith("zh-", StringComparison.Ordinal)) return "zh-Hans";
        return null;
    }
    internal static void Set(string? choice) => Code = Normalize(choice) ?? Normalize(CultureInfo.CurrentUICulture.Name) ?? "en";
    internal static string Label(string code) => VFor(code, "日本語", "English", "简体中文", "繁體中文");
    internal static string VFor(string? code, string ja, string en, string hans, string hant)
        => Normalize(code) switch { "ja" => ja, "zh-Hans" => hans, "zh-Hant" => hant, _ => en };
    internal static string V(string ja, string en, string hans, string hant) => VFor(Code, ja, en, hans, hant);
    internal static string F(string ja, params object[] args) => string.Format(CultureInfo.CurrentCulture, T(ja), args);
    internal static string T(string ja)
        => Code == "ja" || !Catalog.TryGetValue(ja, out var t) ? ja : V(ja, t.En, t.Hans, t.Hant);
}

internal static class Presets
{
    private static readonly (int Travel, int Reversals, int Time)[] Values = [(20, 1, 1200), (30, 2, 1000), (45, 2, 800)];
    internal static int Match(Settings s) => Array.IndexOf(Values, (s.Travel, s.Reversals, s.GestureTime));
    internal static void Apply(Settings s, int id)
    {
        if (id >= 0 && id < Values.Length) (s.Travel, s.Reversals, s.GestureTime) = Values[id];
    }
}
