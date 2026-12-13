using System;

namespace Killendar.Services
{
    /// <summary>
    /// String lookup for engine code. The host owns the translations and plugs its lookup in here.
    /// A missing string, or a host without any, shows the key itself, so a gap is visible instead
    /// of blank.
    /// </summary>
    internal static class UiText
    {
        /// <summary>The host's translations: the text for a Str_ key, or null when it has none.</summary>
        internal static Func<string, string?> Lookup { get; set; } = _ => null;

        internal static string Loc(string key) => Lookup(key) ?? key;
    }
}
