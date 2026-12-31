using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using KillerFamily.Controls;
using Killendar.Controls;
using Killendar.Models;
using KillerFamily.Accessibility;

namespace Killendar.Views
{
    /// <summary>
    /// Shared bits for the code-built calendar views.
    ///
    /// The one rule that matters here: every brush on a code-built element goes on with
    /// SetResourceReference, never a cached SolidColorBrush. A snapshot brush does not follow
    /// a theme switch, which is exactly why the pre-rewrite views hardcoded dark green and
    /// could never be themed - a net48 gotcha.
    /// </summary>
    internal static class CalendarChrome
    {
        // ---- time-grid density ----
        //
        // One scale drives BOTH the hour height and the number of gridlines inside an hour, so a
        // denser grid is also a taller one (2026-07-30). Level 0 is the original 48px hour
        // with no interior lines; each step up adds a line and more room to fit it in.
        //
        // Subdivisions are lines-per-hour: 1 = the hour line only, 2 = a :30 line, 3 = :20 and :40,
        // 4 = quarter hours. HourHeight rises with it because a 48px hour cut into quarters gives
        // 12px rows, which is thinner than the text that has to sit in them.
        private static readonly (double Height, int Subdivisions)[] DensitySteps =
        [
            (48,  1),   // 0 - hour lines only
            (64,  2),   // 1 - half hours
            (84,  3),   // 2 - thirds
            (108, 4),   // 3 - quarter hours
        ];

        internal const int MaxDensity = 3;

        /// <summary>Week view shows Monday to Friday when set (2026-07-31). Owned by the
        /// shell like Density (WorkWeek.cs): persisted there, read here by WeekView on rebuild.</summary>
        internal static bool WorkWeek;

        /// <summary>Flips the work-week setting. Set by the shell (WorkWeek.cs), invoked by the
        /// toggle WeekView builds into its own header - the view cannot reach Settings or the
        /// status line, and this one hook is cheaper than routing an event through the
        /// controller for a single button.</summary>
        internal static Action? WorkWeekToggle;

        /// <summary>Week and Day show only the work hours from Options, widened around any
        /// appointment outside them (WorkSchedule.HoursShown). Owned by the shell like WorkWeek.</summary>
        internal static bool WorkHours;

        /// <summary>Flips the work-hours setting; the shell sets it, the grid's gutter button calls it.</summary>
        internal static Action? WorkHoursToggle;

        /// <summary>Opens the series MASTER in the editor - the chip context menu's "Edit the
        /// series" (2026-07-31, Outlook's reschedule-the-series: a drag or an edit only
        /// ever touches one date, so the whole series needs its own door). Set by the
        /// controller, which owns the store and the editor; same shape as WorkWeekToggle.</summary>
        internal static Action<CalendarEvent>? EditSeriesRequested;

        /// <summary>The appointment card's Edit, Duplicate and Delete. Set by the controller, like
        /// EditSeriesRequested: each loads the appointment in the editor and runs the editor's own
        /// action, so the card asks the same questions the panel's buttons do.</summary>
        internal static Action<CalendarEvent>? EditRequested;
        internal static Action<CalendarEvent>? DuplicateRequested;
        internal static Action<CalendarEvent>? DeleteRequested;

        /// <summary>The empty-day card's Day view tile: show that date in Day view with its agenda.</summary>
        internal static Action<DateTime>? OpenDayRequested;

        /// <summary>The empty-day card's New from template tile for a date, from the window, which owns the
        /// templates. Unset (tests), the tile keeps its spot, dimmed.</summary>
        internal static Func<DateTime, CardTile>? TemplateTileFor;

        private static int _density;

        /// <summary>The density step for the saved setting. Until one is saved it is 1, the first
        /// step at which Month shows titles; step 0 draws only stripes.</summary>
        internal static int DensityFrom(string? saved) =>
            int.TryParse(saved, out int step) ? Math.Max(0, Math.Min(MaxDensity, step)) : 1;

        /// <summary>Current density step, 0 to MaxDensity. Clamped on set.</summary>
        internal static int Density
        {
            get => _density;
            set => _density = value < 0 ? 0 : value > MaxDensity ? MaxDensity : value;
        }

        /// <summary>Pixels per hour at the current density. Was a const 48.</summary>
        internal static double HourHeight => DensitySteps[_density].Height;

        /// <summary>Gridlines drawn per hour at the current density, including the hour line.</summary>
        internal static int Subdivisions => DensitySteps[_density].Subdivisions;

