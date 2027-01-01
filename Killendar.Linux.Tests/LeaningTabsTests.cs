using System.Reflection;
using Avalonia;
using Avalonia.Controls;
using Killendar.Controls;
using Killendar.Features;
using Killendar.Services;
using Killendar.Shell;
using Xunit;

namespace Killendar.Linux.Tests
{
    /// <summary>A side panel pushes the page over, and the title bar's tabs lean after it (KillerUI TitleTabs.Lean has the shapes' own rules).</summary>
    public sealed class LeaningTabsTests
    {
        private static readonly string[] Tabs = ["TabMonth", "TabWeek", "TabDay", "TabAgenda", "TabYear"];

        [Theory]
        [InlineData(false, "Month")]
        [InlineData(false, "Year")]
        [InlineData(true, "Month")]
        [InlineData(true, "Year")]
        public Task TheTabsStandOnThePageAndGoUnderTheBarWhenTheirNamesDontFit(bool right, string view) => RealWindow.Run(async real =>
        {
            const BindingFlags inside = BindingFlags.Instance | BindingFlags.NonPublic;
            var window = real.Window;
            var before = ThemeManager.Current;
            double wide = window.Width;
            bool was = (bool)typeof(MainWindow).GetField("_sidebarRight", inside)!.GetValue(window)!;
            void Side(bool to) => typeof(MainWindow).GetMethod("SelectSidebarSide", inside)!.Invoke(window, [to]);
            static async Task Wait() { await Task.Delay(700); RealWindow.Settle(); }
            var calendar = (CalendarController)typeof(MainWindow).GetField("_calendar", inside)!.GetValue(window)!;
            var band = real.Named<Control>("ViewTabBand");
            var (bar, row, page) = (real.Named<Grid>("TitleToolbarHost"), real.Named<Grid>("ViewTabRow"), real.Named<Control>("ContentPane"));
            KillerFamily.Windowing.LeaningTab? Lean(string tab) => CutTab.GetLean(real.Named<Button>(tab));
            void OnThePage(string when)
            {
                Assert.Same(bar, band.Parent);
                double from = page.TranslatePoint(default, window)!.Value.X, to = page.TranslatePoint(new Point(page.Bounds.Width, 0), window)!.Value.X;
                foreach (string name in Tabs) Assert.True(Lean(name) is not null, $"{when}, {name} doesn't lean");
                // The open tab's two feet. A closed one may hang over the panel.
                var open = Lean("Tab" + view)!;
                double left = bar.TranslatePoint(new Point(open.Start[0].X, 0), window)!.Value.X, end = bar.TranslatePoint(new Point(open.End[0].X, 0), window)!.Value.X;
                Assert.True(open.Open && left > from - 1 && end < to + 1, $"{when}, {view} stands from {left:0} to {end:0} and the page is from {from:0} to {to:0}");
            }
            try
            {
                ThemeManager.Apply(Theme.Dark);
                Side(right);
                calendar.SelectView(view);
                window.Width = 1180;
                await Wait();
                Assert.All(Tabs, name => Assert.Null(Lean(name)));
                ((ICalendarHost)window).ShowDayAgenda(new DateTime(2027, 1, 5), null);
                await Wait();
                window.Width = right ? 1060 : 1180;   // on the right the page reaches past the tabs in a wider one
                await Wait();
                OnThePage("with the panel open");

                window.Width = 800;
                await Wait();
                Assert.Same(row, band.Parent);
                Assert.All(Tabs, name => Assert.Null(Lean(name)));

                window.Width = right ? 1060 : 1180;
                await Wait();
                OnThePage("wide again");

                ThemeManager.Apply(Theme.SE98);
                await Wait();
                Assert.All(Tabs, name => Assert.Null(Lean(name)));
                ThemeManager.Apply(Theme.Dark);
                ((ISecurityHost)window).CloseSidebar();
                await Wait();
                Assert.All(Tabs, name => Assert.Null(Lean(name)));
            }
            finally
            {
                ((ISecurityHost)window).CloseSidebar();
                Side(was);
                calendar.SelectView("Month");
                ThemeManager.Apply(before);
                window.Width = wide;
                await Wait();
            }
        });
    }
}
