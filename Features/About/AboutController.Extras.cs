using System;
using System.ComponentModel;
using Killendar.Controls;
using Killendar.Services;

namespace Killendar.Features.About
{
    /// <summary>What Update now asks the window before the app shuts down: a pending appointment
    /// draft is never dropped without a prompt, and the window's normal close prompt cannot run
    /// once the shutdown has started.</summary>
    internal interface IAboutDraftGuard
    {
        /// <summary>True when there is nothing to lose or the user chose to discard it.</summary>
        bool ConfirmDraftBeforeExit();
    }

    /// <summary>APP-OWNED: Killendar's hooks into the shared About controller.</summary>
    internal sealed partial class AboutController
    {
        /// <summary>Fills the App Settings window (Shell/AppSettings.cs) with what the settings and
        /// the registry hold right now. The About card carried these rows once; it shows none of
        /// them now.</summary>
        internal void ShowSettings()
        {
            _host.StartupUpdateCheck = StartupCheckEnabled;
            if (_host is IAboutStartup startup)
                startup.StartWithWindows = KillerFamily.Deployment.StartupRegistration.IsEnabled(Services.AppInfo.DisplayName);
            if (_host is IAboutTray tray) tray.CloseToTray = CloseToTrayEnabled;
        }

        // No startup update prompt under --demo, so captures stay clean.
        partial void SkipStartupCheck(ref bool skip) => skip |= App.IsDemo;

        // The update ends in Application.Shutdown(), after which OnClosing no longer asks.
        partial void ConfirmUpdateShutdown(ref bool proceed) => proceed &= AllowsShutdown(_host);

        /// <summary>False when the host holds a draft the user chose to keep editing.</summary>
        internal static bool AllowsShutdown(object host) =>
            host is not IAboutDraftGuard guard || guard.ConfirmDraftBeforeExit();

        /// <summary>Whether the app may close for an update now. The draft question comes first, because it can stay up
        /// longer than the new version waits, and closing after that would close for nothing. <paramref name="waiting"/>
        /// answers null when nothing can say.</summary>
        internal static bool MayCloseForUpdate(object host, Func<bool?> waiting) => AllowsShutdown(host) && waiting() != false;

#if NET48 || WINDOWS
        // The new version takes seconds to get ready, with the window open for more changes, so a draft is asked about again.
        partial void ShutdownForUpdate(ref bool handled)
        {
            if (MayCloseForUpdate(_host, () => SelfUpdate.Pending?.StillWaiting)) return;
            handled = true;
            // Off this thread, because ending the waiting copy can take a moment. The button comes back once it's gone.
            if (SelfUpdate.Pending is { } waiting) System.Threading.Tasks.Task.Run(waiting.Cancel);
        }
#endif

        partial void UpdateNotVerified(Exception failure) => Tell(_host.Loc("Str_About_UpdateNotVerified"));

        partial void UpdateHandoffFailed(Exception failure)
        {
            if (HandoffFailureText(failure, _host.Loc) is string text) Tell(text);
        }

        private void Tell(string text) =>
            new ConfirmDialog(AppInfo.DisplayName, text, _host.Loc("Str_Btn_OK"), notice: true) { Owner = _host.Window }.ShowDialog();

        private const int UacDeclined = 1223;

        /// <summary>What to tell the user, or null when the user said no to the UAC prompt.</summary>
        internal static string? HandoffFailureText(Exception failure, Func<string, string> loc) =>
            failure is Win32Exception { NativeErrorCode: UacDeclined } ? null : string.Format(loc("Str_About_UpdateFailed"), failure.Message);
    }
}
