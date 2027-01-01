using System.Globalization;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Media;
using Killendar.Services;
using Xunit;
using PasswordBox = KillerFamily.Compat.PasswordBox;

namespace Killendar.Linux.Tests
{
    /// <summary>Selected words in a text or password box can be read in every theme and accent, as on Windows, where a theme
    /// says how strongly its selection is drawn.</summary>
    public sealed class SelectedWordsTests
    {
        [Fact]
        public Task SelectedWordsCanBeReadInEveryThemeAndAccent() => RealWindow.Run(real =>
        {
            var before = ThemeManager.Current;
            double Bar() => real.Named<Grid>("RootGrid").RowDefinitions[0].ActualHeight;
            double tall = Bar();
            var seen = new List<string>(); var wrong = new List<string>();
            var window = new Window { Width = 320, Height = 60, ShowInTaskbar = false };
            window.Show();
            try
            {
                foreach (Theme theme in Enum.GetValues<Theme>())
                    foreach (Accent accent in ThemeManager.SupportsAccents(theme) ? Enum.GetValues<Accent>() : [Accent.Green])
                    {
                        ThemeManager.LoadDict(theme, accent);
                        var password = new PasswordBox { Password = "homeassistant" };
                        foreach (TextBox box in new[] { new TextBox { Text = "homeassistant" }, password })
                        {
                            string look = $"{theme} {accent} {(box == password ? "password" : "text")}";
                            var (letter, fill) = Drawn(window, box, look);
                            double contrast = Contrast(letter, fill);
                            string line = string.Create(CultureInfo.InvariantCulture, $"{look}: {letter} on {fill} is {contrast:0.0} to 1");
                            seen.Add(line);
                            if (contrast < 4.5) wrong.Add(line);
                        }
                    }
            }
            finally
            {
                window.Close();
                // The themes above were loaded without telling the main window, which the other tests use too. Its title bar is
                // sized again when a theme with another height is picked.
                foreach (Theme theme in new[] { before == Theme.SE98 ? Theme.Dark : Theme.SE98, before }) { ThemeManager.Apply(theme); RealWindow.Settle(); }
            }
            Assert.Equal(tall, Bar());
            if (Environment.GetEnvironmentVariable("KILLENDAR_LINUX_SHOTS") is { Length: > 0 } folder)
                File.WriteAllLines(Path.Combine(folder, "selected-words.txt"), seen);
            Assert.True(wrong.Count == 0, $"{wrong.Count} of {seen.Count} can't be read:\n" + string.Join("\n", wrong));
        });

        /// <summary>The selection is what the middle rows show most, and a letter is what stands out from it most.</summary>
        private static (Color Letter, Color Fill) Drawn(Window window, TextBox box, string look)
        {
            box.Margin = new Thickness(8);
            box.VerticalAlignment = Avalonia.Layout.VerticalAlignment.Top;
            window.Content = new Grid { Background = (IBrush)Application.Current!.FindResource("BackgroundBrush")!, Children = { box } };
            RealWindow.Settle();
            box.Focus();
            box.SelectAll();
            RealWindow.Shoot(window, "selected-" + look);
            RealWindow.Settle();
            using var picture = window.CaptureRenderedFrame()!;
            using var pixels = picture.Lock();
            var seen = new Dictionary<Color, int>();
            int middle = (int)(box.Bounds.Y + box.Bounds.Height / 2);
            for (int y = middle - 4; y < middle + 4; y++)
                for (int x = 18; x < 60; x++)
                {
                    int at = Marshal.ReadInt32(pixels.Address, y * pixels.RowBytes + x * 4);
                    byte low = (byte)at, green = (byte)(at >> 8), high = (byte)(at >> 16);
                    var color = pixels.Format == Avalonia.Platform.PixelFormat.Rgba8888 ? Color.FromRgb(low, green, high) : Color.FromRgb(high, green, low);
                    seen[color] = seen.GetValueOrDefault(color) + 1;
                }
            Color fill = seen.MaxBy(c => c.Value).Key;
            return (seen.Keys.MaxBy(c => Contrast(c, fill)), fill);
        }

        private static double Contrast(Color one, Color other)
        {
            double a = Light(one), b = Light(other);
            return (Math.Max(a, b) + 0.05) / (Math.Min(a, b) + 0.05);
            static double Light(Color c) => 0.2126 * Linear(c.R) + 0.7152 * Linear(c.G) + 0.0722 * Linear(c.B);
            static double Linear(byte v) => v / 255.0 is var s && s <= 0.03928 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4);
        }
    }
}
