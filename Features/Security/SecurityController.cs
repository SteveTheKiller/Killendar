using System;
using System.IO;
using Killendar.Controls;
using Microsoft.Data.Sqlite;
using Killendar.Services;

namespace Killendar.Features
{
    /// <summary>
    /// Password protection and the Killendar file lifecycle: unlock on launch, the title-bar lock
    /// button (set / change / remove), switching between Killendars, and the unlock screen's
    /// "New Killendar" escape hatch.
    ///
    /// A forgotten password can never be recovered - that is what the encryption is for - but the
    /// app must not become a brick, so the locked file is renamed aside and kept, never deleted.
    /// </summary>
    internal sealed class SecurityController
    {
        private readonly ISecurityHost _host;
        private readonly EventStore _store;

        /// <summary>Password of the open Killendar, kept for the session so switching files and
        /// coming back does not re-prompt for one already given.</summary>
        private string? _password;

        /// <summary>Status text produced before the views have painted; the shell collects it once
        /// the first paint is done.</summary>
        private string? _pendingStatus;

        internal SecurityController(ISecurityHost host, EventStore store)
        {
            _host = host;
            _store = store;
        }

        /// <summary>True from Lock until the password is given again.</summary>
        internal bool IsLocked { get; private set; }

        internal bool RemembersPassword => _password != null;

        internal void RememberPassword(string password) => _password = password;

        /// <summary>True while Manage Killendars has an encrypted Killendar closed and the session
        /// still remembers its password. An idle or Windows lock must count this as open.</summary>
        internal bool ManagingEncrypted { get; private set; }

        /// <summary>Closes the encrypted Killendar and forgets its password, so nothing in it can
        /// be read, changed or reached through the command pipe until the password is typed again.
        /// A draft in the panel is hidden with the calendar rather than asked about: an idle or
        /// Windows lock has nobody to ask. False, with a status, when there is no password.</summary>
        internal bool Lock()
        {
            if (IsLocked) return true;
            // Manage Killendars already closed the encrypted store; the remembered password is
            // what would reopen it, so forgetting it is the lock.
            if (ManagingEncrypted)
            {
                _password = null;
                ManagingEncrypted = false;
                IsLocked = true;
                _host.ShowLocked(true);
                _host.RefreshView();
                return true;
            }
            // An import writing on a worker thread owns the connection; the caller retries later.
            if (!_store.IsOpen || _store.IsImporting) return false;
            if (!_store.HasPassword)
            {
                _host.SetStatus(_host.Loc("Str_Status_LockNeedsPassword"));
                return false;
            }
            _store.Close();
            _password = null;
            IsLocked = true;
            _host.ShowLocked(true);
            _host.RefreshView();
            return true;
        }

        /// <summary>Asks for the password of the locked Killendar. Canceling leaves it locked
        /// rather than quitting, so the Killendars button can still open a different one.
        /// True once it is open again.</summary>
        internal bool Unlock()
        {
            if (!IsLocked) return true;
            if (!Open(exitOnCancel: false) || !_store.IsOpen) return false;
            EndLock();
            _host.SetStatus(TakePendingStatus() ?? _host.Loc("Str_Status_Unlocked"));
            return true;
        }

        private void EndLock()
        {
            IsLocked = false;
            _host.ShowLocked(false);
            _host.RefreshView();
        }

        /// <summary>Drops the remembered password. Call when switching to a different file, whose
        /// password is not ours to try.</summary>
        internal void ForgetPassword() => _password = null;

        /// <summary>Returns and clears any queued status message.</summary>
        internal string? TakePendingStatus()
        {
            var s = _pendingStatus;
            _pendingStatus = null;
            return s;
        }

