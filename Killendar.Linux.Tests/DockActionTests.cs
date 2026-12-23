using System.Reflection;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Killendar.Controls;
using Killendar.Features;
using Killendar.Services;
using Killendar.Shell;
using Xunit;
using PasswordBox = KillerFamily.Compat.PasswordBox;

namespace Killendar.Linux.Tests
{
    /// <summary>What the list on the dock icon does in each state Killendar can be in when it's picked.</summary>
    public sealed class DockActionTests
    {
        private const BindingFlags Inside = BindingFlags.Instance | BindingFlags.NonPublic;
        private const string New = "--new-appointment", Today = "--today", Search = "--search", Password = "dock list test";
        private static T Field<T>(MainWindow window, string name) => (T)typeof(MainWindow).GetField(name, Inside)!.GetValue(window)!;
        private static void Call(MainWindow window, string name, params object[] with) => typeof(MainWindow).GetMethod(name, Inside)!.Invoke(window, with);
        private static bool Composing(MainWindow window) => ((ISecurityHost)window).IsSidebarOpen && Field<AppointmentEditor>(window, "_appointments") is var editor
            && typeof(AppointmentEditor).GetField("_baseline", Inside)!.GetValue(editor) != null;

        /// <summary>Does something that waits on dialogs, and answers each one as it comes up. Gives the dialogs it saw.</summary>
        private static List<Avalonia.Controls.Window> Answering(MainWindow window, Action does, Action<Avalonia.Controls.Window, int> answer)
        {
            var seen = new List<Avalonia.Controls.Window>();
            var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(20) };
            timer.Tick += (_, _) =>
            {
                if (window.OwnedWindows.FirstOrDefault(d => d.IsVisible && !seen.Contains(d)) is not { } dialog) return;
                seen.Add(dialog);
                answer(dialog, seen.Count);
            };
            timer.Start();
            try { does(); RealWindow.Settle(); }
            finally { timer.Stop(); }
            return seen;
        }

        private static void Unlock(Avalonia.Controls.Window prompt, string password)
        {
            var dialog = Assert.IsType<PasswordDialog>(prompt);
            dialog.GetVisualDescendants().OfType<PasswordBox>().First(b => b.Name == "PwBox").Password = password;
            dialog.GetVisualDescendants().OfType<Button>().First(b => b.Name == "OkButton").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        }

        private static void Tidy(MainWindow window)
        {
            Field<AppointmentEditor>(window, "_appointments").Clear();
            ((ISecurityHost)window).CloseSidebar();
            if (!window.IsVisible) window.ShowFromTray();
            RealWindow.Settle();
        }

        /// <summary>Runs a test on a calendar with a password, locked.</summary>
        private static Task Locked(Action<MainWindow, SecurityController> test) => RealWindow.Run(real =>
        {
            var store = Field<EventStore>(real.Window, "_store");
            var security = Field<SecurityController>(real.Window, "_security");
            store.SetPassword(Password);
            try
            {
                Assert.True(store.HasPassword);
                Assert.True(security.Lock());
                Field<AppointmentEditor>(real.Window, "_appointments").Clear();
                test(real.Window, security);
            }
            finally
            {
                if (security.IsLocked) Answering(real.Window, () => Call(real.Window, "AskToUnlock"), (d, _) => Unlock(d, Password));
                store.SetPassword(null);
                security.ForgetPassword();
                Tidy(real.Window);
            }
        });

        [Fact]
        public Task ANewAppointmentOpensWithTheWindowOpenOrInTheTray() => RealWindow.Run(real =>
        {
            foreach (bool hidden in new[] { false, true })
            {
                if (hidden) real.Window.Hide();
                Assert.False(Composing(real.Window));
                real.Window.RunDockAction(New);
                RealWindow.Settle();
                Assert.True(real.Window.IsVisible);
                Assert.True(Composing(real.Window));
                Tidy(real.Window);
            }
        });

        [Fact]
        public Task TodayBringsTheCalendarBack() => RealWindow.Run(real =>
        {
            var calendar = Field<CalendarController>(real.Window, "_calendar");
            var label = real.Named<TextBlock>("PeriodLabel");
            string today = label.Text!;
            calendar.GoTo(DateTime.Today.AddYears(2));
            Assert.NotEqual(today, label.Text);
            real.Window.RunDockAction(Today);
            Assert.Equal(today, label.Text);
        });

