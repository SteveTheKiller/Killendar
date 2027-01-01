using System.Windows.Input;
using System.Windows.Media;
using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using Killendar.Models;
using Killendar.Services;

namespace Killendar.Views
{
    /// <summary>
    /// A flat, scrolling list of what is coming up, grouped by day. Shows the chosen number of
    /// days (60 unless the date settings menu says otherwise) from the anchor forward: an agenda is for reading ahead, so it deliberately does not page backwards
    /// the way the grid views do - prev/next shifts the window by the horizon, a month at most
    /// (see StepBy).
    /// </summary>
    internal sealed partial class AgendaView : UserControl, ICalendarView
    {
        /// <summary>The agenda lengths the date settings menu offers.</summary>
        internal static readonly int[] HorizonChoices = [7, 14, 30, 60, 90, 180, 365];
        internal const string HorizonSetting = "AgendaDays";
        private const int DefaultHorizon = 60;

        internal static int HorizonDays(string? setting) =>
            int.TryParse(setting, out int days) && Array.IndexOf(HorizonChoices, days) >= 0 ? days : DefaultHorizon;

        private static int WindowDays => HorizonDays(Settings.Get(HorizonSetting));
        private const double ColumnMinWidth = 480;
        private const double ColumnGap = 24;

        private EventStore? _store;
        private DateTime _anchor = DateTime.Today;
        private readonly Grid _host = new();   // the list shown, and its neighbors while the hand slides them

        /// <summary>One stretch of dates: the view's own, or a neighbor the hand is sliding in (AgendaView.Pan.cs).</summary>
        private sealed class Page
        {
            public readonly Grid List = new() { Margin = new Thickness(16, 10, 16, 16) };
            public readonly ScrollViewer Scroller;
            public readonly List<StackPanel> DayGroups = [];
            public int Columns = 1;

            public Page()
            {
                Scroller = new ScrollViewer
                {
                    VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                    HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                    Content = List,
                };
                Controls.ScrollFade.SetEdges(Scroller, Controls.FadeEdges.Top | Controls.FadeEdges.Bottom);
            }
        }

        /// <summary>The scroller of the list the view, or the drag, is anchored on.</summary>
        internal ScrollViewer Scroller => _pages[0].Scroller;

        public event Action<CalendarEvent>? EventSelected;
        public event Action<DateTime>? DaySelected;
        public event Action<DateTime>? SlotSelected;

        /// <summary>
        /// Never raised - an agenda list has no hour grid to make denser. Declared with empty
        /// accessors rather than as a field: a field-like event that nothing raises is CS0067,
        /// and the interface still has to be satisfied.
        /// </summary>
        public event Action<int>? DensityStepped { add { } remove { } }

        public AgendaView()
        {
            Content = _host;
            BuildPage(0);
            _host.SizeChanged += (_, _) => PlacePages();
            InitPan();
            SetResourceReference(AutomationProperties.NameProperty, "Str_View_Agenda");
        }

        public DateTime Anchor
        {
            get => _anchor;
            set { DropPan(); _anchor = value; Rebuild(); }
        }

        /// <summary>
        /// Accepted and ignored: the agenda is a list of the days that HAVE appointments, so the
        /// day being composed is usually not on screen to mark. Nothing to draw, and pretending
        /// otherwise would mean silently scrolling the list while someone types a date.
        /// </summary>
        public void SetSelection(DateTime? day, TimeSpan? timeOfDay) { }

        public string PeriodLabel
        {
            get
            {
                var end = _anchor.Date.AddDays(WindowDays - 1);
                return $"{_anchor:MMM d} - {end:MMM d, yyyy}";
            }
        }

        // The day of the month a run of monthly pages started on, and the date the last page
        // landed on. A page from any other date starts a new run.
        private int _pageDay;
        private DateTime? _lastPage;

        public DateTime Step(DateTime from, int direction)
        {
            if (_lastPage != from.Date) _pageDay = from.Day;
            var next = StepOnDay(from, direction, _pageDay);
            _lastPage = next.Date;
            return next;
        }

