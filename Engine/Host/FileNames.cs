using System;
using System.Linq;
using System.Runtime.InteropServices;

namespace Killendar.Services
{
    /// <summary>
    /// How file names compare on this system. Windows takes Work.kcal and work.kcal for one file;
    /// Linux keeps both, so treating them as one there would delete or rename the wrong calendar.
    /// </summary>
    internal static class FileNames
    {
        private static readonly bool CaseMatters = RuntimeInformation.IsOSPlatform(OSPlatform.Linux);

        internal static StringComparison Comparison { get; } =
            CaseMatters ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;

        internal static StringComparer Comparer { get; } =
            CaseMatters ? StringComparer.Ordinal : StringComparer.OrdinalIgnoreCase;

        internal static bool Same(string a, string b) => string.Equals(a, b, Comparison);

        /// <summary>A name without what Windows doesn't take, on every system, so that the file can go to any of them.</summary>
        internal static string Clean(string name) =>
            new string([.. name.Where(c => c >= ' ' && "\\/:*?\"<>|".IndexOf(c) < 0)]).Trim().TrimEnd('.');

        /// <summary>A name made safe for a list that separates its parts with '*' and '|'. Windows
        /// forbids both in a file name, so there every name is written as it is.</summary>
        internal static string ToListEntry(string name) => !CaseMatters ? name
            : name.Replace("%", "%25").Replace("*", "%2A").Replace("|", "%7C");

        internal static string FromListEntry(string entry) => !CaseMatters ? entry
            : entry.Replace("%7C", "|").Replace("%2A", "*").Replace("%25", "%");
    }
}
