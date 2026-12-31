using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.TextFormatting;
using Avalonia.VisualTree;
using Killendar.Models;
using Killendar.Services;

namespace Killendar.Screens
{
    /// <summary>The hours of one day, or of a week's days beside each other.</summary>
    internal sealed class TimeGrid : CalendarView
    {
        internal const double HourHeight = 52;
        private const double GutterWidth = 46;
        private const string WorkWeekSetting = "WorkWeek";
        private const string WorkHoursSetting = "WorkHoursOnly";

        private readonly bool _isWeek;
        private readonly Border _head = new(), _allDay = new();
        // All 24 hours are always built; the clip shows the band of them on screen, so a tap and
        // every block keep measuring from midnight.
        private readonly Grid _hours = new() { Height = 24 * HourHeight, VerticalAlignment = VerticalAlignment.Top };
        private readonly Border _clip;
        private readonly Tap _workHours;
        private readonly ScrollViewer _scroll;
        private (int First, int Last) _shown = (0, 24);
        private bool _placed;

        internal TimeGrid(CalendarPane pane, bool isWeek) : base(pane)
        {
            _isWeek = isWeek;
            _clip = new Border { ClipToBounds = true, Child = _hours, VerticalAlignment = VerticalAlignment.Top };
            // A day always goes on above and below, so a shadow there would say nothing.
            _scroll = new ScrollViewer { Content = _clip, VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Hidden };
            // Over the gutter's top corner, where no hour label sits: in Day as well as Week, and
            // still there however far the hours scroll.
            _workHours = K.Button(new TextBlock(), W["TT_WorkHours"], () =>
            {
                Options.Set(WorkHoursSetting, !IsWorkHours);
                _placed = false;
                Pane.Refresh();
            }, 0);
            (_workHours.Height, _workHours.Width, _workHours.Margin, _workHours.Padding, _workHours.BorderThickness) = (34, GutterWidth - 6, new(3, 3, 0, 0), new(2, 0), new(1));
            (_workHours.HorizontalAlignment, _workHours.VerticalAlignment) = (HorizontalAlignment.Left, VerticalAlignment.Top);
            DockPanel.SetDock(_head, Dock.Top);
            DockPanel.SetDock(_allDay, Dock.Top);
            Child = new DockPanel { Children = { _head, _allDay, new Grid { Children = { _scroll, _workHours } } } };
            // Before it has its size, it cannot be scrolled to where it was.
            _scroll.LayoutUpdated += (_, _) =>
            {
                if (_placed || _scroll.Viewport.Height <= 0 || _scroll.Extent.Height < _clip.Height) return;
                _placed = true;
                _scroll.Offset = new(0, Math.Max(0, pane.TopHour - _shown.First) * HourHeight);
            };
            _scroll.ScrollChanged += (_, _) => { if (_placed) pane.TopHour = _scroll.Offset.Y / HourHeight + _shown.First; };
        }

        private static bool IsWorkWeek => Options.Is(WorkWeekSetting);
        private static bool IsWorkHours => Options.Is(WorkHoursSetting);

        private (DateTime First, int Count) Days()
        {
            if (!_isWeek) return (Pane.Chosen, 1);
            var first = FirstOfWeek(Pane.Chosen);
            int count = 7;
            // Near the first and the last day there are, the week is whatever is left of it.
            if (IsWorkWeek && first > DateTime.MinValue && first < DateTime.MaxValue.Date.AddDays(-7)) (first, count) = WorkSchedule.WorkWeek(Pane.Chosen, WeekStartManager.FirstDay);
            return (first, Math.Min(count, (DateTime.MaxValue.Date - first).Days + 1));
        }

        internal override string Period
        {
            get
            {
                var (first, count) = Days();
                return _isWeek ? Range(first, first.AddDays(count - 1))
                    : CultureInfo.CurrentCulture.DateTimeFormat.GetAbbreviatedDayName(first.DayOfWeek) + ", " + Short(first) + (first.Year == Pane.Today.Year ? "" : " " + first.Year.ToString(CultureInfo.CurrentCulture));
            }
        }

        internal override (string Back, string On) Steps => _isWeek ? (W["TT_PrevWeek"], W["TT_NextWeek"]) : (W["TT_Prev"], W["TT_Next"]);

