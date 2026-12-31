using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using Killendar.Models;
using Killendar.Services;

namespace Killendar.Views
{
    internal abstract partial class TimeGridView
    {
        private void Rebuild()
        {
            if (_store == null) return;

            // These belong to columns that are about to be discarded; a stale entry would move or
            // show a Border that is no longer in the tree.
            _selectionBands.Clear();
            ForgetToday();
            // One page of days, or every page the hand is holding (TimeGridView.Pan.cs).
            var built = _pan is { Sideways: true } ? _pages.Keys.ToList() : [0];
            _pages.Clear();
            _headerDays.Children.Clear();
            _allDayDays.Children.Clear();
            _bodyDays.Children.Clear();
            _headerRow.Children.Clear();
            _bodyGrid.Children.Clear();
            _bodyGrid.RowDefinitions.Clear();

            ApplyColumns(_headerRow);
            ApplyColumns(_allDayStrip);
            ApplyColumns(_bodyGrid);

            var start = RangeStart;

            // Day already has its full date in the large toolbar label and can only ever show
            // that one column. Repeating "SUN 16" below it wastes a whole header band.
            _headerDefinition.Height = Days == 1 ? new GridLength(0) : new GridLength(30);
            _headerRow.Visibility = Days == 1 ? Visibility.Collapsed : Visibility.Visible;

            // The work-week toggle sits in the header's gutter corner, left of the first day -
            // where the thing it changes is (2026-07-31; it was on the rail first, which
            // put it a whole window away from the columns it drops). Rebuilt with the header, so
            // its lit state always matches the columns beside it.
            if (OffersWorkWeekToggle)
            {
                // A labeled button that says 5-Day, not a bare glyph (2026-07-31). It is the kit's
                // toggle: gray when off, filled with the accent when on. The header rebuilds on
                // every toggle, and the new button starts with the new state.
                var ww = new ToggleButton
                {
                    Content = LocaleManager.Loc("Str_Btn_WorkWeek"),
                    IsChecked = CalendarChrome.WorkWeek,
                    FontSize = 10,
                    Padding = new Thickness(4, 1, 4, 1),
                    Margin = new Thickness(1, 3, 1, 3),
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center,
                    ToolTip = LocaleManager.Loc("Str_TT_WorkWeek"),
                };
                ww.SetResourceReference(FrameworkElement.StyleProperty, "SurfaceToggle");
                AutomationProperties.SetName(ww, LocaleManager.Loc("Str_TT_WorkWeek"));
                ww.Click += (_, _) => CalendarChrome.WorkWeekToggle?.Invoke();
                Grid.SetColumn(ww, 0);
                if (TimeZones.Second != null) ww.HorizontalAlignment = HorizontalAlignment.Right;
                _headerRow.Children.Add(ww);
            }

            // The second zone's hours run down the gutter's left half; its offset heads that
            // half here, where it stays in view however far the hours are scrolled.
            if (TimeZones.Second is TimeZoneInfo headerZone)
            {
                var zoneLabel = CalendarChrome.Text(TimeZones.Offset(headerZone, start.Date.AddHours(12)), "DimTextBrush", 9, null, "Consolas");
                zoneLabel.HorizontalAlignment = HorizontalAlignment.Left;
                zoneLabel.VerticalAlignment = VerticalAlignment.Center;
                zoneLabel.Margin = new Thickness(3, 0, 0, 0);
                zoneLabel.ToolTip = headerZone.DisplayName;
                AutomationProperties.SetName(zoneLabel, headerZone.DisplayName);
                Grid.SetColumn(zoneLabel, 0);
                _headerRow.Children.Add(zoneLabel);
            }

            _headerRow.Children.Add(_headerDays);

            ApplyShownHours(start);
            BuildGutter(start);
            _bodyGrid.Children.Add(_bodyDays);

            foreach (int index in built) BuildPage(index);
            ShowAllDay();
            PlacePages();

            // The columns are freshly built and their bands are all hidden; re-apply the marker so
            // it survives a rebuild (a navigation step, a store refresh, a language change).
            ApplySelectionBand();
        }

