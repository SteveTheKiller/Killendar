using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using KillerFamily.Controls;

// ============================================================
// TOOLBAR OVERFLOW
//
// The toolbar is a 3-column Grid - actions/prev/Today/period on the left, the next arrow riding
// the flexible middle, the four view buttons pinned right - and nothing in it used to shed when
// the row got narrow. Open the appointment panel on anything but a wide window and the buttons
// ran off the right edge, cut in half; narrower still and the period label itself was sliced,
// which is the one thing that says WHERE YOU ARE. (2026-07-30)
//
// So the bar sheds, in a fixed order, into one "..." menu. What is shed is always reachable -
// nothing is ever merely hidden.
//
// SHED ORDER (first to go, last to go), Steve's order (2026-10-21):
//   1. Export .ics
//   2. Import .ics
//   3. Recently deleted
//   4. Search
//   5. the four view buttons drop their words and keep their icons
//   6. the four view buttons themselves
//   7. Today                   - the arrows still navigate without it
//   8. New                     - the primary action, so it holds on longest
// Prev, Next and the period label NEVER shed, and the date is never trimmed while anything is
// left to shed: the room it needs is its whole text, not a minimum. It is the answer to "where
// am I", and a calendar that cuts it to "Wednesday, October..." has shed the wrong thing.
//
// ------------------------------------------------------------
// THE RULE THIS FILE EXISTS TO OBEY: never call Measure() from a layout event.
//
// The first version called Measure(infinity) inside the SizeChanged handler. That starts a layout
// pass from inside a layout pass: WPF re-measures with the real constraint straight afterwards,
// which raises SizeChanged again, which measures again. The toolbar flickered continuously and the
// loop pinned the UI thread, which made every other interaction feel laggy - the whole bar
// blinked on and off continuously. (2026-07-30)
//
// Nothing here measures. It reads ActualWidth - a value layout has already computed - caches each
// item's width from a frame where that item was visible, and runs dispatched at Loaded priority,
// coalesced behind a flag.
// ============================================================
namespace Killendar.Shell
{
    public partial class MainWindow
    {
        private bool _overflowUpdateQueued;

        /// <summary>Room to leave for the next arrow, which has its own Auto column and belongs to
        /// no shed group, plus a little breathing space.</summary>
        private const double NextArrowAllowance = 60;

        /// <summary>
        /// The width the date needs to show in full, from its text and font - never from layout,
        /// which only reports the trimmed width (see the rule above). The label lives in the star
        /// column and trims rather than pushing anything off, so its whole width is booked here or
        /// the bar keeps its buttons and cuts the date instead.
        /// </summary>
        private double PeriodFullWidth()
        {
            var text = PeriodLabel.Text ?? "";
            if (text.Length == 0) return 0;
            var formatted = new System.Windows.Media.FormattedText(text, System.Globalization.CultureInfo.CurrentUICulture,
                PeriodLabel.FlowDirection, new System.Windows.Media.Typeface(PeriodLabel.FontFamily, PeriodLabel.FontStyle,
                    PeriodLabel.FontWeight, PeriodLabel.FontStretch), PeriodLabel.FontSize, PeriodLabel.Foreground,
                System.Windows.Media.VisualTreeHelper.GetDpi(PeriodLabel).PixelsPerDip);
            // + the label's 12/6 margins and a few pixels for the bevel.
            return formatted.WidthIncludingTrailingWhitespace + 18 + 4;
        }

        /// <summary>
        /// Dead band around each switch point. Shedding an item frees exactly its width, which
        /// immediately satisfies the "does it fit" test and brings it straight back. Without a gap
        /// between the hide threshold and the show threshold the bar flips every frame.
        /// </summary>
        private const double OverflowHysteresis = 24;

        /// <summary>Width the "..." button occupies once anything has been shed into it.</summary>
        private const double OverflowButtonWidth = 32;

        /// <summary>One shed-able item, in shed order.</summary>
        private sealed class ShedItem
        {
            public FrameworkElement Element = null!;
            public double Width;                 // cached from a frame where it was visible
            public bool Shed;
            public Func<IEnumerable<CardTile>> Tiles = null!;    // what it contributes to the "..." card
            /// <summary>Set on the step that only drops the view buttons' words: shedding it
            /// rebuilds them icon-only instead of hiding anything, and puts nothing in "...".</summary>
            public bool WordsOnly;
        }

        /// <summary>True while the view buttons are showing icons only to make room.</summary>
        private bool _viewWordsShed;

        private List<ShedItem> _shed = null!;