        internal override DateTime Step(int direction) => Clamp(Pane.Chosen, direction * (_isWeek ? 7 : 1));

        private static Grid Columns(int days) => new() { ColumnDefinitions = new(string.Join(",", Enumerable.Repeat("*", days))) };

        private static Grid Beside(Control? gutter, Control days)
        {
            var row = new Grid { ColumnDefinitions = new(GutterWidth.ToString(CultureInfo.InvariantCulture) + ",*") };
            if (gutter != null) row.Children.Add(gutter);
            Grid.SetColumn(days, 1);
            row.Children.Add(days);
            return row;
        }

        internal override void Fill()
        {
            var (first, count) = Days();
            var events = Read(first, Clamp(first, count));
            _head.Child = _isWeek ? Head(first, count) : null;
            _allDay.Child = AllDay(events, first, count);
            _allDay.BorderBrush = K.P.Flat("CardBorderBrush");
            _allDay.BorderThickness = new(0, 0, 0, _isWeek || _allDay.Child != null ? 1 : 0);

            // The band on screen: the whole day, or the work hours widened around any appointment.
            var timed = new List<(double, double)>();
            if (IsWorkHours && first < DateTime.MaxValue.Date)
                for (int i = 0; i < count && first.AddDays(i) < DateTime.MaxValue.Date; i++)
                    foreach (var p in CalendarLayout.PlaceTimedDay(events, first.AddDays(i)))
                        timed.Add(((p.VisibleStart - first.AddDays(i)).TotalHours, (p.VisibleEnd - first.AddDays(i)).TotalHours));
            _shown = WorkSchedule.HoursShown(IsWorkHours, timed);
            _hours.Margin = new(0, -_shown.First * HourHeight, 0, 0);
            _clip.Height = (_shown.Last - _shown.First) * HourHeight;
            ((TextBlock)_workHours.Content!).Text = WorkSchedule.RangeLabel(CultureInfo.CurrentCulture);
            Lit(_workHours, (TextBlock)_workHours.Content!, IsWorkHours);
            AutomationProperties.SetItemStatus(_workHours, IsWorkHours ? W["Kc_FlagActive"] : "");

            var gutter = new Canvas();
            // None on the top or bottom edge, where half of it would be cut off.
            for (int hour = _shown.First + 1; hour < _shown.Last; hour++)
            {
                var label = K.Text(DateFormatManager.HourLabel(hour), 10.5, "DimTextBrush", TextWrapping.NoWrap);
                (label.Width, label.TextAlignment) = (GutterWidth - 5, TextAlignment.End);
                Canvas.SetTop(label, hour * HourHeight - 7);
                gutter.Children.Add(label);
            }
            var days = Columns(count);
            for (int i = 0; i < count; i++)
            {
                var day = first.AddDays(i);
                var column = new DayColumn(K.P, day, Pane.Today);
                // A free place starts a new appointment there, on the full or the half hour.
                column.Tapped += (_, e) =>
                {
                    if ((e.Source as Visual)?.FindAncestorOfType<Tap>(includeSelf: true) != null) return;
                    Pane.New(day.AddMinutes(Math.Clamp((int)(e.GetPosition(column).Y / HourHeight * 2), 0, 47) * 30));
                };
                // The last day there is has no end to be cut at.
                if (day < DateTime.MaxValue.Date)
                    foreach (var placed in CalendarLayout.PlaceTimedDay(events, day)) column.Add(placed, Block(placed));
                Grid.SetColumn(column, i);
                days.Children.Add(column);
            }
            _hours.Children.Clear();
            _hours.Children.Add(Beside(gutter, days));
        }

