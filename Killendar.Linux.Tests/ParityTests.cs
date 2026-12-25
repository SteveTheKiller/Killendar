using System.Reflection;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Media;
using Avalonia.VisualTree;
using Killendar.Controls;
using Killendar.Services;
using Killendar.Shell;
using Killendar.Views;
using Xunit;
using Cursors = KillerFamily.Compat.Cursors;

namespace Killendar.Linux.Tests
{
    /// <summary>What the app does on Windows in files that the Linux app doesn't have, or that WPF does by itself.</summary>
    public sealed class ParityTests
    {
        /// <summary>A faint line stands between two rows of months. It's drawn, so only the picture shows it.</summary>
        [Fact]
        public Task TheYearHasALineBetweenTheRowsOfMonths() => RealWindow.Run(async real =>
        {
            var before = ThemeManager.Current;
            object calendar = typeof(MainWindow).GetField("_calendar", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(real.Window)!;
            void Show(string view) => calendar.GetType().GetMethod("SelectView", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)!.Invoke(calendar, [view]);
            try
            {
                Show("Year");
                foreach (var theme in new[] { Theme.Light, Theme.Black })
                {
                    ThemeManager.Apply(theme);
                    await RealWindow.Until(() => Months() is { IsEffectivelyVisible: true, Bounds.Height: > 0 }, "the year");
                    await Task.Delay(700);   // the themes cross over
                    real.Shoot("year-" + theme);
                    var months = Months()!;
                    var rows = (int)months.GetType().GetProperty("Rows")!.GetValue(months)!;
                    Assert.True(rows > 1);
                    RealWindow.Settle();
                    using var picture = real.Window.CaptureRenderedFrame()!;
                    for (int row = 0; row < rows - 1; row++)
                    {
                        double top = YearView.RuleTop(row, months.Bounds.Height / rows, months.GetVisualChildren().OfType<Control>().First().DesiredSize.Height);
                        var at = Avalonia.VisualExtensions.TranslatePoint(months, new Point(0, top + 0.5), real.Window)!.Value;
                        int wide = (int)months.Bounds.Width;
                        double line = Stands(picture, at, wide / 4, wide / 2), end = Stands(picture, at, 0, wide / 50);
                        Assert.True(line > 10, $"{theme}, row {row}: the line stands out by {line}.");
                        Assert.True(end < line / 3, $"{theme}, row {row}: its end stands out by {end}, and its middle by {line}.");
                    }
                }
            }
            finally { Show("Month"); ThemeManager.Apply(before); }

            Control? Months() => real.Window.GetVisualDescendants().OfType<Control>().FirstOrDefault(c => c.GetType().Name == "MonthGrid");
        });

        // How far a row of pixels stands out from the one two above it, on average, because the film grain is on both.
        private static double Stands(Avalonia.Media.Imaging.Bitmap picture, Point from, int skip, int count)
        {
            return Math.Abs(Mean(0) - Mean(-2));
            double Mean(int below)
            {
                byte[] row = new byte[count * 4];
                var pin = System.Runtime.InteropServices.GCHandle.Alloc(row, System.Runtime.InteropServices.GCHandleType.Pinned);
                try { picture.CopyPixels(new PixelRect((int)from.X + skip, (int)from.Y + below, count, 1), pin.AddrOfPinnedObject(), row.Length, row.Length); }
                finally { pin.Free(); }
                return row.Where((_, i) => i % 4 != 3).Average(b => b);
            }
        }

        /// <summary>A dialog has the theme's own face, also one that names none. In 98SE that's a different one.</summary>
        [Fact]
        public Task EveryWindowHasTheThemesFont() => RealWindow.Run(async real =>
        {
            var before = ThemeManager.Current;
            var plain = new Window { Content = new TextBlock { Text = "Killendar" } };
            var own = new Window { FontFamily = new FontFamily("Liberation Mono") };
            try
            {
                ThemeManager.Apply(Theme.SE98);
                plain.Show(); own.Show();
                RealWindow.Settle();
                Assert.Equal(real.Window.FontFamily, plain.FontFamily);
                Assert.NotEqual(FontFamily.Default, plain.FontFamily);
                Assert.Equal("Liberation Mono", own.FontFamily.Name);
                var classic = plain.FontFamily;
                ThemeManager.Apply(Theme.Black);
                RealWindow.Settle();
                Assert.NotEqual(classic, plain.FontFamily);
                Assert.Equal(real.Window.FontFamily, plain.FontFamily);
            }
            finally { plain.Close(); own.Close(); ThemeManager.Apply(before); await Task.CompletedTask; }
        });

        /// <summary>In a right-to-left language the grip is in the left corner, and the pointer over it shows that diagonal.</summary>
        [Fact]
        public Task TheGripsPointerFollowsItsCorner() => RealWindow.Run(real =>
        {
            var before = LocaleManager.Current;
            Control[] grips = [real.Named<Canvas>("ResizeGripDots"), real.Named<Canvas>("ResizeGripLines")];
            try
            {
                LocaleManager.Apply(Locale.FaIR);
                RealWindow.Settle();
                Assert.All(grips, grip => Assert.Same(Cursors.SizeNESW, grip.Cursor));
                LocaleManager.Apply(Locale.EnUS);
                RealWindow.Settle();
                Assert.All(grips, grip => Assert.Same(Cursors.SizeNWSE, grip.Cursor));
            }
            finally { LocaleManager.Apply(before); }
        });

        /// <summary>Killendar's file window has plain icons for pictures too.</summary>
        [Fact]
        public Task PicturesHaveTheirIconInTheFileWindow() => RealWindow.Run(_ => Assert.False(PickerEntry.ShowThumbnails));

        /// <summary>A package upgrade puts a new file where this program came from. Linux then says "(deleted)" behind the path of the running one.</summary>
        [Theory]
        [InlineData("/opt/Killendar/Killendar", true, false)]
        [InlineData("/opt/Killendar/Killendar (deleted)", true, true)]
        [InlineData("/opt/Killendar/Killendar (deleted)", false, false)]   // it was removed, and there's nothing to open again
        [InlineData(null, true, false)]
        public void AnUpgradeUnderARunningCopyIsNoticed(string? link, bool isThere, bool isReplaced) =>
            Assert.Equal(isReplaced, RunningCopy.IsReplaced(link, path => isThere && path == "/opt/Killendar/Killendar"));
    }
}
