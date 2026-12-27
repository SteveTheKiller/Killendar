using System;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Killendar.Models;
using Killendar.Services;

namespace Killendar.Views
{
    public partial class MonthView : UserControl, ICalendarView
    {
        /// <summary>The grain tile shifted so it continues the month's own grain instead of
        /// restarting at the hovered cell's corner, which made the texture jump on hover.</summary>
        private Brush? AlignedGrain(FrameworkElement target)
        {
            if (TryFindResource("GrainTileBrush") is not ImageBrush tile) return null;
            var origin = target.TranslatePoint(new Point(0, 0), MonthSilhouetteGrain);
            double w = tile.Viewport.Width > 0 ? tile.Viewport.Width : 256, h = tile.Viewport.Height > 0 ? tile.Viewport.Height : 256;
            // Whole device pixels: a fractional shift resamples the tile and softens the grain.
            double scale = VisualTreeHelper.GetDpi(target).DpiScaleX;
            double dx = Math.Round((origin.X % w) * scale) / scale, dy = Math.Round((origin.Y % h) * scale) / scale;
            // One frozen brush per tile and shift: hovering a cell again, or another cell the same
            // distance into the tile, reuses it instead of cloning and freezing a new one.
            var key = (tile, dx, dy);
            if (_grainBrushes.TryGetValue(key, out var cached)) return cached;
#if NET48
            var aligned = tile.CloneCurrentValue();
            aligned.Transform = new TranslateTransform(-dx, -dy);
#else
            var aligned = new ImageBrush(tile.Source) { TileMode = tile.TileMode, Stretch = tile.Stretch, Opacity = tile.Opacity,
                DestinationRect = new RelativeRect(new Rect(-dx, -dy, w, h), RelativeUnit.Absolute) };
#endif
            aligned.Freeze();
            _grainBrushes[key] = aligned;
            return aligned;
        }

        private readonly System.Collections.Generic.Dictionary<(ImageBrush Tile, double X, double Y), Brush> _grainBrushes = [];

        private EventStore? _store;
        private Dictionary<DateTime, List<CalendarEvent>> _gridDays = [];
        private DateTime _anchor = DateTime.Today;
        private int _litMonth;   // the month whose days stand out (MonthView.Pan.cs MonthToLight)
        private int _visibleWeeks;
        private int _lastRollingWeeks = 4;
        private DateTime _rollingStart;
        private bool _zoomStartedFromCalendar;
        private int _zoomReturnWeeks;
        private DateTime _gridStart;
        private int _gridRows;
        private readonly System.Collections.Generic.Dictionary<DateTime, double> _dayScrollOffsets = [];
        private readonly System.Collections.Generic.HashSet<Guid> _shrunkAppointments = [];
        private Guid? _focusedAppointmentKey;
        private const string ShrunkAppointmentsSetting = "MonthShrunkAppointments";
        private const double MultiDayLaneHeight = 18;
        private const double MultiDayTop = 24;

        public event Action<CalendarEvent>? EventSelected;
        public event Action<DateTime>? DaySelected;
        public event Action<DateTime>? SlotSelected;
        internal event Action? ZoomChanged;

        /// <summary>A chip dragged to another day (2026-07-31). Month keeps the clock and
        /// moves the DATE; the controller commits - an occurrence as an override, never the series.</summary>
        public event Action<CalendarEvent, DateTime>? EventDropped;

        /// <summary>
        /// Never raised - a month cell is a day, with no hour grid to make denser. Declared with
        /// empty accessors rather than as a field: a field-like event that nothing raises is
        /// CS0067, and the interface still has to be satisfied.
        /// </summary>
        // Month uses the shared density setting as appointment detail rather than hour height.
        // The rail button refreshes through the controller; Ctrl+wheel over Month remains reserved
        // for its separate visible-weeks zoom.
        public event Action<int>? DensityStepped { add { } remove { } }

        /// <summary>The calendar card's corners under the toolbar, from the window's CalendarBodyCornerRadius.</summary>
        private static readonly DependencyProperty CardCornersProperty = DependencyProperty.Register(
            nameof(CardCorners), typeof(CornerRadius), typeof(MonthView),
            new PropertyMetadata(new CornerRadius(0), (d, _) => ((MonthView)d).UpdateMonthSilhouette()));
        private CornerRadius CardCorners => GetValue(CardCornersProperty) is CornerRadius corners ? corners : default;

        public MonthView()
        {
            InitializeComponent();
            SetResourceReference(CardCornersProperty, "CalendarBodyCornerRadius");
            Loaded += (_, _) => SystemParameters.StaticPropertyChanged += OnSystemContrastChanged;
            Unloaded += (_, _) => SystemParameters.StaticPropertyChanged -= OnSystemContrastChanged;
            SetResourceReference(AutomationProperties.NameProperty, "Str_View_Month");
            if (int.TryParse(Settings.Get("MonthVisibleWeeks"), out int saved))
                _lastRollingWeeks = Math.Max(1, Math.Min(6, saved));
            _visibleWeeks = string.Equals(Settings.Get("MonthViewMode"), "Rolling",
                                StringComparison.OrdinalIgnoreCase)
                ? _lastRollingWeeks : 0;
            _rollingStart = _visibleWeeks > 0 ? StartOfWeek(_anchor) : StartOfGrid(_anchor);

            foreach (string value in (Settings.Get(ShrunkAppointmentsSetting) ?? "")
                         .Split([','], StringSplitOptions.RemoveEmptyEntries))
                if (Guid.TryParse(value, out var id)) _shrunkAppointments.Add(id);

            InitPan();
            PreviewMouseWheel += (_, e) =>
            {
                if (Keyboard.Modifiers != ModifierKeys.Control) return;
                Zoom(closer: e.Delta > 0);
                e.Handled = true;
            };
        }