        /// <summary>
        /// Minutes a click snaps to, following the visible subdivision - so the grid never shows a
        /// line you cannot land on, and never lands you somewhere it did not draw.
        /// </summary>
        internal static int SnapMinutes => 60 / DensitySteps[_density].Subdivisions;

        /// <summary>Bind a dependency property to a theme resource key so it repaints on theme change.</summary>
        internal static T Themed<T>(this T el, DependencyProperty prop, string key) where T : FrameworkElement
        {
            el.SetResourceReference(prop, key);
            return el;
        }

        internal static TextBlock Text(string text, string brushKey, double size,
                                       FontWeight? weight = null, string? fontFamily = null)
        {
            var tb = new TextBlock { Text = text, FontSize = size };
            tb.Themed(TextBlock.ForegroundProperty, brushKey);
            if (weight.HasValue) tb.FontWeight = weight.Value;
            if (fontFamily != null) tb.FontFamily = new FontFamily(fontFamily);
            return tb;
        }

        /// <summary>
        /// The chip's tooltip ("\n") or screen reader name (", "): title, time and location. An
        /// untitled appointment (an .ics import can carry one) gets the placeholder the chip
        /// itself shows, so neither starts with a bare separator.
        /// </summary>
        internal static string ChipText(CalendarEvent ev, string untitled, string separator)
        {
            string title = string.IsNullOrWhiteSpace(ev.Title) ? untitled : ev.Title;
            return string.IsNullOrWhiteSpace(ev.Location)
                ? title + separator + ev.TimeLabel
                : title + separator + ev.TimeLabel + separator + ev.Location;
        }

