#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using Killendar.Services;

namespace Killendar.Shell
{
    internal enum RailSize { Small, Medium, Large }

    /// <summary>
    /// The icon rail's three sizes, chosen from the rail's right-click menu and saved with the app's settings. Medium is
    /// the family's rail, and the only one a theme or Controls.xaml knows. Small is the rail before it grew.
    /// <para>In an app: call Init() once the theme is loaded, before the window is built, and put Tiles(Loc) on the rail's
    /// card. The style RailButton follows by itself. A text glyph such as the "?" takes its FontSize from
    /// RailTextGlyphSize, and the rail's column takes RailColumnWidth, or RailSizes.Width in code, again on Changed. What
    /// the app saves or measures with the rail in it has to count with that width too.</para>
    /// </summary>
    internal static class RailSizes
    {
        private const string SettingKey = "RailSize";
        /// <summary>What the rail is wider than its buttons. 98SE's is not, which its RailColumnWidth says.</summary>
        private const double Around = 4;

        private static bool _follows;

        internal static RailSize Current { get; private set; } = RailSize.Medium;

        /// <summary>Another size was chosen, and the resources have it already.</summary>
        internal static event Action? Changed;

        internal static double Button => Current switch { RailSize.Small => 20, RailSize.Large => 36, _ => 28 };
        /// <summary>The rail's width where the app doesn't take it from RailColumnWidth, in the app's own units.</summary>
        internal static double Width => Button + Around;
        private static double Glyph => Current switch { RailSize.Small => 16, RailSize.Large => 28, _ => 20 };
        private static double TextGlyph => Glyph + 2;

        /// <summary>Takes the saved size.</summary>
        internal static void Init()
        {
            Current = ThemeManager.GetSetting(SettingKey) switch { "Small" => RailSize.Small, "Large" => RailSize.Large, _ => RailSize.Medium };
            if (!_follows) ThemeManager.ThemeChanged += Apply;   // the next theme can have another RailColumnWidth
            _follows = true;
            Apply();
        }

        internal static void Choose(RailSize size)
        {
            if (size == Current) return;
            Current = size;
            ThemeManager.SetSetting(SettingKey, size.ToString());
            Apply();
            Changed?.Invoke();
        }

        /// <summary>The three as tiles for the rail's card, the current one marked. loc is the app's own lookup.</summary>
        internal static IEnumerable<KillerFamily.Controls.CardTile> Tiles(Func<string, string> loc) =>
            new[] { (RailSize.Small, "\uE80A"), (RailSize.Medium, "\uE8A9"), (RailSize.Large, "\uF0E2") }.Select(one =>
                new KillerFamily.Controls.CardTile(one.Item2, loc("Str_Rail_" + one.Item1), null, () => Choose(one.Item1)) { Checked = one.Item1 == Current });

        // The app's own resources win over the theme's and those of Controls.xaml, which have Medium's. Without an entry
        // here those show, so Medium is exactly the rail of an app that never asks.
        private static void Apply()
        {
            if (Application.Current is not { } app) return;
            foreach (string key in new[] { "RailButtonSize", "RailGlyphSize", "RailTextGlyphSize", "RailColumnWidth" }) app.Resources.Remove(key);
            if (Current == RailSize.Medium) return;
            double medium = app.TryFindResource("RailColumnWidth") is GridLength theme ? theme.Value : 28 + Around;
            app.Resources["RailButtonSize"] = Button;
            app.Resources["RailGlyphSize"] = Glyph;
            app.Resources["RailTextGlyphSize"] = TextGlyph;
            app.Resources["RailColumnWidth"] = new GridLength(medium - 28 + Button);
        }
    }
}