        /// <summary>One page on. A monthly page goes back to the run's own day where the month has it, so
        /// January 31 pages to February 28 and then March 31, not March 28.</summary>
        private static DateTime StepOnDay(DateTime from, int direction, int day)
        {
            var next = StepBy(from, direction, WindowDays);
            return next == from.AddMonths(direction)
                ? new DateTime(next.Year, next.Month, Math.Min(day, DateTime.DaysInMonth(next.Year, next.Month)))
                : next;
        }

        /// <summary>
        /// One page of the agenda: the shorter of the horizon and a calendar month. A 7, 14 or 30
        /// day agenda never jumps over days it has not shown, and a longer one pages by a month,
        /// which keeps the anchor on the same date of the month.
        /// </summary>
        internal static DateTime StepBy(DateTime from, int direction, int horizonDays)
        {
            var month = from.AddMonths(direction);
            return Math.Abs((month - from).TotalDays) <= horizonDays ? month : from.AddDays(direction * horizonDays);
        }

        public void Initialize(EventStore store)
        {
            _store = store;
            Rebuild();
        }

        public void Refresh() => Rebuild();

        private void Rebuild()
        {
            foreach (var kv in _pages) Fill(kv.Value, PageAnchor(kv.Key));
        }

        private void BuildPage(int index)
        {
            var page = new Page();
            page.Scroller.SizeChanged += (_, _) => ArrangeDays(page);
            _pages[index] = page;
            _host.Children.Add(page.Scroller);
            Fill(page, PageAnchor(index));
        }

        private void Fill(Page page, DateTime anchor)
        {
            if (_store == null) return;
            page.List.Children.Clear();
            page.DayGroups.Clear();

            var from = anchor.Date;
            var to = from.AddDays(WindowDays);
            var events = ShownCalendars.With(_store.GetInRange(from, to), from, to);

            if (events.Count == 0)
            {
                var empty = CalendarChrome.Text(Services.LocaleManager.Loc("Str_Cal_AgendaEmpty"), "DimTextBrush", 12);
                empty.Margin = new Thickness(0, 24, 0, 0);
                empty.HorizontalAlignment = HorizontalAlignment.Center;
                page.List.Children.Add(empty);
                ArrangeDays(page, force: true);
                return;
            }

            // Group by the day each event starts on, clamped to the window so a long-running
            // event that began before the window still shows on the first visible day.
            var byDay = new SortedDictionary<DateTime, List<CalendarEvent>>();
            foreach (var ev in events)
            {
                var key = ev.Start.Date < from ? from : ev.Start.Date;
                if (!byDay.TryGetValue(key, out var bucket))
                {
                    bucket = [];
                    byDay[key] = bucket;
                }
                bucket.Add(ev);
            }

            var today = DateTime.Today;
            foreach (var kv in byDay)
            {
                var group = new StackPanel { VerticalAlignment = VerticalAlignment.Top };
                page.DayGroups.Add(group);
                page.List.Children.Add(group);
                var date = kv.Key;
                bool isToday = date == today;

                // The day heading opens that day's agenda in the sidebar, same as a Month cell
                // or a Week/Day column header; the context menu keeps the explicit create.
                // (2026-07-30)
                var head = new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    Margin = new Thickness(0, 14, 0, 4),
                    Background = Brushes.Transparent,
                    Cursor = Cursors.Hand
                };
                var headDate = date;
                head.MouseLeftButtonDown += (_, e) =>
                {
                    e.Handled = true;
                    DaySelected?.Invoke(headDate.Date);
                };
                var dayName = CalendarChrome.Text(
                    isToday ? Services.LocaleManager.Loc("Str_Cal_Today") : date.ToString("dddd").ToUpperInvariant(),
                    isToday ? "PrimaryBrush" : "MutedTextBrush", 10,
                    isToday ? FontWeights.Bold : (FontWeight?)null);
                dayName.Margin = new Thickness(0, 0, 8, 0);
                dayName.VerticalAlignment = VerticalAlignment.Center;
                // The culture's own month-and-day order ("October 22", "22. Oktober").
                var dayDate = CalendarChrome.Text(
                    date.ToString(System.Globalization.CultureInfo.CurrentCulture.DateTimeFormat.MonthDayPattern), "TextBrush", 13);
                dayDate.VerticalAlignment = VerticalAlignment.Center;
                head.Children.Add(dayName);
                head.Children.Add(dayDate);
                // The click stays on the panel; the border around it is what the keyboard and a
                // screen reader reach, so it carries the create menu too (Shift+F10 opens the
                // focused element's menu, never a child's). The margin moves out so the focus
                // ring hugs the heading.
                var headBox = new CalendarKeyboard.DayBorder(() => DaySelected?.Invoke(headDate.Date))
                {
                    Child = head, Margin = head.Margin, HorizontalAlignment = HorizontalAlignment.Left,
                };
                CalendarChrome.LazyCard(headBox, () => CalendarChrome.DayMenu(headDate.Date.AddHours(9), d => SlotSelected?.Invoke(d)));
                head.Margin = new Thickness(0);
                CalendarKeyboard.MakeDay(headBox, headDate, rows: false);
                group.Children.Add(headBox);

                var rule = new Border { BorderThickness = new Thickness(0, 0, 0, 1), Margin = new Thickness(0, 0, 0, 4) };
                rule.Themed(Border.BorderBrushProperty, "CardBorderBrush");
                group.Children.Add(rule);

                foreach (var ev in kv.Value)
                    group.Children.Add(BuildRow(ev));
            }
            ArrangeDays(page, force: true);
        }

