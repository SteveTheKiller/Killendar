using System.Reflection;
using Avalonia.Controls;
using Killendar.Features;
using Killendar.Shell;
using Xunit;

namespace Killendar.Linux.Tests
{
    public sealed class LockTests
    {
        /// <summary>Saving names the appointment in the status bar, which stays in view while locked.</summary>
        [Fact]
        public Task LockingTakesAppointmentTitlesOffTheStatusBar() => RealWindow.Run(real =>
        {
            const BindingFlags inside = BindingFlags.Instance | BindingFlags.NonPublic;
            var security = (SecurityController)typeof(MainWindow).GetField("_security", inside)!.GetValue(real.Window)!;
            var status = real.Window.FindControl<TextBlock>("StatusText")!;
            ((IShellServices)real.Window).SetStatus("Added Dentist");
            Assert.Equal("Added Dentist", status.Text);
            // The demo calendar has no password. This is the lock it can take, the one from inside Manage Killendars.
            typeof(SecurityController).GetProperty("ManagingEncrypted", inside)!.SetValue(security, true);
            var declined = typeof(MainWindow).GetField("_unlockDeclined", inside)!;
            declined.SetValue(real.Window, true);   // no password prompt over the window
            try
            {
                Assert.True(security.Lock());
                Assert.Equal(real.Window.FindResource("Str_Pw_UnlockHead"), status.Text);
            }
            finally
            {
                declined.SetValue(real.Window, false);
                typeof(SecurityController).GetMethod("EndLock", inside)!.Invoke(security, null);
            }
        });
    }
}