        /// <summary>
        /// One appointment chip. The accent lives on a left edge bar rather than a filled
        /// background, so it reads the same against all six palettes instead of glowing on Light.
        ///
        /// A categorized event is the exception: it is filled with its first category's color,
        /// which is the whole point of categories, and its title switches to black or white by
        /// luminance so it reads on a pale one. Uncategorized events are untouched by that and
        /// keep the themed look described above.
        ///
        /// Everywhere but in 98SE and a contrast theme the chip is cut from paper (AppointmentCut) and rises a
        /// little under the pointer. In those two it is a plain rectangle that dims there.
        /// </summary>
        internal static ChipBorder Chip(CalendarEvent ev, Action<CalendarEvent> onClick,
                                    bool compact = true, bool showTime = false, bool wrap = false,
                                    bool showEndTime = false, Action<ContextMenu, List<CardTile>>? extendCard = null)
        {
            bool other = ev.SourceCalendar.Length > 0;
            string? category = other ? null : Services.CategoryDefinitions.PrimaryOf(ev);
            string untitled = string.IsNullOrWhiteSpace(ev.Title) ? Services.LocaleManager.Loc("Str_Cal_NoTitle") : "";
            var chip = new ChipBorder(() => onClick(ev), AppointmentCut.Key(ev))
            {
                Margin          = new Thickness(0, 1, 0, 1),
                Padding         = compact ? ChipRoom(4, 1, 1) : ChipRoom(6, 3, 3),
                BorderThickness = new Thickness(2, 0, 0, 0),
                Cursor          = Cursors.Hand,
                Focusable       = true,
                Tag             = ev,
                ToolTip         = ChipText(ev, untitled, "\n")
            };
            // A screen reader hears what the tooltip shows, and keyboard focus gets the family
            // ring rather than the system's dotted rectangle.
            AutomationProperties.SetName(chip, ChipText(ev, untitled, ", "));
            chip.FocusVisualStyle = AccessibleControls.FocusStyleFor(chip);
            chip.SizeChanged += (_, _) => chip.FocusVisualStyle = AccessibleControls.FocusStyleFor(chip);
            if (other)
            {
                // Another Killendar's appointment wears that calendar's color and says whose it is.
                chip.ToolTip = ev.SourceCalendar + "\n" + chip.ToolTip;
                AutomationProperties.SetName(chip, ev.SourceCalendar + ", " + AutomationProperties.GetName(chip));
                var color = (Color)ColorConverter.ConvertFromString(ev.SourceColor);
                var fill = new SolidColorBrush(color);
                fill.Freeze();
                chip.Background  = fill;
                chip.BorderBrush = fill;
            }
            else if (category != null)
            {
                var fill = Services.CategoryManager.BrushOf(category);
                chip.Background  = fill;
                chip.BorderBrush = fill;
            }
            else
            {
                // ChipBrush, not RowSelectedBrush: every theme gives untagged chips a color of
                // their OWN that no accent overlay repoints, because the row/selection brushes
                // collided with the day fills - on Black the chip was one shade off SelectionBg
                // and vanished inside the selected day (2026-07-31).
                chip.HasEdge = true;
                chip.Themed(Border.BackgroundProperty, "ChipBrush");
                chip.Themed(Border.BorderBrushProperty, "PrimaryBrush");
            }
            // Hover cannot swap in a theme brush, or the category color would drop out for as long as the pointer is
            // over the chip, and RowHoverBrush would match the hovered cell it sits on. So it rises, or dims where
            // nothing is cut.
            chip.MouseEnter += (_, _) => chip.Over(true);
            chip.MouseLeave += (_, _) => chip.Over(false);
            // Click fires on RELEASE, and only when the pointer has not moved a drag's worth:
            // the grid views move chips by dragging (2026-07-31), and firing on press
            // opened the day agenda at the start of every drag. A view's drag wiring registers
            // with handledEventsToo, so Handled here stops the cell underneath, not the drag.
            //
            // Measured against the WINDOW (GetPosition(null)), never against the chip: during a
            // drag the chip rides the pointer, so chip-relative distance stays near zero and a
            // finished drag read as a click - which reopened the day agenda on the OLD day the
            // moment a month drop landed.
            Point pressedAt = default;
            bool pressed = false;
            chip.MouseLeftButtonDown += (_, e) =>
            {
                e.Handled = true;   // do not let the day cell underneath also fire
                pressed = true;
                pressedAt = e.GetPosition(null);
            };
            chip.MouseLeftButtonUp += (_, e) =>
            {
                if (!pressed) return;
                pressed = false;
                e.Handled = true;
                var p = e.GetPosition(null);
                if (Math.Abs(p.X - pressedAt.X) < SystemParameters.MinimumHorizontalDragDistance &&
                    Math.Abs(p.Y - pressedAt.Y) < SystemParameters.MinimumVerticalDragDistance)
                    onClick(ev);
            };

            chip.MouseRightButtonDown += (_, _) => chip.Focus();
            chip.KeyDown += (_, e) =>
            {
                if (e.Key != Key.Enter && e.Key != Key.Space) return;
                e.Handled = true;
                onClick(ev);
            };

            LazyCard(chip, () => AppointmentCard(ev, other, onClick, extendCard));

            // wrap: the whole title, however long, instead of one trimmed line. The sidebar day
            // agenda asks for this at higher densities; the grid views never do - a wrapping
            // chip in a month cell would push its neighbors out of the cell.
            var line = new TextBlock
            {
                TextTrimming = wrap ? TextTrimming.None : TextTrimming.CharacterEllipsis,
                TextWrapping = wrap ? TextWrapping.Wrap : TextWrapping.NoWrap,
                FontSize     = compact ? 10 : 11.5
            };
            if (other)
                line.Foreground = On((Color)ColorConverter.ConvertFromString(ev.SourceColor));
            else if (category != null)
                line.Foreground = On(Services.CategoryManager.ColorOf(category));
            else
                line.Themed(TextBlock.ForegroundProperty, "TextBrush");

            if (showTime && !ev.AllDay)
            {
                string time = showEndTime
                    ? Services.DateFormatManager.CompactTime(ev.Start) + "-" + Services.DateFormatManager.CompactTime(ev.End)
                    : Services.DateFormatManager.CompactTime(ev.Start);
                line.Inlines?.Add(new Run(time + "  "));
            }

            line.Inlines?.Add(new Run(string.IsNullOrWhiteSpace(ev.Title) ? Services.LocaleManager.Loc("Str_Cal_NoTitle") : ev.Title));
            chip.Child = line;
            return chip;

            static Brush On(Color fill) => IsCut ? Services.CategoryManager.ReadableOn(fill) : Services.CategoryManager.ForegroundFor(fill);
        }

        /// <summary>Whether the theme cuts its pieces from paper: every one but 98SE, and no Windows contrast theme.
        /// The views are built again after every change of theme.</summary>
        internal static bool IsCut => Application.Current?.TryFindResource("CutPaper") is true;

        /// <summary>A chip's padding. A cut one needs a little more at its sides, which lean.</summary>
        internal static Thickness ChipRoom(double side, double top, double bottom) =>
            new(IsCut ? side + 2 : side, top, IsCut ? side + 2 : side, bottom);

