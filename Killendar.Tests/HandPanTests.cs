using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Killendar.Features;
using Killendar.Models;
using Killendar.Services;
using Killendar.Shell;
using Killendar.Views;
using Xunit;

namespace Killendar.Tests
{
    // The hand tool (Views/PanHand.cs) in Week, Day, Year and Agenda, in the real window. Month has its own
    // tests in MonthPanTests.cs.
    [Collection("Calendar settings")]
    public sealed class HandPanTests
    {
        [Theory]
        [InlineData("Week")]
        [InlineData("WorkWeek")]
        [InlineData("Day")]
        [InlineData("Year")]
        [InlineData("ShortYear")]
        [InlineData("Agenda")]
        [InlineData("Pointer")]
        [InlineData("PointerRtl")]
        [InlineData("EscapeInYear")]
        [InlineData("SpaceLetGoInAMenu")]
        [InlineData("OneMovePerFrame")]
        [InlineData("NoIdleShadow")]
        public void TheHandDragsTheView(string mode) => ScratchUiProcess.Run(typeof(HandPanFixture), mode);

        // A page that fits: past a tenth in the direction of the drag goes on to the next one.
        [Theory]
        [InlineData(0.05, 0)]
        [InlineData(0.12, 1)]
        [InlineData(1.05, 1)]
        [InlineData(1.3, 2)]
        [InlineData(-0.05, 0)]
        [InlineData(-0.12, -1)]
        [InlineData(-1.05, -1)]
        [InlineData(-2.0, -2)]
        public void ATenthOfTheWayIsEnough(double at, int rest) => Assert.Equal(rest, PanHand.Rest(at));
    }

