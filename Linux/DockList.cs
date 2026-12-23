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

        private void InitializeDockList() => AfterStartup = () => { _started = true; HandleDockAction(); };

        internal void RunDockAction(string action)
        {
            // A dialog gets its answer first, and the action isn't kept for later. The password prompt is the one it waits for.
            if (_started && !_unlockAsking && _tray.AskingDialog() != null) { ShowFromTray(); return; }
            _dockAction = action;
            ShowFromTray();   // a locked calendar can ask for its password in here, and run the action
            if (_dockAction != null && _started && _security.IsLocked && !_unlockAsking) AskToUnlock();
            HandleDockAction();
        }

        partial void AfterUnlockPrompt()
        {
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
            foreach (var card in new[] { AboutOverlay, ShortcutsOverlay, WhatsNewOverlay })
                if (card.IsVisible) FadeOverlayOut(card);
            switch (action)
            {
                case DockList.New: _calendar.NewAtAnchor(); break;
                case DockList.Today: _calendar.GoToday(); break;
                case DockList.Search: OpenSearch(); break;
            }
        }
    }
}