        /// <summary>
        /// The appointment's right-click card (a family tile card): its title and time in the header with
        /// Delete at its right, then Open, Edit and Duplicate as tiles. Dragging or editing a chip only ever
        /// moves that date, so on a repeating appointment Edit opens a flyout of two tiles, once or the whole
        /// SERIES; on a single one it just edits. Another Killendar's appointment is read only, so
        /// only Open is live there. A view adds its own tiles after these through extendCard (month: Add
        /// appointment and Shrink or Expand). The chip's own card wins over the day cell's card because it
        /// is the closer one.
        /// </summary>
        internal static ContextMenu AppointmentCard(CalendarEvent ev, bool other, Action<CalendarEvent> onClick,
                                                    Action<ContextMenu, List<CardTile>>? extendCard = null)
        {
            string L(string key) => Services.LocaleManager.Loc(key);
            string title = string.IsNullOrWhiteSpace(ev.Title) ? L("Str_Cal_NoTitle") : ev.Title;
            string meta = string.IsNullOrWhiteSpace(ev.Location) ? ev.TimeLabel : ev.TimeLabel + "  ·  " + ev.Location;
            if (other) meta = ev.SourceCalendar + "  ·  " + meta;

            var menu = KillendarCards.Menu();
            menu.Items.Add(KillendarCards.Header(menu, title, meta,
                L("Str_Ctx_Delete"), "Ctrl+Delete", () => DeleteRequested?.Invoke(ev), deleteEnabled: !other));

            // E8E5 opens, E70F edits, F413 duplicates, and in Edit's own flyout E8EE (repeat) edits the whole series.
            void EditOnce() => EditRequested?.Invoke(ev);
            var edit = new CardTile(Glyph(0xE70F), L("Str_Side_Edit"), null, EditOnce, Enabled: !other) { Shown = L("Str_Btn_Edit") };
            if (ev.SeriesId != null)
                edit = edit with
                {
                    FlyoutTiles =
                    [
                        [
                            new(Glyph(0xE70F), L("Str_Ctx_EditOnce"), null, EditOnce),
                            new(Glyph(0xE8EE), L("Str_Ctx_EditSeries"), null, () => EditSeriesRequested?.Invoke(ev)),
                        ],
                    ],
                };
            var tiles = new List<CardTile>
            {
                new(Glyph(0xE8E5), L("Str_Ctx_OpenAppointment"), "Enter", () => onClick(ev)) { Shown = L("Str_Ctx_Open"), Icon = "appointment" },
                edit,
                new(Glyph(0xF413), L("Str_Ctx_Duplicate"), "Ctrl+D", () => DuplicateRequested?.Invoke(ev), Enabled: !other),
            };
            extendCard?.Invoke(menu, tiles);
            // Customizable (kit CardEdit): Open always shows and Delete stays in the header. Every tile starts on
            // the card, since even month's five fill two rows.
            menu.Items.Add(KillendarCards.EditableGrid(menu, "Appointment", [Glyph(0xE8E5)], [], tiles));
            if (!other)
            {
                // The open card is its own popup, so the window never sees these keys; the card
                // runs the keys its tiles show on its own appointment.
                menu.PreviewKeyDown += (_, e) =>
                {
                    if (KillendarCards.Editing(menu) || AppointmentKeyAction(e.Key, Keyboard.Modifiers) is not { } action) return;
                    e.Handled = true;
                    menu.IsOpen = false;
                    action(ev);
                };
            }
            return menu;
        }

        /// <summary>The card action a key chord runs on an appointment: Ctrl+D duplicates and
        /// Ctrl+Delete deletes, through the same paths as the card's buttons.</summary>
        internal static Action<CalendarEvent>? AppointmentKeyAction(Key key, ModifierKeys modifiers)
        {
            if (modifiers != ModifierKeys.Control) return null;
            if (key == Key.D) return ev => DuplicateRequested?.Invoke(ev);
            if (key == Key.Delete) return ev => DeleteRequested?.Invoke(ev);
            return null;
        }

        [ThreadStatic] private static ContextMenu? _placeholder;

