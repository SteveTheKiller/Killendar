using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Killendar.Features;
using Killendar.Views;
using KillerFamily.Controls;
using Xunit;

namespace Killendar.Tests
{
    // The mouse wheel in the real window. App switches the family's wheel step on before anything else
    // (App.xaml.cs, Controls/WheelScroll.cs); the views' own wheel handlers come before it.
    [Collection("Calendar settings")]
    public sealed class WheelScrollTests
    {
        [Theory]
        [InlineData("WheelAgenda")]
        [InlineData("WheelWeek")]
        [InlineData("WheelDay")]
        [InlineData("WheelYear")]
        [InlineData("WheelMonthCell")]
        [InlineData("WheelWithCtrl")]
        [InlineData("WheelOverButtons")]
        public void EveryTurnOfTheWheelCounts(string mode) => ScratchUiProcess.Run(typeof(HandPanFixture), mode);

        [Fact]
        public void ANotchIs120PixelsAtTheWindowsDefault() => Assert.Equal(120, WheelScroll.Step(120, 3, 500));
    }

    public sealed partial class HandPanFixture
    {
        private static void Wheel(Window window, CalendarController calendar, string mode)
        {
            int lines = SystemParameters.WheelScrollLines;
            Assert.True(lines > 0, $"Windows scrolls {lines} lines a notch here, so there is nothing to measure");
            double notch = 40 * lines;   // 120 at the Windows default
            PointerIsInside(window);
            ScrollViewer Grid(string field) => (ScrollViewer)Field(Field(calendar, field)!, "_scroller", typeof(TimeGridView))!;

            string view = mode.Substring("Wheel".Length);
            calendar.SelectView(view is "Week" or "Day" or "Year" or "Agenda" ? view : view == "MonthCell" ? "Month" : "Week");
            calendar.GoTo(new DateTime(2026, 12, 16));
            Settle();
            switch (view)
            {
                case "Agenda": Scrolls(window, ((AgendaView)Field(calendar, "_agenda")!).Scroller, notch); break;
                case "Week": Scrolls(window, Grid("_week"), notch); break;
                case "Day": Scrolls(window, Grid("_day"), notch); break;
                case "Year": YearAndBetweenYears(window, (YearView)Field(calendar, "_year")!, notch); break;
                case "MonthCell":
                    // A day's cell shows 58 pixels in this window, so a notch of 120 would jump past appointments.
                    Scrolls(window, Descendants((MonthView)Field(calendar, "_month")!).OfType<DayScrollViewer>()
                        .OrderByDescending(cell => cell.ScrollableHeight).First(), 48);
                    break;
                case "WithCtrl": WithCtrl(window, calendar, Grid("_week")); break;
                default: OverButtons(window, Grid("_week")); break;
            }
        }

        /// <summary>One notch, then three that all arrive before the view is laid out again, as in a fast spin.</summary>
        private static void Scrolls(Window window, ScrollViewer view, double notch)
        {
            double one = Turn(window, view, 1), three = Turn(window, view, 3);
            double room = view.ScrollableHeight, expected = Math.Min(3 * notch, room);   // a year stops at its foot
            Assert.True(room >= 1.5 * notch, $"only {room:0} pixels to scroll");
            Assert.True(Math.Abs(one - notch) <= 1 && Math.Abs(three - expected) <= 1,
                $"one notch moved it {one:0} pixels and three {three:0}, not {notch:0} and {expected:0}. It shows {view.ViewportHeight:0} at a time");
        }

        private static double Turn(Window window, ScrollViewer view, int notches)
        {
            view.ScrollToTop();
            Settle();
            var at = Center(view);
            Send(window, "Activate, AbsoluteMove", at);
            for (int i = 0; i < notches; i++) Send(window, "VerticalWheelRotate", at, -120);
            Settle();
            return view.VerticalOffset;
        }

