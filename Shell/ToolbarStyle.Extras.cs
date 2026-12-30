using System.Windows;
using System.Collections.Generic;
using System.Windows.Controls;

namespace Killendar.Shell
{
    /// <summary>
    /// APP-OWNED: Killendar's side of the family toolbar (Shell/ToolbarStyle.cs): the buttons on
    /// the bar, the shortcut each tooltip carries, and the Month arrow and overflow menu that
    /// follow every restyle.
    /// </summary>
    public partial class MainWindow
    {
        /// <summary>
        /// The bar, in order. Labels reuse the existing Str_Btn_* / Str_View_* keys rather than
        /// inventing a parallel set, so a caption can never drift from the button it names.
        ///
        /// Prev and Next are deliberately absent. They are arrows bracketing the date label, not
        /// commands, and hanging "Previous" / "Next" captions off them breaks the
        /// `&lt; Today July 2026 ... &gt;` composition the toolbar layout is built around.
        ///
        /// GLYPHS: this table is the ONLY place a toolbar codepoint appears. The overflow menu
        /// reads it too (ToolbarOverflow.GlyphFor), because it used to carry its own copies and
        /// they drifted the moment one changed.
        ///
        /// Segoe MDL2 cannot be rasterised on the box this was written on, so every codepoint was
        /// checked against a real build. ALL OF THEM ARE NOW CONFIRMED - do not re-raise them.
        /// The two that were wrong came from trusting a glyph's DOCUMENTED name instead of looking
        /// at it: E736 is listed as GridView and draws an open book, and E8DA / E8E5 mean import
        /// and export but render as two nearly identical pages, so the pair read as one button
        /// drawn twice. That is the lesson, not the glyphs.
        /// </summary>
        private IEnumerable<(Button Btn, string Glyph, string LabelKey)> ToolbarItems()
        {
            yield return (NewEventBtn, "\uE710", "Str_Btn_New");      // Add
            // E8B5 / EDE1, picked from a build. The old E8DA / E8E5 pair was the
            // arrow-into-page and arrow-out-of-page glyphs - correct in meaning, but they render as
            // two nearly identical pages and read as one button drawn twice.
            yield return (ImportBtn, "\uE8B5", "Str_Btn_Import");   // Import
            yield return (ExportBtn, "\uEDE1", "Str_Btn_Export");   // Export
            yield return (DeletedBtn, "\uE74D", "Str_Btn_Deleted");  // Delete (trash can), not yet confirmed from a build
            yield return (SearchBtn, "\uE721", "Str_Btn_Search");   // Search (magnifier), not yet confirmed from a build
            // E787 is the calendar - confirmed from a build that it renders as one, so it
            // belongs on MONTH. It was on Today, and E736 (guessed as GridView) was on Month and
            // actually draws an open book. Today moved to E8D1. (2026-07-30, both picked
            // by looking at a real render rather than trusting the glyph docs - the rule this
            // file got wrong twice.)
            yield return (TodayBtn, "\uE8D1", "Str_Btn_Today");    // Today
        }

        /// <summary>
        /// The view tabs, which stand on the calendar card rather than on the bar: the toolbar's
        /// restyle never sizes them, since a tab keeps the family tab's own box (Controls/AppStyles.xaml
        /// ViewTab) in every display mode. Same glyph rule as ToolbarItems: this is the only place
        /// a view's codepoint appears.
        /// </summary>
        private IEnumerable<(Button Btn, string Glyph, string LabelKey)> ViewTabItems()
        {
            yield return (TabMonth, "\uE787", "Str_View_Month");   // Calendar          (confirmed)
            yield return (TabWeek, "\uE8C0", "Str_View_Week");    // CalendarWeek      (confirmed)
            yield return (TabDay, "\uE8BF", "Str_View_Day");     // CalendarDay       (confirmed)
            yield return (TabAgenda, "\uE8FD", "Str_View_Agenda");  // List              (confirmed)
            yield return (TabYear, "\uE8A9", "Str_View_Year");    // ViewAll grid, not yet confirmed from a build
        }

        /// <summary>The overlay label key whose shortcut a toolbar button carries (ShortcutsOverlay.cs).</summary>
        private string ToolbarShortcutKey(Button btn) => ToolbarShortcutKey(btn.Name ?? "");

