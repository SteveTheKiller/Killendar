using System.Reflection;
using Avalonia.Controls;
using Avalonia.Headless;
using Killendar.Features;
using Killendar.Services;
using Killendar.Shell;
using Xunit;

namespace Killendar.Linux.Tests
{
    /// <summary>
    /// The view tabs move between the title bar and their own row at one width. If being in one place makes them fit the other, they
    /// go back and forth for good and the window freezes, at that one width alone. So this goes through all of them, pixel by pixel.
    /// </summary>
    public sealed class TabFlipTests
    {
        /// <summary>All 40 take a quarter of an hour, so that's only for KILLENDAR_TAB_FLIPS=all.</summary>
        public static IEnumerable<object[]> Some() => Environment.GetEnvironmentVariable("KILLENDAR_TAB_FLIPS") == "all" ? All() :
        [
            [Theme.Dark, true, true, 1.25, 1.0], [Theme.Dark, false, false, 1.0, 1.5],
            [Theme.SE98, false, false, 1.0, 1.0], [Theme.SE98, true, true, 1.5, 1.0], [Theme.SE98, true, false, 1.0, 1.25],
        ];
        private static IEnumerable<object[]> All() =>
            from theme in new[] { Theme.Dark, Theme.SE98 }
            from russian in new[] { false, true }
            from panel in new[] { false, true }
            from size in new[] { (1.0, 1.0), (1.25, 1.0), (1.5, 1.0), (1.0, 1.25), (1.0, 1.5) }
            select new object[] { theme, russian, panel, size.Item1, size.Item2 };

        /// <param name="size">The app's own size.</param>
        /// <param name="display">What the desktop scales it by.</param>
        [Theory]
        [MemberData(nameof(Some))]
        public Task TheTabsMoveOnceEachWay(Theme theme, bool russian, bool panel, double size, double display) => RealWindow.Run(async real =>
        {
            const BindingFlags inside = BindingFlags.Instance | BindingFlags.NonPublic;
            var window = real.Window;
            object? Call(string name, params object[] with) => typeof(MainWindow).GetMethod(name, inside)!.Invoke(window, with);
            var before = ThemeManager.Current;
            double was = (double)typeof(MainWindow).GetField("_appScale", inside)!.GetValue(window)!, wide = window.Width;
            var band = real.Named<Control>("ViewTabBand");
            var host = real.Named<Grid>("TitleToolbarHost");
            var row = real.Named<Grid>("ViewTabRow");
            static async Task Wait() { await Task.Delay(700); RealWindow.Settle(); }

            int moves = 0, passes = 0;
            object? at = null;
            void Saw(object? sender, EventArgs e)
            {
                if (!ReferenceEquals(band.Parent, at)) { at = band.Parent; moves++; }
                if (++passes > 300) throw new InvalidOperationException($"The window never comes to rest at {window.Width}: {moves} moves.");
            }
            try
            {
                ThemeManager.Apply(theme);
                LocaleManager.Apply(russian ? Locale.RuRU : Locale.EnUS);   // its names are the longer ones
                Call("RelocalizeDynamicUi");
                window.SetRenderScaling(display);
                Call("ApplyAppScale", size, false);
                if (panel) ((ICalendarHost)window).ShowDayAgenda(DateTime.Today, null);
                window.Width = 2600;
                await Wait();
                Assert.Same(host, band.Parent);

                // Here the bar has just as much room as the tabs need. They come back with 24 more.
                double bar = (double)typeof(MainWindow).GetProperty("BarScale", inside)!.GetValue(window)!;
                double edge = Math.Round(window.Width - (host.Bounds.Width - (double)Call("BarNeeds")!) * bar);
                double pixel = 1 / display, most = edge + 24 * bar + 16, least = edge - 16;
                // An open panel takes room from the tabs, or leans them, and then they move in a wider window. So go up until they're back.
                if (panel)
                {
                    window.Width = least;
                    await Wait();
                    Assert.Same(row, band.Parent);
                    while (ReferenceEquals(band.Parent, row) && window.Width < 2600)
                    {
                        window.Width += 8;
                        for (int n = 0; n < 3; n++) RealWindow.Settle();
                    }
                    (most, least) = (window.Width + 16, window.Width - 24 * bar - 24);
                }
                window.Width = most;
                await Wait();
                Assert.Same(host, band.Parent);
                at = band.Parent;
                window.LayoutUpdated += Saw;

                int steps = (int)((most - least) / pixel);
                foreach (bool down in new[] { true, false })
                {
                    moves = 0;
                    for (int i = 0; i <= steps; i++)
                    {
                        passes = 0;
                        window.Width = down ? most - i * pixel : least + i * pixel;
                        for (int n = 0; n < 3; n++) Avalonia.Threading.Dispatcher.UIThread.RunJobs();   // laid out, but not painted
                    }
                    Assert.Same(down ? row : host, band.Parent);
                    Assert.Equal(1, moves);
                }
            }
            finally
            {
                window.LayoutUpdated -= Saw;
                if (panel) ((ISecurityHost)window).CloseSidebar();
                window.SetRenderScaling(1);
                Call("ApplyAppScale", was, false);
                LocaleManager.Apply(Locale.EnUS);
                Call("RelocalizeDynamicUi");
                ThemeManager.Apply(before);
                window.Width = wide;
                await Wait();
            }
        });
    }
}