        private void ArrangeDays(Page page, bool force = false)
        {
            // Reserve the scrollbar width even when it is hidden, so changing the number of
            // columns cannot repeatedly cross the breakpoint by changing scrollbar visibility.
            double available = _host.ActualWidth - SystemParameters.VerticalScrollBarWidth - 32;
            int columns = available >= ColumnMinWidth * 2 + ColumnGap ? 2 : 1;
            if (!force && columns == page.Columns) return;
            page.Columns = columns;
            var list = page.List;
            var groups = page.DayGroups;
            list.ColumnDefinitions.Clear();
            list.RowDefinitions.Clear();
            list.ColumnDefinitions.Add(new ColumnDefinition());
            if (columns == 2)
            {
                list.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(ColumnGap) });
                list.ColumnDefinitions.Add(new ColumnDefinition());
            }
            for (int i = 0; i < groups.Count; i++)
            {
                if (i % columns == 0)
                    list.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                Grid.SetRow(groups[i], i / columns);
                Grid.SetColumn(groups[i], (i % columns) * 2);
                // The gap over a day's heading parts it from the day before. The first row has no day before,
                // so its headings sit at the list's own 10px inset instead of 24px down the card.
                if (groups[i].Children.Count > 0 && groups[i].Children[0] is FrameworkElement headBox)
                    headBox.Margin = new Thickness(0, i < columns ? 0 : 14, 0, 4);
            }
            if (groups.Count == 0 && list.Children.Count != 0)
                Grid.SetColumnSpan(list.Children[0], list.ColumnDefinitions.Count);
        }

        private Grid BuildRow(CalendarEvent ev)
        {
            var row = new Grid { Margin = new Thickness(0, 2, 0, 2) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(136) });   // "12:44 AM - 12:44 AM" on one line
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            var time = CalendarChrome.Text(ev.TimeLabel, "MutedTextBrush", 11, null, "Consolas");
            time.VerticalAlignment = VerticalAlignment.Center;
            time.TextWrapping = TextWrapping.Wrap;
            time.Margin = new Thickness(0, 0, 8, 0);
            Grid.SetColumn(time, 0);
            row.Children.Add(time);

            var chip = CalendarChrome.Chip(ev, e => EventSelected?.Invoke(e), compact: false);
            chip.HorizontalAlignment = HorizontalAlignment.Stretch;
            Grid.SetColumn(chip, 1);
            row.Children.Add(chip);

            return row;
        }
    }
}
