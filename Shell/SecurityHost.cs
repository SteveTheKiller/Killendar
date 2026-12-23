using System.Windows;
using System.Windows.Automation;
using System.Windows.Input;
using System.IO;
using Killendar.Features;
using Killendar.Services;

// MainWindow's side of the security feature: it satisfies ISecurityHost and forwards the two
// button clicks. All the behavior lives in Features/Security/SecurityController.cs.
namespace Killendar.Shell
{
    public partial class MainWindow : ISecurityHost
    {
        private SecurityController _security = null!;

        /// <summary>Lock (0xE72E) when encrypted, unlock (0xE785) when plaintext, Segoe MDL2.
        /// Written as char casts so the private-use glyphs cannot be mangled by tooling.</summary>
        void ISecurityHost.ShowLockState(bool encrypted)
        {
            LockButton.Content = ((char)(encrypted ? 0xE72E : 0xE785)).ToString();
            LockButton.ToolTip = Loc(encrypted ? "Str_Tip_LockOn" : "Str_Tip_LockOff");
        }

        void ISecurityHost.ShowActiveKillendar(string name, bool visible)
        {
            // TITLE BAR ONLY - there is no footer copy (2026-07-30).
            TitleKillendarLabel.Text = name;
            TitleKillendarLabel.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
            NameKillendarsButton();
            // The newly open Killendar is the write target; the others shown beside it reopen
            // around it (it is dropped from them if it was one).
            ShownCalendars.Reload(EventStore.ActiveFile);
            Holidays.Load(_store, EventStore.ActiveFile);
        }

        /// <summary>What a screen reader calls the Killendars button: the name it shows, then what it is. With no name
        /// shown, the style's own name, its tooltip. Called again when the language changes.</summary>
        private void NameKillendarsButton()
        {
            if (TitleKillendarLabel.Visibility == Visibility.Visible)
                AutomationProperties.SetName(KillendarsButton, TitleKillendarLabel.Text + ", " + Loc("Str_TT_Killendars"));
            else KillendarsButton.ClearValue(AutomationProperties.NameProperty);
        }

        void ISecurityHost.RefreshView() => _calendar.Refresh();

        bool ISecurityHost.IsSidebarOpen => _sidebarOpen;

        void ISecurityHost.RestoreSidebar() => RestoreSidebarPanel();

        void ISecurityHost.CloseSidebar() => CloseSidebar();

        bool ISecurityHost.ConfirmLeaveDraft() => _appointments.ConfirmReplace();

        bool ISecurityHost.ConfirmDiscardDraft()
        {
            if (!_appointments.HasUnsavedChanges) return true;
            var dlg = new Controls.ConfirmDialog(Loc("Str_Dlg_LockedDraftHead"), Loc("Str_Dlg_DiscardDraftBody"),
                Loc("Str_Btn_Discard"), Loc("Str_Btn_KeepEditing")) { Owner = this };
            dlg.ShowDialog();
            return dlg.Confirmed;
        }

        /// <summary>The draft question on the way out while locked. A discarded draft goes with its
        /// panel, so the tray never hides a window that still holds it. Opening another Killendar
        /// asks without this, because it keeps the draft when that one can't be opened.</summary>
        internal bool DiscardLockedDraft()
        {
            if (!_appointments.HasUnsavedChanges) return true;
            if (!((ISecurityHost)this).ConfirmDiscardDraft()) return false;
            CloseSidebar();
            return true;
        }

        /// <summary>Routes a shell-opened file after the active Killendar has opened. Internal:
        /// App also calls this for a path forwarded from a blocked second launch.</summary>
        internal void HandlePendingOpenFile()
        {
            string? path = App.PendingOpenFile;
            // While locked, or before the calendar opens at startup, nothing is open to receive the file: it
            // stays pending, and the unlock (Lock.cs, Killendars button) or the end of startup calls this again.
            switch (PendingOpenPolicy.Decide(path, _security.IsLocked || !_store.IsOpen))
            {
                case PendingOpenAction.ImportIcs:
                    App.PendingOpenFile = null;
                    _ics.Import(path!);
                    break;
                case PendingOpenAction.AdoptKcal:
                    _security.AdoptPendingFile();
                    break;
            }
        }

        private void KillendarsButton_Click(object sender, RoutedEventArgs e)
        {
            _security.ShowKillendars();
            HandlePendingOpenFile();   // a file forwarded while locked, if that ended the lock
        }

        private void LockButton_Click(object sender, RoutedEventArgs e)
        {
            if (_security.IsLocked) AskToUnlock();                           // Lock.cs
            else if (_store.HasPassword) ShowLockMenu();
            else _security.ToggleLock();
        }
    }
}

namespace Killendar.Shell
{
    public enum PendingOpenAction { None, Defer, ImportIcs, AdoptKcal }

    internal static class PendingOpenPolicy
    {
        /// <summary>What to do with a forwarded file. While locked nothing is open to receive it, so it
        /// stays pending until the unlock.</summary>
        internal static PendingOpenAction Decide(string? path, bool isLocked)
        {
            if (path == null) return PendingOpenAction.None;
            if (isLocked) return PendingOpenAction.Defer;
            return IsIcs(path) ? PendingOpenAction.ImportIcs : PendingOpenAction.AdoptKcal;
        }

        /// <summary>Every name a text/calendar file goes by, which the Linux launcher entry is offered for.</summary>
        internal static bool IsIcs(string path) =>
            System.IO.Path.GetExtension(path).ToLowerInvariant() is ".ics" or ".ical" or ".icalendar" or ".ifb";
    }
}
