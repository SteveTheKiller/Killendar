using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Killendar.Models;
using Killendar.Services;

namespace Killendar.Screens
{
    /// <summary>What is on the screen most of the time: the month's name with the way to the next and the
    /// last one, the month, and the chosen day's appointments under it or, on a wide screen, beside it.</summary>
    internal sealed class CalendarPane : DockPanel
    {
        private const double HeadHeight = 50, FootHeight = 28, WeekdayHeight = 24;

        private readonly AppView _app;
        private readonly Grid _body = new(), _month = new();
        private readonly StackPanel _day = new() { Spacing = 6, Margin = new(12, 4, 12, 12) };
        private readonly Dictionary<DateTime, Tap> _cells = [];
        private Dictionary<DateTime, List<CalendarEvent>> _events = [];
        private ScrollViewer _dayScroll = new();
        private Border? _head, _foot;
        private DateTime _today;
        private bool _beside;

        internal CalendarPane(AppView app)
        {
            _app = app;
            _today = Chosen = app.Today;
            // The months follow the finger up and down. From side to side is for the panel.
            _month.Background = Brushes.Transparent;
            _month.AddHandler(PointerPressedEvent, Pressed, RoutingStrategies.Tunnel, true);
            _month.AddHandler(PointerMovedEvent, Moved, RoutingStrategies.Tunnel, true);
            _month.AddHandler(PointerReleasedEvent, Released, RoutingStrategies.Tunnel, true);
        }

        private Kit K => _app.Kit;
        private Words W => _app.Kit.W;

        internal DateTime Chosen { get; private set; }

        /// <summary>The names over the columns, from the first day of the week on.</summary>
        internal IReadOnlyList<string> WeekdayNames { get; private set; } = [];

        internal void Build()
        {
            Children.Clear();
            _head = new Border { Height = HeadHeight };
            SetDock(_head, Dock.Top);
            const string copyright = "© 2026 Steve the Killer";
            var line = K.Text(copyright, 13, "MutedTextBrush");
            (line.Opacity, line.FlowDirection) = (0.8, FlowDirection.LeftToRight);
            var site = K.Button(line, copyright, () => _app.Browse("thekiller.net"), 0);
            (site.Height, site.HorizontalAlignment) = (FootHeight, HorizontalAlignment.Stretch);
            AutomationProperties.SetControlTypeOverride(site, AutomationControlType.Hyperlink);
            _foot = new Border { Child = site };
            SetDock(_foot, Dock.Bottom);
            _body.Children.Clear();
            _dayScroll.Content = null;
            _dayScroll = Dialogs.Scroll(_day);
            _body.Children.AddRange([_month, _dayScroll]);
            Children.AddRange([_head, _foot, _body]);
            Arrange();
            Place();
            Refresh();
        }

        /// <summary>Keeps clear of what the system draws over, on the sides where nothing else does.</summary>
        internal void Place()
        {
            if (_head == null || _foot == null) return;
            var safe = _app.Safe;
            Margin = new(_app is { IsWide: true, IsPanelOpen: true } ? 0 : safe.Left, safe.Top, safe.Right, safe.Bottom);
            _foot.IsVisible = !_app.IsKeyboardOpen;
        }

        protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
        {
            base.OnPropertyChanged(change);
            if (change.Property == BoundsProperty && _beside != Bounds.Width > Bounds.Height * 1.2) Arrange();
        }

        private void Arrange()
        {
            _beside = Bounds.Width > Bounds.Height * 1.2;
            _body.RowDefinitions = new(_beside ? "*" : "54*,46*");
            _body.ColumnDefinitions = new(_beside ? "3*,2*" : "*");
            Grid.SetRow(_dayScroll, _beside ? 0 : 1);
            Grid.SetColumn(_dayScroll, _beside ? 1 : 0);
        }

        // ---- Which day ----

        internal void GoTo(DateTime day)
        {
            bool sameMonth = (day.Year, day.Month) == (Chosen.Year, Chosen.Month);
            var before = Chosen;
            Chosen = day.Date;
            if (!sameMonth) { Refresh(); return; }
            Paint(before);
            Paint(Chosen);
            FillHead();
            FillDay();
        }

        // This month comes back to today and every other one starts with its first day.
        private void Turn(int months)
        {
            var first = new DateTime(Chosen.Year, Chosen.Month, 1);
            if (months > 0 ? first >= new DateTime(9999, 12, 1) : first <= DateTime.MinValue) return;
            first = first.AddMonths(months);
            GoTo((first.Year, first.Month) == (_today.Year, _today.Month) ? _today : first);
        }

        /// <summary>The app is looked at again, maybe on another day than it was left.</summary>
        internal void NewDay()
        {
            if (_today == _app.Today) return;
            bool wasToday = Chosen == _today;
            _today = _app.Today;
            if (wasToday) Chosen = _today;
            Refresh();
        }

        // ---- The month ----

        private static DateTime Clamp(DateTime day, int days) =>
            new(Math.Clamp(day.Ticks + days * TimeSpan.TicksPerDay, 0, DateTime.MaxValue.Date.Ticks));