        /// <summary>
        /// Picks the hours on screen and clips the grid to them. The grid keeps all 24 hours at
        /// their usual place; the clip shows the band and the negative top margin lifts its first
        /// hour to the top. The gutter button names the work hours and is lit while they are on.
        /// </summary>
        private void ApplyShownHours(DateTime start)
        {
            var timed = new List<(double, double)>();
            if (CalendarChrome.WorkHours && _store != null)
            {
                var end = start.AddDays(Days);
                var byDay = CalendarLayout.ByDay(ShownCalendars.With(_store.GetInRange(start, end), start, end), start, Days);
                for (int i = 0; i < Days; i++)
                {
                    var day = start.AddDays(i);
                    if (!byDay.TryGetValue(day, out var onDay)) continue;
                    foreach (var p in CalendarLayout.PlaceTimedDay(onDay, day))
                        timed.Add(((p.VisibleStart - day).TotalHours, (p.VisibleEnd - day).TotalHours));
                }
            }
            _shown = WorkSchedule.HoursShown(CalendarChrome.WorkHours, timed);

            double hour = CalendarChrome.HourHeight;
            _bodyGrid.Height = 24 * hour;
            _bodyGrid.Margin = new Thickness(0, -_shown.First * hour, 0, 0);
            _bodyClip.Height = (_shown.Last - _shown.First) * hour;

            // With a second zone the gutter's left half carries that zone's offset at the top.
            _workHoursBtn.Margin = new Thickness(TimeZones.Second != null ? 49 : 3, 3, 3, 0);
            _workHoursBtn.Content = WorkSchedule.RangeLabel(CultureInfo.CurrentCulture);
            _workHoursBtn.ToolTip = LocaleManager.Loc("Str_TT_WorkHours");
            _workHoursBtn.IsChecked = CalendarChrome.WorkHours;
            AutomationProperties.SetName(_workHoursBtn, LocaleManager.Loc("Str_TT_WorkHours"));
        }

        private void ForgetToday()
        {
            _todayTint = null;
            _todayEdge = null;
            _todayHead = null;
            _todayDow = null;
            _todayNum = null;
        }

        /// <summary>A day's name over its column: at full strength on its piece of paper, and quiet without one.</summary>
        private static string HeadTextBrush => CalendarChrome.IsCut ? "TextBrush" : "DimTextBrush";
        private static string TodayTextBrush => CalendarChrome.IsCut ? "DayHeadTodayBrush" : "PrimaryBrush";

        private Grid DayColumns()
        {
            var columns = new Grid();
            for (int i = 0; i < Days; i++)
                columns.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            return columns;
        }

        /// <summary>Shows the all-day row when a page has something for it. A drag never takes it away again,
        /// which would move the hours under the pointer.</summary>
        private void ShowAllDay()
        {
            bool any = _pages.Values.Any(p => p.AllDay.Children.Count > 0);
            if (any || _pan is not { Sideways: true })
                _allDayHost.Visibility = any ? Visibility.Visible : Visibility.Collapsed;
        }

        /// <summary>Builds the days of the period <paramref name="index"/> on from the anchored one.</summary>
        private void BuildPage(int index)
        {
            var start = FirstVisibleDay(PageAnchor(index));
            var today = DateTime.Today;
            var page = new Page { First = start, Header = DayColumns(), AllDay = DayColumns(), Body = DayColumns() };
            _pages[index] = page;

            // ---- day headers ----
            for (int i = 0; i < Days; i++)
            {
                var date = start.AddDays(i);
                bool isToday = date == today;

                // On a piece of paper a long holiday is shortened to what is left beside the date.
                Panel sp = CalendarChrome.IsCut ? new DockPanel() : new StackPanel { Orientation = Orientation.Horizontal };
                sp.HorizontalAlignment = HorizontalAlignment.Center;
                sp.VerticalAlignment = VerticalAlignment.Center;
                var dow = CalendarChrome.Text(
                    CultureInfo.CurrentCulture.DateTimeFormat.AbbreviatedDayNames[(int)date.DayOfWeek].ToUpperInvariant(),
                    HeadTextBrush, 10);
                dow.VerticalAlignment = VerticalAlignment.Center;
                dow.Margin = new Thickness(0, 0, 6, 0);
                // SelectionFg on BOTH the weekday name and the number, matching MonthView. The name
                // used to be PrimaryBrush while the number was SelectionFg, so "THU 30" was printed
                // in two different colors on the one header. (2026-07-30)
                var num = CalendarChrome.Text(date.Day.ToString(),
                    isToday ? TodayTextBrush : "TextBrush", 13,
                    isToday ? FontWeights.Bold : (FontWeight?)null);
                num.VerticalAlignment = VerticalAlignment.Center;
                sp.Children.Add(dow);
                sp.Children.Add(num);
                // A holiday from the holiday calendar is named beside its date.
                string? holiday = Holidays.NameOf(date);
                if (holiday != null)
                {
                    var named = CalendarChrome.Text(holiday, "DimTextBrush", 9.5);
                    named.VerticalAlignment = VerticalAlignment.Center;
                    named.Margin = new Thickness(6, 0, 0, 0);
                    named.MaxWidth = 90;
                    named.TextTrimming = TextTrimming.CharacterEllipsis;
                    named.ToolTip = holiday;
                    sp.Children.Add(named);
                }

                // The header is a quiet axis, matching Month: no selected fill and no outline.
                // Today is carried by the bold accent date number and by the column below.
                var headDay = date;
                var head = new CalendarKeyboard.DayBorder(() => DaySelected?.Invoke(headDay.Date))
                    { Child = sp, Padding = new Thickness(0, 2, 0, 2) };
                CalendarKeyboard.MakeDay(head, date, rows: false);

                // The header is the "whole day" surface a time grid has, so clicking it opens the
                // day's agenda in the sidebar - the empty slots below stay the explicit create.
                // Transparent, not null: a null Background gets no mouse events. (2026-07-30)
                head.Background ??= Brushes.Transparent;
                head.Cursor = Cursors.Hand;
                if (CalendarChrome.IsCut)
                {
                    // It can be clicked, so its piece is clean and rises under the pointer.
                    head.Child = null;
                    head.Padding = default;
                    var piece = CalendarChrome.DayPiece(date.DayOfWeek, sp);
                    head.Child = piece;
                    head.MouseEnter += (_, _) => piece.Lifted = true;
                    head.MouseLeave += (_, _) => piece.Lifted = false;
                }
                var headDate = date;
                head.MouseLeftButtonDown += (_, e) =>
                {
                    e.Handled = true;
                    DaySelected?.Invoke(headDate.Date);
                };
                if (isToday)
                {
                    _todayHead = head;
                    _todayDow = dow;
                    _todayNum = num;
                }

                Grid.SetColumn(head, i);
                page.Header.Children.Add(head);
            }

            // ---- all-day strip ----
            // Read once for every column (other Killendars shown alongside among them) and sorted
            // into days below, not asked again per column.
            var gridEvents = ShownCalendars.With(_store!.GetInRange(start, start.AddDays(Days)), start, start.AddDays(Days));
            _gridDays = CalendarLayout.ByDay(gridEvents, start, Days);
            var allDay = CalendarLayout.PlaceAllDayRange(gridEvents, start, Days);
            if (allDay.Count > 0)
            {
                for (int row = 0; row <= allDay.Max(x => x.Row); row++)
                    page.AllDay.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

                foreach (var placement in allDay)
                {
                    var chip = CalendarChrome.Chip(
                        placement.Event, e => EventSelected?.Invoke(e), compact: false);
                    chip.WentBefore = placement.Event.Start < start;
                    chip.GoesOn = (placement.Event.End - start).TotalDays > Days;
                    // A cut one reaches the edge where it goes on past the days shown.
                    bool cut = CalendarChrome.IsCut;
                    chip.Margin = new Thickness(cut && chip.WentBefore ? 0 : 2, 1, cut && chip.GoesOn ? 0 : 2, 1);
                    Grid.SetColumn(chip, placement.StartColumn);
                    Grid.SetColumnSpan(chip, placement.ColumnSpan);
                    Grid.SetRow(chip, placement.Row);
                    page.AllDay.Children.Add(chip);
                }
            }

            // ---- day columns ----
            for (int i = 0; i < Days; i++)
            {
                var canvas = BuildDayCanvas(start.AddDays(i), 24 * CalendarChrome.HourHeight);
                Grid.SetColumn(canvas, i);
                page.Body.Children.Add(canvas);
            }

            _headerDays.Children.Add(page.Header);
            _allDayDays.Children.Add(page.AllDay);
            _bodyDays.Children.Add(page.Body);
        }

