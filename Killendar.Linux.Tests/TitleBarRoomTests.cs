using System.Reflection;
using Avalonia;
using Avalonia.Controls;
using Avalonia.VisualTree;
using Killendar.Controls;
using Killendar.Services;
using Killendar.Shell;
using Xunit;

namespace Killendar.Linux.Tests
{
    /// <summary>The title bar has room over and under its parts. The open view's tab still runs into the calendar card, and the
    /// tabs' names stand on one line with the open Killendar's name and its buttons.</summary>
    public sealed class TitleBarRoomTests
    {
        [Theory]
        [InlineData(Theme.Dark, 1.0)]
        [InlineData(Theme.Light, 1.25)]
        [InlineData(Theme.SE98, 1.0)]
        public Task TheTabsReachTheCardAndEveryNameIsOnOneLine(Theme theme, double size) => RealWindow.Run(async real =>
        {
            const BindingFlags inside = BindingFlags.Instance | BindingFlags.NonPublic;
            var before = ThemeManager.Current;
            double scale = (double)typeof(MainWindow).GetField("_appScale", inside)!.GetValue(real.Window)!;
            async Task Size(double to) { typeof(MainWindow).GetMethod("ApplyAppScale", inside)!.Invoke(real.Window, [to, false]); await Task.Delay(700); RealWindow.Settle(); }
            try
            {
                ThemeManager.Apply(theme);
                await Size(size);
                real.Window.Width = 1300 * size;
                ((Features.CalendarController)typeof(MainWindow).GetField("_calendar", inside)!.GetValue(real.Window)!).SelectView("Month");
                await Task.Delay(700); RealWindow.Settle();
                real.Shoot($"titleroom-{theme}-{size * 100:0}");
                Rect At(Visual of) => new Rect(of.Bounds.Size).TransformToAABB(of.TransformToVisual(real.Window)!.Value);
                Assert.Same(real.Named<Grid>("TitleToolbarHost"), real.Named<Control>("ViewTabBand").Parent);

                double card = At(real.Named<Control>("ContentPane")).Top;
                Rect month = At(real.Named<Button>("TabMonth"));
                Assert.Equal(card + 2 * size, month.Bottom, 1.0);
                // Its face begins two under the bar's top, so its box begins one over it.
                Assert.InRange(month.Top - At(real.Named<Control>("TitleBarGrid")).Top, -2.1 * size, 2.1 * size);

                if (theme == Theme.SE98) return;   // its closed tabs stand lower, behind the open one
                double name = At(((Grid)real.Named<Button>("TabWeek").Content!).Children[1]).Center.Y;
                foreach (string button in new[] { "KillendarsButton", "LockButton" })
                    Assert.Equal(name, At(real.Named<Button>(button)).Center.Y, 1.3 * size);
            }
            finally { ThemeManager.Apply(before); await Size(scale); }
        });
    }
}
