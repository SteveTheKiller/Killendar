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
using Killendar.Services;
using Killendar.Shell;
using Xunit;

namespace Killendar.Tests
{
    // The view tabs move between the title bar and their own row at one width. If being in one place makes them fit the other,
    // they go back and forth for good and the window freezes, at that one width alone. So this goes through all of them, pixel
    // by pixel, at three sizes of the app and three of Windows' scaling. Russian has the longer names.
    [Collection("Calendar settings")]
    public sealed class TabFlipTests
    {
        [Theory]
        [InlineData("Dark")]
        [InlineData("Dark-panel")]
        [InlineData("Dark-russian")]
        [InlineData("Dark-russian-panel")]
        [InlineData("SE98")]
        [InlineData("SE98-panel")]
        [InlineData("SE98-russian")]
        [InlineData("SE98-russian-panel")]
        public void TheTabsMoveOnceEachWay(string scene) => ScratchUiProcess.Run(typeof(TabFlipFixture), scene);

        // The same on screens of every width around that one: the window is maximized and restored, once from a wider and once
        // from a narrower one. The scene's size is the app's and Windows' in percent.
        [Theory]
        [InlineData("Dark-max-100-100")]
        [InlineData("Dark-max-125-100")]
        [InlineData("Dark-max-150-100")]
        [InlineData("Dark-max-100-125")]
        [InlineData("Dark-max-100-150")]
        [InlineData("SE98-max-100-100")]
        [InlineData("SE98-max-125-100")]
        [InlineData("SE98-max-150-100")]
        [InlineData("SE98-max-100-125")]
        [InlineData("SE98-max-100-150")]
        public void AMaximizedWindowComesToRestAtEveryWidth(string scene) => ScratchUiProcess.Run(typeof(TabFlipFixture), scene);
    }

    public sealed class TabFlipFixture
    {
        [DllImport("user32.dll")] private static extern bool SetProcessDpiAwarenessContext(IntPtr context);

        // Both have to be said before WPF starts, so nothing here names one of its types.
        public void Run(string scene)
        {
            AppContext.SetSwitch("Switch.System.Windows.DoNotScaleForDpiChanges", false);
            if (!SetProcessDpiAwarenessContext((IntPtr)(-4))) throw new InvalidOperationException("The process has no scaling of its own.");
            TabFlipWindow.Check(scene);
        }
    }

    internal static class TabFlipWindow
    {
        private const BindingFlags Inside = BindingFlags.Instance | BindingFlags.NonPublic;
        [StructLayout(LayoutKind.Sequential)] private struct Bounds { public int Left, Top, Right, Bottom; }
        [DllImport("user32.dll")] private static extern IntPtr SendMessage(IntPtr window, int message, IntPtr dpi, ref Bounds place);

        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void Check(string scene)
        {
            Exception? failure = null;
            string where = "";
            var thread = new Thread(() =>
            {
                try
                {
                    System.IO.Packaging.PackUriHelper.Create(new Uri("file:///calendar.html"));   // registers pack: before any theme code
                    Exercise(scene, at => where = at);
                }
                catch (Exception ex) { failure = ex; }
                finally { Dispatcher.CurrentDispatcher.InvokeShutdown(); }
            }) { IsBackground = true };
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            if (!thread.Join(110000)) throw new TimeoutException("The window never came to rest " + where);
            if (failure != null) throw new InvalidOperationException(where + "\n" + failure);
        }

