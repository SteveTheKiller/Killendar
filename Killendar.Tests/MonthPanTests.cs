using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using Killendar.Features;
using Killendar.Services;
using Killendar.Shell;
using Killendar.Views;
using Xunit;

namespace Killendar.Tests
{
    // Month's hand tool (Views/MonthView.Pan.cs) in the real window: the weeks follow the pointer, the title
    // follows the weeks, letting go leaves them where they are, Escape goes back, and a tap of Space still
    // opens the focused day.
    [Collection("Calendar settings")]
    public sealed class MonthPanTests
    {
        [Theory]
        [InlineData("Calendar")]
        [InlineData("Rolling")]
        [InlineData("Keys")]
        [InlineData("RollingKeys")]
        [InlineData("Zoom")]
        [InlineData("Titles")]
        public void TheHandDragsTheMonth(string mode) => ScratchUiProcess.Run(typeof(MonthPanFixture), mode);

        [Fact]
        public void TypingKeepsItsSpaces()
        {
            Exception? failure = null;
            var thread = new Thread(() =>
            {
                try
                {
                    Assert.True(PanHand.TypesSpace(new TextBox()));
                    Assert.True(PanHand.TypesSpace(new PasswordBox()));
                    Assert.True(PanHand.TypesSpace(new ComboBox { IsEditable = true }));
                    Assert.False(PanHand.TypesSpace(new ComboBox()));
                    Assert.False(PanHand.TypesSpace(new Button()));
                    Assert.False(PanHand.TypesSpace(null));
                }
                catch (Exception ex) { failure = ex; }
            });
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            thread.Join();
            Assert.Null(failure);
        }
    }

    public sealed class MonthPanFixture
    {
        private const BindingFlags Hidden = BindingFlags.NonPublic | BindingFlags.Instance;

        public void Run(string mode)
        {
            Exception? failure = null;
            var thread = new Thread(() =>
            {
                try
                {
                    System.IO.Packaging.PackUriHelper.Create(new Uri("file:///calendar.html"));   // registers pack: before any theme code
                    Exercise(mode, mode.StartsWith("Rolling"), keys: mode.EndsWith("Keys"));
                }
                catch (Exception ex) { failure = ex; }
                finally { Dispatcher.CurrentDispatcher.InvokeShutdown(); }
            }) { IsBackground = true };
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            if (!thread.Join(60000)) throw new TimeoutException("The month pan fixture exceeded its deadline.");
            if (failure != null) throw new InvalidOperationException(failure.ToString());
        }

        // Space and the mouse themselves, through WPF's own input, with the appointment panel open: the weeks stay
        // where the pointer left them, whichever of Space and the button comes up first, and nothing later moves them.
        private static void Keys(Window window, CalendarController calendar, MonthView view)
        {
            var clip = (Grid)view.FindName("CalClip");
            foreach (bool spaceFirst in new[] { false, true })
            foreach (double by in new[] { 60.0, 250, -60 })
            {
                calendar.GoTo(new DateTime(2026, 12, 16));
                Settle();
                window.Activate();
                HandPanFixture.PointerIsInside(window);
                var day = Cell(view, new DateTime(2026, 12, 22));
                day.Focus();
                var from = day.PointToScreen(new Point(day.ActualWidth / 2, day.ActualHeight / 2));
                double start = day.TranslatePoint(new Point(0, 0), clip).Y;
                string How() => $"space first {spaceFirst}, by {by}";
                double At() => Cell(view, new DateTime(2026, 12, 22)).TranslatePoint(new Point(0, 0), clip).Y - start;

                HandPanFixture.Send(window, "Activate, AbsoluteMove", from);
                HandPanFixture.SendKey(window, Key.Space, down: true);
                PanHand.SpaceIsDown = () => true;
                HandPanFixture.Send(window, "Button1Press", from);
                Assert.True(view.Hand.IsHeld, "the press did not reach the hand: " + How());
                for (int i = 1; i <= 10; i++)
                {
                    HandPanFixture.Send(window, "AbsoluteMove", new Point(from.X, from.Y + by * i / 10));
                    HandPanFixture.SendKey(window, Key.Space, down: true);
                    Settle();
                }
                Assert.True(Math.Abs(At() - by) < 1.5, $"held at {At()}: {How()}");
                if (spaceFirst) HandPanFixture.SendKey(window, Key.Space, down: false);
                HandPanFixture.Send(window, "Button1Release", new Point(from.X, from.Y + by));
                Settle();
                Assert.True(Math.Abs(At() - by) < 1.5, $"let go at {At()}: {How()}");
                if (!spaceFirst) HandPanFixture.SendKey(window, Key.Space, down: false);
                PanHand.SpaceIsDown = () => false;
                HandPanFixture.Send(window, "AbsoluteMove", new Point(from.X + 30, from.Y + by));
                var until = DateTime.UtcNow.AddSeconds(1.5);
                while (DateTime.UtcNow < until) { Settle(); Thread.Sleep(15); }
                Assert.True(Math.Abs(At() - by) < 1.5, $"moved later to {At()}: {How()}");
            }
        }