        /// <summary>Wire the fit test. Called once from the ctor, after InitToolbarStyle.</summary>
        private void InitToolbarOverflow()
        {
            // Declaration order IS shed order - see the header.
            _shed =
            [
                // No glyph literals here. One() looks the glyph up in ToolbarStyle.cs's
                // ToolbarItems() - the same table that draws the button - so a codepoint can only
                // ever be changed in one place. Hardcoding them here meant that moving Today's
                // glyph left the overflow menu still drawing the old one. (2026-07-30)
                new ShedItem { Element = ExportBtn,    Tiles = () => One(ExportBtn,   ExportBtn_Click) },
                new ShedItem { Element = ImportBtn,    Tiles = () => One(ImportBtn,   ImportBtn_Click) },
                new ShedItem { Element = DeletedBtn,   Tiles = () => One(DeletedBtn,  DeletedBtn_Click) },
                new ShedItem { Element = SearchBtn,    Tiles = () => One(SearchBtn,   SearchBtn_Click) },
                new ShedItem { Element = ViewTabs,     Tiles = () => [], WordsOnly = true },
                new ShedItem { Element = ViewTabs,     Tiles = ViewTiles },
                new ShedItem { Element = TodayBtn,     Tiles = () => One(TodayBtn,    TodayBtn_Click) },
                new ShedItem { Element = NewEventBtn,  Tiles = () => One(NewEventBtn, NewEventBtn_Click) },
            ];
            // A new date can be longer than the old one ("Wednesday, October 21" after "October").
            System.ComponentModel.DependencyPropertyDescriptor
                .FromProperty(TextBlock.TextProperty, typeof(TextBlock))
                .AddValueChanged(PeriodLabel, (_, _) => QueueToolbarOverflowUpdate());

            RebuildOverflowMenu();
            // SizeChanged covers the panel opening, the window resizing and a display-mode switch,
            // which is every case that can change the fit. The handler only QUEUES work.
            ToolbarGrid.SizeChanged += (_, _) => QueueToolbarOverflowUpdate();
        }

        private void ViewOverflowBtn_Click(object sender, RoutedEventArgs e)
        {
            RebuildOverflowMenu();
            // The "..." button is at the window's right end; open leftward so the menu stays
            // inside the window.
            Controls.FlyoutPlacement.AttachBelowRight(ViewOverflowMenu, ViewOverflowBtn);
            ViewOverflowMenu.IsOpen = true;
        }

        /// <summary>Schedule one fit test after the current layout pass. Coalesced: a resize drag
        /// raises SizeChanged dozens of times a second and this runs at most once per frame.</summary>
        private void QueueToolbarOverflowUpdate()
        {
            if (_overflowUpdateQueued) return;
            _overflowUpdateQueued = true;
            Dispatcher.BeginInvoke(new Action(() =>
            {
                _overflowUpdateQueued = false;
                UpdateToolbarOverflow();
            }), DispatcherPriority.Loaded);
        }