        /// <summary>Opens the active Killendar, prompting to unlock when it is encrypted. False
        /// when the user cancels; with exitOnCancel the host window closes instead.</summary>
        internal bool Open(bool exitOnCancel)
        {
            _lastOpenError = null;
            try
            {
                _store.Prepare();   // creates the data folder, migrates a pre-database events.json
                if (_store.LoadError != null)
                {
                    ReportOpenError(_store.LoadError);
                    return false;
                }

                if (EventStore.ActiveIsEncrypted())
                {
                    // Try the session password silently first.
                    if (_password != null)
                    {
                        try { _store.Open(EventStore.ActivePath, _password); }
                        catch (SqliteException) { }
                    }
                    if (!_store.IsOpen && !PromptUnlock(exitOnCancel)) return false;
                }
                else
                {
                    _store.Open(EventStore.ActivePath);
                    _password = null;
                }
            }
            catch (Exception ex)
            {
                ReportOpenError(ex.Message);
                return false;
            }

            // The daily backup runs beside the app (BackupIfDueAsync); only a failure is reported.
            // The continuation runs where this call did (the UI thread), so the localized text is
            // read there, and the error is this backup's own rather than whatever ran last.
            var scheduler = System.Threading.SynchronizationContext.Current != null
                ? System.Threading.Tasks.TaskScheduler.FromCurrentSynchronizationContext()
                : System.Threading.Tasks.TaskScheduler.Default;
            _store.BackupIfDueWithErrorAsync(DateTime.Now).ContinueWith(task =>
            {
                var (path, error) = task.Result;
                if (path != null || error == null) return;
                _host.SetStatus(string.Format(_host.Loc("Str_Status_BackupFailed"), error));
            }, scheduler);
            RefreshLockState();
            RefreshActiveLabel();
            return true;
        }

        /// <summary>Why the last Open failed, as shown; null after a success or a canceled unlock,
        /// which has nothing to report.</summary>
        private string? _lastOpenError;

        private void ReportOpenError(string message)
        {
            _lastOpenError = string.Format(_host.Loc("Str_Status_LoadError"), message);
            _host.SetStatus(_lastOpenError);
        }

        private bool PromptUnlock(bool exitOnCancel)
        {
            string heading = _host.Loc("Str_Pw_UnlockHead");
            while (true)
            {
                var dlg = new PasswordDialog(
                    heading,
                    string.Format(_host.Loc("Str_Pw_Protected"), Path.GetFileName(EventStore.ActivePath)),
                    _host.Loc("Str_Btn_Unlock"),
                    extraText: _host.Loc("Str_Pw_NewKcalBtn")) { Owner = _host.Window };
                KillerFamily.Windowing.DialogScale.Apply(dlg);
                dlg.ShowDialog();

                if (dlg.ExtraClicked)
                {
                    if (StartFresh()) return true;
                    continue;   // declined the confirm - back to the unlock prompt
                }
                if (!dlg.Confirmed)
                {
                    // Quit outright: a plain Close would only hide the window when Close to system
                    // tray is on, leaving a locked app running in the notification area.
                    if (exitOnCancel) System.Windows.Application.Current.Shutdown();
                    return false;
                }
                try
                {
                    _store.Open(EventStore.ActivePath, dlg.Password);
                    _password = string.IsNullOrEmpty(dlg.Password) ? null : dlg.Password;
                    return true;
                }
                catch (SqliteException ex) { heading = UnlockFailureHeading(ex); }
            }
        }

        /// <summary>Only a key failure means the password was wrong. Anything else (a file another
        /// program holds open, a busy or unreadable one) is shown as it is, and the prompt stays up
        /// so a retry can succeed once the file is free.</summary>
        internal string UnlockFailureHeading(SqliteException error) => EventStore.IsKeyFailure(error)
            ? _host.Loc("Str_Pw_WrongPw")
            : string.Format(_host.Loc("Str_Status_LoadError"), error.Message);

        /// <summary>The escape hatch for a forgotten password. The appointments in the locked file
        /// are not recoverable, but the file itself is renamed aside and kept.</summary>
        private bool StartFresh()
        {
            var confirm = new ConfirmDialog(
                _host.Loc("Str_Dlg_FreshHead"),
                _host.Loc("Str_Dlg_FreshBody"),
                _host.Loc("Str_Btn_StartNew"),
                _host.Loc("Str_Btn_Cancel")) { Owner = _host.Window };
            confirm.ShowDialog();
            if (!confirm.Confirmed) return false;

            string archived = EventStore.ArchiveActive();
            _store.Open(EventStore.ActivePath);
            _password = null;
            _pendingStatus = string.Format(_host.Loc("Str_Status_FreshKcal"), Path.GetFileName(archived));
            return true;
        }

        /// <summary>
        /// The Manage Killendars dialog. The store is closed for its whole lifetime so any file -
        /// the active one included - can be renamed or deleted safely, then reopened afterwards.
        /// </summary>
        internal void ShowKillendars() => ShowKillendars(() =>
        {
            var dlg = new KillendarsDialog { Owner = _host.Window, LockedFile = IsLocked ? EventStore.ActiveFile : null };
            KillerFamily.Windowing.DialogScale.Apply(dlg);
            dlg.ShowDialog();
            return dlg.Selected;
        });

