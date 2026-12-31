using System.Windows.Input;
using System.Linq;
using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Threading;
using Microsoft.Win32;
using Killendar.Controls;
using Killendar.Features;
using Killendar.Services;

// Locking an encrypted Killendar: Ctrl+L or Lock now on the lock button's menu, after a chosen
// idle time, or when Windows locks. The controller closes the calendar (SecurityController.Lock);
// this side hides what was on screen and asks for the password once someone can see the window.
namespace Killendar.Shell
{
    public partial class MainWindow
    {
        private DispatcherTimer? _idleTimer;
        private bool _unlockAsking;
        /// <summary>The unlock prompt was canceled: it stays away until the padlock, a key or a
        /// fresh lock asks for it, so the title bar's Killendars button can be reached.</summary>
        private bool _unlockDeclined;
        /// <summary>A lock that came while an import was writing; taken once it finishes.</summary>
        private bool _lockWaiting;

        /// <summary>Hidden, not collapsed: the layout holds still and the panel keeps its draft.</summary>
        void ISecurityHost.ShowLocked(bool locked)
        {
            ScaleHost.Visibility = locked ? Visibility.Hidden : Visibility.Visible;
            // The status bar stays in view, and its last message can name an appointment.
            if (locked) StatusText.Text = Loc("Str_Pw_UnlockHead");
            // Other Killendars shown alongside lock with the app; encrypted ones ask again.
            if (locked) { ShownCalendars.CloseAll(); Holidays.Close(); }
            else { ShownCalendars.Reload(EventStore.ActiveFile); Holidays.Load(_store, EventStore.ActiveFile); }
        }

        private void AttachAutoLock()
        {
            _idleTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(15) };
            _idleTimer.Tick += (_, _) =>
            {
                if (_lockWaiting && !_store.IsImporting) { LockAndAsk(); return; }
                bool idle = AutoLock.IdleDue(AutoLock.IdleTime(), AutoLock.IdleMinutes(Settings.Get(AutoLock.IdleSetting)));
                // Manage Killendars closes the store, but an encrypted one it closed still locks.
                if ((_store.HasPassword || _security.ManagingEncrypted) && !_security.IsLocked && idle) LockAndAsk();
                // No password on the open one, but an encrypted Killendar is shown beside it.
                else if (!_store.HasPassword && idle && ShownCalendars.AnyUnlockedEncrypted) ShownCalendars.LockEncrypted();
            };
            _idleTimer.Start();
            SystemEvents.SessionSwitch += OnSessionSwitch;
            // SessionSwitch is static and would keep this window alive after it closes.
            Closed += (_, _) =>
            {
                SystemEvents.SessionSwitch -= OnSessionSwitch;
                _idleTimer.Stop();
            };
            // A window locked while hidden or minimized asks when it comes back.
            Activated += (_, _) => AskToUnlockWhenSeen();
            // Restoring from the taskbar can activate before the state leaves Minimized.
            StateChanged += (_, _) =>
            {
                // Put away and brought back, the window asks again even after a cancel.
                if (WindowState == WindowState.Minimized) _unlockDeclined = false;
                AskToUnlockWhenSeen();
            };
            // Closing to the tray puts it away too, without a state change.
            ((UIElement)this).IsVisibleChanged += (_, _) => { if (!IsVisible) _unlockDeclined = false; };
        }