        /// <summary>
        /// Gives an element a right-click card that is built the first time it opens. Building
        /// every chip's card up front made a 1000-chip render several times slower than it needed to
        /// be (bench in scratch\kd-perf-20261114, 2026-11-14). The menu service only targets an element whose ContextMenu
        /// is set, so each element holds one shared empty placeholder until then; the swap happens
        /// in ContextMenuOpening, before the service reads the menu it opens. Works for the menu
        /// key and Shift+F10 too, which the old button-down trick did not. The placeholder carries
        /// one item because Microsoft's "Handle the ContextMenuOpening Event" page says the menu
        /// being replaced must be neither null nor empty.
        /// </summary>
        internal static void LazyCard(FrameworkElement element, Func<ContextMenu> build)
        {
            element.ContextMenu = _placeholder ??= new ContextMenu { Items = { new MenuItem() } };
            element.ContextMenuOpening += (_, _) =>
            {
                if (ReferenceEquals(element.ContextMenu, _placeholder))
                    element.ContextMenu = build();
            };
            element.Unloaded += (_, _) =>
            {
                // A popup lives outside its owner's visual tree. Removing a locked calendar's
                // chip must dismiss the copied appointment details as well as the chip itself.
                if (element.ContextMenu is ContextMenu card && !ReferenceEquals(card, _placeholder))
                    card.IsOpen = false;
            };
        }

        /// <summary>An MDL2 glyph as a string, built from its codepoint for the reason MenuGlyph
        /// gives.</summary>
        private static string Glyph(int codepoint) => char.ConvertFromUtf32(codepoint);

        /// <summary>
        /// The right-click card for an empty day cell or hour slot. Shared so month, week and day
        /// all offer the same thing, and so the wording lives in one place. The card is named for
        /// the day; <paramref name="timed"/> adds the slot's time under it, which month leaves
        /// out because its cells have no hours. <paramref name="at"/> is the moment a new
        /// appointment would start.
        /// </summary>
        internal static ContextMenu DayMenu(DateTime at, Action<DateTime> onAdd, bool timed = false, bool inDayView = false)
        {
            string L(string key) => Services.LocaleManager.Loc(key);
            var menu = KillendarCards.Menu();
            // The weekday on top, as the day view's own label leads with it, then the date in the
            // user's chosen format and, for an hour slot, its time.
            string date = Services.DateFormatManager.Format(at);
            menu.Items.Add(KillendarCards.Header(menu,
                System.Globalization.CultureInfo.CurrentCulture.DateTimeFormat.GetDayName(at.DayOfWeek),
                timed ? date + "  ·  " + Services.DateFormatManager.Time(at) : date));
            // E710 is Add, the same glyph the New button on the toolbar carries. N matches the
            // "N" binding in ShortcutsOverlay.cs KsAll; Ctrl+N is only the compatibility alias.
            // One full row, no lone tile: add here, start from a template here, or open the day. E8BF is the
            // Day view button's glyph and D its key; in Day view the card is already on its day, so that tile
            // keeps its spot, dimmed.
            var template = TemplateTileFor?.Invoke(at.Date)
                ?? new CardTile(Glyph(0xE8A5), L("Str_Tpl_NewFrom"), null, () => { }, Enabled: false);
            bool canOpen = !inDayView && OpenDayRequested != null;
            menu.Items.Add(KillendarCards.Grid(menu,
            [
                new CardTile(Glyph(0xE710), L("Str_Ctx_AddAppointment"), "N", () => onAdd(at)),
                template,
                new CardTile(Glyph(0xE8BF), L("Str_KS_Day"), "D", () => OpenDayRequested?.Invoke(at.Date), Enabled: canOpen),
            ]));
            // The open card is its own popup, so the window never sees N or D; the card answers the keys its
            // tiles show.
            menu.PreviewKeyDown += (_, e) =>
            {
                if (Keyboard.Modifiers != ModifierKeys.None) return;
                Action? run = e.Key switch
                {
                    Key.N => () => onAdd(at),
                    Key.D when canOpen => () => OpenDayRequested?.Invoke(at.Date),
                    _ => null,
                };
                if (run == null) return;
                e.Handled = true;
                menu.IsOpen = false;
                run();
            };
            return menu;
        }

        /// <summary>
        /// A Segoe MDL2 glyph ready to hand to MenuItem.Icon. A TextBlock rather than a bare
        /// string so the glyph carries its own font and its own muted brush - and so the menu
        /// template's highlight, which recolors by inheritance, still reaches it.
        /// Built from the codepoint, never a literal private-use character: those do not survive
        /// tooling (the same trap that corrupted Sidebar.cs's chevrons twice).
        /// </summary>
        internal static TextBlock MenuGlyph(int codepoint)
        {
            var tb = new Glyph
            {
                Text = char.ConvertFromUtf32(codepoint),
                FontFamily = new FontFamily("Segoe MDL2 Assets"),
                FontSize = 12,
                VerticalAlignment = VerticalAlignment.Center,
            };
            return tb;
        }

