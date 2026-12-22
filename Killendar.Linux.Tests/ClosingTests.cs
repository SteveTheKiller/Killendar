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

namespace Killendar.Linux.Tests
{
    /// <summary>An open draft is asked about before the window goes away, to the tray too: a hidden window is ended by
    /// signing out or by an update, and neither can ask.</summary>
    public sealed class ClosingTests
    {
        private static AppointmentEditor Draft(MainWindow window)
        {
            var editor = (AppointmentEditor)typeof(MainWindow).GetField("_appointments", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(window)!;
            Assert.True(editor.NewAt(DateTime.Today.AddHours(9)));
            ((IAppointmentView)window).FieldTitle = "Not saved yet";
            Assert.True(editor.HasUnsavedChanges);
            return editor;
        }

        /// <summary>Closes the window and answers each question it asks. Gives how many it asked.</summary>
        private static int Close(MainWindow window, bool discard)
        {
            var asked = new HashSet<ConfirmDialog>();
            var answering = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(20) };
            answering.Tick += (_, _) =>
            {
                if (window.OwnedWindows.OfType<ConfirmDialog>().FirstOrDefault(d => d.IsVisible && !asked.Contains(d)) is not { } question) return;
                asked.Add(question);
                if (!discard) { question.Close(); return; }   // the same as keep editing
                question.GetVisualDescendants().OfType<Button>().First(b => Equals(b.Content, window.FindResource("Str_Btn_Discard")))
                    .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            };
            answering.Start();
            try { window.Close(); RealWindow.Settle(); }
            finally { answering.Stop(); }
            return asked.Count;
        }

        [Fact]
        public Task ADraftIsAskedAboutBeforeTheWindowGoesToTheTray() => RealWindow.Run(real =>
        {
            var editor = Draft(real.Window);
            Settings.Set(KillerFamily.Shell.CloseToTray.SettingName, "1");
            try
            {
                Assert.Equal(1, Close(real.Window, discard: false));
                Assert.True(real.Window.IsVisible);       // kept editing, so it stays
                Assert.True(editor.HasUnsavedChanges);

                Assert.Equal(1, Close(real.Window, discard: true));
                Assert.False(real.Window.IsVisible);      // away to the tray, with nothing left to lose
                Assert.False(editor.HasUnsavedChanges);
                // The panel goes with the draft. Left open it would come back holding text nothing asks about any more.
                Assert.False(((ISecurityHost)real.Window).IsSidebarOpen);
            }
            finally
            {
                Settings.Set(KillerFamily.Shell.CloseToTray.SettingName, "0");
                editor.Clear();
                if (!real.Window.IsVisible) real.Window.ShowFromTray();
            }
        });

        /// <summary>A locked calendar can't take a save, so its question is another one. Discard means the same.</summary>
        [Fact]
        public Task ADraftDiscardedWhileLockedIsGoneFromTheTrayToo() => RealWindow.Run(real =>
        {
            const BindingFlags inside = BindingFlags.Instance | BindingFlags.NonPublic;
            var editor = Draft(real.Window);
            var security = (SecurityController)typeof(MainWindow).GetField("_security", inside)!.GetValue(real.Window)!;
            // The demo calendar has no password. This is the lock it can take, the one from inside Manage Killendars.
            typeof(SecurityController).GetProperty("ManagingEncrypted", inside)!.SetValue(security, true);
            Assert.True(security.Lock());
            // The password prompt was canceled. Otherwise the window asks again as soon as it is active, and this one opens without.
            var declined = typeof(MainWindow).GetField("_unlockDeclined", inside)!;
            declined.SetValue(real.Window, true);
            Settings.Set(KillerFamily.Shell.CloseToTray.SettingName, "1");
            try
            {
                Assert.Equal(1, Close(real.Window, discard: false));
                Assert.True(real.Window.IsVisible);
                Assert.True(editor.HasUnsavedChanges);

                Assert.Equal(1, Close(real.Window, discard: true));
                Assert.True(security.IsLocked);
                Assert.False(real.Window.IsVisible);
                Assert.False(editor.HasUnsavedChanges);
                Assert.False(((ISecurityHost)real.Window).IsSidebarOpen);
            }
            finally
            {
                declined.SetValue(real.Window, false);
                Settings.Set(KillerFamily.Shell.CloseToTray.SettingName, "0");
                typeof(SecurityController).GetMethod("EndLock", inside)!.Invoke(security, null);
                editor.Clear();
                if (!real.Window.IsVisible) real.Window.ShowFromTray();
            }
        });
    }
}
