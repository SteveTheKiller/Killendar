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

        /// <summary>A screen reader opens an appointment with the command it uses for a button.</summary>
        [Fact]
        public Task AScreenReaderOpensAnAppointment() => RealWindow.Run(async real =>
        {
            var calendar = Field<CalendarController>(real.Window, "_calendar");
            calendar.SelectView("Month");
            calendar.GoTo(DateTime.Today);   // the window is shared, and another test may have left it on a month with nothing in it
            RealWindow.Settle();
            var chip= All<Control>(real.Window).First(c => c.GetType().Name == "ChipBorder" && c.IsEffectivelyVisible);
            Assert.False(Field<bool>(real.Window, "_sidebarOpen"));
            var peer = Avalonia.Automation.Peers.ControlAutomationPeer.CreatePeerForElement(chip);
            Assert.Equal(Avalonia.Automation.Peers.AutomationControlType.Button, peer.GetAutomationControlType());
            peer.GetProvider<Avalonia.Automation.Provider.IInvokeProvider>()!.Invoke();
            try { await RealWindow.Until(() => Field<bool>(real.Window, "_sidebarOpen"), "the panel with the appointment's day"); }
            finally { typeof(MainWindow).GetMethod("CloseEditorPanel", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(real.Window, null); RealWindow.Settle(); }
        });

        // Month's names do nothing and have the film grain. Week's open the day and rise. Each stands inside its own column.
        [Theory]
        [InlineData(Theme.Dark, 1200)]
        [InlineData(Theme.Light, 720)]
        [InlineData(Theme.SE98, 1200)]
        public Task ADaysNameStandsOnAPieceOfItsOwn(Theme theme, int width) => RealWindow.Run(async real =>
        {
            var before = ThemeManager.Current;
            var calendar = Field<CalendarController>(real.Window, "_calendar");
            double wide = real.Window.Width;
            Rect Of(Control part) => new(part.TranslatePoint(default, real.Window)!.Value, part.Bounds.Size);
            try
            {
                ThemeManager.Apply(theme);
                real.Window.Width = width;
                calendar.GoTo(new DateTime(2026, 12, 16));
                calendar.SelectView("Month");
                await Task.Delay(500);
                real.Shoot($"heads-month-{theme}");
                var names = All<MonthView>(real.Window).Single().GetVisualDescendants().OfType<Grid>().Single(g => g.Name == "WeekdayHeader").Children.OfType<Grid>().ToArray();
                Assert.Equal(7, names.Length);
                int pieces = theme == Theme.SE98 ? 0 : 7;
                CutFace[] month = [.. names.SelectMany(All<CutFace>)];
                Assert.Equal(pieces, month.Length);
                Assert.All(month, piece => Assert.False(piece.IsEnabled));
                Fits(names, month);

                calendar.SelectView("Week");
                await Task.Delay(500);
                var heads = All<CalendarKeyboard.DayBorder>(real.Window).Where(d => d.IsEffectivelyVisible && d.Bounds.Height is > 0 and < 40).ToArray();
                Assert.Equal(7, heads.Length);
                CutFace[] week = [.. heads.SelectMany(All<CutFace>)];
                Assert.Equal(pieces, week.Length);
                Fits(heads, week);
                real.Window.MouseMove(Of(heads[1]).Center);
                await Task.Delay(300);
                real.Shoot($"heads-week-{theme}");
                Assert.All(week, piece => Assert.True(piece.IsEnabled && piece.Lifted == (piece == week[1])));
                real.Window.MouseMove(new Point(5, 5));
            }
            finally { real.Window.Width = wide; calendar.SelectView("Month"); ThemeManager.Apply(before); }

            void Fits(Control[] columns, CutFace[] all)
            {
                for (int i = 0; i < all.Length; i++)
                {
                    Rect column = Of(columns[i]), words = Of(All<TextBlock>(columns[i]).First());
                    double[] x = [.. all[i].Corners().Select(c => all[i].TranslatePoint(c, real.Window)!.Value.X)];
                    Assert.True(x.Min() >= column.Left + 2 && x.Max() <= column.Right - 2, $"{i}: {x.Min()} to {x.Max()} in {column}");
                    Assert.True(words.Left > x.Min() && words.Right < x.Max(), $"{i}: the words {words} on {x.Min()} to {x.Max()}");
                }
            }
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