        [Fact]
        public Task SearchOpensItsWindow() => RealWindow.Run(real =>
        {
            var seen = Answering(real.Window, () => real.Window.RunDockAction(Search), (d, _) => d.Close());
            Assert.IsType<SearchDialog>(Assert.Single(seen));
        });

        [Fact]
        public Task OneFromAStartWaitsForTheCalendar() => RealWindow.Run(real =>
        {
            typeof(MainWindow).GetField("_started", Inside)!.SetValue(real.Window, false);
            real.Window.RunDockAction(New);
            Assert.False(Composing(real.Window));
            real.Window.AfterStartup!();
            Assert.True(Composing(real.Window));
            Tidy(real.Window);
        });

        [Fact]
        public Task ALockedCalendarAsksForItsPasswordFirst() => Locked((window, security) =>
        {
            bool early = false;
            var seen = Answering(window, () => window.RunDockAction(New), (d, _) => { early = Composing(window); Unlock(d, Password); });
            Assert.IsType<PasswordDialog>(Assert.Single(seen));
            Assert.False(early);
            Assert.False(security.IsLocked);
            Assert.True(Composing(window));
        });

        [Fact]
        public Task ALockedCalendarInTheTrayAsksToo() => Locked((window, security) =>
        {
            window.Hide();
            Assert.IsType<PasswordDialog>(Assert.Single(Answering(window, () => window.RunDockAction(New), (d, _) => Unlock(d, Password))));
            Assert.False(security.IsLocked);
            Assert.True(Composing(window));
        });

        /// <summary>The window is open on a canceled prompt. Picking an action asks again, and canceling that one forgets the action.</summary>
        [Fact]
        public Task ACanceledPasswordForgetsTheAction() => Locked((window, security) =>
        {
            Assert.Single(Answering(window, () => Call(window, "AskToUnlock"), (d, _) => d.Close()));
            Assert.True(security.IsLocked);
            Assert.IsType<PasswordDialog>(Assert.Single(Answering(window, () => window.RunDockAction(New), (d, _) => d.Close())));
            Assert.True(security.IsLocked);
            Answering(window, () => Call(window, "AskToUnlock"), (d, _) => Unlock(d, Password));
            Assert.False(security.IsLocked);
            Assert.False(Composing(window));
        });

        /// <summary>Picked while the password is already being asked for.</summary>
        [Fact]
        public Task OneMoreWhileThePasswordIsAskedForRunsAfterIt() => Locked((window, security) =>
        {
            var seen = Answering(window, () => Call(window, "AskToUnlock"), (d, _) => { window.RunDockAction(New); Assert.False(Composing(window)); Unlock(d, Password); });
            Assert.Single(seen);
            Assert.True(Composing(window));
        });

        [Fact]
        public Task AnotherDialogIsAnsweredFirstAndTheActionIsForgotten() => RealWindow.Run(real =>
        {
            bool under = true;
            var seen = Answering(real.Window, () => real.Window.RunDockAction(Search), (d, _) => { real.Window.RunDockAction(New); under = Composing(real.Window); d.Close(); });
            Assert.Single(seen);
            Assert.False(under);
            Assert.False(Composing(real.Window));
        });

        [Fact]
        public Task AnOpenCardStepsAside() => RealWindow.Run(async real =>
        {
            foreach (string name in new[] { "AboutOverlay", "ShortcutsOverlay", "WhatsNewOverlay" })
            {
                var card = real.Named<Grid>(name);
                Call(real.Window, "FadeOverlayIn", card);
                await RealWindow.Until(() => card.IsVisible && card.Opacity == 1, name);
                real.Window.RunDockAction(New);
                await RealWindow.Until(() => !card.IsVisible, name + " to go");
                Assert.True(Composing(real.Window));
                Tidy(real.Window);
            }
        });

        [Fact]
        public Task ADraftIsAskedAbout() => RealWindow.Run(real =>
        {
            var editor = Field<AppointmentEditor>(real.Window, "_appointments");
            real.Window.RunDockAction(New);
            ((IAppointmentView)real.Window).FieldTitle = "Not saved yet";
            Assert.True(editor.HasUnsavedChanges);
            Assert.IsType<ConfirmDialog>(Assert.Single(Answering(real.Window, () => real.Window.RunDockAction(New), (d, _) => d.Close())));
            Assert.Equal("Not saved yet", ((IAppointmentView)real.Window).FieldTitle);
            Tidy(real.Window);
        });
    }
}