        // Ctrl+wheel after the hand moved the month: it zooms the weeks on screen, and from there a date asked for
        // comes into view and the week arrows go one week, whatever date the calendar was on.
        private static void Zoom(CalendarController calendar, MonthView view)
        {
            var date = new DateTime(2026, 12, 12);
            calendar.GoTo(date);
            Settle();
            var first = GridStart(view);
            double row = ((Grid)view.FindName("CalClip")).ActualHeight / (int)Field(view, "_gridRows")!;
            void ZoomIn(int weeks)
            {
                view.SetRollingMode(false);
                calendar.GoTo(date);
                Settle();
                if (weeks != 0)
                {
                    Press(view);
                    view.PanTo(-row * weeks);
                    Release(view, keep: true);
                    Finish(view);
                }
                view.Zoom(closer: true);
                Settle();
                Assert.Equal(first.AddDays(7 * weeks), GridStart(view));
            }

            ZoomIn(2);
            calendar.GoTo(date);
            Assert.Equal(first.AddDays(7), GridStart(view));   // the week of the 12th, which was above the view

            ZoomIn(2);
            calendar.MoveOneWeek(1);
            Assert.Equal(first.AddDays(21), GridStart(view));
            calendar.MoveOneWeek(-1);
            calendar.MoveOneWeek(-1);
            Assert.Equal(first.AddDays(7), GridStart(view));
            Assert.Equal(calendar.Anchor, view.Anchor);

            // The same from a month the hand never moved.
            ZoomIn(0);
            calendar.MoveOneWeek(1);
            Assert.Equal(first.AddDays(7), GridStart(view));

            // A date already in view moves nothing, and zooming back out shows the month the hand left.
            ZoomIn(1);
            calendar.GoTo(date);
            Assert.Equal(first.AddDays(7), GridStart(view));
            view.Zoom(closer: false);
            Assert.False(view.IsRollingMode);
            Assert.Equal(first, GridStart(view));
        }

        // Every multi-day appointment in view has its title on one bar, wherever the weeks rest.
        private static void Titles(Window window, CalendarController calendar, MonthView view)
        {
            calendar.GoTo(new DateTime(2026, 12, 16));
            Settle();
            double row = ((Grid)view.FindName("CalClip")).ActualHeight / (int)Field(view, "_gridRows")!;
            var grid = (Grid)view.FindName("CalGrid");
            int Titled(string title)
            {
                int titled = 0;
                foreach (Border built in grid.Children)
                    if (built.Child != null && System.Windows.Automation.AutomationProperties.GetName(built).Contains(title)) titled++;
                return titled;
            }
            void Rest(double weeks)
            {
                Press(view);
                view.PanTo(-row * weeks);
                Release(view, keep: true);
                Finish(view);
            }

            // An appointment that ends in the week at the top, which is partly out of view.
            Rest(0.3);
            foreach (string title in new[] { "Stay", "Trip" })
                Assert.True(Titled(title) == 1, $"{title} is titled on {Titled(title)} bars: " +
                    string.Join("; ", Looks(view).FindAll(look => look.Contains(title))));

            // The keyboard scrolls the weeks on, past the one that had the title.
            calendar.GoTo(new DateTime(2026, 12, 16));
            Settle();
            Rest(3.1);
            var before = GridStart(view);
            window.Activate();
            HandPanFixture.SendKey(window, Key.LeftShift, down: true);
            HandPanFixture.SendKey(window, Key.LeftShift, down: false);
            Cell(view, before.AddDays(6 * 7)).Focus();
            Settle();
            Assert.Equal(4, view.Hand.Position, 6);
            var scrolled = Looks(view);
            calendar.Refresh();
            Settle();
            Assert.Equal(Looks(view), scrolled);

            // Weeks gone by are let go of, so a long drag keeps no more than a month built afresh.
            Press(view);
            for (int weeks = 0; weeks <= 30; weeks++) view.PanTo(-row * weeks);
            Release(view, keep: true);
            Finish(view);
            int Kept(string list) => ((System.Collections.ICollection)Field(view, list)!).Count;
            int chips = Kept("_chipRebuilds"), bars = Kept("_barTitles");
            calendar.Refresh();
            Assert.Equal(Kept("_chipRebuilds"), chips);
            Assert.Equal(Kept("_barTitles"), bars);
        }