        /// <summary>Reads the appointments again and draws all of it. Empty while nothing is open.</summary>
        internal void Refresh()
        {
            if (_head == null) return;
            _month.Children.Clear();
            _cells.Clear();
            _events = [];
            WeekdayNames = [];
            FillHead();
            if (_app.Store.IsOpen) FillMonth();
            FillDay();
        }

        private void FillHead()
        {
            _head!.Child = null;
            if (!_app.Store.IsOpen) return;
            var name = K.Painted(Chosen.ToString("Y", CultureInfo.CurrentCulture), 25, "PeriodLabelBrush");
            AutomationProperties.SetHeadingLevel(name, 1);
            var row = new DockPanel { Margin = new(4, 0) };
            void Put(Control control, Dock side) { SetDock(control, side); row.Children.Add(control); }
            Put(K.IconButton("left", W["Cal_PrevMonth"], () => Turn(-1), 17), Dock.Left);
            Put(K.IconButton("right", W["Cal_NextMonth"], () => Turn(1), 17), Dock.Right);
            if (Chosen != _today) Put(K.TextButton(W["Btn_Today"], () => GoTo(_today)), Dock.Right);
            row.Children.Add(new Viewbox { StretchDirection = StretchDirection.DownOnly, HorizontalAlignment = HorizontalAlignment.Left, Margin = new(4, 0), Child = name });
            _head.Child = row;
        }

        private void FillMonth()
        {
            var first = new DateTime(Chosen.Year, Chosen.Month, 1);
            var start = Clamp(first, -(((int)first.DayOfWeek - (int)WeekStartManager.FirstDay + 7) % 7));
            int days = (first - start).Days + DateTime.DaysInMonth(first.Year, first.Month), rows = (days + 6) / 7;
            var end = Clamp(start, rows * 7);
            var events = ShownCalendars.With(_app.Store.GetInRange(start, end), start, end);
            _events = CalendarLayout.ByDay(events, start, rows * 7);

            _month.RowDefinitions = new(WeekdayHeight.ToString(CultureInfo.InvariantCulture) + string.Concat(Enumerable.Repeat(",*", rows)));
            _month.ColumnDefinitions = new("*,*,*,*,*,*,*");
            var format = CultureInfo.CurrentCulture.DateTimeFormat;
            WeekdayNames = [.. Enumerable.Range(0, 7).Select(i => format.GetAbbreviatedDayName((DayOfWeek)(((int)WeekStartManager.FirstDay + i) % 7)))];
            for (int i = 0; i < 7; i++)
            {
                var name = K.Text(WeekdayNames[i], 12, "MutedTextBrush", TextWrapping.NoWrap);
                name.HorizontalAlignment = HorizontalAlignment.Center;
                Put(name, 0, i);
            }
            for (int i = 0; i < rows * 7 && start.Ticks + i * TimeSpan.TicksPerDay <= DateTime.MaxValue.Date.Ticks; i++)
            {
                var day = start.AddDays(i);
                var cell = new Tap { Tag = day, HorizontalContentAlignment = HorizontalAlignment.Stretch, VerticalContentAlignment = VerticalAlignment.Stretch };
                cell.Click += (_, _) => GoTo(day);
                string[] heard = [day.ToString("D", CultureInfo.CurrentCulture), .. Holidays.NameOf(day) is { } holiday ? [holiday] : Array.Empty<string>(), .. On(day).Select(TitleOf)];
                AutomationProperties.SetName(cell, string.Join(", ", heard));
                _cells[day] = cell;
                // Lines run only between two days of the month, as in the Windows app.
                bool Mine(int at) => at < rows * 7 && Clamp(start, at) is var other && (other.Year, other.Month) == (first.Year, first.Month);
                var lines = new Border
                {
                    Child = cell, BorderBrush = K.P.Flat("CardBorderBrush"),
                    BorderThickness = new(0, 0, i % 7 < 6 && Mine(i) && Mine(i + 1) ? 1 : 0, Mine(i) && Mine(i + 7) ? 1 : 0),
                };
                Put(lines, i / 7 + 1, i % 7);
                Paint(day);
            }
            void Put(Control control, int row, int column) { Grid.SetRow(control, row); Grid.SetColumn(control, column); _month.Children.Add(control); }
        }