        /// <summary>
        /// Shed items until the bar fits, or bring them back while there is room, from already
        /// computed widths only.
        /// </summary>
        private void UpdateToolbarOverflow()
        {
            if (ToolbarGrid == null || _shed == null || ViewOverflowBtn == null) return;

            double available = ToolbarGrid.ActualWidth;
            if (available <= 0) return;

            // Cache each visible item's width. A collapsed element reports 0, so only ever record
            // from a frame where it is actually showing.
            foreach (var s in _shed)
                if (!s.Shed && !s.WordsOnly && s.Element.ActualWidth > 0) s.Width = s.Element.ActualWidth;
            // What dropping the words saves: the view buttons as they are, less four icon-only
            // boxes. Only measurable while the words are showing.
            var words = _shed.Find(x => x.WordsOnly);
            if (words != null && !words.Shed && !_viewWordsShed)
                words.Width = Math.Max(0, ViewTabWordsWidth());

            // The part that never sheds: whatever the left group still holds beyond the shed items.
            double fixedPart = ToolbarLeft.ActualWidth;
            foreach (var s in _shed)
                if (!s.Shed && s.Element != ViewTabs) fixedPart -= s.Width;
            if (fixedPart < 0) fixedPart = 0;

            bool anyUncached = false;
            foreach (var s in _shed) if (s.Width <= 0 && !s.WordsOnly) anyUncached = true;   // no words to drop is a real 0
            if (anyUncached && !AnyShed()) return;   // wait for a frame with real numbers

            // + PeriodMinWidth: the date label is no longer inside ToolbarLeft, it has its own
            // flexible column, so its floor has to be booked here or the bar never sheds and the
            // label just trims away instead.
            double needed = fixedPart + NextArrowAllowance + PeriodFullWidth();
            foreach (var s in _shed) if (!s.Shed) needed += s.Width;
            // The view buttons' own width already includes their words, so the words step counts
            // only once: take it back out of the sum and let it stand for the difference.
            if (words != null && !words.Shed) needed -= words.Width;
            // The "..." button itself takes room the moment anything sheds, and it lives in the
            // right-hand column where it competes with the same space. Count it or the first shed
            // frees slightly less than it appears to.
            if (AnyShed()) needed += OverflowButtonWidth;

            bool changed = false;

            // Too wide: shed in declaration order until it fits.
            foreach (var s in _shed)
            {
                if (needed <= available) break;
                if (s.Shed) continue;
                s.Shed = true;
                if (s.WordsOnly) SetViewWords(false, s);
                else s.Element.Visibility = Visibility.Collapsed;
                needed -= s.Width;
                changed = true;
            }

            // Room to spare: bring back in REVERSE order, so the last thing shed is the first thing
            // restored. Hysteresis on the way back, or an item returns into the exact width it just
            // freed and the bar oscillates.
            for (int i = _shed.Count - 1; i >= 0; i--)
            {
                var s = _shed[i];
                if (!s.Shed || s.Width <= 0) continue;
                if (needed + s.Width + OverflowHysteresis > available) break;
                s.Shed = false;
                if (s.WordsOnly) SetViewWords(true, s);
                else s.Element.Visibility = Visibility.Visible;
                needed += s.Width;
                changed = true;
            }

            if (!changed) return;

            UpdateToolbarDividers();
            ViewOverflowBtn.Visibility = AnyShed() ? Visibility.Visible : Visibility.Collapsed;
            RebuildOverflowMenu();
        }

        /// <summary>Which of the two dividers show: one stands between New and the file buttons,
        /// the other before the arrows. A divider only separates two groups that are showing, so
        /// once the file buttons shed their dividers do not pile up beside New.</summary>
        internal static (bool AfterNew, bool BeforeNav) ToolbarDividers(bool newShown, bool fileShown)
            => (newShown && fileShown, newShown || fileShown);

        private void UpdateToolbarDividers()
        {
            bool fileShown = false;
            foreach (var b in new[] { ImportBtn, ExportBtn, DeletedBtn, SearchBtn })
                if (b.Visibility == Visibility.Visible) fileShown = true;
            var (afterNew, beforeNav) = ToolbarDividers(NewEventBtn.Visibility == Visibility.Visible, fileShown);
            FileGroupDivider.Visibility = afterNew ? Visibility.Visible : Visibility.Collapsed;
            NavGroupDivider.Visibility = beforeNav ? Visibility.Visible : Visibility.Collapsed;
        }

        /// <summary>True when something has gone into "..." (dropping words puts nothing there).</summary>
        private bool AnyShed()
        {
            foreach (var s in _shed) if (s.Shed && !s.WordsOnly) return true;
            return false;
        }

        /// <summary>What the view tabs give back by dropping their names: each name and the gap before it.</summary>
        private double ViewTabWordsWidth()
        {
            double saved = 0;
            foreach (var label in ViewTabLabels())
                saved += label.ActualWidth + label.Margin.Left + label.Margin.Right;
            return saved;
        }

        /// <summary>Each view tab's name, the second child of the row BuildViewTabs puts in it.</summary>
        private IEnumerable<TextBlock> ViewTabLabels()
        {
            foreach (var (tab, _, _) in ViewTabItems())
                if (tab.Content is StackPanel row && row.Children.Count > 1 && row.Children[1] is TextBlock label)
                    yield return label;
        }

        /// <summary>Names on or off for the view tabs; their glyphs always stay.</summary>
        private void SetViewWords(bool show, ShedItem words)
        {
            _viewWordsShed = !show;
            var viewTabs = _shed.Find(x => x.Element == ViewTabs && !x.WordsOnly);
            // The view group's cached width follows, or the next step in this pass misjudges it.
            if (viewTabs != null && viewTabs.Width > 0) viewTabs.Width += show ? words.Width : -words.Width;
            foreach (var label in ViewTabLabels())
                label.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        }

        /// <summary>
        /// Drop the cached widths and re-test. Call after anything that changes how wide the
        /// buttons are: a display-mode switch or a language change.
        /// </summary>
        private void InvalidateToolbarOverflow()
        {
            if (_shed == null) return;
            foreach (var s in _shed)
            {
                s.Width = 0;
                // Show everything again so the next frame can record natural widths. Anything that
                // still does not fit is shed one frame later. ApplyToolbarStyle has just rebuilt
                // the view buttons with their words, so that step starts unshed too.
                s.Shed = false;
                s.Element.Visibility = Visibility.Visible;
            }
            _viewWordsShed = false;
            UpdateToolbarDividers();
            ViewOverflowBtn.Visibility = Visibility.Collapsed;
            QueueToolbarOverflowUpdate();
        }