        private Grid Head(DateTime first, int count)
        {
            var days = Columns(count);
            bool isCut = K.P.IsCut;
            if (isCut)
            {
                // A tap opens the day, so each is cut like a button and has no grain.
                Cut.SetIsOn(days, true);
                Cut.SetInset(days, new(2.5, 3));
            }
            var format = CultureInfo.CurrentCulture.DateTimeFormat;
            for (int i = 0; i < count; i++)
            {
                var day = first.AddDays(i);
                bool chosen = day == Pane.Chosen, today = day == Pane.Today;
                var name = K.Text(format.GetAbbreviatedDayName(day.DayOfWeek), 11, chosen ? "SelectionFg" : isCut ? "TextBrush" : "MutedTextBrush", TextWrapping.NoWrap);
                var number = K.Text(day.Day.ToString(CultureInfo.CurrentCulture), 16, chosen ? "SelectionFg" : today ? isCut ? "DayHeadTodayBrush" : "PrimaryBrush" : "TextBrush");
                name.HorizontalAlignment = number.HorizontalAlignment = HorizontalAlignment.Center;
                if (today) number.FontWeight = FontWeight.Bold;
                string heard = day.ToString("D", CultureInfo.CurrentCulture) + (Holidays.NameOf(day) is { } holiday ? ", " + holiday : "");
                var tap = K.Button(new StackPanel { Children = { name, number } }, heard, () => Pane.Show(ViewKind.Day, day), 0);
                (tap.Height, tap.HorizontalAlignment) = (Kit.Finger, HorizontalAlignment.Stretch);
                if (chosen) tap.Colors(K.P["SelectionBg"], K.P["SelectionBg"]);
                else if (isCut) tap.Colors(K.P["DayHeadBrush"], K.Pressed(K.P["DayHeadBrush"]));
                Grid.SetColumn(tap, i);
                days.Children.Add(tap);
            }
            // As in the Windows app, over the hours.
            var label = K.Text(W["Btn_WorkWeek"], 11.5, wrap: TextWrapping.NoWrap);
            var five = K.Button(new Viewbox { StretchDirection = StretchDirection.DownOnly, Child = label }, W["TT_WorkWeek"], () =>
            {
                Options.Set(WorkWeekSetting, !IsWorkWeek);
                Pane.Refresh();
            }, 0);
            (five.Height, five.Margin, five.Padding, five.BorderThickness) = (34, new(2, 0, 4, 0), new(3, 0), new(1));
            five.HorizontalAlignment = HorizontalAlignment.Stretch;
            Lit(five, label, IsWorkWeek);
            AutomationProperties.SetItemStatus(five, IsWorkWeek ? W["Kc_FlagActive"] : "");
            return Beside(five, days);
        }

        // One of the two buttons beside the hours: filled as a selection while it is on. In 98SE it has the accent as its line.
        private void Lit(Tap tap, TextBlock words, bool isOn)
        {
            bool isFilled = isOn && K.P.Theme != "98SE";
            words.Foreground = K.P.Flat(isFilled ? K.OnPicked : isOn ? "PrimaryBrush" : "MutedTextBrush");
            tap.BorderBrush = isFilled ? Brushes.Transparent : K.P[isOn ? "PrimaryBrush" : "InputBorderBrush"];
            if (isFilled) K.MakePicked(tap); else tap.Colors(K.P.Flat("PaneBrush"), K.Held);
        }

        // The bars over the hours. Many of them scroll, so that they never take the hours' place.
        private Control? AllDay(List<CalendarEvent> events, DateTime first, int count)
        {
            var placed = CalendarLayout.PlaceAllDayRange(events, first, count);
            string? holiday = _isWeek ? null : Holidays.NameOf(first);
            if (placed.Count == 0 && holiday == null) return null;
            var bars = Columns(count);
            int rows = placed.Count == 0 ? 0 : placed.Max(p => p.Row) + 1;
            bars.RowDefinitions = new(string.Join(",", Enumerable.Repeat("Auto", rows)));
            foreach (var one in placed)
            {
                // A cut one reaches the edge, and is straight there, where it goes on past the days shown.
                bool wentBefore = one.Event.Start < first, goesOn = (one.Event.End - first).TotalDays > count, isCut = K.P.IsCut;
                var chip = Pane.Chip(one.Event, (text, _) =>
                {
                    var title = Pane.Text(Pane.TitleOf(one.Event), _isWeek ? 11.5 : 15, text, TextWrapping.NoWrap);
                    title.Margin = new(4, 0, isCut ? 4 : 0, 0);
                    if (_isWeek) title.TextTrimming = TextTrimming.None;
                    return title;
                }, 3, wentBefore: wentBefore, goesOn: goesOn);
                (chip.Height, chip.Margin) = (_isWeek ? 22 : 34, isCut ? new(wentBefore ? 0 : 1, 1, goesOn ? 0 : 1, 1) : new(1));
                Grid.SetRow(chip, one.Row);
                Grid.SetColumn(chip, one.StartColumn);
                Grid.SetColumnSpan(chip, one.ColumnSpan);
                bars.Children.Add(chip);
            }
            Control all = bars;
            if (holiday != null)
            {
                var name = K.Text(holiday, 14, "PrimaryBrush");
                name.Margin = new(4, 2);
                all = new StackPanel { Children = { name, bars } };
            }
            var scroll = Dialogs.Scroll(all);
            (scroll.MaxHeight, scroll.Margin) = (118, new(0, 2, 2, 2));
            return Beside(null, scroll);
        }

