using System.Reflection;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.VisualTree;
using Killendar.Controls;
using Killendar.Features;
using Killendar.Models;
using Killendar.Services;
using Killendar.Shell;
using Killendar.Views;
using Xunit;

namespace Killendar.Linux.Tests
{
    /// <summary>The months of the year view on their cards, and the appointments that are cut from paper.</summary>
    public sealed class CutPiecesTests
    {
        private static T Field<T>(MainWindow window, string name) => (T)typeof(MainWindow).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(window)!;

        private static T[] All<T>(Visual under) where T : Visual => [.. under.GetVisualDescendants().OfType<T>()];

        [Theory]
        [InlineData(Theme.Dark, 24)]   // a card and its grain for each month
        [InlineData(Theme.SE98, 0)]
        public Task OnlyTheCurrentMonthHasTheStroke(Theme theme, int layers) => RealWindow.Run(async real =>
        {
            var before = ThemeManager.Current;
            var calendar = Field<CalendarController>(real.Window, "_calendar");
            try
            {
                ThemeManager.Apply(theme);
                calendar.GoTo(new DateTime(2026, 12, 15));
                calendar.SelectView("Year");
                await Task.Delay(400);
                var year = All<YearView>(real.Window).Single();
                string[] Stroked() => [.. All<TextBlock>(year).Where(KillerFamily.Theming.Marker.GetEnabled).Select(text => AutomationProperties.GetName(text) ?? "")];
                year.SeeDay(new DateTime(2026, 12, 31));
                RealWindow.Settle();
                real.Shoot("year-" + theme);
                Assert.Equal(["December, current month"], Stroked());
                Assert.Equal(layers, All<CutFace>(year).Length);
                year.SeeDay(new DateTime(2027, 1, 1));   // midnight
                RealWindow.Settle();
                Assert.Empty(Stroked());
                calendar.GoTo(new DateTime(2027, 1, 1));
                RealWindow.Settle();
                Assert.Equal(["January, current month"], Stroked());
            }
            finally { calendar.SelectView("Month"); ThemeManager.Apply(before); }
        });

        [Theory]
        [InlineData(Theme.Light)]
        [InlineData(Theme.SE98)]
        public Task AnAppointmentRisesUnderThePointerAndCanBeCarried(Theme theme) => RealWindow.Run(async real =>
        {
            var before = ThemeManager.Current;
            var calendar = Field<CalendarController>(real.Window, "_calendar");
            var store = Field<EventStore>(real.Window, "_store");
            var one = new CalendarEvent { Title = "Dentist", Start = new DateTime(2026, 12, 16, 9, 0, 0), End = new DateTime(2026, 12, 16, 10, 0, 0) };
            store.Add(one);
            try
            {
                ThemeManager.Apply(theme);
                calendar.GoTo(new DateTime(2026, 12, 16));
                calendar.SelectView("Month");
                await Task.Delay(400);
                CalendarChrome.ChipBorder Chip() => All<CalendarChrome.ChipBorder>(real.Window).Single(chip => chip.Tag is CalendarEvent { Title: "Dentist" });
                bool cut = theme != Theme.SE98;
                var chip = Chip();
                double cell = chip.Bounds.Width;
                Point at = chip.TranslatePoint(new Point(20, 8), real.Window)!.Value;
                real.Window.MouseMove(at);
                await Task.Delay(300);
                Assert.Equal(cut ? (1.0, 1.0) : (0.0, 0.82), (Math.Round(chip.Raised, 2), Math.Round(chip.Opacity, 2)));
                real.Window.MouseDown(at, MouseButton.Left);
                foreach (double part in new[] { 0.3, 0.7, 1.0 }) real.Window.MouseMove(at + new Point((cell + 8) * part, 0));
                Assert.Equal(0, chip.Raised);   // it is carried, not lifted
                real.Window.MouseUp(at + new Point(cell + 8, 0), MouseButton.Left);
                await Task.Delay(400);
                Assert.Equal(new DateTime(2026, 12, 17, 9, 0, 0), store.GetInRange(new DateTime(2026, 12, 1), new DateTime(2027, 1, 1)).Single(ev => ev.Title == "Dentist").Start);
                real.Window.MouseMove(new Point(5, 5));
            }
            finally
            {
                foreach (var left in store.Events.Where(ev => ev.Title == "Dentist").ToList()) store.Delete(left.Id);
                ThemeManager.Apply(before);
            }
        });
    }
}