        private void Paint(DateTime day)
        {
            if (!_cells.TryGetValue(day, out var cell)) return;
            bool chosen = day == Chosen, today = day == _today, inMonth = (day.Year, day.Month) == (Chosen.Year, Chosen.Month);
            string color = chosen ? "SelectionFg" : inMonth ? "TextBrush" : "OutsideMonthTextBrush";
            var number = K.Text(day.Day.ToString(CultureInfo.CurrentCulture), 16, color);
            number.HorizontalAlignment = HorizontalAlignment.Center;
            if (today) number.FontWeight = FontWeight.Bold;
            var dots = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 3, Height = 6, HorizontalAlignment = HorizontalAlignment.Center };
            foreach (var one in On(day).Take(4)) dots.Children.Add(new Ellipse { Width = 6, Height = 6, Fill = chosen ? K.P.Flat("SelectionFg") : ColorOf(one) });
            cell.Content = new StackPanel { Spacing = 4, VerticalAlignment = VerticalAlignment.Center, Children = { number, dots } };
            cell.BorderBrush = K.P["PrimaryBrush"];
            cell.BorderThickness = new(today && !chosen ? 1 : 0);
            cell.Colors(chosen ? K.P["SelectionBg"] : !inMonth ? K.P["CalendarOutsideMonthBrush"] : WorkSchedule.IsDayOff(day) ? K.P["CalendarWeekendBrush"] : null,
                chosen ? K.P["SelectionBg"] : K.P["RowHoverBrush"]);
        }

        // ---- The day ----

        private IEnumerable<CalendarEvent> On(DateTime day) =>
            _events.TryGetValue(day, out var all) ? all.OrderBy(e => !e.AllDay).ThenBy(e => e.Start).ThenBy(e => e.End) : [];

        private string TitleOf(CalendarEvent one) => string.IsNullOrWhiteSpace(one.Title) ? W["Cal_NoTitle"] : one.Title;

        // One of another calendar has that calendar's color, and one without a category the accent.
        private IBrush ColorOf(CalendarEvent one) =>
            Color.TryParse(one.SourceCalendar.Length > 0 ? one.SourceColor : CategoryDefinitions.PrimaryOf(one) is { } category ? CategoryDefinitions.HexOf(category) : null, out var color)
                ? new SolidColorBrush(color) : K.P["PrimaryBrush"];

        private void FillDay()
        {
            _day.Children.Clear();
            _dayScroll.Offset = default;
            if (!_app.Store.IsOpen) return;
            var date = K.Text(Chosen.ToString("D", CultureInfo.CurrentCulture), 15, "MutedTextBrush");
            AutomationProperties.SetHeadingLevel(date, 2);
            _day.Children.Add(date);
            if (Holidays.NameOf(Chosen) is { } holiday) _day.Children.Add(K.Text(holiday, 14, "PrimaryBrush"));
            foreach (var one in On(Chosen)) _day.Children.Add(Row(one));
            if (On(Chosen).Any()) return;
            var none = K.Text(W["Side_NoAppointments"], 15, "DimTextBrush");
            none.Margin = new(0, 10);
            _day.Children.Add(none);
        }

        private Border Row(CalendarEvent one)
        {
            // One that began or ends on another day says which.
            DateTime next = Clamp(Chosen, 1);
            string from = one.Start >= Chosen ? DateFormatManager.Time(one.Start) : DateFormatManager.MonthDay(one.Start);
            string to = one.End <= next ? DateFormatManager.Time(one.End) : DateFormatManager.MonthDay(one.End);
            var times = new StackPanel { Width = 74, VerticalAlignment = VerticalAlignment.Center };
            if (one.AllDay) times.Children.Add(K.Text(W["Cal_AllDay"], 13.5, "MutedTextBrush"));
            else
            {
                times.Children.Add(K.Text(from, 13.5));
                if (one.End > one.Start) times.Children.Add(K.Text(to, 13.5, "MutedTextBrush"));
            }
            var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { K.Text(TitleOf(one)) } };
            if (one.Location.Length > 0) words.Children.Add(K.Text(one.Location, 13.5, "MutedTextBrush"));
            if (one.SourceCalendar.Length > 0) words.Children.Add(K.Text(one.SourceCalendar, 12.5, "MutedTextBrush"));
            SetDock(times, Dock.Left);
            return new Border
            {
                Child = new DockPanel { Children = { times, words } },
                MinHeight = Kit.Finger, Padding = new(10, 6), CornerRadius = K.P.Corner(),
                Background = K.P["ChipBrush"], BorderBrush = ColorOf(one), BorderThickness = new(4, 0, 0, 0),
            };
        }

        // ---- The finger on the month ----

        private Point _from;
        private bool _mayTurn, _turning;

        private void Pressed(object? sender, PointerPressedEventArgs e) => (_from, _mayTurn, _turning) = (e.GetPosition(this), e.Pointer.IsPrimary, false);

        private void Moved(object? sender, PointerEventArgs e)
        {
            if (!_mayTurn || _turning) return;
            var moved = e.GetPosition(this) - _from;
            if (Math.Abs(moved.X) >= 14 && Math.Abs(moved.X) > Math.Abs(moved.Y)) { _mayTurn = false; return; }
            if (Math.Abs(moved.Y) < 14) return;
            _turning = true;
            e.Pointer.Capture(_month);   // the day under the finger is not meant anymore
        }

        private void Released(object? sender, PointerReleasedEventArgs e)
        {
            if (!_turning) return;
            (_mayTurn, _turning) = (false, false);
            e.Pointer.Capture(null);
            e.Handled = true;
            double moved = e.GetPosition(this).Y - _from.Y;
            if (Math.Abs(moved) >= 40) Turn(moved < 0 ? 1 : -1);
        }
    }
}