        /// <summary>
        /// An appointment chip. A Border, so the views keep positioning and painting it as one,
        /// with a button's automation peer so a screen reader can name it and open it.
        /// </summary>
        internal sealed class ChipBorder : CutFace
        {
            private readonly Action _open;
            private readonly int _cut;

            internal ChipBorder(Action open, int cut) => (_open, _cut) = (open, cut);

            // ---- the piece it is cut to (AppointmentCut) ----

            /// <summary>In the hours: its top and bottom are exactly on the time.</summary>
            internal bool Level { get; set; }
            /// <summary>It began before, or goes on after, what is shown of it here.</summary>
            internal bool WentBefore { get; set; }
            internal bool GoesOn { get; set; }
            /// <summary>It has no category and wears the accent at its start.</summary>
            internal bool HasEdge { get; set; }

            internal override Point[] Corners()
            {
                double[] c = AppointmentCut.Corners(_cut, RenderSize.Width, RenderSize.Height, Level, WentBefore, GoesOn);
                return [new(c[0], c[1]), new(c[2], c[3]), new(c[4], c[5]), new(c[6], c[7])];
            }

            protected override void OnRender(DrawingContext dc)
            {
                base.OnRender(dc);
                if (!HasEdge || !IsCut || BorderBrush is not { } accent || RenderSize.Width < 8) return;
                // The accent follows the slanted side.
                Point[] c = Corners();
                double wide = BorderThickness.Left;
                Point In(Point from, Point to) => new(from.X + wide, from.Y + (to.Y - from.Y) * wide / Math.Max(1, to.X - from.X));
                dc.DrawGeometry(accent, null, CutTab.Shape(c[0], In(c[0], c[1]), In(c[3], c[2]), c[3]));
            }

            // ---- under the pointer and while it is carried ----

            private bool _isCarried;
            private Transform? _home;

            internal void Over(bool isOver)
            {
                if (!IsCut) Opacity = isOver ? 0.82 : 1.0;
                else if (!_isCarried) Lifted = isOver;
            }

            /// <summary>The pointer carries it now, by this. It is down while it is, because the lift moves it too.</summary>
            internal void PickUp(Transform by)
            {
                if (_isCarried) return;
                _isCarried = AtOnce = true;
                Lifted = false;
                _home = RenderTransform as Transform;
                RenderTransform = by;
            }

            internal void PutDown()
            {
                if (!_isCarried) return;
                RenderTransform = _home;
                _isCarried = AtOnce = false;
                if (IsCut) Lifted = this.IsMouseOver;   // "this", or the Linux app does not find it
            }

            // In full, because on Linux the short names are Avalonia's and a cut piece has WPF's (Linux/Kit/Compat/Shell.cs, DrawnBorder).
            protected override System.Windows.Automation.Peers.AutomationPeer OnCreateAutomationPeer() => new ChipPeer(this);

            private sealed class ChipPeer(ChipBorder owner) : System.Windows.Automation.Peers.FrameworkElementAutomationPeer(owner), IInvokeProvider
            {
                protected override System.Windows.Automation.Peers.AutomationControlType GetAutomationControlTypeCore() => System.Windows.Automation.Peers.AutomationControlType.Button;
                protected override string GetClassNameCore() => nameof(ChipBorder);

                public override object? GetPattern(PatternInterface patternInterface) =>
                    patternInterface == PatternInterface.Invoke ? this : base.GetPattern(patternInterface);

                void IInvokeProvider.Invoke()
                {
                    if (!IsEnabled()) throw new ElementNotEnabledException();
                    ((ChipBorder)Owner)._open();
                }
            }
        }

        /// <summary>The loose piece of paper a day's name stands on, over Month's and Week's columns. It lies inside its column with
        /// a gap all round, and the weekday says how it is cut, so it keeps its shape.</summary>
        internal static CutFace DayPiece(DayOfWeek day, UIElement? words = null)
        {
            var piece = new CutFace { Apart = true, Margin = new Thickness(3, 5, 3, 5), Child = words };
            CutTab.SetPlace(piece, (int)day);
            return piece.Themed(Border.BackgroundProperty, "DayHeadBrush");
        }

        /// <summary>Hour label for the time gutter, e.g. "9 AM" or "09:00".</summary>
        internal static string HourLabel(int hour) => Services.DateFormatManager.HourLabel(hour);
    }
}
