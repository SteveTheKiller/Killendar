using System.Reflection;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using Killendar.Controls;
using Killendar.Services;
using Killendar.Shell;
using Xunit;

namespace Killendar.Linux.Tests
{
    /// <summary>Autohide rail: a closed panel's icons leave the window, and come back over the calendar at that edge.</summary>
    public sealed class RailAutohideTests
    {
        private const string Setting = "SidebarRailAutohide";

        [Theory]
        [InlineData("Left", 1.0)]
        [InlineData("Right", 1.0)]
        [InlineData("Left", 1.25)]
        [InlineData("Right", 1.25)]
        public Task AFoldedRailLeavesAndComesBackWithoutMovingTheCalendar(string side, double scale) => On(side, scale, true, async (real, window) =>
        {
            Assert.False(Shown(window), "the rail is there at the start");
            var folded = Place(window, "ContentPane");
            // Both sides of the calendar are window edges now, with the same gap.
            Assert.Equal(folded.Left, window.Width - folded.Right, 1.5);

            var edge = new Point(side == "Left" ? 2 : window.Width - 2, folded.Center.Y);
            window.MouseMove(new(edge.X, edge.Y + 1)); window.MouseMove(edge);
            await Wait(900);
            Assert.True(Shown(window), "resting at the edge didn't bring the rail");
            var rail = Place(window, "RailHost");
            Assert.Equal(32 * scale, rail.Width, 1.0);
            Assert.Equal(side == "Left" ? 0 : window.Width, side == "Left" ? rail.Left : rail.Right, 1.5);
            Assert.Equal(folded, Place(window, "ContentPane"));

            window.MouseMove(new(window.Width / 2, window.Height / 2));
            await Wait(1200);
            Assert.False(Shown(window), "the rail stayed after the mouse left");
            Assert.Equal(folded, Place(window, "ContentPane"));

            Click(window); await Wait(900);
            Assert.True(Shown(window), "an open panel has its rail beside it");
            var panel = Place(window, "AppointmentSidebar"); rail = Place(window, "RailHost");
            Assert.Equal(side == "Left" ? panel.Right : panel.Left, side == "Left" ? rail.Left : rail.Right, 1.0);

            Click(window); await Wait(1800);
            Assert.False(Shown(window), "the rail stayed after the panel closed");
            Assert.Equal(folded.Left, Place(window, "ContentPane").Left, 1.0);
        });

        [Fact]
        public Task ClosingThePanelWithTheKeyboardLetsTheRailGo() => On("Left", 1, true, async (real, window) =>
        {
            Click(window); await Wait(900);
            window.KeyPress(Key.B, RawInputModifiers.None, PhysicalKey.B, "b"); await Wait(100);
            Call(window, "CloseSidebar"); await Wait(1800);
            Assert.False(Shown(window));
        });

        [Fact]
        public Task EscapeClosesThePanelAndTheRailGoesToo() => On("Left", 1, true, async (real, window) =>
        {
            Click(window); await Wait(900);
            window.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null); window.KeyRelease(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null); await Wait(1800);
            Assert.Equal("0", Settings.Get("AppointmentSidebarOpen"));
            Assert.False(Shown(window), "the rail stayed over the calendar");
            window.KeyPress(Key.F9, RawInputModifiers.None, PhysicalKey.F9, null); window.KeyRelease(Key.F9, RawInputModifiers.None, PhysicalKey.F9, null); await Wait(900);
            Assert.Equal("1", Settings.Get("AppointmentSidebarOpen"));   // the shortcuts still work
        });

        [Fact]
        public Task TheCardTurnsItOnAndOffAndTheOtherSideKeepsIt() => On("Left", 1, false, async (real, window) =>
        {
            Assert.True(Shown(window), "it is off until somebody turns it on");
            var usual = Place(window, "ContentPane");

            await Pick(window, 2); await Wait(1500);
            Assert.Equal("1", Settings.Get(Setting));
            Assert.False(Shown(window));
            Assert.Equal(28, usual.Left - Place(window, "ContentPane").Left, 1.0);   // 32 for the rail, less the 4 beside the window's edge

            await Pick(window, 1); await Wait(1500);
            Assert.Equal("Right", Settings.Get("SidebarSide"));
            Assert.False(Shown(window));
            await Pick(window, 0); await Wait(1500);

            // 98SE has no room beside the calendar, and the other themes get theirs back.
            double Gap() => Place(window, "ContentPane").Left - Place(window, "ScaleHost").Left;
            Assert.Equal(4, Gap(), 0.5);
            ThemeManager.Apply(Theme.SE98); await Wait(300);
            Assert.Equal(0, Gap(), 0.5);
            ThemeManager.Apply(Theme.Dark); await Wait(300);
            Assert.Equal(4, Gap(), 0.5);

            await Pick(window, 2); await Wait(500);
            Assert.Equal("0", Settings.Get(Setting));
            Assert.True(Shown(window));
            Assert.Equal(usual, Place(window, "ContentPane"));
        });

