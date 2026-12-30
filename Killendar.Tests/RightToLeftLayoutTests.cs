using System;
using System.Globalization;
using System.IO;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Input;
using Killendar.Services;
using Killendar.Views;
using Xunit;

namespace Killendar.Tests
{
    // Arabic, Hebrew, Persian and Urdu turn the interface around. The calendar grids turn with it, the
    // way Outlook and the Windows clock flyout lay out a week in those languages, so an arrow key that
    // moves across them goes the way it points on screen. The English copyright line keeps its own order.
    public sealed class RightToLeftLayoutTests
    {
        [Theory]
        [InlineData("ar", true)]
        [InlineData("he-IL", true)]
        [InlineData("fa-IR", true)]
        [InlineData("ur-PK", true)]
        [InlineData("en-US", false)]
        [InlineData("de-DE", false)]
        [InlineData("ja-JP", false)]
        [InlineData("bn-BD", false)]
        [InlineData("hi-IN", false)]
        [InlineData("id-ID", false)]
        public void DirectionFollowsTheLanguage(string culture, bool rightToLeft)
        {
            Assert.Equal(rightToLeft ? FlowDirection.RightToLeft : FlowDirection.LeftToRight,
                LayoutDirection.For(new CultureInfo(culture)));
        }

        [Fact]
        public void EveryWindowAndPopupTakesTheLanguagesDirection()
        {
            string app = Read("App.xaml.cs");
            // Before the install and uninstall helpers, which show their prompts ahead of base.OnStartup.
            int install = app.IndexOf("Services.LayoutDirection.Install();", StringComparison.Ordinal);
            Assert.True(install > 0);
            Assert.True(install < app.IndexOf("DeferredUninstall.IsHelperRequest", StringComparison.Ordinal));
            string wiring = Read("Services", "LayoutDirection.Wiring.cs");
            Assert.Contains("typeof(Window), FrameworkElement.LoadedEvent", wiring);
            Assert.Contains("typeof(ContextMenu), ContextMenu.OpenedEvent", wiring);
            Assert.Contains("typeof(ToolTip), ToolTip.OpenedEvent", wiring);
            Assert.Contains("LocaleManager.LocaleChanged += ApplyToOpenWindows;", wiring);
        }

        [Theory]
        [InlineData(Key.Left, FlowDirection.LeftToRight, Key.Left)]
        [InlineData(Key.Right, FlowDirection.LeftToRight, Key.Right)]
        [InlineData(Key.Left, FlowDirection.RightToLeft, Key.Right)]
        [InlineData(Key.Right, FlowDirection.RightToLeft, Key.Left)]
        [InlineData(Key.Up, FlowDirection.RightToLeft, Key.Up)]
        [InlineData(Key.Home, FlowDirection.RightToLeft, Key.Home)]
        public void ArrowsReadAsTheyPointOnScreen(Key pressed, FlowDirection flow, Key meant)
        {
            Assert.Equal(meant, MirroredKeys.Logical(pressed, flow));
        }

        [Fact]
        public void InAMirroredGridLeftMovesToTheNextDay()
        {
            var wednesday = new DateTime(2026, 10, 21);
            Assert.Equal(wednesday.AddDays(1), CalendarKeyboard.DayTarget(wednesday, Key.Left, rows: true, FlowDirection.RightToLeft));
            Assert.Equal(wednesday.AddDays(-1), CalendarKeyboard.DayTarget(wednesday, Key.Right, rows: true, FlowDirection.RightToLeft));
            Assert.Equal(wednesday.AddDays(-7), CalendarKeyboard.DayTarget(wednesday, Key.Up, rows: true, FlowDirection.RightToLeft));
        }

        [Fact]
        public void SpatialArrowHandlersAllReadTheMirroredKey()
        {
            // Moving focus across a grid of days or swatches, leaving a side flyout, docking the sidebar and
            // nudging an appointment by a day are all "the way the arrow points". Previous and next, back and
            // forward are named by time in the shortcut list and keep their keys.
            Assert.Contains("_appointments.Nudge(Services.MirroredKeys.Logical(e.SystemKey, FlowDirection) switch", Read("Shell", "Shortcuts.cs"));
            Assert.Contains("DayTarget(date.Date, e.Key, rows, day.FlowDirection)", Read("Views", "CalendarKeyboard.cs"));
            Assert.Contains("CalendarKeyboard.DayTarget(canvas.Date, e.Key, rows: false, canvas.FlowDirection)", Read("Views", "TimeGridView.Interaction.cs"));
            Assert.Contains("switch (Services.MirroredKeys.Logical(e.Key, menu.FlowDirection))", Read("Controls", "DatePickerFlyout.cs"));
            Assert.Contains("MirroredKeys.Logical(e.SystemKey, FlowDirection) == Key.Right", Read("Shell", "Shortcuts.cs"));
            Assert.Contains("(Services.MirroredKeys.Logical(Key.Left, FlowDirection), altShift", Read("Shell", "SidebarDock.cs"));
            Assert.Contains("NudgeSv(Services.MirroredKeys.Logical(e.Key, _svArea.FlowDirection)", Read("Controls", "ColorPickerDialog.cs"));
        }

