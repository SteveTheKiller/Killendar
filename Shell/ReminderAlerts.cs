using System;
using System.Collections.Generic;
using System.Linq;
using System.Media;
using System.Windows.Threading;
using Killendar.Controls;
using Killendar.Services;

// Reminders come due while Killendar runs, the window in the tray included; the check also runs
// once right after the calendar opens, so what came due while it was closed shows then. A locked
// calendar cannot be read, so it shows only how many came due, from times taken just before the
// lock (Lock.cs).
namespace Killendar.Shell
{
    public partial class MainWindow
    {
        private DispatcherTimer? _reminderTimer;
        private RemindersWindow? _remindersWindow;
        private HashSet<(Guid, DateTime, DateTime)> _shownReminders = [];
        private int _lockedPending;
        private List<DateTime> _lockedComing = [];
        private int _lockedShown;

        private void StartReminders()
        {
            if (_reminderTimer == null)
            {
                _reminderTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(20) };
                _reminderTimer.Tick += (_, _) => CheckReminders();
                _reminderTimer.Start();
                Closed += (_, _) =>
                {
                    _reminderTimer.Stop();
                    CloseRemindersAtOnce();
                };
            }
            CheckReminders();
        }

        private void CheckReminders()
        {
            if (_reminderTimer == null) return;   // not started: the first open has not finished
            if (_store.IsImporting) return;       // the worker owns the connection; next tick
            if (_security.IsLocked)
            {
                int count = _lockedPending + _lockedComing.Count(t => t <= DateTime.Now);
                if (count > _lockedShown)
                {
                    // A closed window stays closed until another reminder comes due.
                    _lockedShown = count;
                    var open = _remindersWindow;
                    ReminderWindow().ShowLockedCount(count);
                    BringForward(open);
                    Alert();
                    _tray.Notify(AppInfo.DisplayName, string.Format(Loc("Str_Rem_Locked"), count));
                }
                return;
            }
            if (!_store.IsOpen) return;
            _store.FollowClock();   // a laptop can be somewhere else by now
            var due = _store.DueReminders(DateTime.Now);
            if (due.Count == 0)
            {
                _remindersWindow?.Close();
                _shownReminders.Clear();
                return;
            }
            // Fire is part of the key so a snoozed reminder counts as new when it comes back.
            var keys = new HashSet<(Guid, DateTime, DateTime)>(due.Select(d => (d.Id, d.Occurrence, d.Fire)));
            bool fresh = !keys.IsSubsetOf(_shownReminders);
            _shownReminders = keys;
            if (_remindersWindow == null && !fresh) return;   // closed by the user; wait for a new one
            var before = _remindersWindow;
            ReminderWindow().ShowReminders(due, Describe);
            if (fresh)
            {
                BringForward(before);
                Alert();
                // In the tray the reminders window still shows; the balloon says where it came from.
                // Windows keeps notifications in Action Center and its own database, outside the
                // encrypted file, so an encrypted Killendar's balloon gives the count and no details,
                // as it does while locked.
                if (_store.HasPassword)
                    _tray.Notify(AppInfo.DisplayName, string.Format(Loc("Str_Rem_DueCount"), due.Count));
                else
                {
                    var first = due[0];
                    string title = string.IsNullOrWhiteSpace(first.Title) ? Loc("Str_Cal_NoTitle") : first.Title;
                    string text = Describe(first) + (due.Count > 1 ? Environment.NewLine + string.Format(Loc("Str_Rem_More"), due.Count - 1) : "");
                    _tray.Notify(title, text);
                }
            }
        }

        private void RemindWhileLocked(int pending, List<DateTime> coming)
        {
            _lockedPending = pending;
            _lockedComing = coming;
            _lockedShown = 0;
            _shownReminders.Clear();
            CloseRemindersAtOnce();
            CheckReminders();
        }

        private void CloseRemindersAtOnce()
        {
            if (_remindersWindow != null) Controls.DialogFade.CloseAtOnce(_remindersWindow);
        }

        private RemindersWindow ReminderWindow()
        {
            if (_remindersWindow != null) return _remindersWindow;
            var window = new RemindersWindow();
            window.Dismissed += reminder => { _store.DismissReminder(reminder); CheckReminders(); };
            window.DismissedAll += reminders =>
            {
                foreach (var reminder in reminders) _store.DismissReminder(reminder);
                CheckReminders();
            };
            window.Snoozed += (reminder, minutes) =>
            {
                _store.SnoozeReminder(reminder, DateTime.Now.AddMinutes(minutes));
                CheckReminders();
            };
            window.OpenRequested += reminder =>
            {
#if !NET48
                // Wayland places both in the middle and raises neither, so the count would cover the unlock prompt.
                // Unlocking shows what is due again.
                if (_security.IsLocked) Controls.DialogFade.CloseAtOnce(window);
#endif
                ShowFromTray();
                Activate();
                if (reminder != null && !_security.IsLocked) ReminderOpen.Run(_appointments.ConfirmReplace, () => ShowDayAgenda(reminder.Start.Date, reminder.Id));
            };
            // From the start of its fade it's no longer the one, so a reminder that comes due then gets a new window.
            window.Closing += (_, _) => { if (_remindersWindow == window) _remindersWindow = null; };
            _remindersWindow = window;
            FitReminders();
            window.Show();
            return window;
        }

        /// <summary>Draws the reminders at the app's size. The window has no owner to take it from, and it can be open while the
        /// size changes.</summary>
        private void FitReminders()
        {
            if (_remindersWindow is { } window)
                KillerFamily.Windowing.DialogScale.Apply(window, window.RootBorder, KillerFamily.Windowing.DialogScale.Of(this));
        }

        /// <summary>The window stays above all others on Windows and X11. Wayland has no such thing, so there one that was already
        /// open can be behind this window.</summary>
        private void BringForward(RemindersWindow? open)
        {
#if !NET48
            if (open != null) InFront.Of(open, this);
#endif
        }

        private static void Alert()
        {
            try { SystemSounds.Asterisk.Play(); } catch { /* no sound device */ }
        }

        private string Describe(DueReminder reminder)
        {
            string when = reminder.AllDay
                ? DateFormatManager.MonthDay(reminder.Start)
                : DateFormatManager.MonthDay(reminder.Start) + " " + DateFormatManager.Time(reminder.Start)
                  + " - " + DateFormatManager.Time(reminder.End);
            return string.IsNullOrWhiteSpace(reminder.Location) ? when : when + "    " + reminder.Location;
        }
    }
}

namespace Killendar.Shell
{
    /// <summary>The decision behind a reminder's Open button, kept out of the window so it can be
    /// tested: opening a day replaces the sidebar, so a pending draft is asked about first.</summary>
    internal static class ReminderOpen
    {
        /// <summary>Runs <paramref name="show"/> unless the user chose to keep the draft being
        /// edited. True when the day was shown.</summary>
        internal static bool Run(Func<bool> confirmReplace, Action show)
        {
            if (!confirmReplace()) return false;
            show();
            return true;
        }
    }
}