        private static Point Center(FrameworkElement of) => of.PointToScreen(new Point(of.ActualWidth / 2, of.ActualHeight / 2));

        private static void YearAndBetweenYears(Window window, YearView view, double notch)
        {
            var scroller = (ScrollViewer)Field(view, "_scroller")!;
            Scrolls(window, scroller, notch);

            // Resting between two years, where the hand left them, the wheel moves the years themselves as far.
            var years = (Grid)Field(view, "_years")!;
            double NextYear() => years.Children.Cast<FrameworkElement>().Max(y => y.TranslatePoint(new Point(0, -y.Margin.Top), scroller).Y);
            view.Hand.Grab(new Point(0, 0));
            view.PanTo(-(scroller.ScrollableHeight - scroller.VerticalOffset) - scroller.ViewportHeight * 0.4);
            view.Hand.LetGo(keep: true);
            view.Hand.FinishSettling();
            Settle();
            double before = NextYear(), offset = scroller.VerticalOffset;
            Send(window, "VerticalWheelRotate", Center(scroller), -120);
            Settle();
            Assert.Equal(before - notch, NextYear(), tolerance: 1);
            Assert.Equal(offset, scroller.VerticalOffset, tolerance: 1);
        }

        /// <summary>Ctrl and the wheel: density in Week, the number of weeks in Month. Neither scrolls.</summary>
        private static void WithCtrl(Window window, CalendarController calendar, ScrollViewer week)
        {
            SendKey(window, "Activate", Key.None);
            HoldCtrl(true);
            int density = CalendarChrome.Density;
            double tighter = Turn(window, week, 1);
            Assert.Equal(density - 1, CalendarChrome.Density);
            Assert.Equal(0, tighter);
            Send(window, "VerticalWheelRotate", Center(week), 120);
            Settle();
            Assert.Equal(density, CalendarChrome.Density);

            HoldCtrl(false);
            calendar.SelectView("Month");
            Settle();
            HoldCtrl(true);
            var month = (MonthView)Field(calendar, "_month")!;
            int rows = (int)Field(month, "_gridRows")!;
            var at = Center(month);
            Send(window, "Activate, AbsoluteMove", at);
            Send(window, "VerticalWheelRotate", at, 120);
            Settle();
            Assert.Equal(rows - 1, (int)Field(month, "_gridRows")!);
            HoldCtrl(false);
        }

        /// <summary>The density button and the wordmark step once a notch, and the calendar stays where it is.</summary>
        private static void OverButtons(Window window, ScrollViewer week)
        {
            week.ScrollToTop();
            Settle();
            int density = CalendarChrome.Density;
            Over("DensityBtn", -120);
            Assert.Equal(density - 1, CalendarChrome.Density);

            Assert.Equal(1.0, (double)Field(window, "_appScale")!);
            Over("LogoMark", 120);
            Assert.Equal(1.02, (double)Field(window, "_appScale")!, 6);
            Assert.Equal(0, week.VerticalOffset);

            void Over(string name, int delta)
            {
                var at = Center((FrameworkElement)window.FindName(name));
                Send(window, "Activate, AbsoluteMove", at);
                Send(window, "VerticalWheelRotate", at, delta);
                Settle();
            }
        }

        /// <summary>Holds Ctrl for this thread only, which is where WPF looks; no key is sent to Windows.</summary>
        private static void HoldCtrl(bool down)
        {
            const int Control = 0x11, LeftControl = 0xA2;
            var keys = new byte[256];
            GetKeyboardState(keys);
            keys[Control] = keys[LeftControl] = (byte)(down ? 0x80 : 0);
            SetKeyboardState(keys);
            Assert.Equal(down ? ModifierKeys.Control : ModifierKeys.None, Keyboard.Modifiers);
        }

        [DllImport("user32.dll")] private static extern bool GetKeyboardState(byte[] keys);
        [DllImport("user32.dll")] private static extern bool SetKeyboardState(byte[] keys);
    }
}