        /// <summary>Manage Killendars with the dialog injected: <paramref name="showDialog"/> shows
        /// it and returns the Killendar it picked, or null.</summary>
        internal void ShowKillendars(Func<string?> showDialog)
        {
            if (IsLocked)
            {
                // The locked Killendar is already closed. The dialog can still open a different
                // one, so a forgotten password never leaves the app stuck on this file.
                string locked = EventStore.ActiveFile;
                EventStore.LastRename = null;
                string lockedDir = EventStore.DataDir;
                ApplyLockedSelection(showDialog(), locked, lockedDir);
                return;
            }
            // The panel is NOT closed here. It used to be, unconditionally, which meant merely
            // LOOKING at the Killendars list threw away whatever you were composing - and on a
            // narrow window it also gave back the width the panel had borrowed, so the main window
            // resized itself behind the dialog. (2026-07-30)
            //
            // It is closed further down, and only if the active file actually changed: a half-typed
            // appointment belongs to the store it was started in, and saving it into a different
            // Killendar would be wrong. Canceling, or picking the file already open, leaves the
            // panel exactly as it was.
            //
            // The draft question comes first, while the store is still open: Save in that prompt
            // writes into the store, and a closed one refuses a new draft and silently drops an
            // edited one.
            if (!_host.ConfirmLeaveDraft()) return;
            string previous = EventStore.ActiveFile;
            string previousDir = EventStore.DataDir;
            string previousPath = EventStore.ActivePath;
            ManagingEncrypted = _store.HasPassword && _password != null;
            _store.Close();
            EventStore.LastRename = null;

            string? picked;
            try { picked = showDialog(); }
            finally { ManagingEncrypted = false; }
            // A lock that came while the dialog was open: the Killendar it closed stays locked,
            // and whatever was picked goes through the locked path, which asks for passwords.
            if (IsLocked) ApplyLockedSelection(picked, previous, previousDir);
            else ApplyKillendarSelection(picked, previous, previousDir, previousPath);
        }

        /// <summary>What Manage Killendars picked while locked. A different Killendar opens and
        /// ends the lock once it is open; the locked one asks for its password; a canceled or
        /// failed open, or a hidden draft the user keeps, leaves the old Killendar locked.
        /// True when a Killendar is open afterwards.</summary>
        internal bool ApplyLockedSelection(string? selected, string locked, string? lockedDir = null)
        {
            lockedDir ??= EventStore.DataDir;
            // A rename in the dialog moved the locked file without unlocking it.
            locked = EventStore.FollowRenames(locked);
            string lockedPath = Path.Combine(lockedDir, locked);
            bool lockedExists = File.Exists(lockedPath);

            // Deleting the locked file in the dialog made another one active.
            string target = selected ?? EventStore.ActiveFile;
            if (lockedExists && string.Equals(Path.Combine(EventStore.DataDir, target), lockedPath,
                                              StringComparison.OrdinalIgnoreCase))
            {
                EventStore.SetActive(locked);
                return selected != null && Unlock();
            }

            // The draft belongs to the locked Killendar, which cannot take a save while closed.
            if (!_host.ConfirmDiscardDraft())
            {
                StayOn(locked, lockedDir, lockedExists);
                return false;
            }
            EventStore.SetActive(target);
            _password = null;
            if (Open(exitOnCancel: false) && _store.IsOpen)
            {
                _host.CloseSidebar();
                EndLock();
                RefreshActiveLabel();
                _host.SetStatus(TakePendingStatus()
                                ?? string.Format(_host.Loc("Str_Status_Opened"), _store.DisplayName));
                return true;
            }
            _store.Close();
            StayOn(locked, lockedDir, lockedExists);
            return false;
        }

        /// <summary>Points the app back at the locked Killendar after a locked switch went nowhere.</summary>
        private static void StayOn(string locked, string lockedDir, bool lockedExists)
        {
            if (!lockedExists) return;
            if (!string.Equals(EventStore.DataDir, lockedDir, StringComparison.OrdinalIgnoreCase))
                ReturnToDataDir(lockedDir);
            EventStore.SetActive(locked);
        }

        /// <summary>Points the app back at a data folder it was already using. Best effort, as it
        /// always was: when settings.json cannot be written, the folder in use stays as it is.</summary>
        private static void ReturnToDataDir(string dir)
        {
            try { EventStore.SetDataDir(dir); }
            catch (SettingsWriteException) { }
        }

