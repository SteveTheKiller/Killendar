using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using KillerFamily.Controls;

// ============================================================
// TOOLBAR OVERFLOW
//
// The toolbar is a 3-column Grid - the actions on the left, the date in the flexible middle, and the
// arrows and Today pinned right (98SE: the arrows before the date, the view tabs pinned right;
// TitleBarToolbar.cs PlaceToolbar) - and nothing in it used to shed when
// the row got narrow. Open the appointment panel on anything but a wide window and the buttons
// ran off the right edge, cut in half; narrower still and the period label itself was sliced,
// which is the one thing that says WHERE YOU ARE. (2026-07-30)
//
// So the bar sheds, in a fixed order, into one "..." menu. What is shed is always reachable -
// nothing is ever merely hidden.
//
// SHED ORDER (first to go, last to go), Steve's order (2026-10-21), with the view tabs first on 98SE,
// where they ride the toolbar's right end:
//   0. the view tabs move to their own row over the card, so nothing of them is lost. On every other
//      theme they ride the title bar, not the toolbar, and move to that row only when the bar has no
//      room for them and TitleTabGrab (TitleBarToolbar.cs); the toolbar's own items never wait on them.
//   1. Export .ics
//   2. Import .ics
//   3. Recently deleted
//   4. Search
//   5. Today                   - the arrows still navigate without it
//   6. New                     - the primary action, so it holds on longest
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
                    PeriodLabel.FontWeight, PeriodLabel.FontStretch), PeriodLabel.FontSize, PeriodLabel.Foreground ?? System.Windows.Media.Brushes.Black,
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
            /// <summary>Set on the view tabs: shedding them moves them to their own row over the card
            /// instead of hiding them, and puts nothing in "...".</summary>
            public bool MovesOut;
        }

        private List<ShedItem> _shed = null!;

        /// <summary>The widest date seen since the last re-measure. The tabs leave the bar or come back by it,
        /// so stepping between views, whose dates run from "2026" to "Wednesday, December 16, 2026", never
        /// bounces them between the bar and their row, as KillerScan keeps its widest view bar.</summary>
        private double _widestPeriod;

        /// <summary>Wire the fit test. Called once from the ctor, after InitToolbarStyle.</summary>
        private void InitToolbarOverflow()
        {
            // Declaration order IS shed order - see the header.
            _shed =
            [
                new ShedItem { Element = ViewTabBand,  Tiles = () => [], MovesOut = true },
                // No glyph literals here. One() looks the glyph up in ToolbarStyle.cs's
                // ToolbarItems() - the same table that draws the button - so a codepoint can only
                // ever be changed in one place. Hardcoding them here meant that moving Today's
                // glyph left the overflow menu still drawing the old one. (2026-07-30)
                new ShedItem { Element = ExportBtn,    Tiles = () => One(ExportBtn,   ExportBtn_Click) },
                new ShedItem { Element = ImportBtn,    Tiles = () => One(ImportBtn,   ImportBtn_Click) },
                new ShedItem { Element = DeletedBtn,   Tiles = () => One(DeletedBtn,  DeletedBtn_Click) },
                new ShedItem { Element = SearchBtn,    Tiles = () => One(SearchBtn,   SearchBtn_Click) },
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
            // In the title bar the tabs and the bar's room are in the tab host's own units, which carry the app size.
            double scale = _appScale > 0 ? _appScale : 1;
            foreach (var s in _shed)
            {
                if (s.Shed || s.Element.ActualWidth <= 0) continue;
                // The tabs on the title bar also keep TitleTabGrab of empty caption to drag the window by.
                s.Width = s.Element.ActualWidth + (s.MovesOut && _toolbarInTitle ? TitleTabGrab / scale : 0);
            }

            // The part that never sheds: whatever the left group and the arrows still hold beyond the shed
            // items. The arrows are in the left group on 98SE and at the right end elsewhere.
            double fixedPart = ToolbarLeft.ActualWidth;
            if (!ReferenceEquals(NavGroup.Parent, ToolbarLeft)) fixedPart += NavGroup.ActualWidth;
            foreach (var s in _shed)
                if (!s.Shed && !s.MovesOut) fixedPart -= s.Width;
            if (fixedPart < 0) fixedPart = 0;

            bool anyUncached = false;
            foreach (var s in _shed) if (s.Width <= 0) anyUncached = true;
            if (anyUncached && !AnyShed() && _tabsOnBar) return;   // wait for a frame with real numbers

            // Outside 98SE the tabs ride the title bar, so the bar's room decides their place, not the toolbar's.
            bool changed = _toolbarInTitle && PlaceTitleTabs();

            // + PeriodMinWidth: the date label is no longer inside ToolbarLeft, it has its own
            // flexible column, so its floor has to be booked here or the bar never sheds and the
            // label just trims away instead.
            double period = PeriodFullWidth();
            _widestPeriod = Math.Max(_widestPeriod, period);
            // Booked against the tabs only: the widest date decides whether they stay on the bar.
            double widerDate = _widestPeriod - period;
            double needed = fixedPart + NextArrowAllowance + period;
            foreach (var s in _shed) if (!s.Shed && !OnTitleBar(s)) needed += s.Width;
            // The "..." button itself takes room the moment anything sheds, and it lives in the
            // right-hand column where it competes with the same space. Count it or the first shed
            // frees slightly less than it appears to.
            if (AnyShed()) needed += OverflowButtonWidth;

            // Too wide: shed in declaration order until it fits.
            foreach (var s in _shed)
            {
                if (s.Shed || OnTitleBar(s)) continue;
                if (needed + (s.MovesOut ? widerDate : 0) <= available)
                {
                    if (s.MovesOut) continue;
                    break;
                }
                s.Shed = true;
                if (s.MovesOut) PlaceViewTabs(onBar: false);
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
                if (!s.Shed || s.Width <= 0 || OnTitleBar(s)) continue;
                if (needed + s.Width + OverflowHysteresis + (s.MovesOut ? widerDate : 0) > available) break;
                s.Shed = false;
                if (s.MovesOut) PlaceViewTabs(onBar: true);
                else s.Element.Visibility = Visibility.Visible;
                needed += s.Width;
                changed = true;
            }

            if (!changed) return;

            UpdateToolbarDividers();
            ViewOverflowBtn.Visibility = AnyShed() ? Visibility.Visible : Visibility.Collapsed;
            RebuildOverflowMenu();
        }

        /// <summary>True for the view tabs outside 98SE, whose place the title bar's room decides.</summary>
        private bool OnTitleBar(ShedItem s) => s.MovesOut && _toolbarInTitle;

        /// <summary>
        /// Outside 98SE: the tabs stay in the title bar while it holds them and TitleTabGrab, and move to their row
        /// over the card when it doesn't, with hysteresis on the way back. True when they moved.
        /// </summary>
        private bool PlaceTitleTabs()
        {
            var tabs = _shed.Find(s => s.MovesOut);
            double room = TitleToolbarHost.ActualWidth;
            if (tabs == null || tabs.Width <= 0 || room <= 0) return false;
            bool fits = tabs.Shed ? tabs.Width + OverflowHysteresis <= room : tabs.Width <= room;
            if (fits != tabs.Shed) return false;
            tabs.Shed = !fits;
            PlaceViewTabs(onBar: fits);
            return true;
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

        /// <summary>True when something has gone into "..." (the tabs moving to their row puts nothing there).</summary>
        private bool AnyShed()
        {
            foreach (var s in _shed) if (s.Shed && !s.MovesOut) return true;
            return false;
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
                // still does not fit is shed one frame later. The tabs go back on the bar to be measured.
                s.Shed = false;
                if (s.MovesOut) PlaceViewTabs(onBar: true);
                else s.Element.Visibility = Visibility.Visible;
            }
            _widestPeriod = 0;
            UpdateToolbarDividers();
            ViewOverflowBtn.Visibility = Visibility.Collapsed;
            QueueToolbarOverflowUpdate();
        }

        // ---- the "..." card ----

        /// <summary>
        /// The "..." card: the Toolbar header, then a tile for each shed item in shed order. Once Today
        /// sheds it also carries New, whether or not New is still on the bar, so the card stays a full
        /// grid: up to four file tiles in a row, then Today and New make two rows of three.
        /// </summary>
        private void RebuildOverflowMenu()
        {
            if (ViewOverflowMenu == null || _shed == null) return;
            var card = Controls.KillendarCards.Prepare(ViewOverflowMenu);
            card.Items.Add(Controls.KillendarCards.Header(card, Loc("Str_Toolbar_Header")));
            var tiles = new List<CardTile>();
            bool todayShed = _shed.Exists(s => s.Shed && s.Element == TodayBtn);
            foreach (var s in _shed)
            {
                if (s.MovesOut) continue;
                bool riding = todayShed && s.Element == NewEventBtn;
                if (s.Shed || riding) tiles.AddRange(s.Tiles());
            }
            if (tiles.Count > 0) card.Items.Add(Controls.KillendarCards.Grid(card, tiles));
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