    /// <summary>The app's real window with a calendar in it. WheelScrollTests.cs turns the mouse wheel in it.</summary>
    public sealed partial class HandPanFixture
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
                    Exercise(mode);
                }
                catch (Exception ex) { failure = ex; }
                finally { Dispatcher.CurrentDispatcher.InvokeShutdown(); }
            }) { IsBackground = true };
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            if (!thread.Join(60000)) throw new TimeoutException("The hand fixture exceeded its deadline.");
            if (failure != null) throw new InvalidOperationException(failure.ToString());
        }

        private static void Exercise(string mode)
        {
            string root = Path.Combine(TestScratch.Root + @"\hand-pan", Guid.NewGuid().ToString("N"));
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
                ["WorkWeek"] = mode == "WorkWeek" ? "1" : "0",
                [MainWindow.WhatsNewEnabledSetting] = "0",
            });
            var store = new EventStore();
            store.Open(Path.Combine(calendars, "Home.kcal"));
            for (int i = 0; i < 40; i++)
                store.Add(new CalendarEvent { Title = "Daily " + i, Start = new DateTime(2026, 12, 14, 9, 0, 0).AddDays(i), End = new DateTime(2026, 12, 14, 12, 0, 0).AddDays(i) });
            store.Add(new CalendarEvent { Title = "Trip", Start = new DateTime(2026, 12, 24), End = new DateTime(2026, 12, 27), AllDay = true });
            bool wheel = mode.StartsWith("Wheel", StringComparison.Ordinal);
            for (int i = 0; wheel && i < 14; i++)   // one day with more than its cell in Month can show
                store.Add(new CalendarEvent { Title = "Busy " + i, Start = new DateTime(2026, 12, 17, 8, 0, 0).AddMinutes(30 * i), End = new DateTime(2026, 12, 17, 8, 30, 0).AddMinutes(30 * i) });
            store.Close();

            RuntimeHelpers.RunClassConstructor(typeof(App).TypeHandle);   // what App sets up before anything else
            KillerFamily.Controls.WheelScroll.Register();   // as App does when it starts
            KillerFamily.Accessibility.AccessibleControls.Initialize();
            var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            foreach (string resource in new[] { "Themes/Dark.xaml", "Controls/Controls.xaml", "Controls/AppStyles.xaml", "Strings/en-US.xaml" })
                app.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("/Killendar;component/" + resource, UriKind.Relative) });
            AppTheme.Configure();
            ThemeManager.GetSetting = Settings.Get;
            ThemeManager.SetSetting = Settings.Set;
            ThemeManager.Apply(Theme.Dark);
            LayoutDirection.Install();   // as App does: windows take their language's direction
            if (mode == "PointerRtl") LocaleManager.Apply(Locale.Ar);
            WorkSchedule.Load(null, null);
            double tall = wheel || mode == "ShortYear" ? 560 : 900;
            var window = new MainWindow
            {
                ShowInTaskbar = false, ShowActivated = false, WindowStartupLocation = WindowStartupLocation.Manual,
                Left = -30000, Top = -30000, Width = 1000, Height = tall,
            };
            try
            {
                window.Show();
                // The app keeps the window inside its monitor, and a small one has no room for a whole year.
                (window.Width, window.Height, window.Left, window.Top) = (1000, tall, -30000, -30000);
                Settle();
                var calendar = (CalendarController)Field(window, "_calendar")!;
                var label = (TextBlock)window.FindName("PeriodLabel");
                switch (mode)
                {
                    case "Week": Days(calendar, label, "Week", new DateTime(2026, 12, 16), 7, 7); break;
                    case "WorkWeek": Days(calendar, label, "Week", new DateTime(2026, 12, 16), 5, 7); break;
                    case "Day": Days(calendar, label, "Day", new DateTime(2026, 12, 23), 1, 1); break;
                    case "Year": Years(calendar, label, tall: false); break;
                    case "ShortYear": Years(calendar, label, tall: true); break;
                    case "Agenda": Agenda(calendar); break;
                    case "EscapeInYear": EscapeInYear(window, calendar, label); break;
                    case "SpaceLetGoInAMenu": SpaceLetGoInAMenu(window, calendar); break;
                    case "OneMovePerFrame": OneMovePerFrame(window, calendar); break;
                    case "NoIdleShadow": NoIdleShadow(window, calendar); break;
                    case "CardFocusF1": CardFocus(window, System.Windows.Input.Key.F1); break;
                    case "CardFocusF12": CardFocus(window, System.Windows.Input.Key.F12); break;
                    case "PaneFocus": PaneFocus(window, calendar); break;
                    case var _ when wheel: Wheel(window, calendar, mode); break;
                    default: ArrowsPointOutward(window, calendar); Pointer(window, calendar, label); break;
                }
            }
            finally
            {
                window.Close();
                app.Shutdown();
                Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
                try { Directory.Delete(root, true); } catch (IOException) { }
            }
        }

        private static void Days(CalendarController calendar, TextBlock label, string name, DateTime anchor, int days, int step)
        {
            calendar.SelectView(name);
            calendar.GoTo(anchor);
            Settle();
            var view = (TimeGridView)Field(calendar, name == "Week" ? "_week" : "_day")!;
            var body = (Grid)Field(view, "_bodyDays", typeof(TimeGridView))!;
            var scroller = (ScrollViewer)Field(view, "_scroller", typeof(TimeGridView))!;
            double width = body.ActualWidth;
            string before = label.Text;
            DateTime first = Columns(body).Min(c => c.Date);
            Assert.Equal(days, Columns(body).Count);

            // A third of the way: the day grabbed stays under the pointer, the next period follows it with nothing
            // between, and the title is already the one letting go would land on.
            view.Hand.Grab(new Point(0, 0));
            view.PanTo(new Vector(-0.08 * width, 5));
            Settle();
            AssertLeft(body, first, -0.08 * width);
            AssertLeft(body, first.AddDays(step), 0.92 * width);
            Assert.Equal(before, label.Text);
            view.PanTo(new Vector(-width / 3, 90));
            Settle();
            AssertLeft(body, first, -width / 3);
            Assert.Equal(anchor.AddDays(step), calendar.Anchor);
            Assert.NotEqual(before, label.Text);
            Assert.True(body.ClipToBounds);

            // On past several periods and back: only the pages in reach stay built.
            foreach (double pages in new[] { 1.5, 4.2, 3.1, -2.6, 1.4 })
            {
                view.PanTo(new Vector(-pages * width, 0));
                Settle();
                int left = (int)Math.Floor(pages);
                AssertLeft(body, first.AddDays(left * step), (left - pages) * width);
                AssertLeft(body, first.AddDays((left + 1) * step), (left + 1 - pages) * width);
                Assert.InRange(Columns(body).Count, days * 2, days * 4);
            }

            // A change saved mid-drag redraws the pages where they are.
            calendar.Refresh();
            Settle();
            AssertLeft(body, first.AddDays(step), -0.4 * width);

            // It slides into place, whatever Windows' own animation setting.
            view.Hand.LetGo(keep: true);
            Assert.True(view.Hand.IsSettling);
            view.Hand.FinishSettling();
            Settle();
            Assert.Equal(anchor.AddDays(2 * step), calendar.Anchor);
            Assert.Equal(calendar.Anchor, view.Anchor);
            Assert.Equal(days, Columns(body).Count);
            AssertLeft(body, first.AddDays(2 * step), 0);
            Assert.False(body.ClipToBounds);

            // Escape: back to where this drag began, title included.
            string settled = label.Text;
            view.Hand.Grab(new Point(0, 0));
            view.PanTo(new Vector(2 * width, 0));
            Settle();
            Assert.NotEqual(settled, label.Text);
            view.Hand.LetGo(keep: false);
            Settle();
            Assert.Equal(settled, label.Text);
            Assert.Equal(anchor.AddDays(2 * step), calendar.Anchor);
            AssertLeft(body, first.AddDays(2 * step), 0);

            // Up and down scrolls the hours and never the days, however far it strays; Escape puts the hours back.
            scroller.ScrollToVerticalOffset(200);
            Settle();
            double top = scroller.VerticalOffset;
            view.Hand.Grab(new Point(0, 0));
            view.PanTo(new Vector(3, -40));
            view.PanTo(new Vector(-0.8 * width, -60));
            Settle();
            Assert.Equal(top + 60, scroller.VerticalOffset, 1);
            Assert.Equal(settled, label.Text);
            view.Hand.LetGo(keep: true);
            Settle();
            Assert.Equal(top + 60, scroller.VerticalOffset, 1);
            view.Hand.Grab(new Point(0, 0));
            view.PanTo(new Vector(0, 50));
            view.Hand.LetGo(keep: false);
            Settle();
            Assert.Equal(top + 60, scroller.VerticalOffset, 1);

            // An arrow pressed while the hand holds the days moves on from what is on screen.
            view.Hand.Grab(new Point(0, 0));
            view.PanTo(new Vector(-0.5 * width, 0));
            var held = calendar.Anchor;
            calendar.Move(1);
            Settle();
            Assert.False(view.Hand.IsHeld);
            Assert.Equal(held.AddDays(step), calendar.Anchor);
            Assert.Equal(days, Columns(body).Count);

            // The ends of the calendar stop the drag instead of throwing.
            foreach (var end in new[] { new DateTime(1, 1, 10), new DateTime(9999, 12, 20) })
            {
                calendar.GoTo(end);
                Settle();
                view.Hand.Grab(new Point(0, 0));
                view.PanTo(new Vector(end.Year == 1 ? 9 * width : -9 * width, 0));
                view.Hand.LetGo(keep: true);
                view.Hand.FinishSettling();
                Assert.Equal(end.Year, calendar.Anchor.Year);
            }
        }

        private static void Years(CalendarController calendar, TextBlock label, bool tall)
        {
            calendar.SelectView("Year");
            calendar.GoTo(new DateTime(2026, 12, 16));
            Settle();
            var view = (YearView)Field(calendar, "_year")!;
            var scroller = (ScrollViewer)Field(view, "_scroller")!;
            var years = (Grid)Field(view, "_years")!;
            double height = years.ActualHeight, room = scroller.ScrollableHeight;
            Assert.Equal(tall, room > 1);

            // Up by half a view past the foot of the year: the next one follows it, and the title names it.
            if (tall) scroller.ScrollToVerticalOffset(Math.Floor(room / 2));   // a whole pixel, or every place below is one off
            Settle();
            double top = scroller.VerticalOffset;
            view.Hand.Grab(new Point(0, 0));
            view.PanTo(-(room - top) - scroller.ViewportHeight / 2);
            Settle();
            Assert.Equal("2027", label.Text);
            var shown = years.Children.Cast<FrameworkElement>().ToList();
            Assert.Equal(2, shown.Count);
            double below = shown[1].TranslatePoint(new Point(0, 0), shown[0]).Y;
            Assert.Equal(height, below, 1);
            Assert.Equal(scroller.ViewportHeight / 2, shown[1].TranslatePoint(new Point(0, 0), scroller).Y - shown[1].Margin.Top, tolerance: 0.6);   // on a whole pixel

            // Let go between two years: they stay exactly there, through a repaint too.
            double NextYear() => years.Children.Cast<FrameworkElement>().Max(y => y.TranslatePoint(new Point(0, -y.Margin.Top), scroller).Y);
            view.Hand.LetGo(keep: true);
            view.Hand.FinishSettling();
            Settle();
            Assert.Equal(scroller.ViewportHeight / 2, NextYear(), tolerance: 0.6);
            calendar.Refresh();
            Settle();
            Assert.Equal(scroller.ViewportHeight / 2, NextYear(), tolerance: 0.6);
            Assert.Equal(new DateTime(2027, 12, 16), calendar.Anchor);
            Assert.Equal(calendar.Anchor, view.Anchor);

            // The next drag goes on from there, and Escape in it comes back there.
            view.Hand.Grab(new Point(0, 0));
            view.PanTo(40);
            Settle();
            Assert.Equal(scroller.ViewportHeight / 2 + 40, NextYear(), tolerance: 0.6);
            view.Hand.LetGo(keep: false);
            Settle();
            Assert.Equal(scroller.ViewportHeight / 2, NextYear(), tolerance: 0.6);

            // The wheel moves them as far as Windows' own lines setting says, and not at all when that is none.
            view.WheelYears(-120, lines: 1);
            Settle();
            Assert.Equal(scroller.ViewportHeight / 2 - 40, NextYear(), tolerance: 0.6);
            view.WheelYears(120, lines: 1);
            view.WheelYears(120, lines: 0);
            Settle();
            Assert.Equal(scroller.ViewportHeight / 2, NextYear(), tolerance: 0.6);

            // A taller window keeps the same spot, with nothing blank below.
            var window = Window.GetWindow(view);
            window.Height += 60;
            Settle();
            Assert.Equal(2, years.Children.Count);
            window.Height -= 60;
            Settle();
            Assert.Equal(scroller.ViewportHeight / 2, NextYear(), tolerance: 0.6);

            // Nor does a change of size take the years out of the hand, which goes on from where it holds them.
            view.Hand.Grab(new Point(0, 0));
            view.PanTo(40);
            Settle();
            double held = view.Hand.Position;
            window.Height += 60;
            Settle();
            Assert.True(view.Hand.IsHeld);
            Assert.Equal(held, view.Hand.Position, 6);
            double next = NextYear();
            view.PanTo(60);
            Settle();
            Assert.Equal(next + 20, NextYear(), tolerance: 1.1);
            view.Hand.LetGo(keep: false);
            window.Height -= 60;
            Settle();
            Assert.Equal(scroller.ViewportHeight / 2, NextYear(), tolerance: 0.6);

            // Asking for a date shows its whole year again.
            calendar.GoTo(new DateTime(2027, 12, 16));
            Settle();
            Assert.Single(years.Children);
            Assert.Equal(0, scroller.VerticalOffset, 1);

            if (tall)
            {
                // Within a year too tall for the view, the hand only scrolls, and it stays where it was let go.
                view.Hand.Grab(new Point(0, 0));
                view.PanTo(-room / 2);
                view.Hand.LetGo(keep: true);
                view.Hand.FinishSettling();
                Settle();
                Assert.Equal(room / 2, scroller.VerticalOffset, 1);
                Assert.Equal("2027", label.Text);
            }

            // Three years back, then Escape.
            double was = scroller.VerticalOffset;
            view.Hand.Grab(new Point(0, 0));
            view.PanTo(3 * height);
            Settle();
            Assert.Equal("2024", label.Text);
            view.Hand.LetGo(keep: false);
            Settle();
            Assert.Equal("2027", label.Text);
            Assert.Equal(was, scroller.VerticalOffset, 1);

            foreach (int end in new[] { 1, 9999 })
            {
                calendar.GoTo(new DateTime(end, 6, 1));
                Settle();
                view.Hand.Grab(new Point(0, 0));
                view.PanTo(end == 1 ? 3 * height : -3 * height);
                view.Hand.LetGo(keep: true);
                view.Hand.FinishSettling();
                Assert.Equal(end, calendar.Anchor.Year);
            }
        }

        private static void Agenda(CalendarController calendar)
        {
            calendar.SelectView("Agenda");
            calendar.GoTo(new DateTime(2026, 12, 14));
            Settle();
            var view = (AgendaView)Field(calendar, "_agenda")!;
            var scroller = view.Scroller;
            Assert.True(scroller.ScrollableHeight > 200);
            var surface = (Action<Vector>)typeof(PanHand).GetProperty("Dragged", Hidden)!.GetValue(view.Hand)!;
            view.Hand.Grab(new Point(0, 0));
            surface(new Vector(0, -150));
            Settle();
            Assert.Equal(150, scroller.VerticalOffset, 1);
            view.Hand.LetGo(keep: true);
            view.Hand.Grab(new Point(0, 0));
            surface(new Vector(0, 100));
            Settle();
            Assert.Equal(50, scroller.VerticalOffset, 1);
            view.Hand.LetGo(keep: false);
            Settle();
            Assert.Equal(150, scroller.VerticalOffset, 1);
            Assert.Equal(new DateTime(2026, 12, 14), calendar.Anchor);

            // Sideways, as in Week: the next month's list follows this one under the pointer, then slides into place.
            var host = (Grid)Field(view, "_host")!;
            double width = host.ActualWidth;
            List<double> Lefts() => host.Children.Cast<FrameworkElement>().Select(p => Math.Round(p.TranslatePoint(new Point(0, 0), host).X)).OrderBy(x => x).ToList();
            view.Hand.Grab(new Point(0, 0));
            surface(new Vector(-0.3 * width, 4));
            Settle();
            Assert.Equal(new[] { Math.Round(-0.3 * width), Math.Round(0.7 * width) }, Lefts());
            Assert.Equal(new DateTime(2027, 1, 14), calendar.Anchor);
            view.Hand.LetGo(keep: true);
            Assert.True(view.Hand.IsSettling);
            view.Hand.FinishSettling();
            Settle();
            Assert.Equal(new[] { 0.0 }, Lefts());
            Assert.Equal(new DateTime(2027, 1, 14), calendar.Anchor);
            Assert.Equal(calendar.Anchor, view.Anchor);

            // Escape from two months back: this month's list again.
            view.Hand.Grab(new Point(0, 0));
            surface(new Vector(2.4 * width, 0));
            Settle();
            calendar.Refresh();
            Assert.Equal(new DateTime(2026, 10, 14), calendar.Anchor);
            view.Hand.LetGo(keep: false);
            Settle();
            Assert.Equal(new[] { 0.0 }, Lefts());
            Assert.Equal(new DateTime(2027, 1, 14), calendar.Anchor);

            // The last day of a month keeps to the last days, under the hand and then with the arrows.
            calendar.GoTo(new DateTime(2027, 1, 31));
            view.Hand.Grab(new Point(0, 0));
            surface(new Vector(-0.5 * width, 0));
            view.Hand.LetGo(keep: true);
            view.Hand.FinishSettling();
            Assert.Equal(new DateTime(2027, 2, 28), calendar.Anchor);
            calendar.Move(1);
            Assert.Equal(new DateTime(2027, 3, 31), calendar.Anchor);

            foreach (var end in new[] { new DateTime(1, 1, 10), new DateTime(9999, 10, 1) })
            {
                calendar.GoTo(end);
                view.Hand.Grab(new Point(0, 0));
                surface(new Vector(end.Year == 1 ? 9 * width : -9 * width, 0));
                view.Hand.LetGo(keep: true);
                view.Hand.FinishSettling();
                Assert.Equal(end.Year, calendar.Anchor.Year);
            }
        }

        // The mouse itself, through WPF's own input processing: the middle button over an appointment, then Space and the left button.
        // Both move the week, and neither moves nor opens the appointment.
        private static void Pointer(Window window, CalendarController calendar, TextBlock label)
        {
            calendar.SelectView("Week");
            var view = (WeekView)Field(calendar, "_week")!;
            var body = (Grid)Field(view, "_bodyDays", typeof(TimeGridView))!;
            var store = (EventStore)Field(window, "_store")!;
            int opened = 0;
            view.EventSelected += _ => opened++;
            var starts = store.Events.Select(e => e.Start).ToList();

            PanHand.SpaceIsDown = () => true;
            foreach (bool space in new[] { false, true })
            {
                var anchor = new DateTime(2026, 12, 16);
                calendar.GoTo(anchor);
                Settle();
                PointerIsInside(window);
                var day = Columns(body).Single(c => c.Date == anchor);
                var chip = day.Children.OfType<Border>().Last();   // that day's 9:00 appointment
                if (space) typeof(PanHand).GetField("_spaceArmed", Hidden)!.SetValue(view.Hand, true);
                var from = chip.PointToScreen(new Point(chip.ActualWidth / 2, chip.ActualHeight / 2));
                double start = day.PointToScreen(new Point(0, 0)).X;
                Send(window, "Activate, AbsoluteMove", from);
                Send(window, space ? "Button1Press" : "Button3Press", from);
                Assert.True(view.Hand.IsHeld, "the press did not reach the hand");
                // To the right on screen: the past, or the future where the calendar reads right to left.
                for (int x = 20; x <= 260; x += 40)
                {
                    Send(window, "AbsoluteMove", new Point(from.X + x, from.Y));
                    Settle();
                }
                Assert.Equal(start + 260, day.PointToScreen(new Point(0, 0)).X, 0);
                Send(window, space ? "Button1Release" : "Button3Release", new Point(from.X + 260, from.Y));
                Assert.False(view.Hand.IsHeld);
                view.Hand.FinishSettling();
                Settle();
                int way = view.FlowDirection == FlowDirection.RightToLeft ? 7 : -7;
                Assert.Equal(anchor.AddDays(way), calendar.Anchor);
                if (space) typeof(PanHand).GetField("_spaceArmed", Hidden)!.SetValue(view.Hand, false);
            }
            Assert.Equal(0, opened);
            Assert.Equal(starts, store.Events.Select(e => e.Start).ToList());
        }

        // Previous and next point away from each other, and the closed panel's arrow points at the calendar, whichever
        // way the window reads. The icon font's chevrons do not turn with the window, so each needs the other glyph.
        private static void ArrowsPointOutward(Window window, CalendarController calendar)
        {
            calendar.SelectView("Week");
            Settle();
            bool rtl = window.FlowDirection == FlowDirection.RightToLeft;
            AssertArrows(window, rtl);
            // Picking another language turns them at once.
            LocaleManager.Apply(rtl ? Locale.EnUS : Locale.Ar);
            Settle();
            AssertArrows(window, !rtl);
            LocaleManager.Apply(rtl ? Locale.Ar : Locale.EnUS);
            Settle();
        }

        private static void AssertArrows(Window window, bool rtl)
        {
            string left = ((char)0xE76B).ToString(), right = ((char)0xE76C).ToString();
            Assert.Equal(rtl, window.FlowDirection == FlowDirection.RightToLeft);
            Assert.Equal(rtl ? right : left, ((Button)window.FindName("PrevBtn")).Content);
            Assert.Equal(rtl ? left : right, ((Button)window.FindName("NextBtn")).Content);
            Assert.Equal(rtl ? left : right, ((Button)window.FindName("SidebarToggleBtn")).Content);
        }

        // Escape puts the year back while the button is still down. The button coming up afterwards is the end of that
        // drag, not a click on the day it happens to be over.
        private static void EscapeInYear(Window window, CalendarController calendar, TextBlock label)
        {
            calendar.SelectView("Year");
            calendar.GoTo(new DateTime(2026, 12, 16));
            Settle();
            PointerIsInside(window);
            var view = (YearView)Field(calendar, "_year")!;
            FrameworkElement Day() => Descendants(view).OfType<FrameworkElement>().First(e =>
                System.Windows.Automation.AutomationProperties.GetName(e) == new DateTime(2026, 6, 17).ToString("D"));
            var day = Day();
            var from = day.PointToScreen(new Point(day.ActualWidth / 2, day.ActualHeight / 2));
            PanHand.SpaceIsDown = () => true;
            typeof(PanHand).GetField("_spaceArmed", Hidden)!.SetValue(view.Hand, true);
            Send(window, "Activate, AbsoluteMove", from);
            Send(window, "Button1Press", from);
            Assert.True(view.Hand.IsHeld, "the press did not reach the hand");
            Send(window, "AbsoluteMove", new Point(from.X, from.Y + 30));
            Settle();
            view.Hand.LetGo(keep: false);
            Settle();
            PointerIsInside(window);   // losing the capture also made WPF look for the real pointer
            Send(window, "Activate, AbsoluteMove", from);
            Assert.True(Day().IsMouseOver, "the pointer is not over the day but over " + System.Windows.Input.Mouse.DirectlyOver
                + ", and hit testing says " + window.InputHitTest(window.PointFromScreen(from)));
            Send(window, "Button1Release", from);
            Settle();
            Assert.Equal("2026", label.Text);

            // The next click is a click again.
            typeof(PanHand).GetField("_spaceArmed", Hidden)!.SetValue(view.Hand, false);
            // It counts anywhere on the day, not only on its number.
            var corner = Day().PointToScreen(new Point(3, 3));
            Send(window, "AbsoluteMove", corner);
            Send(window, "Button1Press", corner);
            Send(window, "Button1Release", corner);
            Settle();
            Assert.NotEqual("2026", label.Text);
        }

        // A menu opened over the calendar takes the keyboard, so the hand never hears Space come up.
        private static void SpaceLetGoInAMenu(Window window, CalendarController calendar)
        {
            calendar.SelectView("Week");
            calendar.GoTo(new DateTime(2026, 12, 16));
            Settle();
            PointerIsInside(window);
            var view = (WeekView)Field(calendar, "_week")!;
            var body = (Grid)Field(view, "_bodyDays", typeof(TimeGridView))!;
            var scroller = (ScrollViewer)Field(view, "_scroller", typeof(TimeGridView))!;
            var from = scroller.PointToScreen(new Point(scroller.ActualWidth / 2, 40));
            typeof(PanHand).GetField("_spaceArmed", Hidden)!.SetValue(view.Hand, true);
            PanHand.SpaceIsDown = () => false;
            Send(window, "Activate, AbsoluteMove", from);
            Send(window, "Button1Press", from);
            Assert.False(view.Hand.IsHeld, "a plain click still drags the calendar");
            Send(window, "Button1Release", from);
        }

        // Space repeating while it is held keeps Windows from merging the mouse moves between, so a view that drew each
        // of them fell seconds behind the pointer. Only the latest move of a frame counts, and letting go loses none.
        private static void OneMovePerFrame(Window window, CalendarController calendar)
        {
            calendar.SelectView("Week");
            calendar.GoTo(new DateTime(2026, 12, 16));
            Settle();
            PointerIsInside(window);
            var view = (WeekView)Field(calendar, "_week")!;
            var scroller = (ScrollViewer)Field(view, "_scroller", typeof(TimeGridView))!;
            var from = scroller.PointToScreen(new Point(scroller.ActualWidth / 2, 40));
            var moves = new List<double>();
            var dragged = typeof(PanHand).GetProperty("Dragged", Hidden)!;
            var move = (Action<Vector>)dragged.GetValue(view.Hand)!;
            dragged.SetValue(view.Hand, (Action<Vector>)(by => { moves.Add(by.X); move(by); }));

            Send(window, "Activate, AbsoluteMove", from);
            Send(window, "Button3Press", from);
            Assert.True(view.Hand.IsHeld, "the press did not reach the hand");
            Settle();
            moves.Clear();
            foreach (int x in new[] { -20, -60, -90, -120 }) Send(window, "AbsoluteMove", new Point(from.X + x, from.Y));
            Assert.Empty(moves);
            Settle();
            Assert.Equal(-120, Assert.Single(moves), 0);

            // Let go before the next frame: the view still ends where the pointer did.
            Send(window, "AbsoluteMove", new Point(from.X - 300, from.Y));
            Send(window, "Button3Release", new Point(from.X - 300, from.Y));
            Assert.Equal(-300, moves.Last(), 0);
            Settle();
            view.Hand.FinishSettling();
            Assert.Equal(new DateTime(2026, 12, 23), calendar.Anchor);

            // Escape: a move still waiting is forgotten.
            Send(window, "Activate, AbsoluteMove", from);
            Send(window, "Button3Press", from);
            Settle();
            moves.Clear();
            Send(window, "AbsoluteMove", new Point(from.X - 300, from.Y));
            view.Hand.LetGo(keep: false);
            Settle();
            Assert.Empty(moves);
            Assert.Equal(new DateTime(2026, 12, 23), calendar.Anchor);
        }

        // The card's shadow is drawn behind it. An effect on the card itself, even one at no opacity, had WPF measure and
        // draw the whole calendar through it on every move of the mouse.
        private static void NoIdleShadow(Window window, CalendarController calendar)
        {
            var card = (Border)window.FindName("ContentPane");
            foreach (string view in new[] { "Year", "Month", "Agenda", "Week", "Year", "Day", "Agenda" })
            {
                calendar.SelectView(view);
                Settle();
                Assert.Null(card.Effect);
            }
        }

        private static IEnumerable<DependencyObject> Descendants(DependencyObject root)
        {
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
            {
                var child = VisualTreeHelper.GetChild(root, i);
                yield return child;
                foreach (var deeper in Descendants(child)) yield return deeper;
            }
        }

        /// <summary>WPF takes the mouse only for a window it has seen the pointer enter.</summary>
        internal static void PointerIsInside(Window window)
        {
            var mouse = Field(PresentationSource.FromVisual(window), "_mouse")!;
            mouse = mouse.GetType().GetProperty("Value", BindingFlags.Public | Hidden)?.GetValue(mouse) ?? mouse;
            mouse.GetType().GetField("_active", Hidden)!.SetValue(mouse, true);
        }

        /// <summary>One report from the mouse, as WPF's window hook makes it from a mouse message. A message itself is
        /// no use here: WPF drops one that comes while the window is not under the real pointer.</summary>
        internal static void Send(Window window, string actions, Point screen, int wheel = 0)
        {
            var source = (HwndSource)PresentationSource.FromVisual(window);
            var at = new POINT { X = (int)Math.Round(screen.X), Y = (int)Math.Round(screen.Y) };
            ScreenToClient(source.Handle, ref at);
            // Windows counts a right-to-left window's pixels from its right edge, and WPF's hook counts them back
            // from the left before it makes the report.
            const int ExtendedStyle = -20, LayoutRtl = 0x400000;
            if ((GetWindowLong(source.Handle, ExtendedStyle) & LayoutRtl) != 0)
            {
                GetClientRect(source.Handle, out var client);
                at.X = client.Right - at.X;
            }
            var core = typeof(System.Windows.Input.InputManager).Assembly;
            var kind = core.GetType("System.Windows.Input.RawMouseActions")!;
            var report = core.GetType("System.Windows.Input.RawMouseInputReport")!.GetConstructors(BindingFlags.Public | Hidden).Single()
                .Invoke(new object[] { System.Windows.Input.InputMode.Foreground, Environment.TickCount, source,
                    Enum.Parse(kind, actions), at.X, at.Y, wheel, IntPtr.Zero });
            var args = (System.Windows.Input.InputEventArgs)core.GetType("System.Windows.Input.InputReportEventArgs")!
                .GetConstructors(BindingFlags.Public | Hidden).Single().Invoke(new object[] { System.Windows.Input.Mouse.PrimaryDevice, report });
            args.RoutedEvent = (RoutedEvent)typeof(System.Windows.Input.InputManager)
                .GetField("PreviewInputReportEvent", BindingFlags.NonPublic | BindingFlags.Static)!.GetValue(null);
            System.Windows.Input.InputManager.Current.ProcessInput(args);
        }

        /// <summary>One report from the keyboard, as <see cref="Send"/> makes the mouse's.</summary>
        internal static void SendKey(Window window, System.Windows.Input.Key key, bool down) =>
            SendKey(window, down ? "KeyDown" : "KeyUp", key);

        internal static void SendKey(Window window, string actions, System.Windows.Input.Key key)
        {
            var source = (HwndSource)PresentationSource.FromVisual(window);
            var core = typeof(System.Windows.Input.InputManager).Assembly;
            var kind = core.GetType("System.Windows.Input.RawKeyboardActions")!;
            var keyboard = System.Windows.Input.InputManager.Current.PrimaryKeyboardDevice;
            var report = core.GetType("System.Windows.Input.RawKeyboardInputReport")!.GetConstructors(BindingFlags.Public | Hidden).Single()
                .Invoke(new object[] { source, System.Windows.Input.InputMode.Foreground, Environment.TickCount,
                    Enum.Parse(kind, actions), 0x39, false, false,
                    System.Windows.Input.KeyInterop.VirtualKeyFromKey(key), IntPtr.Zero });
            var args = (System.Windows.Input.InputEventArgs)core.GetType("System.Windows.Input.InputReportEventArgs")!
                .GetConstructors(BindingFlags.Public | Hidden).Single().Invoke(new object[] { keyboard, report });
            args.RoutedEvent = (RoutedEvent)typeof(System.Windows.Input.InputManager)
                .GetField("PreviewInputReportEvent", BindingFlags.NonPublic | BindingFlags.Static)!.GetValue(null);
            System.Windows.Input.InputManager.Current.ProcessInput(args);
        }

        private struct POINT { public int X, Y; }
        private struct RECT { public int Left, Top, Right, Bottom; }
        [DllImport("user32.dll")] private static extern int GetWindowLong(IntPtr window, int index);
        [DllImport("user32.dll")] private static extern bool GetClientRect(IntPtr window, out RECT client);
        [DllImport("user32.dll")] private static extern bool ScreenToClient(IntPtr window, ref POINT at);

        private static List<CalendarKeyboard.SlotCanvas> Columns(Grid body) =>
            body.Children.OfType<Grid>().SelectMany(p => p.Children.OfType<CalendarKeyboard.SlotCanvas>()).ToList();

        private static void AssertLeft(Grid body, DateTime day, double x)
        {
            var column = Columns(body).SingleOrDefault(c => c.Date == day);
            Assert.True(column != null, $"{day:d} is not built");
            double at = column!.TranslatePoint(new Point(0, 0), body).X;
            Assert.True(Math.Abs(at - x) < 1, $"{day:d} is at {at}, not {x}");
        }

        private static object? Field(object owner, string name, Type? declared = null) =>
            (declared ?? owner.GetType()).GetField(name, Hidden)!.GetValue(owner);

        private static void Settle()
        {
            for (int i = 0; i < 4; i++)
                Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
        }
    }
}