        [Fact]
        public void TheEnglishCopyrightLineKeepsItsOwnReadingOrder()
        {
            // In a right-to-left window the English copyright line's (c) jumped to its far end.
            string corner = Read("Controls", "FooterCorner.cs");
            Assert.Contains("Copyright.Text = \"\u00A9 2026 Steve the Killer\";", corner);
            Assert.Contains("Copyright.FlowDirection = FlowDirection.LeftToRight;", corner);
        }

        [Fact]
        public void AFlyoutBesideARightToLeftTargetOpensOnTheWindow()
        {
            // WPF anchors a custom popup at a right-to-left target's visual top-right and still adds
            // the offset to the right, so every rail menu hung off the window's right edge.
            Exception? failure = null;
            var thread = new System.Threading.Thread(() =>
            {
                try
                {
                    var mirrored = new System.Windows.Controls.Border { FlowDirection = FlowDirection.RightToLeft };
                    var plain = new System.Windows.Controls.Border();
                    Assert.Equal(-48.0, Killendar.Controls.FlyoutPlacement.ScreenX(8, 40, mirrored));
                    Assert.Equal(8.0, Killendar.Controls.FlyoutPlacement.ScreenX(8, 40, plain));
                    Assert.Equal(8.0, Killendar.Controls.FlyoutPlacement.ScreenX(8, 40, null));
                }
                catch (Exception ex) { failure = ex; }
            });
            thread.SetApartmentState(System.Threading.ApartmentState.STA);
            thread.Start();
            thread.Join();
            if (failure != null) throw new InvalidOperationException(failure.ToString());
        }

        private static string Read(params string[] parts) =>
            File.ReadAllText(Path.Combine(Root(), Path.Combine(parts)));

        private static string Root([CallerFilePath] string here = "")
            => Path.GetFullPath(Path.Combine(Path.GetDirectoryName(here)!, ".."));
    }

    // Times follow the Windows region, so an Arabic interface can show an English "8 AM". Inside a
    // right-to-left line the number and the AM swapped places ("AM 8" in the week's time gutter).
    [Collection("Calendar settings")]
    public sealed class RightToLeftClockTests
    {
        [Fact]
        public void AnEnglishClockKeepsItsOrderInARightToLeftInterface()
        {
            var direction = DateFormatManager.InterfaceIsRightToLeft;
            var culture = CultureInfo.CurrentCulture;
            var style = DateFormatManager.CurrentTime;
            var save = DateFormatManager.SetSetting;
            try
            {
                DateFormatManager.SetSetting = (_, _) => { };
                DateFormatManager.ApplyTime(TimeStyle.TwelveHour);
                CultureInfo.CurrentCulture = new CultureInfo("en-US");
                var at = new DateTime(2026, 12, 21, 8, 30, 0);

                DateFormatManager.InterfaceIsRightToLeft = () => true;
                Assert.Equal("‎8 AM", DateFormatManager.HourLabel(8));
                Assert.Equal("‎8:30 AM", DateFormatManager.Time(at));

                DateFormatManager.InterfaceIsRightToLeft = () => false;
                Assert.Equal("8 AM", DateFormatManager.HourLabel(8));
                Assert.Equal("8:30 AM", DateFormatManager.Time(at));

                // A region that reads right to left itself needs no mark.
                DateFormatManager.InterfaceIsRightToLeft = () => true;
                CultureInfo.CurrentCulture = new CultureInfo("ar-SA");
                // Ordinal: a culture-aware search ignores the mark and "finds" it everywhere.
                Assert.Equal(-1, DateFormatManager.HourLabel(8).IndexOf('‎'));

                // Urdu's region reads right to left too, and still writes AM.
                var urdu = new CultureInfo("ur-PK");
                (urdu.DateTimeFormat.AMDesignator, urdu.DateTimeFormat.PMDesignator) = ("AM", "PM");
                CultureInfo.CurrentCulture = urdu;
                Assert.Equal("\u200E8 AM", DateFormatManager.HourLabel(8));
                Assert.Equal("\u200E8:30 AM", DateFormatManager.Time(at));
            }
            finally
            {
                DateFormatManager.InterfaceIsRightToLeft = direction;
                CultureInfo.CurrentCulture = culture;
                DateFormatManager.ApplyTime(style);
                DateFormatManager.SetSetting = save;
            }
        }
    }
}