        /// <summary>Ctrl+wheel: one week fewer in view, or one more.</summary>
        internal void Zoom(bool closer)
        {
            // Zooming a month the hand moved starts from the week it was left on.
            DateTime? left = _pan == null ? null : AddDaysClamped(_pan.GridStart, (int)Math.Round(Hand.Position) * 7);
            DropPan();
            bool enteringFromCalendar = _visibleWeeks == 0;
            int current;
            if (_visibleWeeks > 0)
            {
                current = _visibleWeeks;
            }
            else
            {
                // Entering zoom from a calendar month must retain that month's first grid
                // week. Deriving the start from Anchor instead jumped to the middle week.
                current = NaturalRowCount(_anchor);
                _zoomStartedFromCalendar = true;
                _zoomReturnWeeks = current;
                _rollingStart = left ?? StartOfGrid(_anchor);
            }

            int next = Math.Max(1, Math.Min(6, current + (closer ? -1 : 1)));
            if (enteringFromCalendar && next == current)
            {
                _zoomStartedFromCalendar = false;
                return;
            }
            if (_zoomStartedFromCalendar && next == _zoomReturnWeeks)
            {
                // The temporary zoom has returned to the calendar's natural size. Drop the
                // rolling range completely so the exact calendar-month silhouette returns.
                _visibleWeeks = 0;
                _zoomStartedFromCalendar = false;
                Settings.Set("MonthViewMode", "Calendar");
            }
            else
            {
                _visibleWeeks = next;
                Settings.Set("MonthViewMode", "Rolling");
            }
            if (_visibleWeeks > 0)
            {
                _lastRollingWeeks = _visibleWeeks;
                Settings.Set("MonthVisibleWeeks", _visibleWeeks.ToString(CultureInfo.InvariantCulture));
            }
            Rebuild();
            ZoomChanged?.Invoke();
        }

        internal bool IsRollingMode => _visibleWeeks > 0;

        private void OnSystemContrastChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs args)
        {
            if (args.PropertyName == nameof(SystemParameters.HighContrast))
                Dispatcher.BeginInvoke(new Action(Rebuild));
        }

        internal void SetRollingMode(bool rolling)
        {
            if (rolling == IsRollingMode) return;
            DropPan();
            if (rolling)
            {
                _visibleWeeks = Math.Max(1, Math.Min(6, _lastRollingWeeks));
                _rollingStart = StartOfWeek(_anchor);
            }
            else
            {
                if (_visibleWeeks > 0) _lastRollingWeeks = _visibleWeeks;
                _visibleWeeks = 0;
            }

            _zoomStartedFromCalendar = false;

            Settings.Set("MonthVisibleWeeks", _lastRollingWeeks.ToString(CultureInfo.InvariantCulture));
            Settings.Set("MonthViewMode", rolling ? "Rolling" : "Calendar");
            Rebuild();
            ZoomChanged?.Invoke();
        }

        public void Initialize(EventStore store)
        {
            _store = store;
            Rebuild();
        }

        public DateTime Anchor
        {
            get => _anchor;
            set
            {
                DropPan();
                bool moved = value.Date != _anchor.Date;
                _anchor = value;
                // Zooming leaves the anchor where it was, which can be a day outside the weeks in view.
                if (_visibleWeeks > 0 && (moved || value.Date < _rollingStart ||
                                          value.Date >= AddDaysClamped(_rollingStart, _visibleWeeks * 7)))
                    _rollingStart = StartOfWeek(value);
                Rebuild();
            }
        }

        /// <summary>Moves the rolling weeks one week on or back from the first in view, and returns the new anchor:
        /// the same weekday in the week now first.</summary>
        internal DateTime MoveWeek(int direction)
        {
            DropPan();
            _rollingStart = StartOfWeek(AddDaysClamped(_rollingStart, 7 * direction));
            _anchor = AddDaysClamped(_rollingStart, ((int)_anchor.DayOfWeek - (int)FirstDay + 7) % 7);
            Rebuild();
            return _anchor;
        }

        private DateTime? _selectedDay;

        /// <summary>
        /// The day the appointment panel is editing. The time is ignored here - a month cell is a
        /// day, so a keystroke in the TIME box must not repaint anything.
        ///
        /// Repaints only the cells that can have changed rather than calling Rebuild. This is
        /// driven by TextChanged, so it fires on every keystroke, and rebuilding a 42-cell grid
        /// (each cell re-querying the store for its events) per keystroke would be exactly the kind
        /// of per-input layout churn that made the toolbar lag.
        /// </summary>
        public void SetSelection(DateTime? day, TimeSpan? timeOfDay)
        {
            var v = day?.Date;
            if (v == _selectedDay) return;
            var was = _selectedDay;
            _selectedDay = v;
            RepaintDay(was);
            RepaintDay(v);
            // Today as well. Its appearance depends on whether ANYTHING is selected - it holds the
            // fill only while the selection is empty - so it changes on the null-to-date and
            // date-to-null transitions even though it is neither the old nor the new day. Missing
            // this is what put two solid cells on screen at once. (2026-07-30)
            if (was == null || v == null) RepaintDay(DateTime.Today);
        }

        public string PeriodLabel
        {
            get
            {
                if (_visibleWeeks <= 0) return _anchor.ToString("MMMM yyyy");
                var start = _rollingStart;
                var end = AddDaysClamped(start, _visibleWeeks * 7 - 1);
                // The culture's own orders: its month and day pattern for the start, and its long
                // date without the weekday for the end, so German reads "2. November - 29.
                // November 2026" rather than the English order.
                var format = CultureInfo.CurrentCulture.DateTimeFormat;
                return start.ToString(format.MonthDayPattern, CultureInfo.CurrentCulture) + " - " +
                       end.ToString(WithoutWeekday(format.LongDatePattern), CultureInfo.CurrentCulture);
            }
        }

        /// <summary>A long date pattern with its weekday and the separator after it removed.</summary>
        private static string WithoutWeekday(string pattern)
        {
            int at = pattern.IndexOf("dddd", StringComparison.Ordinal);
            if (at < 0) return pattern;
            int end = at + 4;
            while (end < pattern.Length && (pattern[end] == ',' || pattern[end] == ' ' || pattern[end] == '.')) end++;
            string trimmed = pattern.Remove(at, end - at).Trim().TrimEnd(',');
            return trimmed.Length == 0 ? "D" : trimmed;
        }