        [Fact]
        public Task ASecondRightClickOnTheRailClosesItsCard() => On("Left", 1, false, async (real, window) =>
        {
            var rail = Place(window, "RailHost");
            var at = new Point(rail.Center.X, rail.Top + 120);   // the empty stretch above the icons
            var open = new System.Collections.Generic.List<bool>();
            for (int click = 0; click < 3; click++)
            {
                window.MouseMove(at); window.MouseDown(at, MouseButton.Right); window.MouseUp(at, MouseButton.Right);
                await Wait(400);
                open.Add(KillerFamily.Compat.ContextMenu.OpenNow.Count > 0);
            }
            KillerFamily.Compat.ContextMenu.CloseOn(window); await Wait(200);
            Assert.Equal(new[] { true, false, true }, open);
        });

        [Theory]
        [InlineData("Left", 1.0)]
        [InlineData("Right", 1.25)]
        public Task TheFreePartOfTheRailOpensAndClosesThePanel(string side, double scale) => On(side, scale, false, async (real, window) =>
        {
            async Task Press(string near, double below)
            {
                var from = Place(window, near);
                var at = new Point(Place(window, "RailHost").Center.X, from.Top + below * scale);
                window.MouseMove(at); window.MouseDown(at, MouseButton.Left); window.MouseUp(at, MouseButton.Left);
                await Wait(900);
            }
            await Press("SidebarToggleBtn", 90);
            Assert.Equal("1", Settings.Get("AppointmentSidebarOpen"));
            await Press("RailStack", -4);
            Assert.Equal("1", Settings.Get("AppointmentSidebarOpen"));   // right above the first icon
            await Press("RailStack", -14);
            Assert.Equal("0", Settings.Get("AppointmentSidebarOpen"));
            await Press("SidebarToggleBtn", 14);
            Assert.Equal("1", Settings.Get("AppointmentSidebarOpen"));   // the chevron itself, once
        });

        [Fact]
        public Task AClickOnTheCalendarDoesNotOpenThePanelBecauseTheRailSlidUnderIt() => On("Left", 1, true, async (real, window) =>
        {
            var at = new Point(3, Place(window, "ContentPane").Top + 120);
            window.MouseMove(new(at.X, at.Y + 1)); window.MouseMove(at);
            for (int i = 0; i < 100 && !Shown(window); i++) await Wait(15);
            Assert.True(Shown(window));
            window.MouseDown(at, MouseButton.Left); window.MouseUp(at, MouseButton.Left); await Wait(300);
            Assert.Equal("0", Settings.Get("AppointmentSidebarOpen"));
            at = new(16, at.Y);
            window.MouseMove(at); window.MouseDown(at, MouseButton.Left); window.MouseUp(at, MouseButton.Left); await Wait(900);
            Assert.Equal("1", Settings.Get("AppointmentSidebarOpen"));
        });

        /// <summary>Only pictures: the rail at rest, under the pointer and pressed.</summary>
        [Theory]
        [InlineData(1.0)]
        [InlineData(1.25)]
        [InlineData(1.5)]
        public Task TheRailLightsUpInEveryTheme(double scale) => On("Left", scale, false, async (real, window) =>
        {
            foreach (Theme theme in Enum.GetValues<Theme>())
            {
                window.MouseMove(new(window.Width / 2, window.Height / 2));
                ThemeManager.Apply(theme); await Wait(300);
                RealWindow.Shoot(window, $"railbtn-{theme}-{scale * 100:0}-rest");
                var chevron = Place(window, "SidebarToggleBtn");
                var at = new Point(chevron.Center.X, chevron.Bottom + 60);
                window.MouseMove(at); await Wait(150);
                RealWindow.Shoot(window, $"railbtn-{theme}-{scale * 100:0}-hover");
                window.MouseDown(at, MouseButton.Left); await Wait(100);
                RealWindow.Shoot(window, $"railbtn-{theme}-{scale * 100:0}-pressed");
                at = new(window.Width / 2, window.Height / 2);
                window.MouseMove(at); window.MouseUp(at, MouseButton.Left); await Wait(50);
            }
            Assert.Equal("0", Settings.Get("AppointmentSidebarOpen"));
        });