        // ---- the "..." card ----

        /// <summary>
        /// The "..." card: the Toolbar header, then a tile for each shed item in shed order. Once the
        /// view tabs shed it also carries Today and New, whether or not they are still on the bar, so
        /// the card stays a full grid (4 file tiles, 5 views, Month mode, Today, New: four rows of three).
        /// </summary>
        private void RebuildOverflowMenu()
        {
            if (ViewOverflowMenu == null || _shed == null) return;
            var card = Controls.KillendarCards.Prepare(ViewOverflowMenu);
            card.Items.Add(Controls.KillendarCards.Header(card, Loc("Str_Toolbar_Header")));
            var tiles = new List<CardTile>();
            bool viewsShed = _shed.Exists(s => s.Shed && !s.WordsOnly && s.Element == ViewTabs);
            foreach (var s in _shed)
            {
                if (s.WordsOnly) continue;
                bool riding = viewsShed && (s.Element == TodayBtn || s.Element == NewEventBtn);
                if (s.Shed || riding) tiles.AddRange(s.Tiles());
            }
            if (tiles.Count > 0) card.Items.Add(Controls.KillendarCards.Grid(card, tiles));
        }

        /// <summary>The five views, the open one checked, then the Month mode choice the Month tab's
        /// arrow offers, as one flyout tile.</summary>
        private IEnumerable<CardTile> ViewTiles()
        {
            foreach (var (tab, glyph, key) in ViewTabItems())
            {
                // Tag carries the view name and ViewTab_Click reads it, so the card can never drift from the tabs.
                var tag = tab.Tag as string;
                yield return new CardTile(glyph, Loc(key), ShortcutKeys(ToolbarShortcutKey(tab)),
                    () => { if (tag != null) _calendar.SelectView(tag); })
                { Checked = tab.CommandParameter as string == "selected" };
            }

            bool rollingNow = _calendar.MonthRollingMode;
            var modes = new List<object>();
            foreach (var (rolling, key) in new[] { (false, "Str_MonthMode_Calendar"), (true, "Str_MonthMode_Rolling") })
            {
                bool target = rolling;
                var mode = new MenuItem
                {
                    Header = Loc(key),
                    IsCheckable = true,
                    IsChecked = rollingNow == target,
                    InputGestureText = rollingNow == target ? "" : "R",
                };
                mode.Click += (_, _) => { _calendar.SelectView("Month"); _calendar.SetMonthRollingMode(target); };
                modes.Add(mode);
            }
            // Captioned with the mode Month is in now; its list holds both, with R on the other one.
            yield return Controls.KillendarCards.Flyout("",
                Loc(rollingNow ? "Str_MonthMode_Rolling" : "Str_MonthMode_Calendar"), "R", modes);
        }

        /// <summary>A single shed button as a tile, same caption, glyph, shortcut and action. The glyph
        /// comes from ToolbarItems(), never a literal - see the note in InitToolbarOverflow.</summary>
        private IEnumerable<CardTile> One(Button btn, RoutedEventHandler click)
        {
            yield return new CardTile(GlyphFor(btn) ?? "", ToolbarButtonLabel(btn), ShortcutKeys(ToolbarShortcutKey(btn)),
                () => click(btn, new RoutedEventArgs()));
        }

        /// <summary>The glyph this button or tab draws, from its table. Null if it is in neither, which
        /// cannot happen for anything shed-able.</summary>
        private string? GlyphFor(Button btn)
        {
            foreach (var (b, glyph, _) in AllToolbarItems())
                if (ReferenceEquals(b, btn)) return glyph;
            return null;
        }

        /// <summary>
        /// A toolbar button's caption as text: its localized name from its table. Not the Content,
        /// which in icon-only modes is a glyph, and not the tooltip, which carries the shortcut.
        /// </summary>
        private string ToolbarButtonLabel(Button btn)
        {
            foreach (var (b, _, key) in AllToolbarItems())
                if (ReferenceEquals(b, btn)) return Loc(key);
            return btn.Content as string ?? btn.Tag as string ?? "";
        }

        /// <summary>Rebuild the menu after a language change or a toolbar mode switch.</summary>
        private void RefreshViewOverflowMenu() => RebuildOverflowMenu();
    }
}