        public DateTime Step(DateTime from, int direction)
        {
            if (_visibleWeeks > 0) return AddDaysClamped(_rollingStart, 7 * _visibleWeeks * direction);
            // Past the first or last supported month there is nowhere to go: stay put.
            try { return from.AddMonths(direction); }
            catch (ArgumentOutOfRangeException) { return from; }
        }

        /// <summary>Adds days without leaving the supported date range: the first and last days
        /// stand in for anything past them, so a grid built at either end never throws.</summary>
        private static DateTime AddDaysClamped(DateTime day, int days)
        {
            long ticks = day.Ticks + days * TimeSpan.TicksPerDay;
            return new DateTime(Math.Max(0, Math.Min(DateTime.MaxValue.Date.Ticks, ticks)), day.Kind);
        }

        /// <summary>Whether <paramref name="days"/> after <paramref name="start"/> is a real day.
        /// The grid's last week at the end of the range has cells for days that do not exist.</summary>
        private static bool DayExists(DateTime start, int days) =>
            days >= 0 ? (DateTime.MaxValue.Date - start.Date).TotalDays >= days
                      : (start.Date - DateTime.MinValue).TotalDays >= -days;

        public void Refresh()
        {
            // The rolling anchor was aligned when the view opened. Realign it when
            // refreshed so a changed week start moves dates with their headings.
            if (_visibleWeeks > 0) _rollingStart = StartOfWeek(AddDaysClamped(_rollingStart, 3));
            RealignPan();
            Rebuild();
        }

        /// <summary>First day of the week for the current culture, so this is not hardcoded to Sunday.</summary>
        private static DayOfWeek FirstDay => WeekStartManager.FirstDay;

        private static DateTime StartOfGrid(DateTime anchor)
        {
            var first = new DateTime(anchor.Year, anchor.Month, 1);
            int shift = ((int)first.DayOfWeek - (int)FirstDay + 7) % 7;
            return AddDaysClamped(first, -shift);
        }

        private static DateTime StartOfWeek(DateTime anchor)
        {
            int shift = ((int)anchor.DayOfWeek - (int)FirstDay + 7) % 7;
            return AddDaysClamped(anchor.Date, -shift);
        }

        private static int NaturalRowCount(DateTime anchor)
        {
            var start = StartOfGrid(anchor);
            // The month's own last day, not the next month's first minus one: that goes through
            // December 9999's successor.
            var last = new DateTime(anchor.Year, anchor.Month, DateTime.DaysInMonth(anchor.Year, anchor.Month));
            return (int)Math.Ceiling(((last - start).TotalDays + 1) / 7.0);
        }

        private void Rebuild()
        {
            if (_store == null) return;

            BuildWeekdayHeader();

            // The maps point at Borders that are about to be discarded. Stale entries would make
            // RepaintDay color a cell that is no longer in the tree.
            _cells.Clear();
            _rings.Clear();
            _chipRebuilds.Clear();
            _barTitles.Clear();

            CalGrid.Children.Clear();
            CalGrid.RowDefinitions.Clear();
            CalGrid.ColumnDefinitions.Clear();
            for (int c = 0; c < 7; c++)
                CalGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            var start = _visibleWeeks > 0 ? _rollingStart : StartOfGrid(_anchor);
            int rows = _visibleWeeks > 0 ? _visibleWeeks : NaturalRowCount(_anchor);
            if (_pan != null)
            {
                // The hand moved the grid: the weeks on screen plus PanRows more at each end (MonthView.Pan.cs).
                start = AddDaysClamped(_pan.GridStart, (_pan.Built - PanRows) * 7);
                rows = _pan.Rows + PanRows * 2;
            }
            _gridStart = start;
            _gridRows = rows;
            _litMonth = MonthToLight();
            for (int r = 0; r < rows; r++)
                CalGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            _grainBrushes.Clear();   // cells are new, and a theme change may have replaced the tile
            BuildWeeks(0, rows);
            UpdateMonthSilhouette();
        }

        /// <summary>Builds <paramref name="count"/> weeks of the grid from row <paramref name="first"/>: all of them, or
        /// the ones the hand brings in (MonthView.Pan.cs).</summary>
        private void BuildWeeks(int first, int count)
        {
            if (count <= 0) return;
            var start = _gridStart;
            var today = DateTime.Today;
            var from = AddDaysClamped(start, first * 7);
            var to = AddDaysClamped(start, (first + count) * 7);
            var visibleEvents = ShownCalendars.With(_store!.GetInRange(from, to), from, to);
            // Read once for all these weeks and sorted into days below, not asked again per day:
            // a big calendar took seconds to draw a month at one query per cell.
            _gridDays = CalendarLayout.ByDay(visibleEvents, from, count * 7);
            for (int r = first; r < first + count; r++)
            {
                if (!DayExists(start, r * 7)) break;
                var weekStart = start.AddDays(r * 7);
                var multiDay = CalendarLayout.PlaceMultiDayRange(visibleEvents, weekStart, 7);
                int multiDayLanes = multiDay.Count == 0 ? 0 : multiDay.Max(p => p.Row) + 1;

                for (int c = 0; c < 7; c++)
                {
                    // The last week of the last supported month has cells past the final day.
                    if (!DayExists(start, r * 7 + c)) continue;
                    var date = start.AddDays(r * 7 + c);
                    var cell = BuildDayCell(date, date.Month == _litMonth,date == today, multiDayLanes);
                    Grid.SetRow(cell, r);
                    Grid.SetColumn(cell, c);
                    CalGrid.Children.Add(cell);
                }

                foreach (var placement in multiDay)
                {
                    DateTime barDay = weekStart.AddDays(placement.StartColumn);
                    bool Titled() => barDay == TitleDay(placement.Event);
                    bool showTitle = Titled();
                    Border Bar()
                    {
                        var chip = BuildMonthChip(placement.Event, barDay, spanning: true, showTitle);
                        // An event that spans weeks has one bar per week, all in the same grid. The
                        // week's first day tells a screen reader which bar it is on.
                        AutomationProperties.SetName(chip, AutomationProperties.GetName(chip) + ", " +
                            barDay.ToString("D", CultureInfo.CurrentCulture));
                        chip.Margin = new Thickness(
                            placement.StartColumn == 0 ? 0 : 4,
                            MultiDayTop + placement.Row * MultiDayLaneHeight,
                            placement.StartColumn + placement.ColumnSpan == 7 ? 0 : 4,
                            0);
                        chip.VerticalAlignment = VerticalAlignment.Top;
                        Panel.SetZIndex(chip, 10);
                        Grid.SetRow(chip, (weekStart - _gridStart).Days / 7);   // the hand moves weeks between rows
                        Grid.SetColumn(chip, placement.StartColumn);
                        Grid.SetColumnSpan(chip, placement.ColumnSpan);
                        WireDrag(chip, placement.Event, chip);
                        return chip;
                    }
                    var bar = Bar();
                    CalGrid.Children.Add(bar);
                    var rebuild = TrackChip(placement.Event, barDay, CalGrid.Children, bar, Bar);
                    _barTitles.Add((barDay, () =>
                    {
                        if (Titled() == showTitle) return;
                        showTitle = !showTitle;
                        rebuild();
                    }));
                }
            }
        }

