using System.Globalization;
using Avalonia.Input.Platform;
using Avalonia.Platform.Storage;
using KillerFamily.Sync;

namespace Killendar.Screens
{
    /// <summary>What only the system the app runs on can do. What Avalonia offers itself, such as
    /// picking files, the keyboard and the status bar, is not here. Where the calendars and the settings
    /// are kept is the engine's own affair (AppPaths), and has to be told before it is first used.</summary>
    internal class Host
    {
        /// <summary>A folder whose files may disappear between two runs.</summary>
        internal virtual string CacheFolder => Path.GetTempPath();

        internal virtual string Version => "";

        /// <summary>The phone's own language and region, whatever the app is set to.</summary>
        internal virtual CultureInfo Region => CultureInfo.CurrentCulture;

        /// <summary>The phone's own switch for the 24-hour clock, which the region does not know about.
        /// Null where there is none.</summary>
        internal virtual bool? Uses24Hours => null;

        /// <summary>Who signed the app, and the SHA-256 of the certificate. The system has checked the
        /// signature before it installed the app. Null when there is none.</summary>
        internal virtual (string Publisher, string Thumbprint)? Signature => null;

        /// <summary>The file the app was installed from, whose SHA-256 is on About. Null where there is nothing to
        /// compare it with, as in the copy from Google Play. About then leaves the line out.</summary>
        internal virtual string? AppFile => null;

        /// <summary>Hands a file to the system's share menu. Null where there is none.</summary>
        internal virtual Action<string, string>? Share => null;

        internal virtual IFingerprint? Fingerprint => null;

        /// <summary>Where the keys for sync are kept, and the ways to the other devices. The same one for as long as the process
        /// runs, because nothing may sync twice at once. Null where there is none, and then the app has no sync.</summary>
        internal virtual SyncMeans? SyncMeans => null;

        /// <summary>Tells right away whether the device has a network, and again whenever that changes, from any thread. What it
        /// returns ends that. Null where the system says it by itself.</summary>
        internal virtual IDisposable? WatchNetwork(Action<bool> now) => null;

        /// <summary>What its owner calls this device, for the list of those that sync.</summary>
        internal virtual string DeviceName => "";

        /// <summary>Keeps the screen on while there is a code on it that would be gone with the lock.</summary>
        internal virtual void StayAwake(bool on) { }

        /// <summary>Copies something that no keyboard or preview should show.</summary>
        internal virtual Task CopySecret(IClipboard clipboard, string text) => clipboard.SetTextAsync(text);

        /// <summary>Asks where a new file shall go, and gives what to write it into. Null when nobody picked a place.</summary>
        internal virtual async Task<Stream?> NewFile(IStorageProvider files, FilePickerSaveOptions options) =>
            await files.SaveFilePickerAsync(options) is { } file ? await file.OpenWriteAsync() : null;

        /// <summary>The plan in <see cref="ReminderBook"/> is another one. The system shows what is due, takes
        /// back what no longer is, and wakes for the next.</summary>
        internal virtual void Remind() { }

        /// <summary>Whether the person lets the app show notifications. Null where nobody has to.</summary>
        internal virtual bool? MayRemind => null;

        /// <summary>Asks for that, or opens the system's settings where it may not ask anymore.</summary>
        internal virtual void AskToRemind() { }

        /// <summary>False where a swipe from the edge would stop going back if the navigation bar were hidden.
        /// Full screen then hides only the status bar, which the host does itself.</summary>
        internal virtual bool CanHideNavigation => true;

        /// <summary>Full screen was switched on or off, or has to be set again.</summary>
        internal virtual void FullScreenSet(bool on) { }

        /// <summary>What the camera takes of the screen while the system's bars are hidden. Only where the
        /// system goes on counting a hidden bar as covered, which Android did before 11. Otherwise null.</summary>
        internal virtual Avalonia.Thickness? FullScreenEdges(double scale) => null;

        /// <summary>The camera in the top edge of the screen, measured from the top left. Null where there is none.</summary>
        internal virtual Avalonia.Rect? CameraHole(double scale) => null;

        /// <summary>The camera in the left or the right edge, where a phone on its side has it, measured from the
        /// top left. Null where there is none.</summary>
        internal virtual Avalonia.Rect? SideCamera(double scale, bool right) => null;

        /// <summary>Keeps the picture of the app in the list of open apps empty.</summary>
        internal virtual void HideFromSwitcher(bool hide) { }

        internal virtual void Log(Exception problem) => System.Diagnostics.Trace.WriteLine(problem);
    }

    /// <summary>Passwords that only a registered fingerprint gets out again. Each is kept under the name
    /// of its file.</summary>
    internal interface IFingerprint
    {
        /// <summary>The phone has a reader and somebody's finger is registered on it.</summary>
        bool IsReady { get; }

        bool Holds(string name);

        /// <summary>Asks for the finger, then keeps the password. False when the person called it off.</summary>
        Task<bool> Keep(string name, string password, string title, string cancel);

        /// <summary>Asks for the finger and returns the password. Null when the person called it off or
        /// the system no longer gives it out, such as after a new finger was registered. Holds tells
        /// the two apart.</summary>
        Task<string?> Get(string name, string title, string cancel);

        void Forget(string name);
    }
}
