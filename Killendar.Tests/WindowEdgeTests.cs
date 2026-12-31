using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Killendar.Features;
using Killendar.Models;
using Killendar.Services;
using Killendar.Shell;
using KillerFamily.Accessibility;
using Xunit;

namespace Killendar.Tests
{
    // The floating window has the family's thin line all around, on its outermost pixels. A maximized window has none,
    // 98SE keeps its own frame, and a Windows contrast theme stays without it.
    [Collection("Calendar settings")]
    public sealed class WindowEdgeTests
    {
        [Theory]
        [InlineData("Dark")]
        [InlineData("Light")]
        [InlineData("SE98")]
        public void TheFloatingWindowHasAThinLineAllAround(string theme) =>
            ScratchUiProcess.Run(typeof(WindowEdgeFixture), theme);
    }

    public sealed class WindowEdgeFixture
    {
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
            if (!thread.Join(60000)) throw new TimeoutException("The window edge fixture exceeded its deadline.");
            if (failure != null) throw new InvalidOperationException(failure.ToString());
        }

        private static void Exercise(string theme)
        {
            string root = Path.Combine(TestScratch.Root + @"\window-edge", Guid.NewGuid().ToString("N")), calendars = Path.Combine(root, "calendars");
            Directory.CreateDirectory(calendars);
            void Set(string field, object value) => typeof(Settings).GetField(field, BindingFlags.NonPublic | BindingFlags.Static)!.SetValue(null, value);
            Set("Dir", root);
            Set("FilePath", Path.Combine(root, "settings.json"));
            Set("_cache", new Dictionary<string, string>
            {
                ["KillendarDataDir"] = calendars,
                ["ActiveKillendar"] = "Home.kcal",
                ["CheckForUpdatesOnStartup"] = "0",
                ["CloseToTray"] = "0",
                ["Theme"] = theme,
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
            // Away from every side of the screen, so it doesn't count as snapped, which has the line anyway.
            var window = new MainWindow
            {
                ShowInTaskbar = false, ShowActivated = false, WindowStartupLocation = WindowStartupLocation.Manual,
                Left = -30000, Top = -30000, Width = 1000, Height = 700,
            };
            try
            {
                window.Show();
                window.Left = window.Top = -30000;
                Settle();
                bool line = theme != "SE98";
                var color = ((SolidColorBrush)app.FindResource("AppBorderBrush")).Color;
                Assert.True(Ringed(window, color) == line, $"{theme}, floating: a line all around is {!line}");

                HighContrastResources.Refresh(true, Brushes.Black, Brushes.White, Brushes.Yellow, Brushes.Black);
                Settle();
                Assert.False(Ringed(window, Colors.White), theme + ": a line in a contrast theme");
                HighContrastResources.Refresh(false, Brushes.Black, Brushes.White, Brushes.Yellow, Brushes.Black);
                Settle();
                Assert.True(Ringed(window, color) == line, $"{theme}, after the contrast theme: a line all around is {!line}");

                window.WindowState = WindowState.Maximized;
                Settle();
                Assert.False(Ringed(window, color), theme + ": a line on a maximized window");
                window.WindowState = WindowState.Normal;
                Settle();
                Assert.True(Ringed(window, color) == line, $"{theme}, no longer maximized: a line all around is {!line}");
            }
            finally
            {
                window.Close();
                Settle();
            }
        }

        /// <summary>Whether every one of the window's outermost pixels has this color.</summary>
        private static bool Ringed(Window window, Color color)
        {
            var content = (FrameworkElement)window.Content;
            int width = (int)content.ActualWidth, height = (int)content.ActualHeight;
            var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
            bitmap.Render(content);
            var pixels = new int[width * height];
            bitmap.CopyPixels(pixels, width * 4, 0);
            int wanted = unchecked((int)0xFF000000) | color.R << 16 | color.G << 8 | color.B;
            return Enumerable.Range(0, width).All(x => pixels[x] == wanted && pixels[(height - 1) * width + x] == wanted)
                && Enumerable.Range(0, height).All(y => pixels[y * width] == wanted && pixels[y * width + width - 1] == wanted);
        }

        private static void Settle()
        {
            for (int i = 0; i < 6; i++)
                Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
        }
    }
}
