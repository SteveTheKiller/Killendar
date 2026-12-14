using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Killendar.Services;

namespace Killendar.Screens
{
    /// <summary>Cards to tap a date or a time on, so that neither has to be typed.</summary>
    internal static class Pickers
    {
        private static Grid Table(int columns, IReadOnlyList<Control?> cells)
        {
            var table = new Grid { ColumnDefinitions = new(string.Join(",", Enumerable.Repeat("*", columns))), RowDefinitions = new(string.Join(",", Enumerable.Repeat("Auto", (cells.Count + columns - 1) / columns))) };
            for (int i = 0; i < cells.Count; i++)
            {
                if (cells[i] is not { } cell) continue;
                Grid.SetColumn(cell, i % columns);
                Grid.SetRow(cell, i / columns);
                table.Children.Add(cell);
            }
            return table;
        }

        private static Tap Cell(Kit k, string text, string heard, bool isChosen, bool isMarked, Action action)
        {
            var words = k.Text(text, 16, isChosen ? "SelectionFg" : isMarked ? "PrimaryBrush" : "TextBrush", TextWrapping.NoWrap);
            if (isMarked) words.FontWeight = FontWeight.Bold;
            var cell = k.Button(words, heard, action, 0);
            (cell.Height, cell.HorizontalAlignment) = (44, HorizontalAlignment.Stretch);
            if (isChosen) { cell.Colors(k.P["SelectionBg"], k.P["SelectionBg"]); AutomationProperties.SetItemStatus(cell, k.W["Kc_FlagActive"]); }
            return cell;
        }

        /// <summary>A month to tap a day in. The month's name leads to the twelve months of a year.</summary>
        internal static void Date(AppView app, string title, DateTime day, Action<DateTime> chosen)
        {
            var (k, w) = (app.Kit, app.Kit.W);
            var culture = CultureInfo.CurrentCulture;
            var body = new StackPanel();
            Dialog dialog = null!;
            var shown = new DateTime(day.Year, day.Month, 1);
            bool isYear = false;

            static DateTime Turned(DateTime from, int months)
            {
                long at = Math.Clamp((from.Year - 1) * 12L + from.Month - 1 + months, 0, 9999 * 12L - 1);
                return new((int)(at / 12) + 1, (int)(at % 12) + 1, 1);
            }
            void Turn(int direction) { shown = Turned(shown, direction * (isYear ? 12 : 1)); Draw(); }
            void Draw()
            {
                body.Children.Clear();
                string period = isYear ? shown.Year.ToString(culture) : shown.ToString("Y", culture);
                var name = k.Button(new Viewbox { StretchDirection = StretchDirection.DownOnly, Child = k.Painted(period, 22, "PeriodLabelBrush") }, period, () => { isYear = !isYear; Draw(); });
                var head = new DockPanel();
                var back = k.IconButton("left", w[isYear ? "Phone_PrevYear" : "Cal_PrevMonth"], () => Turn(-1), 17);
                var on = k.IconButton("right", w[isYear ? "Phone_NextYear" : "Cal_NextMonth"], () => Turn(1), 17);
                DockPanel.SetDock(back, Dock.Left);
                DockPanel.SetDock(on, Dock.Right);
                head.Children.AddRange([back, on, name]);
                body.Children.Add(head);
                body.Children.Add(isYear ? Months() : Days());
            }
            Grid Months() => Table(3, [.. Enumerable.Range(1, 12).Select(i =>
            {
                var first = new DateTime(shown.Year, i, 1);
                return Cell(k, culture.DateTimeFormat.GetAbbreviatedMonthName(i), first.ToString("Y", culture), (day.Year, day.Month) == (first.Year, i), (app.Today.Year, app.Today.Month) == (first.Year, i),
                    () => { (shown, isYear) = (first, false); Draw(); });
            })]);
            Border Days()
            {
                var cells = new List<Control?>();
                for (int i = 0; i < 7; i++)
                {
                    var weekday = k.Text(culture.DateTimeFormat.GetShortestDayName((DayOfWeek)(((int)WeekStartManager.FirstDay + i) % 7)), 12, "MutedTextBrush", TextWrapping.NoWrap);
                    (weekday.HorizontalAlignment, weekday.Height) = (HorizontalAlignment.Center, 20);
                    cells.Add(weekday);
                }
                int lead = ((int)shown.DayOfWeek - (int)WeekStartManager.FirstDay + 7) % 7;
                cells.AddRange(Enumerable.Repeat<Control?>(null, lead));
                for (int i = 1; i <= DateTime.DaysInMonth(shown.Year, shown.Month); i++)
                {
                    var one = new DateTime(shown.Year, shown.Month, i);
                    cells.Add(Cell(k, i.ToString(culture), one.ToString("D", culture), one == day.Date, one == app.Today, () => { app.Close(dialog); chosen(one); }));
                }
                // As high as the longest month, so the arrows stay under the finger.
                var table = Table(7, cells);
                table.VerticalAlignment = VerticalAlignment.Top;
                return new Border { Child = table, MinHeight = 20 + 6 * 44 };
            }
            Draw();
            dialog = Dialogs.Custom(app, title, body);
        }