        private void BuildGutter(DateTime start)
        {
            // ---- hour rows + gutter ----
            double fullHeight = 24 * CalendarChrome.HourHeight;
            _bodyGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(fullHeight) });

            var gutter = new Canvas { Height = fullHeight };
            for (int h = 0; h < _shown.Last; h++)
            {
                var lbl = CalendarChrome.Text(CalendarChrome.HourLabel(h), "DimTextBrush", 10, null, "Consolas");
                Canvas.SetTop(lbl, h * CalendarChrome.HourHeight - 6);
                Canvas.SetRight(lbl, 4);
                lbl.Width = 40;
                lbl.TextAlignment = TextAlignment.Right;
                // None on the top edge, where half of it would be cut off and the toggle sits;
                // the loop stops short of the bottom edge for the same reason.
                if (h > _shown.First) gutter.Children.Add(lbl);
            }
            // A second zone's hours run down the left half, on that zone's clock for the first day
            // shown, under a heading naming its offset.
            if (TimeZones.Second is TimeZoneInfo second)
            {
                var heading = CalendarChrome.Text(TimeZones.Offset(second, start.Date.AddHours(12)), "DimTextBrush", 9, null, "Consolas");
                // No fixed width here or on the hours below: "UTC+09:00" and "10:30 PM" need 44 to 45px.
                heading.ToolTip = second.DisplayName;
                // Under the work-hours button, which is pinned over the gutter's top.
                Canvas.SetTop(heading, _shown.First * CalendarChrome.HourHeight + 26);
                Canvas.SetLeft(heading, 3);
                gutter.Children.Add(heading);
                for (int h = _shown.First + 1; h < _shown.Last; h++)
                {
                    var other = CalendarChrome.Text(TimeZones.HourLabel(TimeZones.ToZone(start.Date.AddHours(h), second)),
                        "DimTextBrush", 10, null, "Consolas");
                    Canvas.SetTop(other, h * CalendarChrome.HourHeight - 6);
                    Canvas.SetLeft(other, 3);
                    other.ToolTip = second.DisplayName;
                    gutter.Children.Add(other);
                }
            }
            Grid.SetColumn(gutter, 0);
            Grid.SetRow(gutter, 0);
            _bodyGrid.Children.Add(gutter);
        }
    }
}