        /// <summary>The grid lines right of and under a day.</summary>
        private Thickness DayLines(DateTime date)
        {
            int at = (date - _gridStart).Days;
            // Draw separators only where another real day of this month follows. Edges
            // against spillover dates are the silhouette perimeter, not grid lines; a
            // stroke there puts the unwanted box back around the hollowed-out days.
            bool Line(int next) => SystemParameters.HighContrast || date.Month == _litMonth &&
                DayExists(_gridStart, next) && _gridStart.AddDays(next).Month == _litMonth;
            // Under the hand the last row is out of view, and another may follow it at any moment.
            bool lastRow = _pan == null && at / 7 == _gridRows - 1;
            return new Thickness(0, 0, at % 7 < 6 && Line(at + 1) ? 1 : 0, !lastRow && Line(at + 7) ? 1 : 0);
        }

        /// <summary>Draws a day's lines. One it goes without leaves its pixel empty, so the appointments keep their size
        /// and a new month under the hand does not lay them all out again.</summary>
        private void DrawLines(Border cell, DateTime date)
        {
            int at = (date - _gridStart).Days;
            var lines = DayLines(date);
            cell.BorderThickness = lines;
            cell.Padding = new Thickness(0, 0, at % 7 < 6 ? 1 - lines.Right : 0,
                _pan != null || at / 7 < _gridRows - 1 ? 1 - lines.Bottom : 0);
        }

        /// <summary>The fill a day wears when nothing points at it or selects it.</summary>
        private string RestBrushOf(DateTime date, bool inMonth) => !inMonth
            ? "CalendarOutsideMonthBrush"
            : WorkSchedule.IsDayOff(date)
                ? "CalendarWeekendBrush"
                : (date - _gridStart).Days % 7 % 2 == 0 ? "CalendarEvenColumnBrush" : "CalendarOddColumnBrush";

