using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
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
    // The view tabs in the title bar, KillerScan's layout: wide, the tabs ride in the title bar, 27px tall and
    // 2px clear of its top, the toolbar tops the calendar card under them, and the open tab's foot covers the
    // card's top edge; narrow, the tabs move to their own row over the card and still join it; stepping
    // through the views never moves them. 98SE does the same with a 27px bar and tabs of 25.
    [Collection("Calendar settings")]
    public sealed class TitleBarToolbarTests
    {
        [Theory]
        [InlineData("Dark")]
        [InlineData("TrashPolka")]
        [InlineData("SE98")]
        // Right to left: the open Month tab stands on the card's leading corner, which is still TopLeft.
        [InlineData("Dark-rtl")]
        // The appointment panel docked on the right: the window-side insets are the other way round.
        [InlineData("Dark-right")]
        [InlineData("SE98-right")]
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
                try
                {
                    System.IO.Packaging.PackUriHelper.Create(new Uri("file:///calendar.html"));   // registers pack: before any theme code
                    Exercise(theme);
                }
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
            bool right = scenario.EndsWith("-right", StringComparison.Ordinal);
            string theme = scenario.Split('-')[0];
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
                ["SidebarSide"] = right ? "Right" : "Left",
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

                // A screen reader hears the name the button shows, then what the button is; with no name shown, only that.
                string Heard() => System.Windows.Automation.AutomationProperties.GetName(Named<Button>(window, "KillendarsButton"));
                ((ISecurityHost)window).ShowActiveKillendar("Work", visible: true);
                Assert.Equal("Work, Killendars", Heard());
                ((ISecurityHost)window).ShowActiveKillendar("Killendar", visible: false);
                Assert.Equal("Killendars", Heard());

                AssertShortcutListFillsItsCard(window);

                Assert.Same(Named<object>(window, "CardGrid"), toolbar.Parent);
                var rootGrid = Named<Grid>(window, "RootGrid");
                var barRow = rootGrid.RowDefinitions[0];
                Assert.Equal(se98 ? 27 : 34, barRow.ActualHeight, 1);
                // The strip that drags the window ends with the bar. Windows counts it from the foot of the edge that resizes it.
                var chrome = System.Windows.Shell.WindowChrome.GetWindowChrome(window);
                Assert.Equal(rootGrid.Margin.Top + barRow.ActualHeight, chrome.ResizeBorderThickness.Top + chrome.CaptionHeight, 1);

                // Wide: the tabs in the title bar in every view, each open tab covering the card's top edge, and its face
                // 2px under the bar's top.
                var barParent = Named<object>(window, "TitleToolbarHost");
                foreach (var view in Views)
                {
                    calendar.SelectView(view);
                    Settle();
                    Assert.Same(barParent, band.Parent);
                    AssertJoins(window, view);
                    AssertFaceClearsBarTop(window, view, se98);
                    AssertArrowsPlace(window, view);
                }

                // Windows' own hit test: the window buttons and the tabs take clicks inside the caption band,
                // while the empty bar before the tabs still drags the window, and the page under it doesn't.
                {
                    foreach (var name in new[] { "MinimizeBtn", "KillendarsButton", "MonthModeBtn",
                                                 "TabMonth", "TabWeek", "TabDay", "TabAgenda", "TabYear" })
                    {
                        var button = Named<FrameworkElement>(window, name);
                        int hit = HitTest(window, button, new Point(button.ActualWidth / 2, button.ActualHeight / 2));
                        var over = window.InputHitTest(button.TranslatePoint(new Point(button.ActualWidth / 2, button.ActualHeight / 2), window));
                        Assert.True(hit == HtClient, $"{name} answers hit test {hit}, not a client click (over {over})");
                    }
                    Assert.Equal(HtCaption, HitTest(window, band, new Point(-40, band.ActualHeight / 2)));
                    // The toolbar is on the card, under the bar.
                    Assert.True(toolbar.TranslatePoint(new Point(0, 0), rootGrid).Y >= barRow.ActualHeight,
                        "the toolbar is still in the title bar");
                    Assert.Equal(HtClient, HitTest(window, rootGrid, new Point(rootGrid.ActualWidth / 2, barRow.ActualHeight + 2)));
                }

                // Narrow: their own row over the card, still joined. The bar loses room for them only well under
                // 1000px, since the toolbar doesn't share it.
                window.Width = 700;
                Settle();
                foreach (var view in Views)
                {
                    calendar.SelectView(view);
                    Settle();
                    Assert.Same(Named<object>(window, "ViewTabRow"), band.Parent);
                    AssertJoins(window, view);
                    AssertFaceClearsBarTop(window, view, se98);
                    AssertArrowsPlace(window, view);
                }
                // In their own row the tabs take equal shares of the card, as KillerScan's do, starting at its left edge.
                var month = Named<FrameworkElement>(window, "TabMonth");
                double first = month.ActualWidth;
                Assert.True(first >= 120, $"a row tab is only {first} wide");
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
                AssertNames(window, shown: true);
                // Tighter, where a name has room but no icon's width to spare on its other side: it still shows, and is whole.
                window.Width = 600;
                Settle();
                Assert.InRange(month.ActualWidth, 100, 119);
                AssertNames(window, shown: true);
                foreach (var view in Views)
                {
                    var label = (FrameworkElement)((Grid)Named<Button>(window, "Tab" + view).Content).Children[1];
                    Assert.True(System.Windows.Controls.Primitives.LayoutInformation.GetLayoutClip(label) == null, $"{view}: its name is cut off");
                }

                // As narrow as the window goes: the names no longer fit equal shares, so every tab drops to its icon.
                // The strip still ends on the card's edge, and the corner under an open Year tab is square.
                window.Width = window.MinWidth;
                Settle();
                foreach (var view in Views)
                {
                    calendar.SelectView(view);
                    Settle();
                    AssertNames(window, shown: false);
                    double strip = band.ActualWidth, rowWidth = Named<FrameworkElement>(window, "ViewTabRow").ActualWidth;
                    Assert.True(Math.Abs(strip - rowWidth) < 0.6, $"{view}: the tabs are {strip} wide in a row of {rowWidth}");
                    corners = (CornerRadius)window.FindResource("CalendarCardCornerRadius");
                    Assert.Equal(view == "Month" ? 0 : radius, corners.TopLeft);
                    Assert.Equal(view == "Year" ? 0 : radius, corners.TopRight);
                }
                // Resizing on while they are hidden leaves them hidden: the names are measured afresh each time, not as
                // the icon-only tabs last came out.
                foreach (double wider in new[] { 6, 12, 18, 12 })
                {
                    window.Width = window.MinWidth + wider;
                    Settle();
                    AssertNames(window, shown: false);
                }
                // Room again in the row: the names come back.
                window.Width = 700;
                Settle();
                AssertNames(window, shown: true);

                // Wide again: back on the bar, where the tabs share its room, all one width, and nothing of it stays empty.
                foreach (double wide in new[] { 1800.0, 1200.0, 1100.0 })
                {
                    window.Width = wide;
                    Settle();
                    Assert.Same(barParent, band.Parent);
                    double one = Named<FrameworkElement>(window, "TabMonth").ActualWidth, free = ((FrameworkElement)barParent).ActualWidth - band.ActualWidth;
                    foreach (var view in Views)
                        Assert.True(Math.Abs(one - Named<FrameworkElement>(window, "Tab" + view).ActualWidth) < 0.6,
                            $"{view} is {Named<FrameworkElement>(window, "Tab" + view).ActualWidth} wide on the bar, Month {one}");
                    Assert.True(free > 7, $"at {wide} only {free} is left after the title");
                    Assert.True(one >= 199 || free < 14,$"at {wide} the tabs are {one} wide and leave {free} unused");
                    AssertNames(window, shown: true);
                }

                // At a larger app size the bar grows with the page as one piece, its icon, its buttons and its tabs, and the
                // open tab still joins the page.
                window.Width = 1800;
                var apply = typeof(MainWindow).GetMethod("ApplyAppScale", BindingFlags.Instance | BindingFlags.NonPublic)!;
                double Tall(string name)
                {
                    var part = Named<FrameworkElement>(window, name);
                    if (part is Killendar.Controls.AppMark whole) part = (FrameworkElement)whole.Children[0];   // the icon and the name in one piece
                    return part.TransformToAncestor(window).TransformBounds(new Rect(part.RenderSize)).Height;
                }
                string mark = se98 ? "PlainTitleIcon" : "LogoMark";
                string gripName = se98 ? "ResizeGripLines" : "ResizeGripDots";
                double caption = Tall("CloseBtn"), icon = Tall(mark), status = Tall("StatusText"), grip = Tall(gripName);
                foreach (double size in new[] { 1.25, 1.5 })
                {
                    apply.Invoke(window, new object[] { size, false });
                    // The app keeps the window inside its monitor, and on a small one there is no room for the tabs in the bar.
                    (window.Width, window.Left, window.Top) = (1800, -30000, -30000);
                    Settle();
                    Assert.Equal(se98 ? Math.Ceiling(27 * size) : Math.Round(34 * size), barRow.ActualHeight, 1);
                    // 98SE's fill the bar, with 2 pixels over and under them at 100% and 3 at 125% and 150%.
                    if (se98) Assert.Equal(barRow.ActualHeight - 2 * Math.Floor(2 * size + 0.5), Tall("CloseBtn"), 1);
                    else Assert.InRange(Tall("CloseBtn"), caption * size - 0.5, caption * size + 0.5);   // it fills the bar, which is whole pixels tall
                    Assert.InRange(Tall(mark), icon * size - size, icon * size + size);   // on whole pixels, at 100% already
                    // The footer grows as much.
                    Assert.Equal(24 * size, rootGrid.RowDefinitions[2].ActualHeight, 1);
                    Assert.InRange(Tall("StatusText"), status * size - 0.8, status * size + 0.8);
                    Assert.Equal(grip * size, Tall(gripName), 1);
                    if (!se98) continue;
                    foreach (var view in Views)
                    {
                        calendar.SelectView(view);
                        Settle();
                        Assert.Same(barParent, band.Parent);
                        AssertJoins(window, view, size);
                        AssertFaceClearsBarTop(window, view, se98, size);
                    }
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

        /// <summary>Every tab shows its name after the icon, or none does and the icon stands in the tab's middle. The name
        /// stays on the tab for screen readers either way.</summary>
        private static void AssertNames(MainWindow window, bool shown)
        {
            foreach (var view in Views)
            {
                var tab = Named<Button>(window, "Tab" + view);
                var parts = ((Grid)tab.Content).Children;
                var icon = (FrameworkElement)parts[0];
                var label = (FrameworkElement)parts[1];
                Assert.True(label.IsVisible == shown, $"{view}: its name is {(label.IsVisible ? "shown" : "hidden")} at {window.Width}px");
                Assert.False(string.IsNullOrEmpty(System.Windows.Automation.AutomationProperties.GetName(tab)));
                if (shown) continue;
                double middle = icon.TranslatePoint(new Point(icon.ActualWidth / 2, 0), tab).X;
                // 98SE's tab padding sits 2.5px to one side, for the names as for the icons.
                Assert.True(Math.Abs(middle - tab.ActualWidth / 2) < 3,$"{view}: the icon's middle is at {middle} of {tab.ActualWidth}");
            }
        }

        private static double? _cardTop;

        /// <summary>
        /// The open view's tab stands 2px into the card, over its top edge rows, or on 98SE over the three that Agenda
        /// and Year have and none in the other views; every tab's name sits on one
        /// line, open or not; and the card's top never moves between views.
        /// </summary>
        private static void AssertJoins(MainWindow window, string view, double size = 1)
        {
            var tab = Named<FrameworkElement>(window, "Tab" + view);
            var card = Named<FrameworkElement>(window, "ContentPane");
            var root = (FrameworkElement)window.Content;
            double foot = tab.TranslatePoint(new Point(0, tab.ActualHeight), root).Y;
            double top = card.TranslatePoint(new Point(0, 0), root).Y;
            double reach = 2 * size;
            Assert.True(Math.Abs(foot - top - reach) < 0.6, $"{view}: the open tab's foot is at {foot}, the card's top at {top}");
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

        /// <summary>
        /// The open tab's face starts 2px under the title bar's top on the bar, or 2px under its foot in the row
        /// (TabActiveMargin's 3px from the button's top), and stands 32px over the card at 100%, 25 on 98SE.
        /// </summary>
        private static void AssertFaceClearsBarTop(MainWindow window, string view, bool se98, double size = 1)
        {
            var tab = Named<FrameworkElement>(window, "Tab" + view);
            var root = Named<Grid>(window, "RootGrid");
            double faceTop = tab.TranslatePoint(new Point(0, 0), root).Y + 3 * size;
            double bar = Named<Grid>(window, "RootGrid").RowDefinitions[0].ActualHeight;
            double cardTop = Named<FrameworkElement>(window, "ContentPane").TranslatePoint(new Point(0, 0), root).Y;
            bool onBar = ReferenceEquals(Named<object>(window, "ViewTabBand") is FrameworkElement b ? b.Parent : null,
                Named<object>(window, "TitleToolbarHost"));
            Assert.True(Math.Abs(faceTop - (onBar ? 2 * size : bar + 2 * size)) < 0.6, $"{view}: the open tab's face starts at {faceTop}, the bar is {bar}");
            Assert.True(Math.Abs(cardTop - faceTop - (se98 ? 25 : 32) * size) < 0.6, $"{view}: the open tab stands {cardTop - faceTop}px over the card");
            // The feet's curves, the shadow and 98SE's right edge are drawn beside the tab. A tab that gets less height
            // than it asks for is cut to its own box, and they are gone.
            var cut = System.Windows.Controls.Primitives.LayoutInformation.GetLayoutClip(tab);
            Assert.True(cut == null, $"{view}: the open tab is cut to {cut?.Bounds}, {(onBar ? "in the title bar" : "in its own row")}");
        }

        /// <summary>The arrows and Today: at the toolbar's right end, where Next never moves whatever the date's
        /// length sheds. They never overlap the date.</summary>
        private static void AssertArrowsPlace(MainWindow window, string view)
        {
            var toolbar = Named<FrameworkElement>(window, "ToolbarGrid");
            var nav = Named<FrameworkElement>(window, "NavGroup");
            var date = Named<TextBlock>(window, "PeriodLabel");
            double navLeft = nav.TranslatePoint(new Point(0, 0), toolbar).X, navRight = navLeft + nav.ActualWidth;
            // The label fills its column and has room for the stroke's end after the words, so its words end where that room begins.
            double wordsEnd = date.TranslatePoint(new Point(date.ActualWidth - date.Padding.Right, 0), toolbar).X;
            Assert.True(Math.Abs(navRight - toolbar.ActualWidth) < 0.6, $"{view}: the arrows end at {navRight} of {toolbar.ActualWidth}");
            Assert.True(wordsEnd <= navLeft, $"{view}: the date's words can go on to {wordsEnd}, the arrows start at {navLeft}");
        }

        /// <summary>The shortcut list scrolls right to the card's edge on both sides and at the foot, where its shadow lies,
        /// and still ends with room below its last row.</summary>
        private static void AssertShortcutListFillsItsCard(MainWindow window)
        {
            void Toggle() => typeof(MainWindow).GetMethod("ToggleShortcutsOverlay", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(window, null);
            Toggle();
            Settle();
            var card = Named<Grid>(window, "ShortcutCardGrid");
            var list = Named<ScrollViewer>(window, "KsListHostScroll");
            Assert.True(list.ScrollableHeight > 40, "The list fits its card, so there is nothing to see here.");
            var place = list.TransformToAncestor(card).TransformBounds(new Rect(list.RenderSize));
            var inside = new Rect(1, 0, card.ActualWidth - 2, card.ActualHeight - 1);   // the card's border is 1
            Assert.True(Math.Abs(place.Left - inside.Left) < 0.6 && Math.Abs(place.Right - inside.Right) < 0.6 && Math.Abs(place.Bottom - inside.Bottom) < 0.6,
                $"The list lies at {place} in a card of {inside}.");
            list.ScrollToEnd();
            Settle();
            var rows = Named<StackPanel>(window, "KsListHost");
            Assert.Equal(18, list.ActualHeight - rows.TranslatePoint(new Point(0, rows.ActualHeight), list).Y, 1);

            // The keyboard map beside it: a key that takes the keyboard has the family's focus ring.
            typeof(MainWindow).GetMethod("BuildKeyboardMap", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(window, null);
            var keys = Named<StackPanel>(window, "KsMapRows").Children.OfType<Panel>().SelectMany(row => row.Children.OfType<FrameworkElement>()).Where(key => key.Focusable).ToList();
            Assert.True(keys.Count > 5, $"Only {keys.Count} keys take the keyboard.");
            Assert.All(keys, key => Assert.Same(KillerFamily.Accessibility.AccessibleControls.FocusStyleFor(key), key.FocusVisualStyle));
            Toggle();
            Settle();
            Named<Grid>(window, "ShortcutsOverlay").Visibility = Visibility.Collapsed;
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
