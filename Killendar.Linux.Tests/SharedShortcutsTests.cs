using System.Reflection;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Killendar.Services;
using Killendar.Shell;
using Xunit;

namespace Killendar.Linux.Tests
{
    /// <summary>The shortcuts every Killer app shares, pressed in the real window.</summary>
    public sealed class SharedShortcutsTests
    {
        private const BindingFlags Inside = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
        private const RawInputModifiers AltShift = RawInputModifiers.Alt | RawInputModifiers.Shift, CtrlShift = RawInputModifiers.Control | RawInputModifiers.Shift;

        private static void Press(RealWindow real, PhysicalKey key, RawInputModifiers held)
        {
            real.Window.KeyPressQwerty(key, held);
            real.Window.KeyReleaseQwerty(key, held);
            RealWindow.Settle();
        }

        private static T Field<T>(RealWindow real, string name) => (T)typeof(MainWindow).GetField(name, Inside)!.GetValue(real.Window)!;

        [Theory]
        [InlineData(PhysicalKey.K, "ThemeMenu")]
        [InlineData(PhysicalKey.J, "LangMenu")]
        public Task AltShiftOpensTheMenu(PhysicalKey key, string name) => RealWindow.Run(async real =>
        {
            var menu = Field<ContextMenu>(real, name);
            try
            {
                Press(real, key, AltShift);
                await RealWindow.Until(() => menu.IsOpen, name);
            }
            finally { menu.Close(); RealWindow.Settle(); }
        });

        [Fact]
        public Task ShiftF12OpensTheReleaseNotesAndNotAbout() => RealWindow.Run(real =>
        {
            int opened = 0;
            var field = typeof(MainWindow).GetField("_openReleaseNotes", Inside)!;
            field.SetValue(real.Window, (Action)(() => opened++));
            try
            {
                Press(real, PhysicalKey.F12, RawInputModifiers.Shift);
                Assert.Equal(1, opened);
                Assert.False(real.Named<Control>("AboutOverlay").IsVisible);
            }
            finally { field.SetValue(real.Window, null); }
        });

        [Fact]
        public Task CtrlQQuits() => RealWindow.Run(real =>
        {
            int asked = 0;
            var field = typeof(MainWindow).GetField("_quit", Inside)!;
            field.SetValue(real.Window, (Action)(() => asked++));
            try
            {
                Press(real, PhysicalKey.Q, RawInputModifiers.Control);
                Assert.Equal(1, asked);
            }
            finally { field.SetValue(real.Window, null); }
        });

        [Fact]
        public Task CtrlShiftZDoesAgainWhatCtrlZTookBack() => RealWindow.Run(real =>
        {
            var store = Field<EventStore>(real, "_store");
            var one = new Killendar.Models.CalendarEvent { Title = "Shared keys", Start = DateTime.Today.AddHours(9), End = DateTime.Today.AddHours(10) };
            bool Has() => store.Events.Any(e => e.Title == "Shared keys");
            store.Add(one);
            try
            {
                real.Window.Focus();
                Press(real, PhysicalKey.Z, RawInputModifiers.Control);
                Assert.False(Has());
                Press(real, PhysicalKey.Z, CtrlShift);
                Assert.True(Has());
            }
            finally { if (store.Events.FirstOrDefault(e => e.Title == "Shared keys") is { } left) store.Delete(left.Id); RealWindow.Settle(); }
        });

        [Fact]
        public Task AltShiftYOpensTheSyncWindow() => RealWindow.Run(async real =>
        {
            Killendar.Controls.SyncDialog? shown = null;
            DispatcherTimer.RunOnce(() =>
            {
                shown = real.Window.OwnedWindows.OfType<Killendar.Controls.SyncDialog>().FirstOrDefault();
                shown?.Close();
            }, TimeSpan.FromSeconds(1));
            Press(real, PhysicalKey.Y, AltShift);
            await RealWindow.Until(() => shown != null, "the sync window");
        });

        /// <summary>The demo calendar has no password, and the status bar says so. Ctrl+L does the same.</summary>
        [Fact]
        public Task CtrlShiftUIsLockToo() => RealWindow.Run(real =>
        {
            var status = real.Named<TextBlock>("StatusText");
            var said = new List<string?>();
            foreach (var (key, held) in new[] { (PhysicalKey.L, RawInputModifiers.Control), (PhysicalKey.U, CtrlShift) })
            {
                status.Text = "";
                Press(real, key, held);
                said.Add(status.Text);
            }
            Assert.NotEqual("", said[0]);
            Assert.Equal(said[0], said[1]);
        });
    }
}
