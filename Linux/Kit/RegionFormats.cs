using System.Globalization;

namespace KillerFamily.Localization;

/// <summary>
/// The formats somebody picked for their region, apart from the desktop's language: a German region on an English desktop
/// has a 24-hour clock, weeks from Monday and 24.12.2026. GNOME and KDE hand them over in LC_TIME. .NET takes the language's
/// own instead, so without this such a person gets AM and PM. On Windows it's the region from Settings by itself.
/// <see cref="Apply"/> runs once at the start, before anything asks for a date's format.
/// </summary>
public static class RegionFormats
{
    /// <summary>Only the formats change. The language of the interface comes from CurrentUICulture, which stays.</summary>
    public static void Apply()
    {
        if (From(Environment.GetEnvironmentVariable) is not { } region) return;
        CultureInfo.CurrentCulture = region;
        CultureInfo.DefaultThreadCurrentCulture = region;
    }

    /// <summary>The region the variables name, or null when they name none that .NET knows, and then its own choice stays.</summary>
    internal static CultureInfo? From(Func<string, string?> variable)
    {
        // The order the C library goes by. An empty one counts as missing.
        string? set = new[] { "LC_ALL", "LC_TIME", "LANG" }.Select(variable).FirstOrDefault(value => !string.IsNullOrEmpty(value));
        if (set == null) return null;
        // language_REGION.encoding@modifier, such as de_DE.UTF-8 or sr_RS.UTF-8@latin. C and POSIX name no region.
        string[] parts = set.Split('@', 2);
        string name = parts[0].Split('.')[0];
        if (name is "" or "C" or "POSIX") return null;
        string[] tag = name.Split('_', 2);
        string? script = parts.Length < 2 ? null : parts[1].ToLowerInvariant() switch { "latin" => "Latn", "cyrillic" => "Cyrl", "devanagari" => "Deva", _ => null };
        try { return CultureInfo.GetCultureInfo(string.Join('-', new[] { tag[0], script, tag.Length > 1 ? tag[1] : null }.OfType<string>()), predefinedOnly: true); }
        catch (CultureNotFoundException) { return null; }
    }
}