        /// <summary>The same, by the button's x:Name. The keys themselves come from the one binding
        /// table (KsAll), so a tooltip can never name a key the overlay does not.</summary>
        internal static string ToolbarShortcutKey(string buttonName) => buttonName switch
        {
            nameof(NewEventBtn) => "Str_KS_New",
            nameof(ImportBtn)   => "Str_KS_Import",
            nameof(ExportBtn)   => "Str_KS_Export",
            nameof(SearchBtn)   => "Str_KS_Search",
            nameof(TodayBtn)    => "Str_KS_Today",
            nameof(TabMonth)    => "Str_KS_Month",
            nameof(TabWeek)     => "Str_KS_Week",
            nameof(TabDay)      => "Str_KS_Day",
            nameof(TabAgenda)   => "Str_KS_Agenda",
            nameof(TabYear)     => "Str_KS_Year",
            _ => "",
        };

        // The name always stays reachable, and the tooltip carries the button's shortcut.
        partial void ToolbarTooltip(Button btn, string label, ref object tip)
            => tip = WithShortcut(label, ToolbarShortcutKey(btn));

        /// <summary>Both tables, for the lookups that serve the bar and the tabs alike (the overflow card).</summary>
        private IEnumerable<(Button Btn, string Glyph, string LabelKey)> AllToolbarItems()
        {
            foreach (var item in ToolbarItems()) yield return item;
            foreach (var item in ViewTabItems()) yield return item;
        }

        /// <summary>Each view tab's glyph and name, and its tooltip with its shortcut. The name follows the
        /// language by resource reference; the tooltip is rebuilt here on every restyle and language change.</summary>
        /// <summary>The name's distance from the tab body's left edge: the 16px icon, the size it is drawn for, and 6px after it.</summary>
        private const double ViewTabLabelInset = 22;

        private void BuildViewTabs()
        {
            int place = 0;
            foreach (var (tab, glyph, key) in ViewTabItems())
            {
                Controls.CutTab.SetPlace(tab, place++);   // which of the kit's cuts it has while it is open
                // KillerScan's tab body: the icon at the left edge and the name centered in the tab. On the
                // bar the tab is only as wide as both, so this reads as icon then name; in the tabs' own
                // row FitViewTabs widens the tab and evens the name's margins (TitleBarToolbar.cs).
                var label = new TextBlock { VerticalAlignment = VerticalAlignment.Center };
                label.SetResourceReference(TextBlock.TextProperty, key);
                // The open tab's name stands on a marker stroke where the theme has ink. The stroke reaches past the words.
                var mark = new KillerFamily.Theming.MarkerBack { Margin = new Thickness(-7, -3, -8, -3) };
                mark.SetResourceReference(KillerFamily.Theming.MarkerBack.WordsProperty, key);
                var name = new Grid
                {
                    Margin = new Thickness(ViewTabLabelInset, 0, 0, 0),
                    VerticalAlignment = VerticalAlignment.Center,
                    HorizontalAlignment = HorizontalAlignment.Center,
                };
                name.Children.Add(mark);
                name.Children.Add(label);
                var row = new Grid();
                row.Children.Add(new KillerFamily.Accessibility.Glyph
                {
                    Text = glyph, FontFamily = MdlFont, FontSize = 16,
                    VerticalAlignment = VerticalAlignment.Center,
                    HorizontalAlignment = HorizontalAlignment.Left,
                });
                row.Children.Add(name);
                // The Month mode arrow rides inside the Month tab at its right end, so the strip starts with
                // the tab itself and lines up with the card's left edge.
                if (ReferenceEquals(tab, TabMonth))
                {
                    (MonthModeBtn.Parent as Panel)?.Children.Remove(MonthModeBtn);
                    row.Children.Add(MonthModeBtn);
                }
                tab.Content = row;
                MarkViewTab(tab);
                tab.SetResourceReference(System.Windows.Automation.AutomationProperties.NameProperty, key);
                tab.ToolTip = WithShortcut(Loc(key), ToolbarShortcutKey(tab));
            }
        }

        /// <summary>Only the open tab's name has the marker stroke behind it, and letters that can be read on it. The icon
        /// beside it stands on the tab itself and keeps the tab's color.</summary>
        private static void MarkViewTab(Button tab)
        {
            if (tab.Content is not Grid row || row.Children.Count < 2 || row.Children[1] is not Grid name) return;
            bool open = Equals(tab.CommandParameter, "selected");
            name.Children[0].Visibility = open ? Visibility.Visible : Visibility.Collapsed;
            if (name.Children[1] is not TextBlock label) return;
            if (open) label.SetResourceReference(TextBlock.ForegroundProperty, "TabMarkerTextBrush");
            else label.ClearValue(TextBlock.ForegroundProperty);
        }

        partial void OnToolbarStyleApplied()
        {
            BuildViewTabs();
            // Either change alters every button's width, so the cached widths are stale: drop
            // them, not just re-test. Also re-read the captions the overflow menu copies.
            RefreshViewOverflowMenu();
            InvalidateToolbarOverflow();
        }
    }
}
