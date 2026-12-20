using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Killendar.Services;
using KillerFamily.Accessibility;
using Xunit;

namespace Killendar.Tests
{
    /// <summary>The view tabs' names under a Windows contrast theme. Draws the app's own tab style without a window.</summary>
    [Collection("Calendar settings")]
    public sealed class ViewTabContrastTests
    {
        /// <summary>A contrast theme replaces the text color in every app theme, so the tab behind it has to follow.
        /// With both tabs the same color, the line under the open one tells them apart.</summary>
        [Theory]
        [InlineData("black")]
        [InlineData("white")]
        public void EveryThemesTabNamesCanBeRead(string contrast)
            => ScratchUiProcess.Run(typeof(ViewTabContrastFixture), contrast);
    }

    public sealed class ViewTabContrastFixture
    {
        private static readonly Color Nothing = Color.FromRgb(255, 0, 255);   // shows through where the theme paints nothing

        public void Run(string contrast) => KitTestHost.Sta(() =>
        {
            System.IO.Packaging.PackUriHelper.Create(new Uri("file:///tabs.html"));   // registers pack: before any theme code
            var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            foreach (string resource in new[] { "Themes/Dark.xaml", "Controls/Controls.xaml", "Controls/AppStyles.xaml", "Strings/en-US.xaml" })
                app.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("/Killendar;component/" + resource, UriKind.Relative) });
            AppTheme.Configure();
            ThemeManager.GetSetting = _ => null!;
            ThemeManager.SetSetting = (_, _) => { };

            bool black = contrast == "black";
            Brush window = black ? Brushes.Black : Brushes.White, text = black ? Brushes.White : Brushes.Black;
            Brush highlight = black ? Brushes.Cyan : Brushes.Purple;
            var report = new List<string>();
            var unreadable = new List<string>();
            foreach (Theme theme in Enum.GetValues(typeof(Theme)))
            {
                ThemeManager.Apply(theme);
                HighContrastResources.Refresh(true, window, text, highlight, window);
                foreach (bool open in new[] { false, true })
                {
                    var (fill, ink, ratio, marked) = Draw(app, open, ((SolidColorBrush)highlight).Color, theme + "-" + contrast + (open ? "-open" : "-closed"));
                    string line = $"{theme} {(open ? "open" : "closed")}: {ink} on {fill}, {ratio:0.0} to 1, {(marked ? "marked" : "not marked")} as open";
                    report.Add(line);
                    if (ratio < 4.5 || marked != open) unreadable.Add(line);
                }
            }
            if (Environment.GetEnvironmentVariable("KILLENDAR_VIEWTAB_SHOTS") is { Length: > 0 } shots)
                File.WriteAllLines(Path.Combine(shots, contrast + ".txt"), report);
            Assert.True(unreadable.Count == 0, "Under the " + contrast + " contrast theme: " + string.Join("; ", unreadable));
        });

        /// <summary>The color behind a tab's name, the color in the name that stands out from it most, and whether the
        /// tab has a line in the contrast theme's highlight color.</summary>
        private static (Color Fill, Color Ink, double Ratio, bool Marked) Draw(Application app, bool open, Color highlight, string shot)
        {
            var name = new TextBlock { Text = "MWHE", FontSize = 13 };
            var tab = new Button { Style = (Style)app.FindResource("ViewTab"), Content = name, CommandParameter = open ? "selected" : null };
            var bar = new Border { Padding = new Thickness(10, 6, 10, 0), Child = tab };
            bar.SetResourceReference(Border.BackgroundProperty, "BackgroundBrush");
            var host = new Grid { Width = 120, Height = 44, Background = new SolidColorBrush(Nothing), UseLayoutRounding = true, Children = { bar } };
            HighContrastResources.SetIsActive(host, true);   // as Publish does on every window
            host.Measure(new Size(120, 44));
            host.Arrange(new Rect(0, 0, 120, 44));
            host.UpdateLayout();

            var bitmap = new RenderTargetBitmap(240, 88, 192, 192, PixelFormats.Pbgra32);
            bitmap.Render(host);
            if (Environment.GetEnvironmentVariable("KILLENDAR_VIEWTAB_SHOTS") is { Length: > 0 } shots)
            {
                Directory.CreateDirectory(shots);
                var png = new PngBitmapEncoder { Frames = { BitmapFrame.Create(bitmap) } };
                using var file = File.Create(Path.Combine(shots, shot + ".png"));
                png.Save(file);
            }
            var box = name.TransformToAncestor(host).TransformBounds(new Rect(name.RenderSize));
            var area = new Int32Rect((int)(box.X * 2), (int)(box.Y * 2), (int)(box.Width * 2), (int)(box.Height * 2));
            var colors = Pixels(bitmap, area);
            var fill = colors.GroupBy(c => c).OrderByDescending(g => g.Count()).First().Key;
            var ink = colors.OrderByDescending(c => Ratio(c, fill)).First();
            bool marked = Pixels(bitmap, new Int32Rect(0, 0, 240, 88)).Contains(highlight);
            return (fill, ink, Ratio(ink, fill), marked);
        }

        private static List<Color> Pixels(BitmapSource bitmap, Int32Rect area)
        {
            var pixels = new byte[area.Width * area.Height * 4];
            bitmap.CopyPixels(area, pixels, area.Width * 4, 0);
            return Enumerable.Range(0, area.Width * area.Height)
                .Select(i => Color.FromRgb(pixels[i * 4 + 2], pixels[i * 4 + 1], pixels[i * 4])).ToList();
        }

        private static double Ratio(Color a, Color b)
        {
            double x = Luminance(a), y = Luminance(b);
            return (Math.Max(x, y) + 0.05) / (Math.Min(x, y) + 0.05);
        }

        private static double Luminance(Color c)
        {
            double Part(byte v) { double s = v / 255.0; return s <= 0.03928 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4); }
            return 0.2126 * Part(c.R) + 0.7152 * Part(c.G) + 0.0722 * Part(c.B);
        }
    }
}
