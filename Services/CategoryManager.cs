using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;

namespace Killendar.Services
{
    /// <summary>
    /// Paints the open Killendar's categories. The names and colors themselves are
    /// CategoryDefinitions in Killendar.Engine; this turns "Work" into a brush for a view.
    ///
    /// The brushes built here are deliberately literal SolidColorBrushes rather than
    /// SetResourceReference bindings, which is the opposite of the rule in CalendarChrome. That
    /// rule exists so THEME colors follow a theme switch; a category color is user data and must
    /// not change when the palette does.
    ///
    /// The one refinement to that rule (2026-07-31): in Bruised, where the panes have the accent's hue, a
    /// SEEDED tag color of that hue drowns in it - the green tag vanished into the green
    /// pane. The stored color still never changes; the DISPLAYED color swaps to a same-family
    /// neighbor while that accent is up. Same pattern and the same replacement hexes as
    /// KillerScan's per-theme device-type overrides. Only the seeded hexes are mapped: a custom
    /// color is the user's exact pick and stays exact.
    /// </summary>
    internal static class CategoryManager
    {
        // Keyed by stored color, not by name: an edit that points a category at another color
        // simply looks up another brush, so nothing here goes stale when the store reloads.
        private static readonly Dictionary<string, SolidColorBrush> _brushes =
            new(StringComparer.OrdinalIgnoreCase);

        /// <summary>Frozen brush for a category name. Frozen because the same brush is handed to
        /// every chip in every view and never mutated.</summary>
        internal static SolidColorBrush BrushOf(string name)
        {
            string hex = CategoryDefinitions.HexOf(name);
            if (_brushes.TryGetValue(hex, out var cached)) return cached;
            var brush = new SolidColorBrush(ColorOf(name));
            brush.Freeze();
            _brushes[hex] = brush;
            return brush;
        }

        internal static Color ColorOf(string name) =>
            GuardAgainstPane(ParseHex(Displayed(CategoryDefinitions.HexOf(name))));

        /// <summary>98SE uses a white client area. If a stored category is effectively the same
        /// color, tint only its displayed brush toward the active accent so the appointment does
        /// not vanish; the database value remains untouched.</summary>
        private static Color GuardAgainstPane(Color color)
        {
            if (ThemeManager.Current != Theme.SE98) return color;
            if (Controls.GrainTexture.PlainColor(Application.Current.TryFindResource("PaneBrush")) is not Color bg)
                return color;
            int distance = Math.Abs(color.R - bg.R) + Math.Abs(color.G - bg.G) + Math.Abs(color.B - bg.B);
            if (distance >= 54) return color;
            if (Application.Current.TryFindResource("PrimaryBrush") is not SolidColorBrush accent)
                return Color.FromRgb(0xD9, 0xD9, 0xD9);
            Color a = accent.Color;
            return Color.FromRgb(
                (byte)(bg.R * 0.76 + a.R * 0.24),
                (byte)(bg.G * 0.76 + a.G * 0.24),
                (byte)(bg.B * 0.76 + a.B * 0.24));
        }

        // ── Theme-aware display (see the header) ────────────────────────────────
        // Salmon on red, lime on green and pale blue on blue are KillerScan's picks, proven on the same panes. Apricot on
        // orange and lilac on purple do the same there. Yellow is bright enough on its own pane, and no seeded tag is teal or
        // magenta. The neutral themes need no map: their surfaces are gray.
        private static readonly Dictionary<Accent, (string From, string To)> OnBruised = new()
        {
            [Accent.Red]    = ("#DD504B", "#F08A5A"),
            [Accent.Orange] = ("#E8962C", "#FFC07A"),
            [Accent.Green]  = ("#1EA54C", "#7BE06A"),
            [Accent.Blue]   = ("#50AEE8", "#8FC4FF"),
            [Accent.Purple] = ("#B982E3", "#D9B8F7"),
        };

        private static string Displayed(string hex) =>
            ThemeManager.Current == Theme.Bruised && OnBruised.TryGetValue(ThemeManager.AccentChoiceFor(Theme.Bruised), out var swap)
            && string.Equals(hex, swap.From, StringComparison.OrdinalIgnoreCase) ? swap.To : hex;

        /// <summary>Theme switched: the display overrides just changed, so cached brushes are
        /// stale. The caller repaints the views afterwards (CalendarHost owns that order).</summary>
        internal static void OnThemeChanged() => _brushes.Clear();

        /// <summary>A malformed hex must not throw mid-render - a hand-edited database or a
        /// future format change lands here, and a gray chip is a better outcome than a crash.</summary>
        internal static Color ParseHex(string hex)
        {
            try { return (Color)ColorConverter.ConvertFromString(hex); }
            catch { return Color.FromRgb(0x9A, 0x9A, 0x9A); }
        }

        private static double Luminance(Color c) =>
            (0.299 * c.R + 0.587 * c.G + 0.114 * c.B) / 255.0;

        /// <summary>Black on a pale category, white on a dark one, so the title reads on both.
        /// 0.55 is KillerNotes' threshold, kept identical so the two apps agree on borderline
        /// colors like the seeded yellow.</summary>
        internal static Brush ForegroundFor(Color c) =>
            Luminance(c) > 0.55 ? Brushes.Black : Brushes.White;

        /// <summary>Black or white, whichever reads better on a cut appointment. One of the two always has a contrast
        /// of 4.5 or more.</summary>
        internal static Brush ReadableOn(Color c) =>
            ColorContrast.Contrast(Colors.Black, c) >= ColorContrast.Contrast(Colors.White, c) ? Brushes.Black : Brushes.White;
    }
}
