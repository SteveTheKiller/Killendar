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
    // follows the weeks, letting go settles on a month or a week, Escape goes back, and a tap of Space still
    // opens the focused day.
    [Collection("Calendar settings")]
    public sealed class MonthPanTests
    {
        [Theory]
        [InlineData("Calendar")]
        [InlineData("Rolling")]
        public void TheHandDragsTheMonth(string mode) => ScratchUiProcess.Run(typeof(MonthPanFixture), mode);

        [Fact]
        public void TypingKeepsItsSpaces()
        {
            Exception? failure = null;
            var thread = new Thread(() =>
            {
                try
                {
                    Assert.True(MonthView.TypesSpace(new TextBox()));
                    Assert.True(MonthView.TypesSpace(new PasswordBox()));
                    Assert.True(MonthView.TypesSpace(new ComboBox { IsEditable = true }));
                    Assert.False(MonthView.TypesSpace(new ComboBox()));
                    Assert.False(MonthView.TypesSpace(new Button()));
                    Assert.False(MonthView.TypesSpace(null));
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
                try { Exercise(mode == "Rolling"); }
                catch (Exception ex) { failure = ex; }
                finally { Dispatcher.CurrentDispatcher.InvokeShutdown(); }
            }) { IsBackground = true };
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            if (!thread.Join(60000)) throw new TimeoutException("The month pan fixture exceeded its deadline.");
            if (failure != null) throw new InvalidOperationException(failure.ToString());
        }

        private static void Exercise(bool rolling)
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
                ["MonthVisibleWeeks"] = "4",
                [MainWindow.WhatsNewEnabledSetting] = "0",
            });
            var store = new EventStore();
            store.Open(Path.Combine(calendars, "Home.kcal"));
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

                // Three weeks up, past a month and, farther on, past the weeks first built: a day stays under the hand.
                foreach (double weeks in new[] { 3.25, 9.5, 30.0, 3.25 })
                {
                    view.PanTo(-row * weeks);
                    Settle();
                    AssertTop(view, clip, first.AddDays(7 * Math.Floor(weeks)), -row * (weeks - Math.Floor(weeks)));
                }
                Assert.NotEqual(before, label.Text);

                // Letting go settles: January, or the rolling weeks three on.
                Release(view, keep: true);
                Finish(view);
                Assert.Null(Field(view, "_pan"));
                Assert.Equal(rolling ? first.AddDays(21) : new DateTime(2026, 12, 27), GridStart(view));
                Assert.Equal(calendar.Anchor, view.Anchor);
                Assert.Equal(rolling ? new DateTime(2027, 1, 6) : new DateTime(2027, 1, 16), calendar.Anchor);
                if (!rolling) Assert.Equal("January 2027", label.Text);
                Assert.Equal(new Thickness(0), ((Grid)view.FindName("CalGrid")).Margin);
                Assert.False(clip.ClipToBounds);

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
                Assert.Null(Field(view, "_panPress"));
                Assert.Equal(calendar.Anchor, view.Anchor);
                if (!rolling) Assert.Equal(held.AddMonths(1), calendar.Anchor);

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
                typeof(MonthView).GetMethod("PassSpaceOn", fixedHidden)!.Invoke(null, new object[] { cell, up });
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

        // The pointer's part, without a pointer: a press is this field, and a release is EndPanDrag.
        private static void Press(MonthView view) =>
            typeof(MonthView).GetField("_panPress", Hidden)!.SetValue(view, (Point?)new Point(0, 0));

        private static void Release(MonthView view, bool keep) => view.EndPanDrag(keep);

        private static void Finish(MonthView view)
        {
            typeof(MonthView).GetMethod("FinishSettling", Hidden)!.Invoke(view, null);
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

        private static DateTime GridStart(MonthView view) => (DateTime)Field(view, "_gridStart")!;

        private static object? Field(object owner, string name) => owner.GetType().GetField(name, Hidden)!.GetValue(owner);

        private static void Settle()
        {
            for (int i = 0; i < 4; i++)
                Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
        }
    }
}
