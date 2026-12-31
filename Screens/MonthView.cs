using System.Globalization;
using Avalonia;
using Avalonia.Automation;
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
    /// <summary>The month, and the chosen day's appointments under it or, on a wide screen, beside it.</summary>
    internal sealed class MonthView : CalendarView
    {
        private const double WeekdayHeight = 24;

        private readonly Grid _body = new(), _month = new() { Background = Brushes.Transparent };
        private readonly StackPanel _day = new() { Spacing = 6, Margin = new(12, 4, 12, 12) };
        private readonly ScrollViewer _dayScroll;
        private readonly Dictionary<DateTime, Tap> _cells = [];
        private Dictionary<DateTime, List<CalendarEvent>> _events = [];
        private bool _beside;

        internal MonthView(CalendarPane pane) : base(pane)
        {
            _dayScroll = Dialogs.Scroll(_day);
            _body.Children.AddRange([_month, _dayScroll]);
            Child = _body;
            Lay();
            // The months follow the finger up and down. From side to side is for the panel.
            _month.AddHandler(PointerPressedEvent, Pressed, RoutingStrategies.Tunnel, true);
            _month.AddHandler(PointerMovedEvent, Moved, RoutingStrategies.Tunnel, true);
            _month.AddHandler(PointerReleasedEvent, Released, RoutingStrategies.Tunnel, true);
        }

        internal IReadOnlyList<string> WeekdayNames { get; private set; } = [];

        internal override string Period => Pane.Chosen.ToString("Y", CultureInfo.CurrentCulture);
        internal override (string Back, string On) Steps => (W["Cal_PrevMonth"], W["Cal_NextMonth"]);

        // This month comes back to today and every other one starts with its first day.
        internal override DateTime Step(int direction)
        {
            var first = new DateTime(Pane.Chosen.Year, Pane.Chosen.Month, 1);
            if (direction > 0 ? first >= new DateTime(9999, 12, 1) : first <= DateTime.MinValue) return Pane.Chosen;
            first = first.AddMonths(direction);
            return SameMonth(first, Pane.Today) ? Pane.Today : first;
        }

        private static bool SameMonth(DateTime one, DateTime other) => (one.Year, one.Month) == (other.Year, other.Month);

        protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
        {
            base.OnPropertyChanged(change);
            if (change.Property == BoundsProperty && _beside != Bounds.Width > Bounds.Height * 1.2) Lay();
        }

        private void Lay()
        {
            _beside = Bounds.Width > Bounds.Height * 1.2;
            _body.RowDefinitions = new(_beside ? "*" : "54*,46*");
            _body.ColumnDefinitions = new(_beside ? "3*,2*" : "*");
            Grid.SetRow(_dayScroll, _beside ? 0 : 1);
            Grid.SetColumn(_dayScroll, _beside ? 1 : 0);
        }

        internal override void Choose(DateTime before)
        {
            if (!SameMonth(before, Pane.Chosen)) { Fill(); return; }
            Paint(before);
            Paint(Pane.Chosen);
            FillDay();
        }

        internal override void Fill()
        {
            _month.Children.Clear();
            _cells.Clear();
            var first = new DateTime(Pane.Chosen.Year, Pane.Chosen.Month, 1);
            var start = FirstOfWeek(first);
            int lead = ((int)first.DayOfWeek - (int)WeekStartManager.FirstDay + 7) % 7;
            int rows = (lead + DateTime.DaysInMonth(first.Year, first.Month) + 6) / 7;
            // Before the very first day there is none, and its month starts in the middle of a week.
            int missing = lead - (first - start).Days;
            var end = Clamp(start, rows * 7 - missing);
            _events = CalendarLayout.ByDay(Read(start, end), start, rows * 7 - missing);

            _month.RowDefinitions = new(WeekdayHeight.ToString(CultureInfo.InvariantCulture) + string.Concat(Enumerable.Repeat(",*", rows)));
            _month.ColumnDefinitions = new("*,*,*,*,*,*,*");
            var format = CultureInfo.CurrentCulture.DateTimeFormat;
            WeekdayNames = [.. Enumerable.Range(0, 7).Select(i => format.GetAbbreviatedDayName((DayOfWeek)(((int)WeekStartManager.FirstDay + i) % 7)))];
            for (int i = 0; i < 7; i++)
            {
                var name = K.Text(WeekdayNames[i], 12, K.P.IsCut ? "TextBrush" : "MutedTextBrush", TextWrapping.NoWrap);
                name.HorizontalAlignment = HorizontalAlignment.Center;
                Put(K.P.IsCut ? Piece.OfDay(K.P, (DayOfWeek)(((int)WeekStartManager.FirstDay + i) % 7), name) : name, 0, i);
            }
            DateTime? At(int cell) => cell >= missing && cell < rows * 7 && start.Ticks + (cell - missing) * TimeSpan.TicksPerDay is var ticks && ticks <= DateTime.MaxValue.Date.Ticks ? new(ticks) : null;
            bool Mine(int cell) => At(cell) is { } other && SameMonth(other, first);
            for (int i = 0; i < rows * 7; i++)
            {
                if (At(i) is not { } day) continue;
                var cell = new Tap { Tag = day, HorizontalContentAlignment = HorizontalAlignment.Stretch, VerticalContentAlignment = VerticalAlignment.Stretch };
                cell.Click += (_, _) => Pane.GoTo(day);
                cell.ContextRequested += (_, e) => { e.Handled = true; Offer(day); };   // a finger held on it, or the right mouse button
                string[] heard = [day.ToString("D", CultureInfo.CurrentCulture), .. Holidays.NameOf(day) is { } holiday ? [holiday] : Array.Empty<string>(), .. On(day).Select(Pane.TitleOf)];
                AutomationProperties.SetName(cell, string.Join(", ", heard));
                _cells[day] = cell;
                // Lines run only between two days of the month, as in the Windows app.
                Put(new Border
                {
                    Child = cell, BorderBrush = K.P.Flat("CardBorderBrush"),
                    BorderThickness = new(0, 0, i % 7 < 6 && Mine(i) && Mine(i + 1) ? 1 : 0, Mine(i) && Mine(i + 7) ? 1 : 0),
                }, i / 7 + 1, i % 7);
                Paint(day);
            }
            void Put(Control control, int row, int column) { Grid.SetRow(control, row); Grid.SetColumn(control, column); _month.Children.Add(control); }
            FillDay();
        }

        internal override void Arrived() => KeepPlace(_dayScroll);

        private void Offer(DateTime day)
        {
            _mayTurn = false;
            Pane.GoTo(day);
            Dialogs.List(Pane.App, day.ToString("D", CultureInfo.CurrentCulture),
            [
                (W["Side_New"], "plus", false, () => Pane.New()),
                (W["View_Day"], "day", false, () => Pane.Show(ViewKind.Day)),
                (W["View_Week"], "week", false, () => Pane.Show(ViewKind.Week)),
            ]);
        }

        private void Paint(DateTime day)
        {
            if (!_cells.TryGetValue(day, out var cell)) return;
            bool chosen = day == Pane.Chosen, today = day == Pane.Today, inMonth = SameMonth(day, Pane.Chosen);
            string color = chosen ? "SelectionFg" : inMonth ? "TextBrush" : "OutsideMonthTextBrush";
            var number = K.Text(day.Day.ToString(CultureInfo.CurrentCulture), 16, color);
            number.HorizontalAlignment = HorizontalAlignment.Center;
            if (today) number.FontWeight = FontWeight.Bold;
            var dots = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 3, Height = 6, HorizontalAlignment = HorizontalAlignment.Center };
            foreach (var one in On(day).Take(4)) dots.Children.Add(new Ellipse { Width = 6, Height = 6, Fill = chosen ? K.P.Flat("SelectionFg") : Pane.ColorOf(one) });
            var all = new Panel { Children = { new StackPanel { Spacing = 4, VerticalAlignment = VerticalAlignment.Center, Children = { number, dots } } } };
            // Its color covers the grain of the month. The chosen day and the one under a finger are clean, as everything that is tapped.
            if (!chosen && !inMonth) all.Children.Insert(0, new Grain(K.P) { [!IsVisibleProperty] = cell.GetObservable(Button.IsPressedProperty, isPressed => !isPressed).ToBinding() });
            cell.Content = all;
            cell.BorderBrush = K.P["PrimaryBrush"];
            cell.BorderThickness = new(today && !chosen ? 1 : 0);
            cell.Colors(chosen ? K.P["SelectionBg"] : !inMonth ? K.P["CalendarOutsideMonthBrush"] : WorkSchedule.IsDayOff(day) ? K.P["CalendarWeekendBrush"] : null,
                chosen ? K.P["SelectionBg"] : K.P["RowHoverBrush"]);
        }

        private IEnumerable<CalendarEvent> On(DateTime day) => _events.TryGetValue(day, out var all) ? CalendarPane.Sorted(all) : [];

        private void FillDay()
        {
            _day.Children.Clear();
            _dayScroll.Offset = default;
            var date = K.Text(Pane.Chosen.ToString("D", CultureInfo.CurrentCulture), 15, "MutedTextBrush");
            AutomationProperties.SetHeadingLevel(date, 2);
            _day.Children.Add(date);
            if (Holidays.NameOf(Pane.Chosen) is { } holiday) _day.Children.Add(K.Text(holiday, 14, "PrimaryBrush"));
            foreach (var one in On(Pane.Chosen)) _day.Children.Add(Pane.Row(one, Pane.Chosen));
            if (On(Pane.Chosen).Any()) return;
            var none = K.Text(W["Side_NoAppointments"], 15, "DimTextBrush");
            none.Margin = new(0, 10);
            _day.Children.Add(none);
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
            if (Math.Abs(moved) >= 40) Pane.Turn(moved < 0 ? 1 : -1);
        }
    }
}