        /// <summary>Opens what Manage Killendars selected (or reopens the active file), falling
        /// back to the previous Killendar when that fails or is canceled.</summary>
        internal void ApplyKillendarSelection(string? selected, string previous, string previousDir, string previousPath)
        {
            // The password belongs to the Killendar open now. Switching drops it so the next one
            // asks for its own; going back to this one hands it back, so the fallback does not
            // prompt for a file the user had just unlocked.
            string? previousPassword = _password;
            if (selected != null &&
                !string.Equals(selected, EventStore.ActiveFile, StringComparison.OrdinalIgnoreCase))
            {
                EventStore.SetActive(selected);
                _password = null;
            }

            // A rename in the dialog moved the previous Killendar without changing it: follow it, so
            // it is still the one the panel's input belongs to. A previous file that is gone (the
            // dialog deleted it) is never named again: opening a missing path creates an empty one.
            string followed = EventStore.FollowRenames(previous);
            if (!string.Equals(followed, previous, StringComparison.Ordinal))
            {
                previous = followed;
                previousPath = Path.Combine(previousDir, followed);
            }
            bool previousExists = File.Exists(previousPath);

            // A switch would close the panel and lose unsaved input. Keeping it means staying on
            // the Killendar the input belongs to.
            if (previousExists &&
                !string.Equals(EventStore.ActivePath, previousPath, StringComparison.OrdinalIgnoreCase) &&
                !_host.ConfirmLeaveDraft())
            {
                if (!string.Equals(EventStore.DataDir, previousDir, StringComparison.OrdinalIgnoreCase))
                    ReturnToDataDir(previousDir);
                EventStore.SetActive(previous);
                _password = previousPassword;
            }

            bool opened = Open(exitOnCancel: false);
            string? failure = _lastOpenError;
            if (!opened && previousExists)
            {
                // Opening the chosen Killendar failed or its unlock was canceled - fall back to
                // the previous one rather than leaving the app with nothing open.
                ReturnToDataDir(previousDir);
                EventStore.SetActive(previous);
                _password = previousPassword;
                opened = Open(exitOnCancel: false);
                failure ??= _lastOpenError;
            }

            // Only now, and only if we actually landed on a different Killendar - see the note at
            // the top. Anything being composed belongs to the store it was started in.
            if (!string.Equals(EventStore.ActivePath, previousPath, StringComparison.OrdinalIgnoreCase))
                _host.CloseSidebar();

            _host.RefreshView();
            RefreshActiveLabel();
            // "Opened" only describes a verified open with nothing worse to say. A failure stays
            // on screen even when the fallback worked, so a broken file does not pass silently.
            if (failure != null) _host.SetStatus(failure);
            else if (opened)
                _host.SetStatus(TakePendingStatus()
                                ?? string.Format(_host.Loc("Str_Status_Opened"), _store.DisplayName));
        }

        /// <summary>Opens a .kcal in the data folder or copies an external one there first,
        /// falling back to what was open before if the switch is canceled or fails.
        /// Returns the status text to show.</summary>
        internal string AdoptFile(string path)
        {
            if (!_host.ConfirmLeaveDraft()) return string.Empty;
            _host.CloseSidebar();

            string previous = EventStore.ActiveFile;
            try
            {
                string name = EventStore.ImportKillendar(path);
                _store.Close();
                EventStore.SetActive(name);
                _password = null;

                if (!Open(exitOnCancel: false))
                {
                    EventStore.SetActive(previous);
                    _password = null;
                    Open(exitOnCancel: false);
                    _host.RefreshView();
                    RefreshActiveLabel();
                    return string.Empty;
                }

                _host.RefreshView();
                RefreshActiveLabel();
                return string.Format(_host.Loc("Str_Status_Opened"), _store.DisplayName);
            }
            catch (Exception ex)
            {
                // The copy failed before anything switched, or the switch failed after it - either
                // way, get a Killendar open again before the next edit needs one.
                if (!_store.IsOpen)
                {
                    EventStore.SetActive(previous);
                    Open(exitOnCancel: false);
                    _host.RefreshView();
                    RefreshActiveLabel();
                }
                return string.Format(_host.Loc("Str_Kc_LoadFailed"), ex.Message);
            }
        }

