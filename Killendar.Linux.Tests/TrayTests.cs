using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;
using KillerFamily.Shell;
using Killendar.Services;
using Xunit;
using CompatWindow = KillerFamily.Compat.Window;

namespace Killendar.Linux.Tests
{
    /// <summary>Starting minimized, going to the tray and coming back.</summary>
    public sealed class TrayTests
    {
        private static CloseToTray Attach(CompatWindow window) => CloseToTray.Attach(window, "Killendar", key => key, () => true);
        private static int Icons => TrayIcon.GetIcons(Application.Current!)?.Count ?? 0;

        [Fact]
        public Task OneTrayIconLastsUntilTheWindowIsClosedForGood() => RealWindow.Run(_ =>
        {
            Application.Current!.ClearValue(TrayIcon.IconsProperty);   // the main window's, where another test put it away
            var window = new CompatWindow { Width = 200, Height = 100 };
            var tray = Attach(window);
            window.Show();
            Assert.Equal(0, Icons);
            for (int i = 0; i < 5; i++)
            {
                Assert.True(tray.KeepRunning(new CancelEventArgs()));
                Assert.Equal(1, Icons);
                tray.ShowWindow();
                Assert.Equal(1, Icons);
            }
            window.Close();
            Assert.Equal(0, Icons);
        });

        // The icon stays after the window comes back, so the language can change while it is there.
        [Fact]
        public Task TheTrayMenuFollowsALanguageChange() => RealWindow.Run(_ =>
        {
            Application.Current!.ClearValue(TrayIcon.IconsProperty);
            var window = new CompatWindow { Width = 200, Height = 100 };
            string exit = "Exit";
            var tray = CloseToTray.Attach(window, "Killendar", key => key == "Str_Tray_Exit" ? exit : key, () => true);
            window.Show();
            tray.KeepRunning(new CancelEventArgs());
            tray.ShowWindow();
            exit = "Beenden";
            LocaleManager.Apply(LocaleManager.Current);
            Assert.Equal("Beenden", TrayIcon.GetIcons(Application.Current)![0].Menu!.Items.OfType<NativeMenuItem>().Last().Header);
            window.Close();
            LocaleManager.Apply(LocaleManager.Current);
            Assert.Equal(0, Icons);
        });

        // The pictures are those of the Windows tray card's tiles, and each row keeps its own through a language change.
        [Fact]
        public Task EveryTrayMenuRowHasItsPicture() => RealWindow.Run(_ =>
        {
            Application.Current!.ClearValue(TrayIcon.IconsProperty);
            var window = new CompatWindow { Width = 200, Height = 100 };
            var tray = Attach(window);
            window.Show();
            tray.KeepRunning(new CancelEventArgs());
            NativeMenuItem[] Rows() => [.. TrayIcon.GetIcons(Application.Current!)![0].Menu!.Items.OfType<NativeMenuItem>()];
            var pictures = Rows().Select(row => row.Icon).ToArray();
            Assert.DoesNotContain(null, pictures);
            Assert.Equal([TrayPictures.Get(char.ConvertFromUtf32(0xE8A7), true), TrayPictures.Get(char.ConvertFromUtf32(0xE7E8), true)], pictures);
            LocaleManager.Apply(LocaleManager.Current);
            Assert.Equal(pictures, Rows().Select(row => row.Icon));
            tray.ShowWindow();
            window.Close();
        });

        // Wayland has no request for an app to bring back its own minimized window. A window shown afresh comes up, so
        // there it is put away and shown again.
        [Fact]
        public Task TheTrayBringsBackAMinimizedWindow() => RealWindow.Run(_ =>
        {
            var window = new CompatWindow { Width = 200, Height = 100 };
            var tray = Attach(window);
            window.Show();
            window.WindowState = WindowState.Minimized;
            int opened = 0;
            window.Opened += (_, _) => opened++;
            tray.ShowWindow(wayland: true);
            Assert.Equal(WindowState.Normal, window.WindowState);
            Assert.True(window.IsVisible);
            Assert.Equal(1, opened);
            window.Close();
        });

        // On X11 the desktop restores it, with the size it had. Told "normal" first, it would give a window that is tiled, or
        // maximized in height only, its old size back. The desktop here never restores one, so the app does it after a moment.
        [Fact]
        public Task OnX11TheDesktopRestoresAMinimizedWindow() => RealWindow.Run(async _ =>
        {
            var window = new CompatWindow { Width = 200, Height = 100 };
            var tray = Attach(window);
            window.Show();
            window.WindowState = WindowState.Minimized;
            RealWindow.Settle();
            int opened = 0, activated = 0;
            window.Opened += (_, _) => opened++;
            window.Activated += (_, _) => activated++;
            tray.ShowWindow(wayland: false);
            Assert.Equal(WindowState.Minimized, window.WindowState);
            await RealWindow.Until(() => window.WindowState == WindowState.Normal, "the app to restore it after all");
            Assert.Equal((0, 1, true), (opened, activated, window.IsVisible));
            window.Close();
        });

