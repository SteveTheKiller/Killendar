using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.VisualTree;
using Killendar.Controls;
using Killendar.Services;
using Killendar.Shell;
using Xunit;

namespace Killendar.Linux.Tests
{
    /// <summary>The icon rail's three sizes, picked on its right-click menu: the window follows at once, and the panel keeps its
    /// width.</summary>
    public sealed class RailSizeTests
    {
        [Theory]
        [InlineData("Left", 1.0)]
        [InlineData("Right", 1.25)]
        public Task EverySizeFitsBesideAnOpenPanelThatKeepsItsWidth(string side, double scale) => On(side, scale, open: true, autohide: false, async window =>
        {
            double panel = Place(window, "AppointmentSidebar").Width, all = window.Width;
            // Small is 4 larger than in 98SE, because a Killer icon needs 20 for itself.
            foreach (var (size, rail, button) in new[] { (RailSize.Small, 28, 24),(RailSize.Large, 40, 36), (RailSize.Medium, 32, 28) })
            {
                RailSizes.Choose(size);
                await Wait(200);
                Assert.Equal(rail * scale, Place(window, "RailHost").Width, 1.0);
                Assert.Equal(button * scale, Place(window, "ThemeButton").Width, 1.0);
                Assert.Equal(panel, Place(window, "AppointmentSidebar").Width, 1.0);
                Assert.Equal(all, window.Width);
                Assert.Equal(size.ToString(), Settings.Get("RailSize"));
            }
        });

        [Theory]
        [InlineData(1.0)]
        [InlineData(1.25)]
        public Task TheLargestRailFitsTheLowestWindow(double scale) => On("Left", scale, open: false, autohide: false, async window =>
        {
            RailSizes.Choose(RailSize.Large);
            window.Height = window.MinHeight;
            await Wait(300);
            Assert.True(Place(window, "RailStack").Top >= Place(window, "SidebarToggleBtn").Bottom, $"the icons start at {Place(window, "RailStack").Top}, and the chevron ends at {Place(window, "SidebarToggleBtn").Bottom}");
        });

        [Theory]
        [InlineData("Left")]
        [InlineData("Right")]
        public Task ARailThatIsOutTakesTheNewSizeAndStillLeaves(string side) => On(side, 1, open: false, autohide: true, async window =>
        {
            var calendar = Place(window, "ContentPane");
            var edge = new Point(side == "Left" ? 2 : window.Width - 2, calendar.Center.Y);
            window.MouseMove(new(edge.X, edge.Y + 1)); window.MouseMove(edge);
            await Wait(900);
            RailSizes.Choose(RailSize.Large);
            await Wait(400);
            var rail = Place(window, "RailHost");
            Assert.Equal(40, rail.Width, 1.0);
            Assert.Equal(side == "Left" ? 0 : window.Width, side == "Left" ? rail.Left : rail.Right, 1.5);
            Assert.Equal(calendar, Place(window, "ContentPane"));
            window.MouseMove(new(window.Width / 2, window.Height / 2));
            await Wait(1200);
            Assert.Equal(0.0, Find(window, "RailHost").Opacity);
        });

        /// <summary>Alt+Shift+Plus, Minus and 0, on the main keys and the number pad, also while somebody types.</summary>
        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public Task TheKeysChooseTheSize(bool typing) => On("Left", 1, open: true, autohide: false, async window =>
        {
            if (typing) Find(window, "FieldTitle").Focus();
            await Wait(100);
            foreach (var (key, physical, size) in new[]
            {
                (Key.OemPlus, PhysicalKey.Equal, RailSize.Large), (Key.OemPlus, PhysicalKey.Equal, RailSize.Large), (Key.OemMinus, PhysicalKey.Minus, RailSize.Medium),
                (Key.OemMinus, PhysicalKey.Minus, RailSize.Small), (Key.D0, PhysicalKey.Digit0, RailSize.Medium), (Key.Add, PhysicalKey.NumPadAdd, RailSize.Large),
                (Key.Insert, PhysicalKey.NumPad0, RailSize.Medium), (Key.Subtract, PhysicalKey.NumPadSubtract, RailSize.Small), (Key.NumPad0, PhysicalKey.NumPad0, RailSize.Medium),
            })
            {
                window.KeyPress(key, RawInputModifiers.Alt | RawInputModifiers.Shift, physical, null);
                window.KeyRelease(key, RawInputModifiers.Alt | RawInputModifiers.Shift, physical, null);
                await Wait(50);
                Assert.Equal((key, size), (key, RailSizes.Current));
            }
            window.KeyPress(Key.OemPlus, RawInputModifiers.Control | RawInputModifiers.Shift, PhysicalKey.Equal, null);
            await Wait(50);
            Assert.Equal(RailSize.Medium, RailSizes.Current);
            Assert.Equal("Alt+Shift+Plus / Minus / 0", MainWindow.ShortcutKeys("Str_KS_RailSize"));
        });

        private static Control Find(MainWindow window, string name) => window.GetVisualDescendants().OfType<Control>().First(c => c.Name == name);

        private static Rect Place(MainWindow window, string name)
        {
            var control = Find(window, name);
            return new Rect(control.Bounds.Size).TransformToAABB(control.TransformToVisual(window)!.Value);
        }

        private static async Task Wait(int ms)
        {
            for (var wait = System.Diagnostics.Stopwatch.StartNew(); wait.ElapsedMilliseconds < ms; await Task.Delay(15)) RealWindow.Settle();
        }

        private static Task On(string side, double scale, bool open, bool autohide, Func<MainWindow, Task> test) => RealWindow.Run(async real =>
        {
            var before = ThemeManager.Current;
            string? appSize = ThemeManager.GetSetting("AppScale"), wasOpen = Settings.Get("AppointmentSidebarOpen");
            Settings.Set("WindowPlacement", "10,20,1300,900,0"); Settings.Set("AppointmentSidebarOpen", open ? "1" : "0");
            Settings.Set("SidebarSide", side); Settings.Set("SidebarRailAutohide", autohide ? "1" : "0");
            ThemeManager.SetSetting("AppScale", scale.ToString(System.Globalization.CultureInfo.InvariantCulture));
            ThemeManager.Apply(Theme.Dark);
            var window = new MainWindow();
            try
            {
                window.Show(); window.MouseMove(new(window.Width / 2, window.Height / 2));
                await Wait(900);
                await test(window);
            }
            finally
            {
                window.Close(); await Wait(200);
                // The app ends with its window. Here the calendar's file stays open, and a later test couldn't give it a password.
                ((EventStore)typeof(MainWindow).GetField("_store", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.GetValue(window)!).Close();
                RailSizes.Choose(RailSize.Medium);
                Settings.Set("SidebarSide", "Left"); Settings.Set("SidebarRailAutohide", "0"); Settings.Set("AppointmentSidebarOpen", wasOpen ?? "0");
                ThemeManager.SetSetting("AppScale", appSize ?? "1");
                ThemeManager.Apply(before);
                FlyoutPlacement.UsePane(real.Named<Border>("ContentPane"), SidebarSide.Left);
                await Wait(100);
            }
        });
    }
}