        private void OnSessionSwitch(object sender, SessionSwitchEventArgs e)
        {
            if (e.Reason == SessionSwitchReason.SessionLock && Settings.Get(AutoLock.WindowsSetting) == "1")
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    if (_store.HasPassword || _security.ManagingEncrypted) LockAndAsk();
                    else ShownCalendars.LockEncrypted();
                }));
        }

        private void LockAndAsk()
        {
            // An all-users install has closed the store and ends in a relaunch.
            if (_installing) return;
            // An import writing on a worker thread owns the connection: lock when it is done.
            _lockWaiting = _store.IsImporting;
            if (_lockWaiting || !(_store.HasPassword || _security.ManagingEncrypted)) return;
            // Overlays, menus and dialogs (search results above all, and Manage Killendars, whose
            // return then takes the locked path) could still show the calendar.
            if (ShortcutsOverlay.Visibility == Visibility.Visible) ToggleShortcutsOverlay();
            if (_deletedMenu != null) _deletedMenu.IsOpen = false;
            CloseDialogsAtOnce();
            var pending = _store.HasPassword ? _store.DueReminders(DateTime.Now).Count : 0;
            var coming = _store.HasPassword ? _store.UpcomingReminderTimes(DateTime.Now, TimeSpan.FromDays(1)) : [];
            if (!_security.Lock()) return;
            _unlockDeclined = false;
            LockButton.ToolTip = Loc("Str_Pw_UnlockHead");
            RemindWhileLocked(pending, coming);   // ReminderAlerts.cs
            Dispatcher.BeginInvoke(new Action(AskToUnlockWhenSeen), DispatcherPriority.Background);
        }

        /// <summary>Without their fade, because they can show appointments.</summary>
        private void CloseDialogsAtOnce()
        {
            foreach (Window owned in OwnedWindows.Cast<Window>().ToList()) Controls.DialogFade.CloseAtOnce(owned);
        }

        private void AskToUnlockWhenSeen()
        {
            // Not visible comes first: on Linux the window is maximized while it is being made, before there is a lock.
            if (!IsVisible || !_security.IsLocked || _unlockDeclined || _unlockAsking || WindowState == WindowState.Minimized) return;
            bool hold = false;
            HoldUnlockPrompt(ref hold);
            if (hold) return;
            _unlockAsking = true;
            try { _unlockDeclined = !_security.Unlock(); }
            finally { _unlockAsking = false; }
            if (!_security.IsLocked) { CheckReminders(); HandlePendingOpenFile(); }
            else StatusText.Text = Loc("Str_Pw_UnlockHead");
            AfterUnlockPrompt();
        }

        /// <summary>Puts the prompt off while the window isn't ready for it. Linux asks again itself (Linux/DockList.cs).</summary>
        partial void HoldUnlockPrompt(ref bool hold);

        /// <summary>The password was given, or the prompt was canceled. The dock's list on Linux waits for it (Linux/DockList.cs).</summary>
        partial void AfterUnlockPrompt();

        /// <summary>The padlock or a key press while locked: asks again after a canceled prompt.</summary>
        private void AskToUnlock()
        {
            _unlockDeclined = false;
            AskToUnlockWhenSeen();
        }

        private void LockShortcut()
        {
            if (!_store.HasPassword)
            {
                // Nothing of its own to lock, but an encrypted Killendar shown beside it locks.
                if (ShownCalendars.AnyUnlockedEncrypted)
                {
                    ShownCalendars.LockEncrypted();
                    StatusText.Text = Loc("Str_Shown_LockedAgain");
                }
                else StatusText.Text = Loc("Str_Status_LockNeedsPassword");
                return;
            }
            LockAndAsk();
        }

        /// <summary>With a password, the lock button opens Lock now, the password change and the
        /// automatic locks; without one it goes straight to setting a password, as before.</summary>
        private void ShowLockMenu()
        {
            // A family tile card: Lock now and the password change, then the automatic locks: the idle
            // times as a flyout tile, and locking with Windows as an on/off tile.
            var menu = Controls.KillendarCards.Menu();
            FlyoutPlacement.AttachTopRight(menu);   // the pane's top-right corner, 8px in
            menu.Items.Add(Controls.KillendarCards.Header(menu, Loc("Str_KS_Lock")));

            int current = AutoLock.IdleMinutes(Settings.Get(AutoLock.IdleSetting));
            var idleRows = new List<object>();
            foreach (int minutes in new[] { 0 }.Concat(AutoLock.IdleChoices))
            {
                var choice = new MenuItem
                {
                    Header = minutes == 0 ? Loc("Str_Lock_IdleNever") : string.Format(Loc("Str_Lock_IdleMinutes"), minutes),
                    IsCheckable = true,
                    IsChecked = minutes == current,
                };
                choice.Click += (_, _) => Settings.Set(AutoLock.IdleSetting, minutes.ToString());
                idleRows.Add(choice);
            }
            bool withWindows = Settings.Get(AutoLock.WindowsSetting) == "1";
            menu.Items.Add(Controls.KillendarCards.Grid(menu,
            [
                new KillerFamily.Controls.CardTile(char.ConvertFromUtf32(0xE72E), Loc("Str_Lock_Now"), "Ctrl+L", LockAndAsk),
                new KillerFamily.Controls.CardTile(char.ConvertFromUtf32(0xE8D7), Loc("Str_Lock_Change"), null, () => _security.ToggleLock()) { Shown = Loc("Str_Card_ShownPassword") },
                Controls.KillendarCards.Flyout(char.ConvertFromUtf32(0xE823), Loc("Str_Lock_Idle"), null, idleRows) with { Shown = Loc("Str_Card_ShownWhenIdle") },
                new KillerFamily.Controls.CardTile(char.ConvertFromUtf32(0xE7EF), Loc("Str_Lock_WithWindows"), null,
                    () => Settings.Set(AutoLock.WindowsSetting, withWindows ? "0" : "1")) { Checked = withWindows, Icon = "screen", Shown = Loc("Str_Card_ShownWithWindows") },
            ]));
            Controls.KillendarCards.Keys(menu, (Key.L, ModifierKeys.Control, LockAndAsk));
            menu.IsOpen = true;
        }
    }
}