        /// <summary>Makes an empty Killendar and opens it, for one that another device offers. If that doesn't work, the one
        /// that was open stays, and the status bar says why.</summary>
        internal bool OpenOffered(string title)
        {
            string name;
            try { name = EventStore.CreateOffered(title); }
            catch (Exception ex)
            {
                _host.SetStatus(string.Format(_host.Loc("Str_Kc_CreateFailed"), ex.Message));
                return false;
            }
            string said = AdoptFile(Path.Combine(EventStore.DataDir, name));
            if (said.Length > 0) _host.SetStatus(said);
            if (_store.IsOpen && FileNames.Same(EventStore.ActiveFile, name)) return true;
            EventStore.DeleteKillendar(name);
            return false;
        }

        /// <summary>Adopts a double-clicked .kcal once a Killendar is open.
        ///
        /// A file already in the data folder opens directly. An external file is copied there
        /// because a live Killendar must not write into Downloads or a network share.
        ///
        /// Confirm before copying an external file and changing the open Killendar.</summary>
        internal void AdoptPendingFile()
        {
            if (IsLocked) return;   // the file stays pending until the unlock
            string? path = App.PendingOpenFile;
            App.PendingOpenFile = null;
            if (path == null || !_store.IsOpen) return;

            // Already the open one - nothing to copy, nothing to ask.
            if (string.Equals(Path.GetFullPath(path), Path.GetFullPath(_store.FilePath),
                              StringComparison.OrdinalIgnoreCase))
                return;

            if (!EventStore.IsInDataDir(path))
            {
                var confirm = new ConfirmDialog(
                    string.Format(_host.Loc("Str_Kc_AddHead"), Path.GetFileName(path)),
                    _host.Loc("Str_Kc_AddBody"),
                    _host.Loc("Str_Btn_Add"),
                    _host.Loc("Str_Btn_Cancel")) { Owner = _host.Window };
                confirm.ShowDialog();
                if (!confirm.Confirmed) return;
            }

            // AdoptFile refreshes the view itself wherever the open Killendar changed.
            string status = AdoptFile(path);
            if (status.Length > 0) _host.SetStatus(status);
        }

        /// <summary>Sets, changes or removes the password on the open Killendar.</summary>
        internal void ToggleLock()
        {
            if (IsLocked || !_store.IsOpen) return;

            try
            {
                if (!_store.HasPassword)
                {
                    var dlg = new PasswordDialog(
                        _host.Loc("Str_Pw_SetHead"),
                        _host.Loc("Str_Pw_SetBody"),
                        _host.Loc("Str_Btn_Encrypt"),
                        showConfirm: true, showHint: true) { Owner = _host.Window };
                    KillerFamily.Windowing.DialogScale.Apply(dlg);
                    dlg.ShowDialog();
                    if (!dlg.Confirmed || string.IsNullOrEmpty(dlg.Password)) return;
                    if (dlg.Password != dlg.PasswordConfirm)
                    {
                        _host.SetStatus(_host.Loc("Str_Status_PwMismatch"));
                        return;
                    }
                    var outcome = _store.SetPassword(dlg.Password);
                    _password = dlg.Password;
                    outcome = AfterPasswordChange(outcome, _password);
                    if (!IsLocked) _host.SetStatus(WithBackupWarning(PasswordStatus(outcome, "Str_Status_Encrypted")));
                }
                else
                {
                    // An empty box on the change prompt means "remove the password", which is why
                    // this path does not reject a blank entry the way the set path does.
                    var dlg = new PasswordDialog(
                        _host.Loc("Str_Pw_ChangeHead"),
                        _host.Loc("Str_Pw_ChangeBody"),
                        _host.Loc("Str_Btn_Apply"),
                        showConfirm: true, showHint: true) { Owner = _host.Window };
                    KillerFamily.Windowing.DialogScale.Apply(dlg);
                    dlg.ShowDialog();
                    if (!dlg.Confirmed) return;
                    if (dlg.Password != dlg.PasswordConfirm)
                    {
                        _host.SetStatus(_host.Loc("Str_Status_PwMismatch"));
                        return;
                    }
                    var outcome = _store.SetPassword(string.IsNullOrEmpty(dlg.Password) ? null : dlg.Password);
                    _password = string.IsNullOrEmpty(dlg.Password) ? null : dlg.Password;
                    outcome = AfterPasswordChange(outcome, _password);
                    if (!IsLocked) _host.SetStatus(WithBackupWarning(PasswordStatus(outcome, _password != null
                        ? "Str_Status_PwChanged" : "Str_Status_PwRemoved")));
                }
            }
            catch (Exception ex)
            {
                _host.SetStatus(string.Format(_host.Loc("Str_Status_PwFailed"), ex.Message));
            }
            RefreshLockState();
        }