        private Tap Block(CalendarLayout.TimedPlacement placed)
        {
            var one = placed.Event;
            double height = DayColumn.HeightOf(placed);
            return Pane.Chip(one, (text, muted) =>
            {
                double more = K.P.IsCut ? 2 : 0;   // the sides of a cut one lean inward
                // Beside another one it is so narrow that its sides lean by 1 at most, and it needs all of its width.
                if (_isWeek) return new NarrowTitle(Pane.Text(Pane.TitleOf(one), 11, text)) { Margin = new(3, 2, placed.LaneCount > 1 ? 0 : more, 2) };
                var words = new StackPanel { Margin = new(8, height < 30 ? 0 : 4, 4 + more, 0) };
                words.Children.Add(Pane.Text(Pane.TitleOf(one), 15, text, TextWrapping.NoWrap));
                if (height < 44) return words;
                bool isTall = height >= 64;
                bool hasPlace = one.Location.Length > 0;
                words.Children.Add(Pane.Text(hasPlace && !isTall ? one.TimeLabel + "  ·  " + one.Location : one.TimeLabel, 13, muted, TextWrapping.NoWrap));
                if (hasPlace && isTall) words.Children.Add(Pane.Text(one.Location, 13, muted, TextWrapping.NoWrap));
                return words;
            }, _isWeek ? 2 : 4, level: true);
        }
    }

    /// <summary>A title in a block that can be narrower than a word. Words are never broken. One that
    /// nearly fits is made a little smaller. Where a good part of the longest one would be cut off, and
    /// the block is longer than it is wide, the title runs down along the block instead.</summary>
    internal sealed class NarrowTitle : Panel
    {
        private const double Line = 14, Enough = 0.7, Smallest = 9.5;

        private readonly TextBlock _title;
        private readonly string _text;
        private readonly string[] _words;
        private readonly double _longest, _size;
        private bool _isSideways;

        internal NarrowTitle(TextBlock title)
        {
            (_title, _size) = (title, title.FontSize);
            (title.LineHeight, title.TextTrimming) = (Line, TextTrimming.None);
            (title.HorizontalAlignment, title.VerticalAlignment) = (HorizontalAlignment.Stretch, VerticalAlignment.Stretch);
            // Chinese and Japanese can go on to the next line after any character, so there is nothing to keep together.
            _text = title.Text ?? "";
            _words = _text.Any(c => c is >= '⺀' and < '가') ? [] : _text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            _longest = _words.Select(WidthOf).DefaultIfEmpty(0).Max();
            Children.Add(title);
        }

        private double WidthOf(string text) => new TextLayout(text, new Typeface(Kit.Sans), _size, null).Width;

        // The layout breaks a word that is wider than the line, so then the lines are made here.
        private string Lines(double width)
        {
            var lines = new List<string>();
            foreach (string word in _words)
                if (lines.Count > 0 && WidthOf(lines[^1] + " " + word) <= width) lines[^1] += " " + word;
                else lines.Add(word);
            return string.Join("\n", lines);
        }

