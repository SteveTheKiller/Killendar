using System.Reflection;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.VisualTree;
using Killendar.Controls;
using Killendar.Features;
using Killendar.Models;
using Killendar.Services;
using Killendar.Shell;
using KillerFamily.Windowing;
using Cursors = KillerFamily.Compat.Cursors;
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

        /// <summary>The window draws its own frame here, so its edges have to size it, as they do on Windows. The pointer says which way.</summary>
        [Theory]
        [InlineData(Avalonia.Media.FlowDirection.LeftToRight)]
        [InlineData(Avalonia.Media.FlowDirection.RightToLeft)]
        public Task TheWindowSizesFromItsEdges(Avalonia.Media.FlowDirection reads) => RealWindow.Run(real =>
        {
            var window = real.Window;
            var (before, size) = (window.FlowDirection, window.Bounds.Size);
            double right = size.Width - 3, bottom = size.Height - 3, middle = size.Width / 2, half = size.Height / 2;
            double name = reads == Avalonia.Media.FlowDirection.LeftToRight ? 60 : size.Width - 60;   // the view tabs further in keep their clicks up to the top
            var ways = new (string Edge, Avalonia.Point At, Avalonia.Input.Cursor Pointer)[]
            {
                ("left", new(3, half), Cursors.SizeWE), ("right", new(right, half), Cursors.SizeWE),
                ("top", new(name, 3), Cursors.SizeNS), ("bottom", new(middle, bottom), Cursors.SizeNS),
                ("bottom left", new(3, bottom), Cursors.SizeNESW), ("bottom right", new(right, bottom), Cursors.SizeNWSE),
            };
            void Move(Avalonia.Point to) { Avalonia.Headless.HeadlessWindowExtensions.MouseMove(window, to); RealWindow.Settle(); }
            try
            {
                window.FlowDirection = reads;
                RealWindow.Settle();
                foreach (var (edge, at, pointer) in ways)
                {
                    Move(at);
                    Assert.True(window.Cursor == pointer, $"{edge}: {window.Cursor}");
                    Move(new(middle, half));
                    Assert.True(window.Cursor != pointer, $"{edge}, and back inside: {window.Cursor}");
                }
                window.WindowState = WindowState.Maximized;   // which has no edges
                RealWindow.Settle();
                Move(new(3, half));
                Assert.True(window.Cursor != Cursors.SizeWE, $"maximized: {window.Cursor}");
            }
            finally
            {
                window.WindowState = WindowState.Normal;
                window.FlowDirection = before;
                Move(new(middle, half));
            }
        });

        /// <summary>The app's icon and name are the handle of the window, so a right-click on them opens the window's menu as one on the bar does.</summary>
        [Theory]
        [InlineData(Theme.Dark)]
        [InlineData(Theme.SE98)]
        public Task ARightClickOnTheNameOpensTheWindowMenu(Theme theme) => RealWindow.Run(async real =>
        {
            var before = ThemeManager.Current;
            KillerFamily.Compat.ContextMenu? Menu() => (KillerFamily.Compat.ContextMenu?)typeof(MainWindow).GetField("_sysMenu", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.GetValue(real.Window);
            try
            {
                ThemeManager.Apply(theme);
                for (int i = 0; i < 6; i++) { RealWindow.Settle(); await Task.Delay(20); }
                Assert.False(Menu() is { IsOpen: true });
                Avalonia.Point name = new(60, 16);
                Avalonia.Headless.HeadlessWindowExtensions.MouseMove(real.Window, name);
                Avalonia.Headless.HeadlessWindowExtensions.MouseDown(real.Window, name, Avalonia.Input.MouseButton.Right);
                Avalonia.Headless.HeadlessWindowExtensions.MouseUp(real.Window, name, Avalonia.Input.MouseButton.Right);
                RealWindow.Settle();
                Assert.True(Menu() is { IsOpen: true }, "no menu");
            }
            finally
            {
                if (Menu() is { } menu) menu.IsOpen = false;
                Avalonia.Headless.HeadlessWindowExtensions.MouseMove(real.Window, new(600, 400));
                ThemeManager.Apply(before);
                RealWindow.Settle();
            }
        });

        /// <summary>The window has the family's thin line all around, on its outermost pixels, as on Windows. Maximized it has none,
        /// and 98SE keeps its own frame.</summary>
        [Theory]
        [InlineData(Theme.Dark, true)]
        [InlineData(Theme.Light, true)]
        [InlineData(Theme.SE98, false)]
        public Task TheWindowHasAThinLineAllAround(Theme theme, bool line) => RealWindow.Run(real =>
        {
            var before = ThemeManager.Current;
            try
            {
                ThemeManager.Apply(theme);
                RealWindow.Settle();
                real.Shoot("edge-" + theme);
                var color = Assert.IsAssignableFrom<Avalonia.Media.ISolidColorBrush>(Avalonia.Application.Current!.FindResource("AppBorderBrush")).Color;
                Assert.Equal(color.R, color.B);   // so it doesn't matter in which order the picture keeps them
                Assert.True(Ringed() == line, $"a line all around is {!line}");
                real.Window.WindowState = WindowState.Maximized;
                RealWindow.Settle();
                Assert.False(Ringed(), "a line on a maximized window");
                real.Window.WindowState = WindowState.Normal;
                RealWindow.Settle();
                Assert.True(Ringed() == line, $"no longer maximized, a line all around is {!line}");

                bool Ringed()
                {
                    using var picture = real.Window.CaptureRenderedFrame()!;
                    var (wide, tall) = (picture.PixelSize.Width, picture.PixelSize.Height);
                    var all = new byte[wide * tall * 4];
                    var pin = System.Runtime.InteropServices.GCHandle.Alloc(all, System.Runtime.InteropServices.GCHandleType.Pinned);
                    try { picture.CopyPixels(new Avalonia.PixelRect(0, 0, wide, tall), pin.AddrOfPinnedObject(), all.Length, wide * 4); }
                    finally { pin.Free(); }
                    bool Is(int x, int y) => all.AsSpan((y * wide + x) * 4, 3).SequenceEqual([color.R, color.G, color.B]);
                    return Enumerable.Range(0, wide).All(x => Is(x, 0) && Is(x, tall - 1)) && Enumerable.Range(0, tall).All(y => Is(0, y) && Is(wide - 1, y));
                }
            }
            finally
            {
                real.Window.WindowState = WindowState.Normal;
                ThemeManager.Apply(before);
                RealWindow.Settle();
            }
        });

        [Fact]
        public Task AWindowClosedMaximizedOpensMaximized()=> RealWindow.Run(async _ =>
        {
            Settings.Set("WindowPlacement", "10,20,1010,710,1");
            var window = new MainWindow();
            Assert.Equal(WindowState.Maximized, window.WindowState);
            window.Show();
            RealWindow.Settle();
            await CloseForGood(window);
            Assert.EndsWith(",1", Settings.Get("WindowPlacement"));
        });

        /// <summary>The mark says what the button does: Restore on a window that opens maximized, before anyone has changed its state.</summary>
        [Theory]
        [InlineData(false, 1, "\uE923")]
        [InlineData(true, 1, "\uE923")]
        [InlineData(false, 0, "\uE922")]
        public Task TheMaximizeButtonHasTheRightMarkAtOnce(bool wayland, int maximized, string mark) => RealWindow.Run(async _ =>
        {
            Settings.Set("WindowPlacement", "10,20,1010,710," + maximized);
            App.OnWayland = wayland;
            var window = new MainWindow();
            try
            {
                window.Show();
                RealWindow.Settle();
                RealWindow.Shoot(window, $"opens-{(maximized == 1 ? "maximized" : "normal")}{(wayland ? "-wayland" : "")}");
                var button = window.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "MaximizeBtn");
                Assert.Equal(maximized == 1 ? WindowState.Maximized : WindowState.Normal, window.WindowState);
                Assert.Equal(mark, button.Content);
            }
            finally { App.OnWayland = false; await CloseForGood(window); }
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

        /// <summary>An X11 desktop forgets a window's state as it hides, and under Wayland one shown again is a new window. A
        /// window in this test keeps its state, so the test takes it away as they do.</summary>
        [Theory]
        [InlineData(false, WindowState.Maximized)]
        [InlineData(false, WindowState.Normal)]
        [InlineData(true, WindowState.Maximized)]
        [InlineData(true, WindowState.Normal)]
        public Task AWindowComesBackFromTheTrayAsItWas(bool wayland, WindowState before) => RealWindow.Run(async _ =>
        {
            Settings.Set("WindowPlacement", "10,20,1010,710,0");
            Settings.Set(KillerFamily.Shell.CloseToTray.SettingName, "1");
            var window = new MainWindow();
            string place = "10,20,1010,710," + (before == WindowState.Maximized ? 1 : 0);
            try
            {
                App.OnWayland = wayland;
                window.Show();
                RealWindow.Settle();
                window.PropertyChanged += (_, e) => { if (!wayland && e.Property == Avalonia.Visual.IsVisibleProperty && !window.IsVisible) window.WindowState = WindowState.Normal; };
                window.Opened += (_, _) => { if (wayland) window.WindowState = WindowState.Normal; };
                window.WindowState = before;
                if (before == WindowState.Maximized) (window.Width, window.Height) = (1600, 900);   // as the desktop does
                RealWindow.Settle();
                foreach (string time in new[] { "first", "second" })
                {
                    window.Close();
                    RealWindow.Settle();
                    Assert.False(window.IsVisible, time);
                    Assert.Equal(place, Settings.Get("WindowPlacement"));   // signing out now leaves it at that
                    window.ShowFromTray();
                    RealWindow.Settle();
                    Assert.Equal((time, true, before), (time, window.IsVisible, window.WindowState));
                    // Under X11 a window that asks for its normal size just then is drawn smaller than the desktop makes it.
                    if (before == WindowState.Maximized && !wayland) Assert.Equal(1600, window.Width);
                }
                window.WindowState = WindowState.Normal;
                RealWindow.Settle();
                Assert.Equal((10, 20, 1010, 710), (window.Left, window.Top, window.Width, window.Height));
            }
            finally
            {
                App.OnWayland = false;
                Settings.Set(KillerFamily.Shell.CloseToTray.SettingName, "0");
                await CloseForGood(window);
            }
            Assert.Equal("10,20,1010,710,0", Settings.Get("WindowPlacement"));
        });

        /// <summary>Under Wayland a window can't be maximized before it is there, and comes up Normal. Asked to start minimized
        /// too, it still is.</summary>
        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public Task OnWaylandAWindowClosedMaximizedOpensMaximized(bool minimized) => RealWindow.Run(async _ =>
        {
            Settings.Set("WindowPlacement", "10,20,1010,710,1");
            App.OnWayland = true;
            var window = new MainWindow();
            try
            {
                window.WindowState = WindowState.Normal;   // what is left of it before the window is there
                window.Opened += (_, _) => window.WindowState = WindowState.Normal;
                if (minimized) KillerFamily.Windowing.MinimizedStart.StartMinimized(window, App.OnWayland);
                window.Show();
                RealWindow.Settle();
                if (minimized)
                {
                    Assert.Equal(WindowState.Minimized, window.WindowState);
                    window.ShowFromTray();
                    RealWindow.Settle();
                }
                Assert.Equal(WindowState.Maximized, window.WindowState);
                window.WindowState = WindowState.Normal;
                RealWindow.Settle();
                Assert.Equal((1010, 710), (window.Width, window.Height));
            }
            finally { App.OnWayland = false; await CloseForGood(window); }
        });

        /// <summary>The desktop here never restores a minimized window, so the app does it after a moment.</summary>
        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public Task AMaximizedWindowThatTheDesktopWontRestoreComesBackMaximized(bool wayland) => RealWindow.Run(async _ =>
        {
            Settings.Set("WindowPlacement", "10,20,1010,710,1");   // opened maximized, which the lock hears before it is set up
            var window = new MainWindow();
            try
            {
                App.OnWayland = wayland;
                window.Show();
                RealWindow.Settle();
                Assert.Equal(WindowState.Maximized, window.WindowState);
                window.WindowState = WindowState.Minimized;
                RealWindow.Settle();
                window.ShowFromTray();
                await RealWindow.Until(() => window.WindowState != WindowState.Minimized, "the window to come back");
                Assert.Equal((true, WindowState.Maximized), (window.IsVisible, window.WindowState));
            }
            finally { App.OnWayland = false; await CloseForGood(window); }
        });

        /// <summary>A screen at 200% has two pixels to each of the app's units, and the desktop places windows in pixels.</summary>
        [Theory]
        [InlineData(1000, 1000)]   // room to grow, so it stays
        [InlineData(2400, null)]   // too far right, so it moves just enough to end at the screen's edge
        public Task OpeningTheSidePanelAt200PercentKeepsTheWindowInPlace(int x, int? stays) => RealWindow.Run(async real =>
        {
            var window = real.Window;
            var editor = (AppointmentEditor)typeof(MainWindow).GetField("_appointments", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(window)!;
            var (size, place) = ((window.Width, window.Height), window.Position);
            Avalonia.Headless.HeadlessWindowExtensions.SetRenderScaling(window, 2);
            try
            {
                window.Width = 600;
                window.Position = new(x, 100);
                RealWindow.Settle();
                Assert.True(editor.NewAt(DateTime.Today.AddHours(9)));
                await RealWindow.Until(() => window.MinWidth > 700, "the panel to slide out");
                double edge = System.Windows.SystemParameters.WorkArea.Right;
                Assert.Equal(stays ?? (int)Math.Round((edge - window.Width) * 2), window.Position.X);

                editor.Clear();
                ((ISecurityHost)window).CloseSidebar();
                await RealWindow.Until(() => window.Width == 600, "the panel to slide back");
                Assert.Equal(x, window.Position.X);
            }
            finally
            {
                editor.Clear();
                ((ISecurityHost)window).CloseSidebar();
                Avalonia.Headless.HeadlessWindowExtensions.SetRenderScaling(window, 1);
                ((window.Width, window.Height), window.Position) = (size, place);
                RealWindow.Settle();
            }
        });

        [Fact]
        public Task AReminderAt200PercentIsInTheCorner() => RealWindow.Run(real =>
        {
            Avalonia.Headless.HeadlessWindowExtensions.SetRenderScaling(real.Window, 2);
            var reminder = new Killendar.Controls.RemindersWindow();
            Avalonia.Headless.HeadlessWindowExtensions.SetRenderScaling(reminder, 2);
            try
            {
                reminder.ShowLockedCount(2);
                reminder.Show();
                RealWindow.Settle();
                var area = System.Windows.SystemParameters.WorkArea;
                Assert.InRange(reminder.Position.X / 2.0 + reminder.Bounds.Width, area.Right - 9, area.Right - 7);
                Assert.InRange(reminder.Position.Y / 2.0 + reminder.Bounds.Height, area.Bottom - 9, area.Bottom - 7);
            }
            finally
            {
                reminder.Close();
                Avalonia.Headless.HeadlessWindowExtensions.SetRenderScaling(real.Window, 1);
                RealWindow.Settle();
            }
        });

        /// <summary>Wayland has no window that stays on top, so a reminder window left open is behind the calendar once that was clicked. What
        /// comes due next belongs in front of it. The calendar is its parent only for a moment: minimizing a parent hides its child too.</summary>
        [Fact]
        public Task ASecondReminderBringsTheOpenWindowForward() => RealWindow.Run(async real =>
        {
            const BindingFlags inside = BindingFlags.Instance | BindingFlags.NonPublic;
            var store = (EventStore)typeof(MainWindow).GetField("_store", inside)!.GetValue(real.Window)!;
            void Check() { typeof(MainWindow).GetMethod("CheckReminders", inside)!.Invoke(real.Window, null); RealWindow.Settle(); }
            RemindersWindow? Open() => (RemindersWindow?)typeof(MainWindow).GetField("_remindersWindow", inside)!.GetValue(real.Window);
            static CalendarEvent Due(string title) => new() { Title = title, Start = DateTime.Now.AddMinutes(-1), End = DateTime.Now.AddHours(1), ReminderMinutes = 0 };
            CalendarEvent first = Due("First"), second = Due("Second"), third = Due("Third");
            var told = new List<(Avalonia.Controls.Window, Avalonia.Controls.Window?)>();
            var tell = InFront.SetParent;
            InFront.SetParent = (window, parent) => { told.Add((window, parent)); tell(window, parent); };
            var dialog = new Avalonia.Controls.Window();
            bool wayland = App.OnWayland;
            App.OnWayland = true;
            try
            {
                store.Add(first);
                Check();
                var reminder = Assert.IsType<RemindersWindow>(Open());
                real.Window.Activate();
                RealWindow.Settle();
                Check();   // nothing new
                Assert.Empty(told);

                store.Add(second);
                Check();
                Assert.Same(reminder, Open());
                Assert.Equal((reminder, real.Window), Assert.Single(told));
                await RealWindow.Until(() => told.Count > 1, "the calendar to let go of it");
                Assert.Equal((reminder, null), told[1]);

                // Wayland puts both in the middle, and a question must not be covered.
                dialog.Show(real.Window);
                RealWindow.Settle();
                InFront.Of(reminder, real.Window);
                Assert.Equal(2, told.Count);
                dialog.Close();
                real.Window.Activate();
                RealWindow.Settle();
                InFront.Of(reminder, real.Window);   // and with the question gone it does come forward
                Assert.Equal(3, told.Count);
                await RealWindow.Until(() => told.Count > 3, "the calendar to let go of it");

                // Wayland doesn't say that a window is minimized, only that it isn't active. Its child would go away with it.
                var impl = typeof(TopLevel).GetProperty("PlatformImpl", BindingFlags.Public | inside)!.GetValue(real.Window)!;
                ((Action)impl.GetType().GetProperty("Deactivated")!.GetValue(impl)!)();
                RealWindow.Settle();
                Assert.False(real.Window.IsActive);
                store.Add(third);
                Check();
                Assert.Equal(4, told.Count);

                // X11 keeps the reminder on top by itself.
                real.Window.Activate();
                RealWindow.Settle();
                App.OnWayland = false;
                InFront.Of(reminder, real.Window);
                Assert.Equal(4, told.Count);
            }
            finally
            {
                App.OnWayland = wayland;
                InFront.SetParent = tell;
                dialog.Close();
                foreach (var one in new[] { first, second, third }) store.Delete(one.Id);
                Check();
            }
        });

        /// <summary>A reminder can be looked at and left open, and then close by itself while something is being typed in the main window.</summary>
        [Fact]
        public Task AReminderThatClosesLeavesTheKeyboardWithTheText() => RealWindow.Run(async real =>
        {
            var editor = (AppointmentEditor)typeof(MainWindow).GetField("_appointments", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(real.Window)!;
            try
            {
                Assert.True(editor.NewAt(DateTime.Today.AddHours(9)));
                ((IAppointmentView)real.Window).FieldTitle = "Dentist";
                RealWindow.Settle();
                var title = Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(real.Window).OfType<TextBox>().First(box => box.Text == "Dentist");
                var reminder = new Killendar.Controls.RemindersWindow();
                bool closed = false;
                reminder.Closed += (_, _) => closed = true;
                reminder.ShowLockedCount(2);
                reminder.Show();
                reminder.Activate();
                RealWindow.Settle();
                real.Window.Activate();
                RealWindow.Settle();
                title.Focus();
                title.SelectAll();
                Assert.True(title.IsFocused);
                reminder.Close();
                await RealWindow.Until(() => closed, "the reminder to close");
                Assert.Equal((true, "Dentist"), (title.IsFocused, title.SelectedText));
            }
            finally { editor.Clear(); ((ISecurityHost)real.Window).CloseSidebar(); RealWindow.Settle(); }
        });

        /// <summary>Alt+Space opens the window menu, and Windows' letters pick from it.</summary>
        [Theory]
        [InlineData(PhysicalKey.X, WindowState.Maximized, WindowState.Normal)]
        [InlineData(PhysicalKey.R, WindowState.Normal, WindowState.Maximized)]
        [InlineData(PhysicalKey.N, WindowState.Minimized, WindowState.Normal)]
        public Task ALetterPicksFromTheWindowMenu(PhysicalKey letter, WindowState after, WindowState from) => RealWindow.Run(async real =>
        {
            var window = real.Window;
            ContextMenu? Card() => typeof(MainWindow).GetField("_sysMenu", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(window) as ContextMenu;
            void Press(PhysicalKey key, RawInputModifiers held = RawInputModifiers.None)
            {
                window.KeyPressQwerty(key, held);
                window.KeyReleaseQwerty(key, held);
                RealWindow.Settle();
            }
            window.WindowState = from;
            for (int i = 0; i < 6; i++) { RealWindow.Settle(); await Task.Delay(40); }
            try
            {
                Press(PhysicalKey.Space, RawInputModifiers.Alt);
                await RealWindow.Until(() => Card() is { IsOpen: true }, "the window menu");
                Press(letter);
                await RealWindow.Until(() => window.WindowState == after, $"{letter} to make the window {after}");
                Assert.False(Card()?.IsOpen == true);
            }
            finally
            {
                if (Card() is { IsOpen: true } open) open.Close();
                window.WindowState = WindowState.Normal;
                for (int i = 0; i < 6; i++) { RealWindow.Settle(); await Task.Delay(40); }
            }
        });

        /// <summary>After Size and Move in the window menu the arrow keys do it, as on Windows, with Ctrl by one pixel.
        /// Enter keeps it, and Esc puts the window back.</summary>
        [Fact]
        public Task TheArrowKeysSizeAndMoveTheWindow() => RealWindow.Run(async real =>
        {
            var window = real.Window;
            ContextMenu? Card() => typeof(MainWindow).GetField("_sysMenu", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(window) as ContextMenu;
            void Press(PhysicalKey key, RawInputModifiers held = RawInputModifiers.None)
            {
                window.KeyPressQwerty(key, held);
                window.KeyReleaseQwerty(key, held);
                RealWindow.Settle();
            }
            async Task Choose(string name)
            {
                Press(PhysicalKey.Space, RawInputModifiers.Alt);
                await RealWindow.Until(() => Card() is { IsOpen: true }, "the window menu");
                string words = LocaleManager.Loc(name);
                Card()!.GetVisualDescendants().OfType<Button>().Single(b => b.GetVisualDescendants().OfType<TextBlock>().Any(t => t.Text == words)).Focus();
                Press(PhysicalKey.Enter);
                await RealWindow.Until(() => Card()?.IsOpen != true, "the menu to close");
            }
            var (size, place) = (window.ClientSize, window.Position);
            try
            {
                await Choose("Str_Sys_Size");
                Press(PhysicalKey.ArrowRight);
                Press(PhysicalKey.ArrowDown);
                Press(PhysicalKey.ArrowDown, RawInputModifiers.Control);
                Assert.Equal(new Avalonia.Size(size.Width + 10, size.Height + 11), window.ClientSize);
                Press(PhysicalKey.Escape);
                Assert.Equal(size, window.ClientSize);

                await Choose("Str_Sys_Move");
                Press(PhysicalKey.ArrowLeft);
                Press(PhysicalKey.Enter);
                Press(PhysicalKey.ArrowLeft);   // the calendar has the keys again
                Assert.Equal(place.WithX(place.X - 10), window.Position);
            }
            finally
            {
                Press(PhysicalKey.Escape);
                (window.Width, window.Height, window.Position) = (size.Width, size.Height, place);
                RealWindow.Settle();
            }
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
