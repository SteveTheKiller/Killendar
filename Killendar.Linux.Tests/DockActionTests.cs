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

        /// <summary>Picks an action, and waits until it ran or was forgotten: a window without the keyboard gets a moment to have it first.</summary>
        private static void Pick(MainWindow window, string action)
        {
            window.RunDockAction(action);
            bool Waits() => Field<string?>(window, "_dockAction") != null;
            WhileSo(Waits);
            Assert.False(Waits(), action + " never ran");
            RealWindow.Settle();
        }

        /// <summary>Lets the window work while something is so. Timers fire only while the dispatcher runs, as it does under a dialog.</summary>
        private static void WhileSo(Func<bool> so)
        {
            if (!so()) return;
            var frame = new DispatcherFrame();
            var clock = System.Diagnostics.Stopwatch.StartNew();
            var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(20) };
            timer.Tick += (_, _) => { if (!so() || clock.Elapsed > TimeSpan.FromSeconds(10)) { timer.Stop(); frame.Continue = false; } };
            timer.Start();
            Dispatcher.UIThread.PushFrame(frame);
        }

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
            try
            {
                does();
                // A minimized window takes a moment to come back, and the password prompt a moment more.
                WhileSo(() => window.WindowState == WindowState.Minimized || Field<DispatcherTimer?>(window, "_unlockSoon") is { IsEnabled: true });
                RealWindow.Settle();
            }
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
        private static Task Locked(Action<MainWindow, SecurityController> test, bool draft = false) =>
            Locked((window, security) => { test(window, security); return Task.CompletedTask; }, draft);

        private static Task Locked(Func<MainWindow, SecurityController, Task> test, bool draft = false) => RealWindow.Run(async real =>
        {
            var store = Field<EventStore>(real.Window, "_store");
            var security = Field<SecurityController>(real.Window, "_security");
            store.SetPassword(Password);
            try
            {
                Assert.True(store.HasPassword);
                if (draft)
                {
                    Assert.True(Field<AppointmentEditor>(real.Window, "_appointments").NewAt(DateTime.Today.AddHours(9)));
                    ((IAppointmentView)real.Window).FieldTitle = "Not saved yet";
                }
                Assert.True(security.Lock());
                if (!draft) Field<AppointmentEditor>(real.Window, "_appointments").Clear();
                await test(real.Window, security);
            }
            finally
            {
                if (security.IsLocked) Answering(real.Window, () => Call(real.Window, "AskToUnlock"), (d, _) => Unlock(d, Password));
                store.SetPassword(null);
                security.ForgetPassword();
                Tidy(real.Window);
            }
        });

        /// <summary>A file opened while the first password is still asked for has no calendar to go to yet. It was dropped.</summary>
        [Theory]
        [InlineData(".ics")]
        [InlineData(".kcal")]
        public Task AFileOpenedBeforeTheCalendarWaitsForIt(string kind) => RealWindow.Run(real =>
        {
            var store = Field<EventStore>(real.Window, "_store");
            string calendar = store.FilePath, file = Path.ChangeExtension(calendar, kind);
            store.Close();
            try
            {
                App.PendingOpenFile = file;
                real.Window.HandlePendingOpenFile();
                Assert.Equal(file, App.PendingOpenFile);
            }
            finally { App.PendingOpenFile = null; store.Open(calendar); }
        });

        [Fact]
        public Task ANewAppointmentOpensWithTheWindowOpenOrInTheTray() => RealWindow.Run(real =>
        {
            foreach (bool hidden in new[] { false, true })
            {
                if (hidden) real.Window.Hide();
                Assert.False(Composing(real.Window));
                Pick(real.Window, New);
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
            Pick(real.Window, Today);
            Assert.Equal(today, label.Text);
        });

        [Fact]
        public Task SearchOpensItsWindow() => RealWindow.Run(real =>
        {
            var seen = Answering(real.Window, () => Pick(real.Window, Search), (d, _) => d.Close());
            Assert.IsType<SearchDialog>(Assert.Single(seen));
        });

        /// <summary>On Wayland a window that comes back gets the keyboard a moment later. A dialog opened before that lost it to the window
        /// behind it, and typing went nowhere.</summary>
        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public Task ADialogWaitsForTheWindowToHaveTheKeyboard(bool arrives) => RealWindow.Run(async real =>
        {
            var impl = typeof(TopLevel).GetProperty("PlatformImpl", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)!.GetValue(real.Window)!;
            var activated = impl.GetType().GetProperty("Activated")!;
            var tell = (Action)activated.GetValue(impl)!;
            var seen = new List<Avalonia.Controls.Window>();
            var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(20) };
            timer.Tick += (_, _) => { foreach (var d in real.Window.OwnedWindows.Where(d => d.IsVisible && !seen.Contains(d)).ToList()) { seen.Add(d); d.Close(); } };
            real.Window.Hide();
            activated.SetValue(impl, null);
            timer.Start();
            try
            {
                real.Window.RunDockAction(Search);
                RealWindow.Settle();
                Assert.True(real.Window.IsVisible);
                Assert.Empty(seen);
                if (arrives) tell();
                // On X11 the window's place comes just after the keyboard, and a dialog opened before that is centered on the wrong one.
                Assert.Empty(seen);
                await RealWindow.Until(() => seen.Count > 0, "Search");   // a desktop can also refuse the keyboard, and then it still opens
                Assert.IsType<SearchDialog>(Assert.Single(seen));
            }
            finally { timer.Stop(); activated.SetValue(impl, tell); Tidy(real.Window); }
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
            var seen = Answering(window, () => Pick(window, New), (d, _) => { early = Composing(window); Unlock(d, Password); });
            Assert.IsType<PasswordDialog>(Assert.Single(seen));
            Assert.False(early);
            Assert.False(security.IsLocked);
            Assert.True(Composing(window));
        });

        [Fact]
        public Task ALockedCalendarInTheTrayAsksToo() => Locked((window, security) =>
        {
            window.Hide();
            Assert.IsType<PasswordDialog>(Assert.Single(Answering(window, () => Pick(window, New), (d, _) => Unlock(d, Password))));
            Assert.False(security.IsLocked);
            Assert.True(Composing(window));
        });

        /// <summary>Closes the prompts that come up on their own while something runs, and counts them.</summary>
        private static async Task<int> Prompts(MainWindow window, Func<Func<int>, Task> does)
        {
            var prompts = new HashSet<PasswordDialog>();   // one that's fading out is still there on the next tick
            var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(20) };
            timer.Tick += (_, _) => { foreach (var d in window.OwnedWindows.Where(d => d.IsVisible).OfType<PasswordDialog>().ToList()) if (prompts.Add(d)) d.Close(); };
            timer.Start();
            try { await does(() => prompts.Count); }
            finally
            {
                await RealWindow.Until(() => !Field<bool>(window, "_unlockAsking"), "the prompt to be gone");
                timer.Stop();
            }
            return prompts.Count;
        }

        /// <summary>What the desktop tells the window: that it has the keyboard, or that it lost it.</summary>
        private static void Tell(MainWindow window, string what)
        {
            var impl = typeof(TopLevel).GetProperty("PlatformImpl", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)!.GetValue(window)!;
            ((Action)impl.GetType().GetProperty(what)!.GetValue(impl)!)();
        }

        /// <summary>X11 tells a window its place a moment after it comes back. A prompt opened before that was centered on the wrong one.</summary>
        [Fact]
        public Task APromptWaitsForAWindowThatComesBackFromTheTray() => Locked(async (window, security) =>
        {
            window.Hide();
            RealWindow.Settle();
            Assert.Equal(1, await Prompts(window, async prompts =>
            {
                window.ShowFromTray();
                RealWindow.Settle();
                Assert.Equal(0, prompts());
                await RealWindow.Until(() => prompts() > 0, "the password prompt");
            }));
        });

        /// <summary>Wayland doesn't tell a window that it was minimized: it is only no longer active. Nothing brings it back once a prompt
        /// is open over it, so a lock that comes then asks when the window is back.</summary>
        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public Task APromptWaitsForAMinimizedWindowOnWayland(bool wayland) => Locked(async (window, security) =>
        {
            Tell(window, "Deactivated");
            Assert.False(window.IsActive);
            App.OnWayland = wayland;
            try
            {
                Assert.Equal(1, await Prompts(window, async prompts =>
                {
                    Call(window, "AskToUnlockWhenSeen");
                    for (int i = 0; i < 40; i++) { RealWindow.Settle(); await Task.Delay(20); }
                    Assert.Equal(wayland ? 0 : 1, prompts());   // elsewhere the window knows it is in view
                    if (wayland) Tell(window, "Activated");
                    await RealWindow.Until(() => prompts() > 0, "the password prompt");
                }));
            }
            finally { App.OnWayland = false; }
        });

        /// <summary>The window is open on a canceled prompt. Picking an action asks again, and canceling that one forgets the action.</summary>
        [Fact]
        public Task ACanceledPasswordForgetsTheAction() => Locked((window, security) =>
        {
            Assert.Single(Answering(window, () => Call(window, "AskToUnlock"), (d, _) => d.Close()));
            Assert.True(security.IsLocked);
            Assert.IsType<PasswordDialog>(Assert.Single(Answering(window, () => Pick(window, New), (d, _) => d.Close())));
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
            var seen = Answering(real.Window, () => Pick(real.Window, Search), (d, _) => { real.Window.RunDockAction(New); under = Composing(real.Window); d.Close(); });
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
                Pick(real.Window, New);
                await RealWindow.Until(() => !card.IsVisible, name + " to go");
                Assert.True(Composing(real.Window));
                RealWindow.Settle();
                Assert.True(real.Named<TextBox>("FieldTitle").IsKeyboardFocusWithin, name + " kept the keyboard");   // typing goes in the title
                Tidy(real.Window);
            }
        });

        /// <summary>The action would close the card before anyone read it, so the card keeps for the next start.</summary>
        [Fact]
        public Task WhatsNewWaitsForAStartWithoutAnAction() => RealWindow.Run(real =>
        {
            var demo = typeof(App).GetProperty("IsDemo", BindingFlags.Static | BindingFlags.NonPublic)!;
            var action = typeof(MainWindow).GetField("_dockAction", Inside)!;
            var asked = typeof(MainWindow).GetField("_whatsNewChecked", Inside)!;
            var card = real.Named<Grid>("WhatsNewOverlay");
            object? was = demo.GetValue(null), askedWas = asked.GetValue(real.Window);
            // A test build, as this one is, keeps a mark of its own beside the released app's.
            string? seen = Settings.Get("WhatsNewSeen"), seenHere = Settings.Get("WhatsNewSeenUnreleased");
            demo.SetValue(null, false);
            asked.SetValue(real.Window, false);
            Settings.Set("WhatsNewSeen", "1.0.0");
            Settings.Set("WhatsNewSeenUnreleased", "1.0.0");
            try
            {
                action.SetValue(real.Window, New);
                Call(real.Window, "ShowWhatsNewAfterUpdate");
                Assert.False(card.IsVisible);
                Assert.Equal("1.0.0", Settings.Get("WhatsNewSeenUnreleased"));
                action.SetValue(real.Window, null);
                Call(real.Window, "ShowWhatsNewAfterUpdate");
                Assert.True(card.IsVisible);
                Assert.Equal("1.0.0", Settings.Get("WhatsNewSeen"));
            }
            finally
            {
                demo.SetValue(null, was);
                asked.SetValue(real.Window, askedWas);
                action.SetValue(real.Window, null);
                Settings.Set("WhatsNewSeen", seen ?? "");
                Settings.Set("WhatsNewSeenUnreleased", seenHere ?? "");
                card.IsVisible = false;
                Tidy(real.Window);
            }
        });

        /// <summary>Exit ends a locked calendar without its password. Only the draft behind the lock is asked about, and
        /// keeping it leaves the window open on the password prompt.</summary>
        [Theory]
        [InlineData("open")]
        [InlineData("tray")]
        [InlineData("minimized")]
        [InlineData("asking")]
        public Task ExitAsksForNoPassword(string state) => Locked((window, security) =>
        {
            if (state == "tray") window.Hide();
            if (state == "minimized") window.WindowState = WindowState.Minimized;
            var seen = Answering(window, state == "asking" ? () => Call(window, "AskToUnlock") : window.ExitForGood, (d, n) =>
            {
                if (state == "asking" && n == 1)
                {
                    window.ExitForGood();
                    if (d.IsVisible) d.Close();   // left waiting, it would hold the test forever
                }
                else if (d is PasswordDialog) Unlock(d, Password);
                else d.Close();   // keep editing
            });
            var after = seen.Skip(state == "asking" ? 1 : 0).Select(d => d.GetType().Name);
            Assert.Equal([nameof(ConfirmDialog), nameof(PasswordDialog)], after);
            Assert.True(window.IsVisible);
            Assert.False(security.IsLocked);
            Assert.Equal("Not saved yet", ((IAppointmentView)window).FieldTitle);
        }, draft: true);

        /// <summary>Manage Killendars can be open after a canceled prompt. Exit brings it up for its answer, with no prompt over it.</summary>
        [Fact]
        public Task ExitPutsNoPromptOverAnotherDialog() => Locked(async (window, security) =>
        {
            Assert.Single(Answering(window, () => Call(window, "AskToUnlock"), (d, _) => d.Close()));
            var other = new Avalonia.Controls.Window { Width = 100, Height = 50 };
            other.Show(window);
            try
            {
                Assert.Equal(0, await Prompts(window, async _ =>
                {
                    window.ExitForGood();
                    for (int i = 0; i < 30; i++) { RealWindow.Settle(); await Task.Delay(20); }
                }));
                Assert.True(other.IsVisible);
            }
            finally { other.Close(); }
        });

        [Fact]
        public Task ADraftIsAskedAbout() => RealWindow.Run(real =>
        {
            var editor = Field<AppointmentEditor>(real.Window, "_appointments");
            Pick(real.Window, New);
            ((IAppointmentView)real.Window).FieldTitle = "Not saved yet";
            Assert.True(editor.HasUnsavedChanges);
            Assert.IsType<ConfirmDialog>(Assert.Single(Answering(real.Window, () => Pick(real.Window, New), (d, _) => d.Close())));
            Assert.Equal("Not saved yet", ((IAppointmentView)real.Window).FieldTitle);
            Tidy(real.Window);
        });
    }
}