        private void MonthRoot_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            ResizePan();
            UpdateMonthSilhouette();
        }

        private void UpdateMonthSilhouette()
        {
            double width = MonthRoot.ActualWidth;
            double height = MonthRoot.ActualHeight;
            // The weekday header row's height (MonthView.xaml), Week's 30.
            const double headerHeight = 30;
            if (width <= 0 || height <= headerHeight || _gridRows <= 0) return;

            double cellWidth = width / 7.0;
            // Held by the hand, the grid is taller than the view and slid: its rows keep the view's height,
            // and whatever lies outside the view is cut off below.
            double cellHeight = (height - headerHeight) / (_pan?.Rows ?? _gridRows);
            double firstRow = _pan == null ? headerHeight : headerHeight - PanRows * cellHeight + _panShift;
            // The weekday names are the card's first row, so the card starts right under the view
            // tabs and the Month tab joins it, as Week's day header does.
            var geometry = new GeometryGroup { FillRule = FillRule.Nonzero };
            // The weekday row takes the card's top corners: rounded, or square where the open tab stands on
            // the corner (Shell/TitleBarToolbar.cs UpdateCardCorners). A rounded rectangle, with its lower
            // half and any square corner filled back in.
            var corners = CardCorners;
            double r = Math.Min(headerHeight / 2, Math.Max(corners.TopLeft, corners.TopRight));
            if (r > 0)
            {
                geometry.Children.Add(new RectangleGeometry(new Rect(0, 0, width, headerHeight), r, r));
                geometry.Children.Add(new RectangleGeometry(new Rect(0, r, width, headerHeight - r)));
                if (corners.TopLeft <= 0) geometry.Children.Add(new RectangleGeometry(new Rect(0, 0, r, r)));
                if (corners.TopRight <= 0) geometry.Children.Add(new RectangleGeometry(new Rect(width - r, 0, r, r)));
            }
            else geometry.Children.Add(new RectangleGeometry(new Rect(0, 0, width, headerHeight)));
            for (int row = 0; row < _gridRows; row++)
            for (int column = 0; column < 7; column++)
            {
                if (!DayExists(_gridStart, row * 7 + column)) continue;
                var date = _gridStart.AddDays(row * 7 + column);
                if (date.Month != _litMonth) continue;
                double top = firstRow + row * cellHeight, bottom = top + cellHeight;
                if (_pan != null)
                {
                    top = Math.Max(headerHeight, top);
                    bottom = Math.Min(height, bottom);
                    if (bottom <= top) continue;
                }
                geometry.Children.Add(new RectangleGeometry(new Rect(column * cellWidth, top, cellWidth, bottom - top)));
            }

            // The shape that casts the shadow goes on up behind the toolbar, where the window cuts it off, so the shadow is
            // at full strength where the card's own ends (Shell/TitleBarToolbar.cs ClipCardShade). 98SE has no shadow.
            const double behind = 40;
            var caster = new GeometryGroup { FillRule = FillRule.Nonzero };
            caster.Children.Add(geometry);
            if (ThemeManager.Current != Services.Theme.SE98) caster.Children.Add(new RectangleGeometry(new Rect(0, -behind, width, behind + headerHeight / 2)));
            MonthSilhouette.Data = caster;
            MonthSilhouetteGrain.Data = geometry;
            MonthSilhouetteInk.Clip = geometry;
        }

        private void BuildWeekdayHeader()
        {
            WeekdayHeader.Children.Clear();
            WeekdayHeader.ColumnDefinitions.Clear();
            for (int c = 0; c < 7; c++)
                WeekdayHeader.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            var names = CultureInfo.CurrentCulture.DateTimeFormat.AbbreviatedDayNames;
            for (int c = 0; c < 7; c++)
            {
                var dow = (DayOfWeek)(((int)FirstDay + c) % 7);
                var tb = CalendarChrome.Text(names[(int)dow].ToUpperInvariant(), "DimTextBrush", 10);
                tb.HorizontalAlignment = HorizontalAlignment.Center;
                tb.VerticalAlignment = VerticalAlignment.Center;
                var headerCell = new Border { Child = tb, Background = Brushes.Transparent };
                Grid.SetColumn(headerCell, c);
                WeekdayHeader.Children.Add(headerCell);
            }
        }

        private Border BuildDayCell(DateTime date, bool inMonth, bool isToday, int multiDayLanes)
        {
            // The grid's appointments (other Killendars shown alongside among them) on this day.
            var events = (_gridDays.TryGetValue(date.Date, out var onDay) ? onDay : [])
                .Where(e => !CalendarLayout.IsMultiDay(e))
                .OrderBy(e => !e.AllDay)
                .ThenBy(e => e.Start)
                .ThenBy(e => e.End)
                .ToList();

            var cell = new CalendarKeyboard.DayBorder(() => DaySelected?.Invoke(date.Date))
            {
                Cursor = Cursors.Hand,
                Tag = date
            };
            DrawLines(cell, date);
            CalendarKeyboard.MakeDay(cell, date, rows: true);
            cell.Themed(Border.BorderBrushProperty, "CardBorderBrush");

            // Days outside the current month sit back. The SELECTED day - the one the appointment
            // panel is talking about - gets the SelectionBg fill, and today gets it too whenever
            // nothing is selected. When the two differ, today falls back to a 1px accent ring so
            // the strongest mark on the grid is always the day you are actually editing.
            //
            // In-month days carry NO fill of their own. They used to paint PaneBrush, which is the
            // same color as the card underneath - so it looked identical while quietly covering
            // the card's film grain, and only the semi-transparent out-of-month cells (RowAltBrush
            // is #14FFFFFF) showed any texture. Transparent, NOT null: a Border with a null
            // Background receives no mouse events, and the cell has to stay clickable.
            //
            // SelectionBg is the family's "this one is active" fill - the same brush behind a
            // selected tool, tab or menu item. Today used to be the neutral SurfaceBrush, which is
            // the same brush the PRESS state uses, so it looked permanently half-clicked.
            // (2026-07-30)
            var content = new Grid { Margin = new Thickness(4, 3, 4, 3) };
            content.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            content.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            // The foreground follows the CELL STATE in ApplyRest/ApplyPointerState. It cannot be
            // chosen from isToday alone: today loses its fill while another day is selected, and
            // every selected non-today cell gains that fill. Ectoplasm exposed both failures at
            // once because its SelectionFg is intentionally near-black against yellow.
            var dayNum = CalendarChrome.Text(
                date.Day.ToString(),
                inMonth ? "TextBrush" : "DimTextBrush",
                11,
                isToday ? FontWeights.Bold : (FontWeight?)null);
            dayNum.HorizontalAlignment = HorizontalAlignment.Right;
            dayNum.Margin = new Thickness(0, 1, 2, 3);
            Grid.SetRow(dayNum, 0);
            content.Children.Add(dayNum);

            // A holiday from the holiday calendar is named on its day, left of the number,
            // trimmed to fit with the whole name on hover.
            string? holiday = Holidays.NameOf(date);
            if (holiday != null)
            {
                var named = CalendarChrome.Text(holiday, "DimTextBrush", 9.5);
                named.HorizontalAlignment = HorizontalAlignment.Left;
                named.TextTrimming = TextTrimming.CharacterEllipsis;
                named.Margin = new Thickness(1, 2, 22, 3);
                named.ToolTip = holiday;
                Grid.SetRow(named, 0);
                content.Children.Add(named);
            }

            var eventList = new StackPanel();
            foreach (var ev in events)
            {
                Border CellChip()
                {
                    var built = BuildMonthChip(ev, date.Date);
                    WireDrag(built, ev, cell);
                    return built;
                }
                var chip = CellChip();
                eventList.Children.Add(chip);
                TrackChip(ev, date.Date, eventList.Children, chip, CellChip);
            }

            var eventScroll = new DayScrollViewer
            {
                Content = eventList,
                Margin = new Thickness(0, multiDayLanes * MultiDayLaneHeight, 0, 0),
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                PanningMode = PanningMode.VerticalOnly,
            };
            // Each day's scroll area takes keyboard focus, so it carries the date as its name.
            AutomationProperties.SetName(eventScroll, holiday == null
                ? date.ToString("D", CultureInfo.CurrentCulture)
                : date.ToString("D", CultureInfo.CurrentCulture) + ", " + string.Format(LocaleManager.Loc("Str_Hol_DayTip"), holiday));
            Grid.SetRow(eventScroll, 1);
            content.Children.Add(eventScroll);

            DateTime scrollKey = date.Date;
            eventScroll.Loaded += (_, _) =>
            {
                if (_dayScrollOffsets.TryGetValue(scrollKey, out double offset))
                    eventScroll.ScrollToVerticalOffset(offset);
            };
            eventScroll.ScrollChanged += (_, _) =>
            {
                if (eventScroll.IsLoaded)
                    _dayScrollOffsets[scrollKey] = eventScroll.VerticalOffset;
            };

            // The ring lives on its own layer rather than on the cell's BorderThickness, because
            // that thickness is the GRID LINE (0,0,1,1, suppressed on the last column and row) -
            // reusing it for the today marker would blow a hole in the grid.
            var ring = new Border
            {
                BorderThickness = new Thickness(1),
                IsHitTestVisible = false,
                Visibility = Visibility.Collapsed,
            };
            ring.Themed(Border.BorderBrushProperty, "PrimaryBrush");
            _rings[date.Date] = ring;

            var layers = new Grid();
            layers.Children.Add(content);
            var hoverGrain = new Border
            {
                IsHitTestVisible = false,
                Visibility = Visibility.Collapsed,
            };
            hoverGrain.SetResourceReference(OpacityProperty, "GrainOpacity");
            layers.Children.Add(hoverGrain);
            layers.Children.Add(ring);
            cell.Child = layers;

            _cells[date.Date] = (cell, dayNum, inMonth, isToday, RestBrushOf(date, inMonth));
            RepaintDay(date);
            // Looked up when it is needed: a drag of the hand moves the day in and out of the month (RepaintMonth).
            void Point(string? background = null)
            {
                if (!_cells.TryGetValue(date.Date, out var day)) return;
                ApplyPointerState(cell, dayNum, day.InMonth, background ??
                    (day.RestBrush == "CalendarWeekendBrush" ? "CalendarWeekendHoverBrush" : "CalendarDayHoverBrush"));
            }
            cell.MouseEnter += (_, _) =>
            {
                Point();
                hoverGrain.Background = AlignedGrain(hoverGrain);
                hoverGrain.Visibility = Visibility.Visible;
            };
            cell.MouseLeave += (_, _) =>
            {
                hoverGrain.Visibility = Visibility.Collapsed;
                RepaintDay(date);
            };

            // Clicking a day opens that day's agenda in the sidebar - viewing first, editing
            // behind an Edit action. The context menu below still offers the explicit create.
            // (2026-07-30)
            cell.MouseLeftButtonDown += (_, e) =>
            {
                e.Handled = true;
                // Press state: one tier brighter than hover, so the click is acknowledged before
                // the sidebar slides out. MouseLeave restores it if the pointer moves away first.
                Point("SurfaceBrush");
                DaySelected?.Invoke(date.Date);
            };
            cell.MouseLeftButtonUp += (_, _) => Point();
            // Right-click is the explicit create, for anyone who wants to skip the agenda.
            CalendarChrome.LazyCard(cell, () => CalendarChrome.DayMenu(date.Date.AddHours(9), d => SlotSelected?.Invoke(d)));

            return cell;
        }

        /// <summary>
        /// Month translates the shared four-step density scale into progressively richer event
        /// marks: stripe, title, start time + title, then a taller two-line full time range/title
        /// card. This gives the
        /// rail control a visible purpose without pretending a month grid has hourly subdivisions.
        /// Tooltips retain the full title/time/location at every level.
        /// </summary>
        /// <summary>Month's own tiles on the shared appointment card: add on this day, and shrink
        /// or expand. Runs when the card first opens, never at render.</summary>
        /// <paramref name="day"/> is the cell the chip sits in, which for a bar that spans weeks
        /// is that week's first day of it, not the appointment's start.
        private void ExtendChipCard(ContextMenu menu, System.Collections.Generic.List<KillerFamily.Controls.CardTile> tiles,
                                    Guid shrinkKey, bool shrunk, DateTime day)
        {
            // E710 is Add, as on the day cell's card. Chevron-down expands detail and chevron-up
            // collapses it.
            tiles.Add(new KillerFamily.Controls.CardTile(char.ConvertFromUtf32(0xE710),
                Services.LocaleManager.Loc("Str_Ctx_AddAppointment"), "N", () => SlotSelected?.Invoke(day.Date.AddHours(9))));
            tiles.Add(new KillerFamily.Controls.CardTile(char.ConvertFromUtf32(shrunk ? 0xE70D : 0xE70E),
                Services.LocaleManager.Loc(shrunk ? "Str_Ctx_Expand" : "Str_Ctx_Shrink"), "Ctrl+Shift+M",
                () => ToggleAppointmentSize(shrinkKey)) { Id = "shrink" });   // one name for both glyphs on a customized card
            menu.PreviewKeyDown += (_, e) =>
            {
                if (Controls.KillendarCards.Editing(menu)) return;
                // N is the Add tile's key, as it is on the day cell's card.
                if (e.Key == Key.N && Keyboard.Modifiers == ModifierKeys.None)
                {
                    e.Handled = true;
                    menu.IsOpen = false;
                    SlotSelected?.Invoke(day.Date.AddHours(9));
                    return;
                }
                if (e.Key != Key.M ||
                    (Keyboard.Modifiers & (ModifierKeys.Control | ModifierKeys.Shift)) !=
                    (ModifierKeys.Control | ModifierKeys.Shift)) return;
                e.Handled = true;
                menu.IsOpen = false;
                ToggleAppointmentSize(shrinkKey);
            };
        }

        private Border BuildMonthChip(CalendarEvent ev, DateTime day, bool spanning = false, bool showTitle = true)
        {
            Guid shrinkKey = ev.SeriesKey;
            bool shrunk = _shrunkAppointments.Contains(shrinkKey);
            int detail = shrunk ? 0 : CalendarChrome.Density;
            var chip = CalendarChrome.Chip(ev, OnChipClick,
                showTime: detail == 2, showEndTime: false, extendCard: (menu, tiles) => ExtendChipCard(menu, tiles, shrinkKey, shrunk, day));
            chip.KeyDown += (_, e) =>
            {
                if (e.Key != Key.M ||
                    (Keyboard.Modifiers & (ModifierKeys.Control | ModifierKeys.Shift)) !=
                    (ModifierKeys.Control | ModifierKeys.Shift)) return;
                e.Handled = true;
                ToggleAppointmentSize(shrinkKey);
            };

            if (!showTitle)
            {
                chip.Child = null;
            }

            if (detail == 0)
            {
                chip.Child = null;
                chip.Height = 5;
                chip.MinHeight = 5;
                chip.Padding = new Thickness(0);
                chip.Margin = new Thickness(0, 2, 0, 2);
            }
            else if (detail == 3 && !spanning)
            {
                // The previous top two settings differed only by a few characters at the start
                // of the same tiny line, so in practice month view appeared to have two density
                // levels. Give the richest setting an actual second line and a little height.
                Brush foreground = (chip.Child as TextBlock)?.Foreground ?? Brushes.White;
                string title = string.IsNullOrWhiteSpace(ev.Title)
                    ? Services.LocaleManager.Loc("Str_Cal_NoTitle") : ev.Title;
                string time = ev.AllDay
                    ? Services.LocaleManager.Loc("Str_Cal_AllDay")
                    : Services.DateFormatManager.CompactTime(ev.Start) + "-" + Services.DateFormatManager.CompactTime(ev.End);

                var lines = new StackPanel { Margin = new Thickness(0) };
                lines.Children.Add(new TextBlock
                {
                    Text = time,
                    FontSize = 8.5,
                    Foreground = foreground,
                    TextTrimming = TextTrimming.CharacterEllipsis,
                });
                lines.Children.Add(new TextBlock
                {
                    Text = title,
                    FontSize = 10,
                    Foreground = foreground,
                    TextTrimming = TextTrimming.CharacterEllipsis,
                });
                chip.Child = lines;
                chip.Padding = new Thickness(4, 1, 4, 2);
            }

            if (spanning && detail > 0)
            {
                chip.Height = 16;
                chip.MinHeight = 16;
                chip.Padding = new Thickness(4, 1, 4, 1);
            }

            return chip;
        }

        // date -> the cell and what it is, so a selection change can repaint two cells instead of
        // rebuilding all 42 (each of which re-queries the store for its events).
        private readonly System.Collections.Generic.Dictionary<DateTime, (Border Cell, TextBlock DayNum, bool InMonth, bool IsToday, string RestBrush)> _cells = [];
        private readonly System.Collections.Generic.Dictionary<DateTime, Border> _rings = [];

        /// <summary>
        /// The cell's resting appearance for the current selection. Called on build, on mouse
        /// leave, and when the selected day moves.
        /// </summary>
        private void ApplyRest(Border cell, TextBlock dayNum, DateTime date, bool inMonth, bool isToday, string restBrush)
        {
            bool selected = _selectedDay == date;
            // Today keeps the fill only while nothing is selected; otherwise the fill belongs to
            // the day being edited and today wears the ring instead.
            bool todayFilled = isToday && _selectedDay == null;

            if (selected || todayFilled)
            {
                cell.SetResourceReference(Border.BackgroundProperty, "SelectionBg");
                dayNum.SetResourceReference(TextBlock.ForegroundProperty, "SelectionFg");
            }
            else
            {
                if (inMonth)
                    cell.SetResourceReference(Border.BackgroundProperty, restBrush);
                else
                    cell.Background = Brushes.Transparent;
                dayNum.SetResourceReference(TextBlock.ForegroundProperty, inMonth ? "TextBrush" : "DimTextBrush");
            }

            if (_rings.TryGetValue(date, out var ring))
                ring.Visibility = isToday && !todayFilled && !selected
                                  ? Visibility.Visible : Visibility.Collapsed;
        }

        private static void ApplyPointerState(Border cell, TextBlock dayNum, bool inMonth, string background)
        {
            cell.SetResourceReference(Border.BackgroundProperty, background);
            dayNum.SetResourceReference(TextBlock.ForegroundProperty, inMonth ? "TextBrush" : "DimTextBrush");
        }

        /// <summary>Re-apply one day's resting appearance, if that day is on screen.</summary>
        private void RepaintDay(DateTime? date)
        {
            if (date is not DateTime d) return;
            if (_cells.TryGetValue(d.Date, out var e))
                ApplyRest(e.Cell, e.DayNum, d.Date, e.InMonth, e.IsToday, e.RestBrush);
        }

        internal bool ToggleFocusedAppointmentSize()
        {
            if (_focusedAppointmentKey is not Guid key) return false;
            ToggleAppointmentSize(key);
            return true;
        }

        private void ToggleAppointmentSize(Guid key)
        {
            if (!_shrunkAppointments.Remove(key)) _shrunkAppointments.Add(key);
            Settings.Set(ShrunkAppointmentsSetting,
                string.Join(",", _shrunkAppointments.OrderBy(x => x)));
            // Only that appointment's chips change. The grid's lanes have a fixed height, so
            // nothing else moves and the rest of the month keeps its elements.
            foreach (var rebuild in _chipRebuilds.Where(c => c.Key == key).Select(c => c.Rebuild).ToList())
                rebuild();
        }

        // Each chip in the grid, its day, and how to draw it again in place. Cleared by Rebuild; the hand drops the
        // days it slides out (MonthView.Pan.cs SlideWeeks).
        private readonly System.Collections.Generic.List<(Guid Key, DateTime Day, Action Rebuild)> _chipRebuilds = [];
        // Each multi-day bar, its first day, and how to draw it again if it should now have, or lose, its title.
        private readonly System.Collections.Generic.List<(DateTime Day, Action Retitle)> _barTitles = [];

        /// <summary>Records how to swap a chip for a freshly built one at the same spot in its
        /// panel, keeping keyboard focus on it.</summary>
        private Action TrackChip(CalendarEvent ev, DateTime day, UIElementCollection children, Border chip, Func<Border> build)
        {
            var current = chip;
            void Swap()
            {
                int index = children.IndexOf(current);
                if (index < 0) return;
                bool focused = current.IsKeyboardFocusWithin;
                var next = build();
                children.RemoveAt(index);
                children.Insert(index, next);
                current = next;
                if (focused) next.Focus();
            }
            _chipRebuilds.Add((ev.SeriesKey, day, Swap));
            return Swap;
        }

        private void OnChipClick(CalendarEvent ev)
        {
            _focusedAppointmentKey = ev.SeriesKey;
            EventSelected?.Invoke(ev);
        }

        /// <summary>The dropped start as a delta in whole days between the grabbed and released cells.</summary>
        internal static DateTime DroppedStart(DateTime eventStart, DateTime grabCellDay, DateTime dropCellDay, bool allDay)
        {
            // Clamped: an appointment grabbed late in a long span and dropped on the first or last
            // supported day would otherwise land outside the date range.
            var day = AddDaysClamped(eventStart.Date, (dropCellDay.Date - grabCellDay.Date).Days);
            return allDay ? day : day + eventStart.TimeOfDay;
        }

        /// <summary>The day under a point in CalGrid (uniform star rows and columns over the grid start).</summary>
        private DateTime CellDayAt(Point p)
        {
            int rows = Math.Max(1, CalGrid.RowDefinitions.Count);
            int c = (int)Math.Max(0, Math.Min(6, p.X / (CalGrid.ActualWidth / 7)));
            int r = (int)Math.Max(0, Math.Min(rows - 1, p.Y / (CalGrid.ActualHeight / rows)));
            return AddDaysClamped(_gridStart, r * 7 + c).Date;
        }

        /// <summary>
        /// Drag a chip to another day (2026-07-31). Same shape as TimeGridView.WireDrag:
        /// the chip rides a RenderTransform, a press that never travels stays a click, and
        /// everything is read BEFORE ReleaseMouseCapture - that release fires LostMouseCapture,
        /// which resets the drag state (the lesson the week grid taught the same day). The drop
        /// cell is plain arithmetic: uniform star rows and columns over StartOfGrid.
        /// The chip's z-order is per-panel, so the CELL is lifted while in flight - lifting only
        /// the chip would slide it underneath every later-built neighbor cell. A day-cell chip
        /// is also clipped by its cell's ScrollViewer, so it travels as a ghost on DragOverlay.
        /// </summary>
        private void WireDrag(Border chip, CalendarEvent ev, UIElement dragLayer)
        {
            if (ev.SourceCalendar.Length > 0) return;   // another Killendar's: read only
            var move = new TranslateTransform();
            chip.RenderTransform = move;

            Point start = default;
            DateTime grabDay = default;
            bool dragging = false;
            // The family grab cursor: open hand over the chip, closed hand while it is carried.
            chip.Cursor = Controls.DragCursors.Open;

            // A day-cell chip lives inside its cell's ScrollViewer, whose presenter clips it to
            // the cell however far its transform carries it. So a cell chip stays home, dimmed,
            // and a ghost painted from it with a VisualBrush rides the overlay above the whole
            // grid. A multi-day bar is a direct CalGrid child and still moves itself.
            bool usesGhost = dragLayer != chip;
            System.Windows.Shapes.Rectangle? ghost = null;
            var ghostMove = new TranslateTransform();

            void Reset()
            {
                dragging = false;
                DragCommit.EndFor(chip);
                Controls.DragCursors.EndDrag();
                move.X = move.Y = 0;
                chip.Opacity = 1.0;
                Panel.SetZIndex(dragLayer, dragLayer == chip ? 10 : 0);
                if (ghost != null)
                {
                    DragOverlay.Children.Remove(ghost);
                    ghost = null;
                }
            }

            void ShowGhost()
            {
                if (chip.ActualWidth <= 0 || chip.ActualHeight <= 0) return;
                var at = chip.TranslatePoint(new Point(0, 0), DragOverlay);
                ghostMove.X = ghostMove.Y = 0;
                ghost = new System.Windows.Shapes.Rectangle
                {
                    Width = chip.ActualWidth,
                    Height = chip.ActualHeight,
                    IsHitTestVisible = false,
                    RenderTransform = ghostMove,
                    Fill = new VisualBrush(chip)
                    {
                        Stretch = Stretch.None,
                        AlignmentX = AlignmentX.Left,
                        AlignmentY = AlignmentY.Top,
                    },
                };
                Canvas.SetLeft(ghost, at.X);
                Canvas.SetTop(ghost, at.Y);
                DragOverlay.Children.Add(ghost);
            }

            chip.AddHandler(MouseLeftButtonDownEvent, new MouseButtonEventHandler((_, e) =>
            {
                start = e.GetPosition(CalGrid);
                grabDay = CalGrid.ActualWidth < 1 || CalGrid.ActualHeight < 1 ? ev.Start.Date : CellDayAt(start);
                dragging = false;
                chip.CaptureMouse();
            }), handledEventsToo: true);

            chip.MouseMove += (_, e) =>
            {
                if (!chip.IsMouseCaptured) return;
                var p = e.GetPosition(CalGrid);
                double dx = p.X - start.X, dy = p.Y - start.Y;
                if (!dragging &&
                    (Math.Abs(dx) >= SystemParameters.MinimumHorizontalDragDistance ||
                     Math.Abs(dy) >= SystemParameters.MinimumVerticalDragDistance))
                {
                    dragging = true;
                    DragCommit.BeginFor(chip);       // Escape now snaps it home
                    Controls.DragCursors.BeginDrag();
                    chip.Opacity = 0.7;
                    Panel.SetZIndex(dragLayer, 99);
                    if (usesGhost) ShowGhost();
                }
                if (!dragging) return;
                if (ghost != null) { ghostMove.X = dx; ghostMove.Y = dy; }
                else { move.X = dx; move.Y = dy; }
            };

            chip.AddHandler(MouseLeftButtonUpEvent, new MouseButtonEventHandler((_, e) =>
            {
                if (!chip.IsMouseCaptured) return;
                bool wasDragging = dragging;
                var p = e.GetPosition(CalGrid);
                chip.ReleaseMouseCapture();          // fires LostMouseCapture -> Reset()
                if (!wasDragging) return;

                // Let go off the grid (the weekday header, the sidebar, the toolbar): it snaps
                // home rather than landing on the nearest edge cell.
                // The grid is taller than what shows of it once the hand has moved it, so CalClip is what counts.
                if (!DragCommit.Lands(e.GetPosition(CalClip), new Rect(0, 0, CalClip.ActualWidth, CalClip.ActualHeight))) return;
                var target = CellDayAt(p);

                // Month moves the start by the whole days between the grabbed and released cells,
                // so grabbing a spanning bar on its fourth day moves it by the pointer's travel.
                // The clock is kept; the controller keeps an all-day event's span.
                EventDropped?.Invoke(ev, DroppedStart(ev.Start, grabDay, target, ev.AllDay));
            }), handledEventsToo: true);

            chip.LostMouseCapture += (_, _) => Reset();
        }
    }
}