        /// <summary>A committed change that left its previous copy behind names that copy, and an
        /// unencrypted one asks to be deleted. A safety backup that failed before the change is
        /// reported too: the change went ahead without it.</summary>
        internal string PasswordStatus(PasswordChangeOutcome outcome, string successKey) =>
            WithSafetyBackup(outcome, outcome.RetainedBackup == null
                ? _host.Loc(successKey)
                : string.Format(_host.Loc(outcome.RetainedBackupIsUnencrypted
                    ? "Str_Status_PwPlainBackupKept" : "Str_Status_PwBackupKept"), outcome.RetainedBackup));

        private string WithSafetyBackup(PasswordChangeOutcome outcome, string status) =>
            outcome.SafetyBackupError == null ? status
                : status + " " + string.Format(_host.Loc("Str_Status_BackupFailed"), outcome.SafetyBackupError);

        /// <summary>A backup that could not be rewritten under the new password still opens with
        /// the old one, or with none; the user has to know which files to delete.</summary>
        private string WithBackupWarning(string status) =>
            _store.BackupsNotRekeyed.Count == 0 ? status
                : status + " " + string.Format(_host.Loc("Str_Status_BackupNotRekeyed"), string.Join(", ", _store.BackupsNotRekeyed));

        /// <summary>A password change can commit and still leave the store closed (the reopen kept
        /// failing). The new password is the one the file now needs, so it is tried once more; if the
        /// file still will not open, the app locks and asks for the password rather than showing a
        /// calendar that is not there.</summary>
        internal PasswordChangeOutcome AfterPasswordChange(PasswordChangeOutcome outcome, string? newPassword)
        {
            if (!outcome.ReopenNeeded || _store.IsOpen) return outcome;
            _password = newPassword;
            try { _store.Open(EventStore.ActivePath, newPassword); }
            catch (Exception) { try { _store.Close(); } catch (Exception) { } }
            if (_store.IsOpen)
            {
                // The rewritten file has now opened, so the previous copy the store kept while that
                // was unproven can go. One that will not delete is still reported.
                if (outcome.RetainedBackup == null) return outcome;
                try
                {
                    File.Delete(outcome.RetainedBackup);
                    return new PasswordChangeOutcome(null, false, safetyBackupError: outcome.SafetyBackupError);
                }
                catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
                {
                    return outcome;
                }
            }
            _password = null;
            IsLocked = true;
            _host.ShowLocked(true);
            _host.RefreshView();
            // The previous copy is the only one known to open, so it is named without the advice
            // to delete it that an unencrypted leftover gets after a change that reopened.
            string status = _host.Loc("Str_Pw_UnlockHead");
            if (outcome.RetainedBackup != null)
                status += " " + string.Format(_host.Loc("Str_Status_PwBackupKept"), outcome.RetainedBackup);
            _host.SetStatus(WithSafetyBackup(outcome, status));
            return outcome;
        }

        internal void RefreshLockState() => _host.ShowLockState(IsLocked || _store.HasPassword);

        /// <summary>The label is hidden when there is only the default Killendar and nothing is
        /// encrypted - the common case does not need the noise.</summary>
        internal void RefreshActiveLabel()
        {
            string name = _store.DisplayName;
            bool onlyDefault = string.Equals(EventStore.ActiveFile, EventStore.DefaultFileName,
                                             StringComparison.OrdinalIgnoreCase)
                               && EventStore.ListKillendars().Count <= 1;
            _host.ShowActiveKillendar(name, !(string.IsNullOrEmpty(name) || onlyDefault));
        }

        /// <summary>Reopens the active file from disk so changes made by another program become
        /// visible immediately. The session password is retained for encrypted Killendars.</summary>
        internal void ReloadActive()
        {
            if (IsLocked) return;
            if (!_host.ConfirmLeaveDraft()) return;
            bool restoreSidebar = _host.IsSidebarOpen;
            _host.CloseSidebar();
            _store.Close();
            if (!Open(exitOnCancel: false))
            {
                // The store is closed now, so the views must stop drawing what it held.
                _host.RefreshView();
                return;
            }
            _host.RefreshView();
            if (restoreSidebar) _host.RestoreSidebar();
            _host.SetStatus(_host.Loc("Str_Status_Reloaded"));
        }
    }
}
