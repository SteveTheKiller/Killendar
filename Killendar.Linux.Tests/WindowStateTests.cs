using System.Reflection;
using Avalonia.Controls;
using Killendar.Services;
using Killendar.Shell;
using KillerFamily.Windowing;
using Xunit;

namespace Killendar.Linux.Tests
{
    /// <summary>The main window keeps its size, its place and whether it was maximized, as on Windows.</summary>
    public sealed class WindowStateTests
    {
        [Fact]
        public Task TheWindowComesBackAtTheSizeItWasClosedAt() => RealWindow.Run(async _ =>
        {
            Settings.Set("WindowPlacement", "10,20,1010,710,0");
            var window = new MainWindow();
            Assert.Equal((1010, 710), (window.Width, window.Height));

            window.Show();
            RealWindow.Settle();
            (window.Width, window.Height) = (900, 640);
            RealWindow.Settle();
            await CloseForGood(window);
            Assert.Contains(",900,640,0", Settings.Get("WindowPlacement"));
        });

        [Fact]
        public Task TheWindowComesBackWhereItWasClosed() => RealWindow.Run(async _ =>
        {
            Settings.Set("WindowPlacement", "10,20,1010,710,0");
            var window = new MainWindow();
            window.Show();
            RealWindow.Settle();
            window.Position = new(130, 70);
            RealWindow.Settle();
            await CloseForGood(window);
            Assert.Equal("130,70,1010,710,0", Settings.Get("WindowPlacement"));
        });

        [Theory]
        [InlineData(5000, 5000)]   // the only screen left is far to the right of where it was closed
        [InlineData(-1500, 10)]    // half off the side, where it can still be dragged
        public Task AWindowClosedOnAnUnpluggedScreenOpensWithinReach(int screen, int x) => RealWindow.Run(async _ =>
        {
            const int y = 20;
            var monitors = WorkAreaFit.Monitors;
            WorkAreaFit.Monitors = _ => [new(new(screen, 0, 1920, 1080), new(screen, 0, 1920, 1040), 1)];
            Settings.Set("WindowPlacement", "10,20,1010,710,0");
            var window = new MainWindow();
            try
            {
                window.Show();
                RealWindow.Settle();
                for (var wait = System.Diagnostics.Stopwatch.StartNew(); wait.ElapsedMilliseconds < 1500; await Task.Delay(20)) RealWindow.Settle();
                Assert.Equal((x, y, 1010, 710), (window.Position.X, window.Position.Y, window.Width, window.Height));
            }
            finally { WorkAreaFit.Monitors = monitors; await CloseForGood(window); }
        });

        [Fact]
        public Task AWindowClosedMaximizedOpensMaximized() => RealWindow.Run(async _ =>
        {
            Settings.Set("WindowPlacement", "10,20,1010,710,1");
            var window = new MainWindow();
            Assert.Equal(WindowState.Maximized, window.WindowState);
            window.Show();
            RealWindow.Settle();
            await CloseForGood(window);
            Assert.EndsWith(",1", Settings.Get("WindowPlacement"));
        });

        [Fact]
        public Task AWindowMinimizedFromMaximizedComesBackMaximized() => RealWindow.Run(real =>
        {
            var window = real.Window;
            window.WindowState = WindowState.Maximized;
            window.WindowState = WindowState.Minimized;
            window.WindowState = WindowState.Normal;   // what the tray and a second launch ask for
            Assert.Equal(WindowState.Maximized, window.WindowState);
            window.WindowState = WindowState.Normal;
            Assert.Equal(WindowState.Normal, window.WindowState);
        });

        /// <summary>Closes a window and waits out its fade. The app ends there, so the window leaves its calendar open. Here
        /// that would keep the file from the tests that put a password on it.</summary>
        private static async Task CloseForGood(MainWindow window)
        {
            bool closed = false;
            window.Closed += (_, _) => closed = true;
            window.Close();
            await RealWindow.Until(() => closed, "the window to close");
            ((EventStore)typeof(MainWindow).GetField("_store", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(window)!).Close();
        }
    }
}