        protected override Size MeasureOverride(Size available)
        {
            _isSideways = _longest * Enough > available.Width && Math.Min(_longest, available.Height) > available.Width * 1.5;
            var room = _isSideways ? new Size(available.Height, available.Width) : available;
            // A hair less than the room, which the layout rounds.
            double width = room.Width - 1, size = _longest <= width ? _size : Math.Max(Smallest, _size * width / _longest);
            bool fits = _longest * size / _size <= width;
            (_title.FontSize, _title.Text, _title.TextWrapping) = (size, fits ? _text : Lines(width * _size / size), fits ? TextWrapping.Wrap : TextWrapping.NoWrap);
            _title.MaxLines = Math.Max(1, (int)(room.Height / Line));
            _title.Measure(room);
            return default;
        }

        protected override Size ArrangeOverride(Size size)
        {
            _title.RenderTransformOrigin = RelativePoint.TopLeft;
            _title.RenderTransform = _isSideways ? new MatrixTransform(new Matrix(0, 1, -1, 0, size.Width, 0)) : null;
            _title.Arrange(_isSideways ? new(0, 0, size.Height, size.Width) : new(size));
            return size;
        }
    }

    /// <summary>One day's hours: the time off shaded, a line at every hour, and the appointments where
    /// and as long as they are.</summary>
    internal sealed class DayColumn : Panel
    {
        private const double Shortest = 20;

        private readonly DateTime _day;
        private readonly List<CalendarLayout.TimedPlacement> _placed = [];

        // The lines are the first child, behind the appointments.
        internal DayColumn(Palette colors, DateTime day, DateTime today)
        {
            _day = day;
            Background = Brushes.Transparent;   // all of it takes the finger
            ClipToBounds = true;
            Children.Add(new Lines(colors, day, today));
        }

        internal void Add(CalendarLayout.TimedPlacement placed, Control block)
        {
            _placed.Add(placed);
            Children.Add(block);
        }

        internal static double HeightOf(CalendarLayout.TimedPlacement placed) =>
            Math.Max(Shortest, (placed.VisibleEnd - placed.VisibleStart).TotalHours * TimeGrid.HourHeight - 1);

        private Rect PlaceOf(int i, double width)
        {
            var one = _placed[i];
            double lane = (width - 3) / one.LaneCount, height = HeightOf(one);
            double top = Math.Min((one.VisibleStart - _day).TotalHours * TimeGrid.HourHeight + 1, 24 * TimeGrid.HourHeight - height);
            return new(2 + one.Lane * lane, top, Math.Max(0, lane - 1), height);
        }

        protected override Size MeasureOverride(Size available)
        {
            double width = double.IsFinite(available.Width) ? available.Width : 0;
            for (int i = 0; i < _placed.Count; i++) Children[i + 1].Measure(PlaceOf(i, width).Size);
            return new(0, 24 * TimeGrid.HourHeight);
        }

        protected override Size ArrangeOverride(Size size)
        {
            Children[0].Arrange(new(size));
            for (int i = 0; i < _placed.Count; i++) Children[i + 1].Arrange(PlaceOf(i, size.Width));
            return size;
        }

        private sealed class Lines(Palette colors, DateTime day, DateTime today) : Control
        {
            public override void Render(DrawingContext drawing)
            {
                double width = Bounds.Width, hour = TimeGrid.HourHeight;
                var off = colors["CalendarWeekendBrush"];
                if (WorkSchedule.IsDayOff(day)) drawing.FillRectangle(off, new(0, 0, width, 24 * hour));
                else
                {
                    drawing.FillRectangle(off, new(0, 0, width, WorkSchedule.StartHour * hour));
                    drawing.FillRectangle(off, new(0, WorkSchedule.EndHour * hour, width, (24 - WorkSchedule.EndHour) * hour));
                }
                var line = colors.Flat("CardBorderBrush");
                for (int i = 1; i < 24; i++) drawing.FillRectangle(line, new(0, i * hour, width, 1));
                // Not over the accent that today has at its end.
                if (CalendarView.Clamp(day, -1) != today) drawing.FillRectangle(line, new(0, 0, 1, 24 * hour));
                if (day != today) return;
                var accent = colors.Flat("PrimaryBrush");
                drawing.FillRectangle(accent, new(0, 0, 1, 24 * hour));
                drawing.FillRectangle(accent, new(width - 1, 0, 1, 24 * hour));
            }
        }
    }
}
