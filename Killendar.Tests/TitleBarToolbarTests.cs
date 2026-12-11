using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Killendar.Features;
using Killendar.Models;
using Killendar.Services;
using Killendar.Shell;
using Xunit;

namespace Killendar.Tests
{
    // The toolbar in the title bar, KillerScan's layout: wide, the toolbar and the view tabs ride in the
    // title bar and the open tab's foot covers the calendar card's top edge; narrow, the tabs move to their
    // own row over the card and still join it; stepping through the views never moves them; on 98SE the
    // toolbar keeps its row under the navy caption.
    [Collection("Calendar settings")]
    public sealed class TitleBarToolbarTests
    {
        [Theory]
        [InlineData("Dark")]
        [InlineData("TrashPolka")]
        [InlineData("SE98")]
        // Right to left: the open Month tab stands on the card's leading corner, which is still TopLeft.
        [InlineData("Dark-rtl")]
        public void TheToolbarAndTabsSitWhereTheBarHasRoom(string theme) =>
            ScratchUiProcess.Run(typeof(TitleBarToolbarFixture), theme);
    }

    public sealed class TitleBarToolbarFixture
    {
        private static readonly string[] Views = ["Month", "Week", "Day", "Agenda", "Year"];

        public void Run(string theme)
        {
            Exception? failure = null;
            var thread = new Thread(() =>
            {
                try { Exercise(theme); }
                catch (Exception ex) { failure = ex; }
                finally { Dispatcher.CurrentDispatcher.InvokeShutdown(); }
            }) { IsBackground = true };
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            if (!thread.Join(60000)) throw new TimeoutException("The title bar toolbar fixture exceeded its deadline.");
            if (failure != null) throw new InvalidOperationException(failure.ToString());
        }