        /// <summary>Only pictures, for somebody to look at.</summary>
        [Theory]
        [InlineData("Dark", "Left", 1.0)]
        [InlineData("Light", "Right", 1.0)]
        [InlineData("SE98", "Left", 1.0)]
        [InlineData("TrashPolka", "Left", 1.0)]
        [InlineData("TrashPolka", "Left", 1.25)]
        [InlineData("Dark", "Left", 1.5)]
        public Task ItIsDrawnInTheThemesOwnSurface(string theme, string side, double scale) => On(side, scale, true, async (real, window) =>
        {
            ThemeManager.Apply((Theme)Enum.Parse(typeof(Theme), theme)); await Wait(400);
            RealWindow.Shoot(window, $"rail-{theme}-{side}-{scale * 100:0}-away");
            var edge = new Point(side == "Left" ? 2 : window.Width - 2, window.Height / 2);
            window.MouseMove(new(edge.X, edge.Y + 1)); window.MouseMove(edge);
            await Wait(900);
            RealWindow.Shoot(window, $"rail-{theme}-{side}-{scale * 100:0}-out");
            Assert.True(Shown(window));
            var menu = Card(window); menu.PlacementTarget = window; menu.IsOpen = true; await Wait(400);
            RealWindow.Shoot(TopLevel.GetTopLevel(menu) ?? window, $"rail-{theme}-{side}-{scale * 100:0}-card");
            menu.IsOpen = false; await Wait(100);
        });

        private static Task On(string side, double scale, bool autohide, Func<RealWindow, MainWindow, Task> test) => RealWindow.Run(async real =>
        {
            var before = ThemeManager.Current;
            string? size = ThemeManager.GetSetting("AppScale"), open = Settings.Get("AppointmentSidebarOpen");
            Settings.Set("WindowPlacement", "10,20,1100,760,0"); Settings.Set("AppointmentSidebarOpen", "0");
            Settings.Set("SidebarSide", side); Settings.Set(Setting, autohide ? "1" : "0");
            ThemeManager.SetSetting("AppScale", scale.ToString(System.Globalization.CultureInfo.InvariantCulture));
            ThemeManager.Apply(Theme.Dark);
            var window = new MainWindow();
            try
            {
                window.Show(); window.MouseMove(new(window.Width / 2, window.Height / 2));
                await Wait(900);
                await test(real, window);
            }
            finally
            {
                window.Close(); await Wait(200);
                Settings.Set("SidebarSide", "Left"); Settings.Set(Setting, "0"); Settings.Set("AppointmentSidebarOpen", open ?? "0");
                ThemeManager.SetSetting("AppScale", size ?? "1");
                ThemeManager.Apply(before);
                FlyoutPlacement.UsePane(real.Named<Border>("ContentPane"), SidebarSide.Left);
                await Wait(100);
            }
        });

        private static async Task Wait(int ms)
        {
            for (var wait = System.Diagnostics.Stopwatch.StartNew(); wait.ElapsedMilliseconds < ms; await Task.Delay(15)) RealWindow.Settle();
        }

        private static Control Named(Window window, string name) => window.GetVisualDescendants().OfType<Control>().First(c => c.Name == name);
        private static Rect Place(Window window, string name)
        {
            var control = Named(window, name);
            return new Rect(control.Bounds.Size).TransformToAABB(control.TransformToVisual(window)!.Value);
        }
        private static bool Shown(Window window) => Named(window, "RailHost").GetSelfAndVisualAncestors().All(v => v.IsVisible && v.Opacity > 0);
        private static void Click(Window window) => Named(window, "SidebarToggleBtn").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        private static object? Call(MainWindow window, string method)
            => typeof(MainWindow).GetMethod(method, BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(window, null);
        private static KillerFamily.Compat.ContextMenu Card(MainWindow window) => (KillerFamily.Compat.ContextMenu)Call(window, "BuildSidebarDockMenu")!;

        /// <summary>Picks a tile of the sidebar's card: 0 Left, 1 Right, 2 Autohide rail.</summary>
        private static async Task Pick(MainWindow window, int tile)
        {
            string name = LocaleManager.Loc(new[] { "Str_Sidebar_Left", "Str_Sidebar_Right", "Str_Sidebar_AutohideRail" }[tile]);
            var menu = Card(window);
            menu.PlacementTarget = window; menu.IsOpen = true; await Wait(400);
            var top = TopLevel.GetTopLevel(menu) ?? window;
            top.GetVisualDescendants().OfType<Button>().First(b => Avalonia.Automation.AutomationProperties.GetName(b) == name).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Wait(200);
        }
    }
}