        private static void Exercise(string scene, Action<string> says)
        {
            string theme = scene.Split('-')[0];
            string root = Path.Combine(TestScratch.Root + @"\tab-flip", Guid.NewGuid().ToString("N")), calendars = Path.Combine(root, "calendars");
            Directory.CreateDirectory(calendars);
            void Put(string field, object value) => typeof(Settings).GetField(field, BindingFlags.NonPublic | BindingFlags.Static)!.SetValue(null, value);
            Put("Dir", root);
            Put("FilePath", Path.Combine(root, "settings.json"));
            Put("_cache", new Dictionary<string, string>
            {
                ["KillendarDataDir"] = calendars, ["ActiveKillendar"] = "Home.kcal", ["CheckForUpdatesOnStartup"] = "0", ["CloseToTray"] = "0",
                ["Theme"] = theme, [MainWindow.WhatsNewEnabledSetting] = "0",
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
            if (scene.Contains("russian")) LocaleManager.Apply(Locale.RuRU);
            WorkSchedule.Load(null, null);
            var window = new MainWindow
            {
                ShowInTaskbar = false, ShowActivated = false, WindowStartupLocation = WindowStartupLocation.Manual, Left = -30000, Top = -30000, Width = 2400, Height = 500,
            };
            try
            {
                window.Show();
                Settle();
                if (scene.Contains("russian")) Assert.Equal("Неделя", AutomationName(window, "TabWeek"));
                if (scene.EndsWith("panel", StringComparison.Ordinal)) ((ICalendarHost)window).ShowDayAgenda(DateTime.Today, null);
                Settle();
                string[] parts = scene.Split('-');
                if (parts.Contains("max")) Maximized(window, int.Parse(parts[2]) / 100.0, int.Parse(parts[3]), says);
                else foreach (var (size, percent) in new[] { (1.0, 100), (1.25, 100), (1.5, 100), (1.0, 125), (1.0, 150) }) Through(window, size, percent, says);
            }
            finally
            {
                window.Close();
                app.Shutdown();
                Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
                try { Directory.Delete(root, true); } catch (IOException) { }
            }
        }

        private static void Through(MainWindow window, double size, int percent, Action<string> says)
        {
            object? Call(string name, params object[] with) => typeof(MainWindow).GetMethod(name, Inside)!.Invoke(window, with);
            var band = (FrameworkElement)window.FindName("ViewTabBand");
            var host = (FrameworkElement)window.FindName("TitleToolbarHost");
            var row = (FrameworkElement)window.FindName("ViewTabRow");
            void Wide(double width) { window.Width = width; (window.Left, window.Top) = (-30000, -30000); }

            says($"at {size} and {percent}%");
            Call("ApplyAppScale", size, false);
            int dpi = 96 * percent / 100;
            var place = new Bounds { Left = -30000, Top = -30000, Right = -30000 + 2400 * percent / 100, Bottom = -30000 + 500 * percent / 100 };
            SendMessage(new WindowInteropHelper(window).Handle, 0x02E0 /* WM_DPICHANGED */, (IntPtr)(dpi | dpi << 16), ref place);
            Wide(2400);
            Settle();
            Assert.Equal(percent / 100.0, VisualTreeHelper.GetDpi(window).DpiScaleX);
            Assert.Same(host, band.Parent);

            // Here the bar has just as much room as the tabs need. They come back with 24 more.
            double bar = (double)typeof(MainWindow).GetProperty("BarScale", Inside)!.GetValue(window)!, pixel = 100.0 / percent;
            double edge = Math.Round(window.ActualWidth - (host.ActualWidth - (double)Call("BarNeeds")!) * bar), most = edge + 24 * bar + 16, least = edge - 16;
            // An open panel takes room from the tabs, or leans them, and then they move in a wider window. So go up until they're back.
            if (((ColumnDefinition)window.FindName("SidebarCol")).ActualWidth > 0)
            {
                Wide(least);
                Settle();
                Assert.Same(row, band.Parent);
                while (ReferenceEquals(band.Parent, row) && window.Width < 2400)
                {
                    Wide(window.Width + 8);
                    for (int n = 0; n < 3; n++) Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
                }
                (most, least) = (window.Width + 16, window.Width - 24 * bar - 24);
            }
            Wide(most);
            Settle();
            Assert.Same(host, band.Parent);
            Assert.InRange(window.ActualWidth, most - 1, most + 1);

            int moves = 0, passes = 0;
            object at = band.Parent;
            void Saw(object? sender, EventArgs e)
            {
                if (!ReferenceEquals(band.Parent, at)) { at = band.Parent; moves++; }
                if (++passes > 300) throw new InvalidOperationException($"The window never comes to rest at {window.Width}: {moves} moves.");
            }
            window.LayoutUpdated += Saw;
            try
            {
                int steps = (int)((most - least) / pixel);
                foreach (bool down in new[] { true, false })
                {
                    moves = 0;
                    for (int i = 0; i <= steps; i++)
                    {
                        passes = 0;
                        window.Width = down ? most - i * pixel : least + i * pixel;
                        says($"at {size} and {percent}%, {window.Width} wide, going {(down ? "down" : "up")}, after {moves} moves");
                        for (int n = 0; n < 3; n++) Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
                    }
                    Assert.Same(down ? row : host, band.Parent);
                    Assert.Equal(1, moves);
                }
            }
            finally { window.LayoutUpdated -= Saw; }
        }

        [StructLayout(LayoutKind.Sequential)] private struct Spot { public int X, Y; }
        [StructLayout(LayoutKind.Sequential)] private struct Limits { public Spot Reserved, MaxSize, MaxPosition, MinTrack, MaxTrack; }
        [StructLayout(LayoutKind.Sequential)] private struct Placing { public IntPtr Window, After; public int X, Y, Wide, Tall; public uint Flags; }
        [DllImport("user32.dll")] private static extern bool IsZoomed(IntPtr window);

        private static void Maximized(MainWindow window, double size, int percent, Action<string> says)
        {
            object? Call(string name, params object[] with) => typeof(MainWindow).GetMethod(name, Inside)!.Invoke(window, with);
            var band = (FrameworkElement)window.FindName("ViewTabBand");
            var host = (FrameworkElement)window.FindName("TitleToolbarHost");
            IntPtr handle = new WindowInteropHelper(window).Handle;
            int tall = 500 * percent / 100, screen = 2400 * percent / 100;   // the work area, in pixels

            // The newest hook is asked first. This one answers for the screen, in place of the window's own (Shell/Chrome.cs).
            IntPtr Screen(IntPtr h, int message, IntPtr w, IntPtr l, ref bool handled)
            {
                if (message == 0x0024 /* WM_GETMINMAXINFO */)
                {
                    var limits = Marshal.PtrToStructure<Limits>(l);
                    limits.MaxSize = new Spot { X = screen, Y = tall };
                    limits.MaxTrack = new Spot { X = 8000, Y = 8000 };
                    limits.MinTrack = new Spot { X = 100, Y = 100 };
                    Marshal.StructureToPtr(limits, l, false);
                    handled = true;
                }
                else if (message == 0x0046 /* WM_WINDOWPOSCHANGING */ && IsZoomed(h))
                {
                    var place = Marshal.PtrToStructure<Placing>(l);
                    (place.Wide, place.Tall) = (screen, tall);
                    Marshal.StructureToPtr(place, l, false);
                    handled = true;
                }
                else if (message == 0x02E0) handled = true;   // Windows knows the real monitor's scaling and would put it back
                return IntPtr.Zero;
            }

            says($"maximized at {size} and {percent}%");
            Call("ApplyAppScale", size, false);
            int dpi = 96 * percent / 100;
            var bounds = new Bounds { Left = -30000, Top = -30000, Right = -30000 + screen, Bottom = -30000 + tall };
            SendMessage(handle, 0x02E0 /* WM_DPICHANGED */, (IntPtr)(dpi | dpi << 16), ref bounds);
            Settle();
            Assert.Equal(percent / 100.0, VisualTreeHelper.GetDpi(window).DpiScaleX);
            HwndSource.FromHwnd(handle)!.AddHook(Screen);
            window.WindowState = WindowState.Maximized;
            Settle();
            Assert.InRange(window.ActualWidth, 2399, 2401);
            Assert.Same(host, band.Parent);

            // A maximized window's bar has other margins, so its width is a different one.
            double bar = (double)typeof(MainWindow).GetProperty("BarScale", Inside)!.GetValue(window)!;
            double edge = Math.Round(window.ActualWidth - (host.ActualWidth - (double)Call("BarNeeds")!) * bar), most = edge + 24 * bar + 8, least = edge - 8;
            window.WindowState = WindowState.Normal;
            Settle();

            int moves = 0, passes = 0;
            object at = band.Parent;
            window.LayoutUpdated += (_, _) =>
            {
                if (!ReferenceEquals(band.Parent, at)) { at = band.Parent; moves++; }
                if (++passes > 300) throw new InvalidOperationException($"The window never comes to rest: {moves} moves.");
            };
            var wrong = new List<string>();
            void Turn(WindowState to, double normal)
            {
                moves = passes = 0;
                string what = $"at {size} and {percent}%, {to} on a screen {screen} pixels wide, from a window of {normal:0}";
                says(what);
                window.WindowState = to;
                for (int n = 0; n < 3; n++) Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
                Assert.Equal(to, window.WindowState);
                if (moves > 1) wrong.Add(what + ": " + moves + " moves");
            }
            foreach (double normal in new[] { most + 100, least - 20 })
            {
                window.Width = normal;
                Settle();
                bool up = false, down = false;
                for (screen = (int)(most * percent / 100); screen >= (int)(least * percent / 100); screen--)
                {
                    Turn(WindowState.Maximized, normal);
                    Assert.InRange(window.ActualWidth * percent / 100, screen - 1, screen + 1);
                    if (ReferenceEquals(band.Parent, host)) up = true; else down = true;
                    Turn(WindowState.Normal, normal);
                }
                Assert.True(up && down, $"from {normal:0} the tabs were {(up ? "always" : "never")} on the bar");
            }
            Assert.True(wrong.Count == 0, string.Join("\n", wrong));
        }

        private static string AutomationName(MainWindow window, string name) => System.Windows.Automation.AutomationProperties.GetName((Button)window.FindName(name));

        private static void Settle()
        {
            for (int i = 0; i < 6; i++) Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
            Thread.Sleep(600);   // the side panel slides
            for (int i = 0; i < 6; i++) Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
        }
    }
}