        // Wayland never tells an app its window was minimized: it still reads Normal and is only no longer active.
        // A window already in front is left where it is, so bringing it back doesn't flicker.
        [Theory]
        [InlineData(false, 1)]
        [InlineData(true, 0)]
        public Task OnWaylandTheTrayBringsBackAWindowThatIsNotActive(bool active, int shownAgain) => RealWindow.Run(_ =>
        {
            var window = new CompatWindow { Width = 200, Height = 100, ShowActivated = active };
            var tray = Attach(window);
            window.Show();
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(active, window.IsActive);
            int opened = 0;
            window.Opened += (_, _) => opened++;
            tray.ShowWindow(wayland: true);
            Assert.Equal(shownAgain, opened);
            Assert.True(window.IsVisible);
            window.Close();
        });

        [Fact]
        public Task OnWaylandAWindowWithADialogOpenIsNotShownAgain() => RealWindow.Run(_ =>
        {
            var window = new CompatWindow { Width = 200, Height = 100, ShowActivated = false };
            var tray = Attach(window);
            window.Show();
            var dialog = new CompatWindow { Width = 100, Height = 50, ShowActivated = false };
            dialog.Show(window);
            Dispatcher.UIThread.RunJobs();
            int opened = 0;
            window.Opened += (_, _) => opened++;
            tray.ShowWindow(wayland: true);
            Assert.Equal(0, opened);
            Assert.True(dialog.IsVisible);
            dialog.Close();
            window.Close();
        });

        [Fact]
        public Task ItIsMinimizedBeforeItShowsAndComesBackMaximized() => RealWindow.Run(_ =>
        {
            var window = new CompatWindow { Width = 200, Height = 100, WindowState = WindowState.Maximized };
            KillerFamily.Windowing.MinimizedStart.StartMinimized(window, App.OnWayland);
            Assert.Equal(WindowState.Minimized, window.WindowState);
            window.Show();
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(WindowState.Minimized, window.WindowState);
            window.WindowState = WindowState.Normal;
            Assert.Equal(WindowState.Maximized, window.WindowState);
            window.WindowState = WindowState.Normal;
            Assert.Equal(WindowState.Normal, window.WindowState);
            window.Close();
        });

        /// <summary>On Wayland a password prompt opened over a minimized window can't be brought back, so it waits until the
        /// window is seen. A window that starts minimized can be active for a moment first, which doesn't count.</summary>
        [Fact]
        public Task WhatNeedsTheWindowSeenWaitsForIt() => RealWindow.Run(async _ =>
        {
            var window = new CompatWindow { Width = 200, Height = 100 };
            int asked = 0;
            App.OnceSeen(window, () => asked++);
            window.Show();
            window.Hide();
            await Task.Delay(700);
            RealWindow.Settle();
            Assert.Equal(0, asked);
            window.Show();
            await RealWindow.Until(() => asked > 0, "the window to be seen");
            window.Hide();
            window.Show();
            await Task.Delay(700);
            RealWindow.Settle();
            Assert.Equal(1, asked);
            window.Close();
        });

        /// <summary>A desktop can open the window in front although it was asked for minimized.</summary>
        [Fact]
        public Task WhatNeedsTheWindowSeenGoesOnInOneThatIsInFrontAlready() => RealWindow.Run(async _ =>
        {
            var window = new CompatWindow { Width = 200, Height = 100 };
            window.Show();
            RealWindow.Settle();
            Assert.True(window.IsActive);
            int asked = 0;
            App.OnceSeen(window, () => asked++);
            try { await RealWindow.Until(() => asked > 0, "the window to be seen"); }
            finally { window.Close(); }
        });

        [Fact]
        public Task AWindowStartedMinimizedComesBackMaximizedOnWayland() => RealWindow.Run(_ =>
        {
            var window = new CompatWindow { Width = 200, Height = 100, WindowState = WindowState.Maximized };
            var tray = Attach(window);
            KillerFamily.Windowing.MinimizedStart.StartMinimized(window, App.OnWayland);
            window.Show();
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(WindowState.Minimized, window.WindowState);
            tray.ShowWindow(wayland: true);
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(WindowState.Maximized, window.WindowState);
            Assert.True(window.IsVisible);
            window.Close();
        });
    }
}
