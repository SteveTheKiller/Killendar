// The right-click list on the dock or taskbar icon. Linux/Package/Killendar.desktop has the list; each action starts Killendar with
// one of these, and a second launch hands it to the running one. Exit is handled before the app starts (Program.cs).
namespace Killendar
{
    internal static class DockList
    {
        internal const string New = "--new-appointment", Today = "--today", Search = "--search";

        /// <summary>The action a launch asks for, or null.</summary>
        internal static string? From(string[] args) => args is [New or Today or Search] ? args[0] : null;
    }
}

namespace Killendar.Shell
{
    public partial class MainWindow
    {
        /// <summary>The action that waits for the calendar to open, or for its password.</summary>
        private string? _dockAction = DockList.From(App.Args);
        private bool _started;

        /// <summary>Exit was picked while a password was being asked for. It goes on once that prompt is closed.</summary>
        private bool _exitAsked;

        private void InitializeDockList()
        {
            AfterStartup = () =>
            {
                _started = true;
                if (_exitAsked) { ExitForGood(); return; }
                TellFailedUpdate();
                HandleDockAction();
            };
            _tray.ExitPicked = ExitForGood;
        }

        // Wayland can't bring back a minimized window that has a dialog open, so a start that is minimized asks for the password
        // once the window is up. Without one the calendar opens at once, and its reminders arrive.
        partial void HoldStartup(ref System.Action start)
        {
            if (!App.OnWayland || !App.Args.Contains(KillerFamily.Deployment.StartupRegistration.MinimizedArgument) || !Services.EventStore.ActiveIsEncrypted()) return;
            var open = start;
            start = () => App.OnceSeen(this, open);
        }

        private Avalonia.Threading.DispatcherTimer? _unlockSoon;
        private bool _unlockNow;

        // A window on its way back isn't ready for the prompt. X11 tells it its place a moment later, and the prompt would be centered on the
        // wrong one. On Wayland a minimized window is only no longer active, so there the prompt waits until the window is in front.
        partial void HoldUnlockPrompt(ref bool hold)
        {
            if (_unlockNow) return;
            hold = true;
            if (_unlockSoon == null)
            {
                _unlockSoon = new() { Interval = System.TimeSpan.FromSeconds(0.2) };
                _unlockSoon.Tick += (_, _) =>
                {
                    _unlockSoon.Stop();
                    if (App.OnWayland && !IsActive) return;   // coming to the front asks again
                    _unlockNow = true;
                    try { AskToUnlockWhenSeen(); }
                    finally { _unlockNow = false; }
                };
            }
            _unlockSoon.Start();   // one that runs already goes on, so typing doesn't keep putting it off
        }

        // The action would close the card before anyone read it, so the card keeps for the next start.
        partial void HoldWhatsNew(ref bool skip) => skip |= _dockAction != null;

        /// <summary>Exit in the tray's menu or the dock's list. It asks for no password: only a draft is asked about.</summary>
        internal void ExitForGood()
        {
            if (_tray.AskingDialog() is Controls.PasswordDialog prompt && (_unlockAsking || !_started))
            {
                _exitAsked = true;
                prompt.Close();
                return;
            }
            _exitAsked = false;
            bool locked = _security.IsLocked, asking = _unlockAsking;
            if (locked) _unlockAsking = true;   // bringing the window back would ask for the password
            _tray.Exit();
            if (!locked || _closeFaded) return;   // on its way out, and still not asking
            _unlockAsking = asking;
            if (_tray.AskingDialog() != null) return;   // it gets its answer first
            _unlockDeclined = false;
            AskToUnlockWhenSeen();   // the draft was kept, so its calendar has to open
        }

        internal void RunDockAction(string action)
        {
            // A dialog gets its answer first, and the action isn't kept for later. The password prompt is the one it waits for.
            if (_started && !_unlockAsking && _tray.AskingDialog() != null) { ShowFromTray(); return; }
            _dockAction = action;
            ShowWithKeyboard(() =>   // a locked calendar can ask for its password on the way, and run the action
            {
                if (!IsVisible) { _dockAction = null; return; }   // put away again while it waited
                if (_dockAction != null && _started && _security.IsLocked && !_unlockAsking) AskToUnlock();
                HandleDockAction();
            });
        }

        /// <summary>Brings the window back, then goes on once it has the keyboard. Wayland gives it a moment later, and a dialog
        /// opened before that loses it to the window behind it. A desktop can refuse it too, so the wait is short. X11 tells the window
        /// its place just after that, and a dialog opened in between is centered as if it were in the corner of the screen.</summary>
        private void ShowWithKeyboard(System.Action then)
        {
            if (IsVisible && IsActive) { ShowFromTray(); then(); return; }
            var wait = new Avalonia.Threading.DispatcherTimer { Interval = System.TimeSpan.FromSeconds(1) };
            void Came(object? sender, System.EventArgs e) => wait.Interval = System.TimeSpan.FromSeconds(0.2);
            Activated += Came;
            wait.Tick += (_, _) =>
            {
                wait.Stop();
                Activated -= Came;
                then();
            };
            ShowFromTray();
            wait.Start();
        }

        partial void AfterUnlockPrompt()
        {
            if (_exitAsked) { _dockAction = null; ExitForGood(); return; }
            HandleDockAction();
            _dockAction = null;   // canceled, so a later unlock doesn't bring it up
        }

        private void HandleDockAction()
        {
            if (_dockAction is not { } action || !_started || _security.IsLocked) return;
            _dockAction = null;
            if (!_store.IsOpen) return;   // it couldn't be opened, and the status bar says why
            if (_tray.AskingDialog() is { } dialog) { dialog.Activate(); return; }
            // One card at a time, as App Settings does it.
            // Closed at once: a card still fading out keeps the keyboard, and typing has to reach the new appointment's title.
            foreach (var card in new[] { AboutOverlay, ShortcutsOverlay, WhatsNewOverlay })
            {
                if (!card.IsVisible) continue;
                card.Visibility = System.Windows.Visibility.Collapsed;
                OnOverlayHidden(card);
            }
            switch (action)
            {
                case DockList.New: _calendar.NewAtAnchor(); break;
                case DockList.Today: _calendar.GoToday(); break;
                case DockList.Search: OpenSearch(); break;
            }
        }
    }
}