        /// <summary>Hours and every fifth minute to tap, and one minute at a time beside them.</summary>
        internal static void Time(AppView app, string title, TimeSpan time, Action<TimeSpan> chosen)
        {
            var (k, w) = (app.Kit, app.Kit.W);
            var culture = CultureInfo.CurrentCulture;
            bool twelve = DateFormatManager.Uses12Hour(culture);
            int at = (int)time.TotalMinutes;
            var body = new StackPanel { Spacing = 8 };
            Dialog dialog = null!;
            void Set(int minutes) { at = (minutes + 1440) % 1440; Draw(); }
            void Draw()
            {
                body.Children.Clear();
                int hour = at / 60, minute = at % 60;
                var now = k.Text(DateFormatManager.Time(DateTime.Today.AddMinutes(at)), 26, "PrimaryBrush", TextWrapping.NoWrap);
                (now.HorizontalAlignment, now.MinWidth, now.TextAlignment) = (HorizontalAlignment.Center, 130, TextAlignment.Center);
                AutomationProperties.SetLiveSetting(now, AutomationLiveSetting.Polite);
                body.Children.Add(new StackPanel
                {
                    Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center,
                    Children = { k.IconButton("minus", w["Phone_MinuteBefore"], () => Set(at - 1)), now, k.IconButton("plus", w["Phone_MinuteLater"], () => Set(at + 1)) },
                });
                if (twelve)
                {
                    var format = DateFormatManager.ClockFormat(culture);
                    body.Children.Add(Table(6, [.. Enumerable.Range(0, 12).Select(i =>
                    {
                        string name = (i == 0 ? 12 : i).ToString(culture);
                        return Cell(k, name, name, hour % 12 == i, false, () => Set((hour / 12 * 12 + i) * 60 + minute));
                    })]));
                    body.Children.Add(Table(2,
                    [
                        Cell(k, format.AMDesignator, format.AMDesignator, hour < 12, false, () => Set(hour % 12 * 60 + minute)),
                        Cell(k, format.PMDesignator, format.PMDesignator, hour >= 12, false, () => Set((hour % 12 + 12) * 60 + minute)),
                    ]));
                }
                else body.Children.Add(Table(6, [.. Enumerable.Range(0, 24).Select(i => { string name = i.ToString("00", culture); return Cell(k, name, name, hour == i, false, () => Set(i * 60 + minute)); })]));
                body.Children.Add(new Border { Height = 1, Background = k.P["MenuBorderBrush"] });
                var minutes = Table(6, [.. Enumerable.Range(0, 12).Select(i => { string name = ":" + (i * 5).ToString("00", culture); return Cell(k, name, name, minute == i * 5, false, () => Set(hour * 60 + i * 5)); })]);
                // A clock is written from left to right in every language.
                minutes.FlowDirection = FlowDirection.LeftToRight;
                body.Children.Add(minutes);
            }
            Draw();
            dialog = Dialogs.Custom(app, title, body, below: Dialogs.Answers(
                k.TextButton(w["Btn_Cancel"], () => app.Close(dialog), "MutedTextBrush"),
                k.TextButton(w["Btn_OK"], () => { app.Close(dialog); chosen(TimeSpan.FromMinutes(at)); })));
        }
    }
}