        private static void Exercise(string mode, bool rolling, bool keys)
        {
            string root = Path.Combine(TestScratch.Root + @"\month-pan", Guid.NewGuid().ToString("N"));
            string calendars = Path.Combine(root, "calendars");
            Directory.CreateDirectory(calendars);
            const BindingFlags fixedHidden = BindingFlags.NonPublic | BindingFlags.Static;
            typeof(Settings).GetField("Dir", fixedHidden)!.SetValue(null, root);
            typeof(Settings).GetField("FilePath", fixedHidden)!.SetValue(null, Path.Combine(root, "settings.json"));
            typeof(Settings).GetField("_cache", fixedHidden)!.SetValue(null, new Dictionary<string, string>
            {
                ["KillendarDataDir"] = calendars,
                ["ActiveKillendar"] = "Home.kcal",
                ["CheckForUpdatesOnStartup"] = "0",
                ["CloseToTray"] = "0",
                ["MonthViewMode"] = rolling ? "Rolling" : "Calendar",
                ["MonthVisibleWeeks"] = keys ? "6" : "4",
                ["AppointmentSidebarOpen"] = keys ? "1" : "0",
                ["TimeGridDensity"] = "1",   // at the lowest detail the bars have no titles to check
                [MainWindow.WhatsNewEnabledSetting] = "0",
            });
            var store = new EventStore();
            store.Open(Path.Combine(calendars, "Home.kcal"));
            for (int i = 0; i < 60; i++)
                store.Add(new Models.CalendarEvent { Title = "Daily " + i, Start = new DateTime(2026, 11, 20, 9, 0, 0).AddDays(i), End = new DateTime(2026, 11, 20, 10, 0, 0).AddDays(i) });
            store.Add(new Models.CalendarEvent { Title = "Trip", Start = new DateTime(2026, 12, 23), End = new DateTime(2027, 1, 13), AllDay = true });
            if (mode == "Titles")
                store.Add(new Models.CalendarEvent { Title = "Stay", Start = new DateTime(2026, 12, 1), End = new DateTime(2026, 12, 4), AllDay = true });
            store.Close();

            var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            foreach (string resource in new[] { "Themes/Dark.xaml", "Controls/Controls.xaml", "Controls/AppStyles.xaml", "Strings/en-US.xaml" })
                app.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("/Killendar;component/" + resource, UriKind.Relative) });
            AppTheme.Configure();
            ThemeManager.GetSetting = Settings.Get;
            ThemeManager.SetSetting = Settings.Set;
            ThemeManager.Apply(Theme.Dark);
            WorkSchedule.Load(null, null);
            var window = new MainWindow
            {
                ShowInTaskbar = false, ShowActivated = false, WindowStartupLocation = WindowStartupLocation.Manual,
                Left = -30000, Top = -30000, Width = 1000, Height = 800,
            };
            try
            {
                window.Show();
                Settle();
                var calendar = (CalendarController)typeof(MainWindow).GetField("_calendar", Hidden)!.GetValue(window)!;
                var view = (MonthView)typeof(CalendarController).GetField("_month", Hidden)!.GetValue(calendar)!;
                var label = (TextBlock)window.FindName("PeriodLabel");
                if (keys) { Keys(window, calendar, view); return; }
                if (mode == "Zoom") { Zoom(calendar, view); return; }
                if (mode == "Titles") { Titles(window, calendar, view); return; }
                var clip = (Grid)view.FindName("CalClip");
                calendar.GoTo(new DateTime(2026, 12, 16));
                Settle();
                string before = label.Text;
                DateTime first = GridStart(view);
                int rows = (int)Field(view, "_gridRows")!;
                double row = clip.ActualHeight / rows;

                // Half a row: the grid follows the pointer exactly and nothing has changed month.
                Press(view);
                view.PanTo(-row / 2);
                Settle();
                AssertTop(view, clip, first, -row / 2);
                Assert.Equal(DateTime.Parse("2026-12-16"), calendar.Anchor);

                // On into another month and back: the days already built stay, and look as they would built afresh.
                var kept = Cell(view, new DateTime(2026, 12, 30));
                foreach (double weeks in new[] { 1.25, 2.25, 3.25, 2.4, 0.5, -0.75, 1.25 })
                {
                    view.PanTo(-row * weeks);
                    Settle();
                    AssertTop(view, clip, first.AddDays(7 * Math.Floor(weeks)), -row * (weeks - Math.Floor(weeks)));
                    if (weeks >= 0.5) Assert.Same(kept, Cell(view, new DateTime(2026, 12, 30)));
                }
                var slid = Looks(view);
                typeof(MonthView).GetMethod("Rebuild", Hidden)!.Invoke(view, null);
                Settle();
                Assert.Equal(Looks(view), slid);

                // Let go anywhere and the weeks stay exactly there: no springing back, and no rounding to a week.
                var grid = (Grid)view.FindName("CalGrid");
                foreach (double weeks in new[] { 0.2, -0.2, 0.45, 1.3, -2.6 })
                {
                    calendar.GoTo(new DateTime(2026, 12, 16));
                    Settle();
                    void Stays() => AssertTop(view, clip, first.AddDays(7 * Math.Floor(weeks)), -row * (weeks - Math.Floor(weeks)));
                    Press(view);
                    view.PanTo(-row * weeks);
                    Release(view, keep: true);
                    Finish(view);
                    Stays();
                    // The bars have the titles a month built afresh there gives them.
                    var rested = Looks(view);
                    calendar.Refresh();
                    Settle();
                    Assert.Equal(Looks(view), rested);
                    if (!rolling && Math.Abs(weeks) < 1) Assert.Equal(before, label.Text);

                    // Through a repaint, and the window changing width as the appointment panel opens.
                    calendar.Refresh();
                    Settle();
                    Stays();
                    window.Width += 120;
                    Settle();
                    Stays();
                    window.Width -= 120;
                    Settle();

                    // The next drag goes on from there, and Escape in it comes back there.
                    Press(view);
                    view.PanTo(-row * 2);
                    Settle();
                    AssertTop(view, clip, first.AddDays(7 * Math.Floor(weeks + 2)), -row * (weeks - Math.Floor(weeks)));
                    Release(view, keep: false);
                    Settle();
                    Stays();

                    // A chip is dropped on the day under the pointer, not the one a whole month would have there.
                    Assert.Equal(first.AddDays(7 * Math.Floor(weeks)), typeof(MonthView).GetMethod("CellDayAt", Hidden)!
                        .Invoke(view, new object[] { clip.TranslatePoint(new Point(1, 1), grid) }));
                }
                // The month that stands out is the one in the middle of the view, at rest and wherever the hand takes the
                // weeks, so taking hold of them never moves it.
                foreach (var date in new[] { new DateTime(2026, 12, 2), new DateTime(2026, 12, 16), new DateTime(2026, 12, 30) })
                {
                    calendar.GoTo(date);
                    Settle();
                    int lit = MonthStandingOut(view);
                    AssertMiddleStandsOut(view, clip, $"{date:d} at rest");
                    Press(view);
                    view.PanTo(-5);
                    Settle();
                    Assert.Equal(lit, MonthStandingOut(view));
                    for (double weeks = -4; weeks <= 4; weeks += 0.5)
                    {
                        view.PanTo(-row * weeks);
                        Settle();
                        AssertMiddleStandsOut(view, clip, $"{date:d} moved {weeks} weeks");
                    }
                    Release(view, keep: true);
                    Settle();
                    AssertMiddleStandsOut(view, clip, $"{date:d} let go");
                }

                // The window changing size under the hand does not take the weeks out of it.
                calendar.GoTo(new DateTime(2026, 12, 16));
                Settle();
                var under = new DateTime(2026, 12, 23);
                double Top() => Cell(view, under).TranslatePoint(new Point(0, 0), clip).Y;
                Press(view);
                view.PanTo(60);
                Settle();
                double heldAt = Top();
                window.Width += 120;
                Settle();
                Assert.True(view.Hand.IsHeld, "a change of width let go");
                view.PanTo(80);
                Settle();
                Assert.True(Math.Abs(Top() - heldAt - 20) < 1.5, $"{Top()} after {heldAt}");
                double weeksIn = view.Hand.Position;
                window.Height += 90;
                Settle();
                Assert.True(view.Hand.IsHeld, "a change of height let go");
                Assert.Equal(weeksIn, view.Hand.Position, 6);
                heldAt = Top();
                view.PanTo(100);
                Settle();
                Assert.True(Math.Abs(Top() - heldAt - 20) < 1.5, $"{Top()} after {heldAt}");
                Release(view, keep: false);   // Escape still goes back to where it began
                window.Width -= 120;
                window.Height -= 90;
                Settle();
                Assert.Null(Field(view, "_pan"));
                Assert.Equal(new DateTime(2026, 12, 16), calendar.Anchor);

                // The same date asked for again shows its whole month.
                calendar.GoTo(new DateTime(2026, 12, 16));
                if (!rolling) Assert.Equal(first, GridStart(view));
                calendar.GoTo(new DateTime(2027, 5, 1));
                calendar.GoTo(new DateTime(2026, 12, 16));
                Settle();
                first = GridStart(view);
                rows = (int)Field(view, "_gridRows")!;
                before = label.Text;
                Press(view);

                // Three weeks up, past a month and, farther on, past the weeks first built: a day stays under the hand.
                foreach (double weeks in new[] { 3.25, 9.5, 30.0, 3.25 })
                {
                    view.PanTo(-row * weeks);
                    Settle();
                    AssertTop(view, clip, first.AddDays(7 * Math.Floor(weeks)), -row * (weeks - Math.Floor(weeks)));
                }
                Assert.NotEqual(before, label.Text);

                Release(view, keep: true);
                Finish(view);
                AssertTop(view, clip, first.AddDays(21), -row * 0.25);
                Assert.Equal(calendar.Anchor, view.Anchor);
                Assert.Equal(rolling ? new DateTime(2027, 1, 6) : new DateTime(2027, 1, 16), calendar.Anchor);
                if (!rolling) Assert.Equal("January 2027", label.Text);

                // Down to an earlier month, then Escape: back to where the drag began, title included.
                string settled = label.Text;
                first = GridStart(view);
                Press(view);
                view.PanTo(row * 5);
                Settle();
                Assert.NotEqual(settled, label.Text);
                Release(view, keep: false);
                Settle();
                Assert.Equal(first, GridStart(view));
                Assert.Equal(settled, label.Text);

                // An arrow pressed while the hand still holds the grid moves on from what is on screen.
                Press(view);
                view.PanTo(-row * 4);
                Settle();
                var held = calendar.Anchor;
                calendar.Move(1);
                Settle();
                Assert.Null(Field(view, "_pan"));
                Assert.False(view.Hand.IsHeld);
                Assert.Equal(calendar.Anchor, view.Anchor);
                if (!rolling) Assert.Equal(held.AddMonths(1), calendar.Anchor);
                Assert.Equal(new Thickness(0), grid.Margin);
                Assert.False(clip.ClipToBounds);

                // The first month there is: no weeks to bring in, so the drag does nothing.
                calendar.GoTo(new DateTime(1, 1, 5));
                Settle();
                Press(view);
                view.PanTo(row * 4);
                Assert.Null(Field(view, "_pan"));
                Release(view, keep: true);

                // Space held back for the hand, then let up with no drag, still opens the focused day.
                calendar.GoTo(new DateTime(2026, 12, 16));
                Settle();
                DateTime? opened = null;
                view.DaySelected += d => opened = d;
                var cells = (System.Collections.IDictionary)Field(view, "_cells")!;
                var cell = (Border)cells[new DateTime(2026, 12, 17)].GetType().GetField("Item1").GetValue(cells[new DateTime(2026, 12, 17)]);
                var up = new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(window), 0, Key.Space)
                    { RoutedEvent = Keyboard.PreviewKeyUpEvent };
                PanHand.PassSpaceOn(cell, up);
                Assert.Equal(new DateTime(2026, 12, 17), opened);
            }
            finally
            {
                window.Close();
                app.Shutdown();
                Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
                try { Directory.Delete(root, true); } catch (IOException) { }
            }
        }

        // The pointer's part, without a pointer. HandPanTests sends real mouse messages.
        private static void Press(MonthView view) => view.Hand.Grab(new Point(0, 0));

        private static void Release(MonthView view, bool keep) => view.Hand.LetGo(keep);

        private static void Finish(MonthView view)
        {
            view.Hand.FinishSettling();
            Settle();
        }

        /// <summary>The cell of <paramref name="day"/> starts <paramref name="y"/> from the top of the view.</summary>
        private static void AssertTop(MonthView view, Grid clip, DateTime day, double y)
        {
            var cells = (System.Collections.IDictionary)Field(view, "_cells")!;
            Assert.True(cells.Contains(day), $"{day:d} is not built");
            var cell = (Border)cells[day]!.GetType().GetField("Item1").GetValue(cells[day]);
            double at = cell.TranslatePoint(new Point(0, 0), clip).Y;
            Assert.True(Math.Abs(at - y) < 1.5, $"{day:d} is at {at}, not {y}");
            double foot = clip.ActualHeight;
            var last = day.AddDays(7 * (int)Math.Ceiling((foot - y) / cell.ActualHeight) - 1);
            Assert.True(cells.Contains(last), $"nothing is built at the foot of the view ({last:d})");
        }

        private static int MonthStandingOut(MonthView view)
        {
            var months = new HashSet<int>();
            foreach (System.Collections.DictionaryEntry cell in (System.Collections.IDictionary)Field(view, "_cells")!)
                if ((bool)cell.Value.GetType().GetField("Item3").GetValue(cell.Value)) months.Add(((DateTime)cell.Key).Month);
            return Assert.Single(months);
        }

        /// <summary>The week across the middle of the view has days of the month that stands out.</summary>
        private static void AssertMiddleStandsOut(MonthView view, Grid clip, string when)
        {
            int lit = MonthStandingOut(view);
            var middle = new List<DateTime>();
            foreach (DateTime day in ((System.Collections.IDictionary)Field(view, "_cells")!).Keys)
            {
                var cell = Cell(view, day);
                double top = cell.TranslatePoint(new Point(0, 0), clip).Y, at = clip.ActualHeight / 2;
                if (top <= at + 1 && top + cell.ActualHeight >= at - 1) middle.Add(day);
            }
            Assert.True(middle.Exists(d => d.Month == lit), $"month {lit} stands out, not the one in the middle: {when}");
        }

        private static Border Cell(MonthView view, DateTime day)
        {
            var cells = (System.Collections.IDictionary)Field(view, "_cells")!;
            Assert.True(cells.Contains(day), $"{day:d} is not built");
            return (Border)cells[day]!.GetType().GetField("Item1").GetValue(cells[day]);
        }

        /// <summary>Every day and bar in the grid: where it is, its lines, its fill and its number's color.</summary>
        private static List<string> Looks(MonthView view)
        {
            var looks = new List<string>();
            var cells = (System.Collections.IDictionary)Field(view, "_cells")!;
            foreach (Border built in ((Grid)view.FindName("CalGrid")).Children)
            {
                string look = $"{Grid.GetRow(built)},{Grid.GetColumn(built)},{Grid.GetColumnSpan(built)} {built.BorderThickness} {built.Background}";
                if (built.Tag is DateTime day && cells.Contains(day))
                    look += $" {day:d} " + ((TextBlock)cells[day]!.GetType().GetField("Item2").GetValue(cells[day])).Foreground;
                else look += " " + System.Windows.Automation.AutomationProperties.GetName(built) + (built.Child == null ? "" : " titled");
                looks.Add(look);
            }
            looks.Sort(StringComparer.Ordinal);
            return looks;
        }

        private static DateTime GridStart(MonthView view) => (DateTime)Field(view, "_gridStart")!;

        private static object? Field(object owner, string name) => owner.GetType().GetField(name, Hidden)!.GetValue(owner);

        private static void Settle()
        {
            for (int i = 0; i < 4; i++)
                Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
        }
    }
}