        private static void Exercise(string scenario)
        {
            bool rtl = scenario.EndsWith("-rtl", StringComparison.Ordinal);
            string theme = rtl ? scenario.Substring(0, scenario.Length - 4) : scenario;
            string root = Path.Combine(TestScratch.Root + @"\titlebar-toolbar", Guid.NewGuid().ToString("N"));
            string calendars = Path.Combine(root, "calendars");
            Directory.CreateDirectory(calendars);
            var settingsType = typeof(Settings);
            settingsType.GetField("Dir", BindingFlags.NonPublic | BindingFlags.Static)!.SetValue(null, root);
            settingsType.GetField("FilePath", BindingFlags.NonPublic | BindingFlags.Static)!.SetValue(null, Path.Combine(root, "settings.json"));
            settingsType.GetField("_cache", BindingFlags.NonPublic | BindingFlags.Static)!.SetValue(null, new Dictionary<string, string>
            {
                ["KillendarDataDir"] = calendars,
                ["ActiveKillendar"] = "Home.kcal",
                ["CheckForUpdatesOnStartup"] = "0",
                ["CloseToTray"] = "0",
                ["Theme"] = theme,
                ["ToolbarIconSize"] = "Small",
                ["ToolbarLabels"] = "None",
                // The What's new card covers the whole window, title bar included, for the hit test below.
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
            ThemeManager.Apply((Theme)Enum.Parse(typeof(Theme), theme));
            WorkSchedule.Load(null, null);
            var window = new MainWindow();
            try
            {
                window.ShowInTaskbar = false;
                window.ShowActivated = false;
                if (rtl) window.FlowDirection = FlowDirection.RightToLeft;
                window.WindowStartupLocation = WindowStartupLocation.Manual;
                window.Left = window.Top = -30000;
                window.Width = 1800;
                window.Height = 900;
                window.Show();
                window.Left = window.Top = -30000;
                Settle();
                var calendar = Field<CalendarController>(window, "_calendar");
                var toolbar = Named<Grid>(window, "ToolbarGrid");
                var band = Named<FrameworkElement>(window, "ViewTabBand");
                bool se98 = theme == "SE98";

                Assert.Same(se98 ? Named<object>(window, "CalendarArea") : Named<object>(window, "TitleToolbarHost"), toolbar.Parent);
                if (!se98)
                {
                    // The bar grew to hold the toolbar, and the drag band grew with it.
                    var row = Named<Grid>(window, "RootGrid").RowDefinitions[0];
                    Assert.True(row.ActualHeight >= Named<FrameworkElement>(window, "ToolbarLeft").ActualHeight,
                        $"title bar {row.ActualHeight} is shorter than the toolbar");
                    Assert.Equal(row.ActualHeight, System.Windows.Shell.WindowChrome.GetWindowChrome(window).CaptionHeight, 1);
                }

                // Wide: the tabs on the bar's right end in every view, each open tab covering the card's top edge.
                foreach (var view in Views)
                {
                    calendar.SelectView(view);
                    Settle();
                    Assert.Same(Named<object>(window, "ToolbarRight"), band.Parent);
                    AssertJoins(window, view);
                }

                // Windows' own hit test: the toolbar's buttons and the tabs take clicks inside the caption band,
                // while the date and the empty bar before the tabs still drag the window.
                if (!se98)
                {
                    foreach (var name in new[] { "MinimizeBtn", "KillendarsButton", "NewEventBtn", "PrevBtn", "TodayBtn", "NextBtn", "SearchBtn", "MonthModeBtn",
                                                 "TabMonth", "TabWeek", "TabDay", "TabAgenda", "TabYear" })
                    {
                        var button = Named<FrameworkElement>(window, name);
                        int hit = HitTest(window, button, new Point(button.ActualWidth / 2, button.ActualHeight / 2));
                        var over = window.InputHitTest(button.TranslatePoint(new Point(button.ActualWidth / 2, button.ActualHeight / 2), window));
                        Assert.True(hit == HtClient, $"{name} answers hit test {hit}, not a client click (over {over})");
                    }
                    var date = Named<FrameworkElement>(window, "PeriodLabel");
                    Assert.Equal(HtCaption, HitTest(window, date, new Point(date.ActualWidth / 2, date.ActualHeight / 2)));
                    Assert.Equal(HtCaption, HitTest(window, band, new Point(-40, band.ActualHeight / 2)));
                }

                // Narrow: their own row over the card, still joined.
                window.Width = 1000;
                Settle();
                foreach (var view in Views)
                {
                    calendar.SelectView(view);
                    Settle();
                    Assert.Same(Named<object>(window, "ViewTabRow"), band.Parent);
                    AssertJoins(window, view);
                }
                // In their own row the tabs take equal shares of the card, as KillerScan's do, starting at its left edge.
                var month = Named<FrameworkElement>(window, "TabMonth");
                double first = month.ActualWidth;
                Assert.True(first >= 150, $"a row tab is only {first} wide");
                // The last tab takes the remainder of the whole-pixel shares, under one pixel per tab.
                foreach (var view in Views)
                    Assert.True(Math.Abs(first - Named<FrameworkElement>(window, "Tab" + view).ActualWidth) < Views.Length,
                        $"{view} is {Named<FrameworkElement>(window, "Tab" + view).ActualWidth} wide, Month {first}");
                var rootElement = (FrameworkElement)window.Content;
                var paneElement = Named<FrameworkElement>(window, "ContentPane");
                Assert.Equal(paneElement.TranslatePoint(new Point(0, 0), rootElement).X, month.TranslatePoint(new Point(0, 0), rootElement).X, 0);
                // The Month mode arrow rides inside the Month tab.
                Assert.True(Named<FrameworkElement>(window, "MonthModeBtn").IsDescendantOf(month), "the Month arrow is outside the Month tab");
                // A card corner goes square only under an open tab standing on it.
                calendar.SelectView("Month");
                Settle();
                var corners = (CornerRadius)window.FindResource("CalendarCardCornerRadius");
                Assert.True(corners.TopLeft == 0, $"Month open on the card's left edge, but its corner is {corners.TopLeft}");
                calendar.SelectView("Week");
                Settle();
                corners = (CornerRadius)window.FindResource("CalendarCardCornerRadius");
                double radius = window.TryFindResource("PanelCornerRadius") is CornerRadius pr ? pr.TopLeft : 0;
                Assert.Equal(radius, corners.TopLeft);

                // Wide again: back on the bar, each tab only as wide as its name.
                window.Width = 1800;
                Settle();
                Assert.Same(Named<object>(window, "ToolbarRight"), band.Parent);
                Assert.True(Named<FrameworkElement>(window, "TabDay").ActualWidth < Named<FrameworkElement>(window, "TabAgenda").ActualWidth,
                    "the bar's tabs kept the row's equal widths");
            }
            finally
            {
                window.Close();
                app.Shutdown();
                Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
                try { Directory.Delete(root, true); } catch (IOException) { }
            }
        }

        private static double? _cardTop;

        /// <summary>
        /// The open view's tab stands 2px into the card, over its top edge rows; every tab's name sits on one
        /// line, open or not; and the card's top never moves between views.
        /// </summary>
        private static void AssertJoins(MainWindow window, string view)
        {
            var tab = Named<FrameworkElement>(window, "Tab" + view);
            var card = Named<FrameworkElement>(window, "ContentPane");
            var root = (FrameworkElement)window.Content;
            double foot = tab.TranslatePoint(new Point(0, tab.ActualHeight), root).Y;
            double top = card.TranslatePoint(new Point(0, 0), root).Y;
            Assert.True(Math.Abs(foot - top - 2) < 0.6, $"{view}: the open tab's foot is at {foot}, the card's top at {top}");
            if (view == Views[0]) _cardTop = top;
            Assert.True(Math.Abs(top - _cardTop!.Value) < 0.6, $"{view}: the card's top moved from {_cardTop} to {top}");
            var names = new List<string>();
            double? line = null;
            foreach (var other in Views)
            {
                var label = (FrameworkElement)((Grid)((Button)window.FindName("Tab" + other)).Content).Children[1];
                double middle = label.TranslatePoint(new Point(0, label.ActualHeight / 2), root).Y;
                names.Add($"{other} {middle}");
                line ??= middle;
                Assert.True(Math.Abs(middle - line.Value) < 0.6, $"{view} open: the names are not level: {string.Join(", ", names)}");
            }
        }

        private const int HtClient = 1, HtCaption = 2;

        /// <summary>What WM_NCHITTEST answers at a point of <paramref name="element"/>: the test Windows itself runs
        /// to decide whether a press is a click or the start of a window drag.</summary>
        private static int HitTest(Window window, FrameworkElement element, Point at)
        {
            var screen = element.PointToScreen(at);
            int x = (int)Math.Round(screen.X), y = (int)Math.Round(screen.Y);
            var lParam = new IntPtr(unchecked((int)(((uint)(ushort)(short)y << 16) | (ushort)(short)x)));
            var hwnd = new System.Windows.Interop.WindowInteropHelper(window).Handle;
            return SendMessage(hwnd, 0x0084, IntPtr.Zero, lParam).ToInt32();
        }

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

        private static void Settle()
        {
            for (int i = 0; i < 6; i++)
                Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
        }

        private static T Named<T>(MainWindow window, string name) => (T)window.FindName(name)!;

        private static T Field<T>(object owner, string name) =>
            (T)owner.GetType().GetField(name, BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(owner)!;
    }
}
