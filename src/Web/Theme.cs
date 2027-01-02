using System.Text;
using System.Text.RegularExpressions;

namespace HealthDataCollector.Web;

/// <summary>Eigene Farben der Oberfläche, getrennt für hell und dunkel. Was fehlt, behält die Farbe aus app.css.</summary>
public sealed class ThemeOptions
{
    public IDictionary<string, string> Light { get; } = new Dictionary<string, string>();

    public IDictionary<string, string> Dark { get; } = new Dictionary<string, string>();
}

internal static partial class Theme
{
    /// <summary>Name in den Einstellungen und Variable in app.css.</summary>
    private static readonly Dictionary<string, string> Variables = new(StringComparer.OrdinalIgnoreCase)
    {
        ["background"] = "--background",
        ["panel"] = "--panel",
        ["text"] = "--text",
        ["muted"] = "--muted",
        ["border"] = "--border",
        ["accent"] = "--accent",
        ["button"] = "--button",
        ["buttonText"] = "--button-text",
        ["danger"] = "--danger",
        ["line"] = "--line",
        ["secondLine"] = "--second-line",
        ["grid"] = "--grid",
        ["deep"] = "--deep",
        ["light"] = "--light",
        ["rem"] = "--rem",
        ["awake"] = "--awake",
        ["asleep"] = "--asleep",
        ["limitHigh"] = "--limit-high",
        ["limitLow"] = "--limit-low",
        ["warning"] = "--warning",
        ["irregularRhythm"] = "--irregular-rhythm",
        ["zone1"] = "--zone-1",
        ["zone2"] = "--zone-2",
        ["zone3"] = "--zone-3",
        ["zone4"] = "--zone-4",
        ["zone5"] = "--zone-5",
    };

    /// <summary>Die Anmeldeseite braucht die Farben schon vor der Anmeldung.</summary>
    public static void MapTheme(this IEndpointRouteBuilder app, CollectorOptions options)
    {
        var css = CreateCss(options.Theme);
        app.MapGet("/theme.css", () => Results.Text(css, "text/css", Encoding.UTF8)).AllowAnonymous();
    }

    /// <exception cref="InvalidOperationException">Ein Name oder eine Farbe ist falsch geschrieben.</exception>
    internal static string CreateCss(ThemeOptions theme) => CreateBlock("light", theme.Light) + CreateBlock("dark", theme.Dark);

    private static string CreateBlock(string scheme, IDictionary<string, string> colors)
    {
        var values = new Dictionary<string, string>();
        foreach (var (name, color) in colors)
        {
            if (!Variables.TryGetValue(name, out var variable))
            {
                throw new InvalidOperationException($"Collector:Theme kennt „{name}“ nicht. Möglich sind: {string.Join(", ", Variables.Keys)}.");
            }

            if (!HexColor().IsMatch(color ?? ""))
            {
                throw new InvalidOperationException($"Collector:Theme: „{name}“ braucht eine Farbe wie #0f766e.");
            }

            values[variable] = color!;
        }

        if (values.TryGetValue("--accent", out var accent))
        {
            values.TryAdd("--line", accent);
            values.TryAdd("--button", accent);
        }

        if (values.TryGetValue("--line", out var line))
        {
            // Die Spanne zwischen Minimum und Maximum hat die Farbe der Linie mit 20 % Deckkraft.
            values["--band"] = line + "33";
        }

        return values.Count == 0
            ? ""
            : $"@media (prefers-color-scheme: {scheme}) {{ :root {{ {string.Join(" ", values.Select(v => $"{v.Key}: {v.Value};"))} }} }}\n";
    }

    [GeneratedRegex(@"^#[0-9A-Fa-f]{6}\z")]
    private static partial Regex HexColor();
}
