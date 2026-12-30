using System.Globalization;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Android;
using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.Text.Format;
using AndroidX.Core.Content;
using Avalonia.Input.Platform;
using Killendar.Screens;
using KillerFamily.Sync;
using SystemSettings = Android.Provider.Settings;

namespace Killendar.Phone
{
    /// <summary>What the app asks of Android while there is no window.</summary>
    internal class QuietHost(Context app) : Host
    {
        // Asked of Android each time. The app sets .NET's own to the language that is chosen in it.
        internal override CultureInfo Region
        {
            get
            {
                string? tag = app.Resources?.Configuration?.Locales?.Get(0)?.ToLanguageTag();
                try { return tag == null ? base.Region : CultureInfo.GetCultureInfo(tag); }
                catch (CultureNotFoundException) { return base.Region; }
            }
        }

        internal override bool? Uses24Hours => DateFormat.Is24HourFormat(app);
        internal override string CacheFolder { get; } = app.CacheDir!.AbsolutePath;
        internal override SyncMeans? SyncMeans => PhoneSync.Means;
        internal override IFingerprint? Fingerprint => new Fingerprint(app);   // enough to forget, while asking needs the window
        internal override void Log(Exception problem) => Android.Util.Log.Error("Killendar", problem.ToString());
    }

    /// <summary>What the screens ask of Android.</summary>
    internal sealed class PhoneHost(Activity activity) : QuietHost(activity.ApplicationContext!)
    {
        internal override string Version { get; } = activity.PackageManager!.GetPackageInfo(activity.PackageName!, 0)!.VersionName ?? "";
#if !FOR_PLAY
        internal override string? AppFile => activity.ApplicationInfo?.SourceDir;
#endif

        internal override (string Publisher, string Thumbprint)? Signature
        {
            get
            {
                var signers = activity.PackageManager!.GetPackageInfo(activity.PackageName!, PackageInfoFlags.SigningCertificates)?.SigningInfo?.GetApkContentsSigners();
                if (signers is not { Length: > 0 } || signers[0].ToByteArray() is not { } bytes) return null;
                using var certificate = X509CertificateLoader.LoadCertificate(bytes);
                return (certificate.GetNameInfo(X509NameType.SimpleName, forIssuer: false), Convert.ToHexString(SHA256.HashData(bytes)));
            }
        }

        // ---- Sync ----

        internal override IDisposable WatchNetwork(Action<bool> now) => new NetworkWatch(activity.ApplicationContext!, now);

        internal override string DeviceName =>
            SystemSettings.Global.GetString(activity.ContentResolver, SystemSettings.Global.DeviceName) is { Length: > 0 } name ? name : Android.OS.Build.Model ?? "Android";

        internal override void StayAwake(bool on)
        {
            if (on) activity.Window?.AddFlags(Android.Views.WindowManagerFlags.KeepScreenOn);
            else activity.Window?.ClearFlags(Android.Views.WindowManagerFlags.KeepScreenOn);
        }

        // From Android 13 on, a corner of the screen shows what was copied, and dots for something like this.
        internal override Task CopySecret(IClipboard clipboard, string text)
        {
            if (activity.GetSystemService(Context.ClipboardService) is not ClipboardManager board || ClipData.NewPlainText("", text) is not { Description: { } about } clip) return base.CopySecret(clipboard, text);
            var secret = new Android.OS.PersistableBundle();
            secret.PutBoolean("android.content.extra.IS_SENSITIVE", true);
            about.Extras = secret;
            board.PrimaryClip = clip;
            return Task.CompletedTask;
        }

        internal override IFingerprint? Fingerprint { get; } = new Fingerprint(activity);
        internal override Action<string, string>? Share => Send;

        // Android before 11 takes no Back swipe while an app hides the navigation bar.
        internal override bool CanHideNavigation => OperatingSystem.IsAndroidVersionAtLeast(30) || !SwipesBack;

        /// <summary>The phone is set to swipes instead of navigation buttons. Xiaomi had them before Android did.</summary>
        private bool SwipesBack => SystemSettings.Secure.GetInt(activity.ContentResolver, "navigation_mode", 0) == 2
            || SystemSettings.Global.GetInt(activity.ContentResolver, "force_fsg_nav_bar", 0) == 1;

        internal override void FullScreenSet(bool on)
        {
            if (activity.Window is not { } window) return;
            if (OperatingSystem.IsAndroidVersionAtLeast(30))
            {
                // Avalonia asks for bars that a swipe brings back for a moment. Android then takes no Back swipe.
                if (on && window.InsetsController is { } bars) bars.SystemBarsBehavior = 1;   // BEHAVIOR_DEFAULT, which has that name only since Android 12
            }
            else if (on && SwipesBack) window.AddFlags(Android.Views.WindowManagerFlags.Fullscreen);
            else window.ClearFlags(Android.Views.WindowManagerFlags.Fullscreen);
        }

        internal override Avalonia.Thickness? FullScreenEdges(double scale)
        {
            if (OperatingSystem.IsAndroidVersionAtLeast(30)) return null;
            var insets = activity.Window?.DecorView.RootWindowInsets;
            double shown = CanHideNavigation ? 0 : insets?.StableInsetBottom ?? 0;
            return insets?.DisplayCutout is { } cut
                ? new(cut.SafeInsetLeft / scale, cut.SafeInsetTop / scale, cut.SafeInsetRight / scale, Math.Max(shown, cut.SafeInsetBottom) / scale) : new(0, 0, 0, shown / scale);
        }

        internal override Avalonia.Rect? CameraHole(double scale) => Place(Cutout?.BoundingRectTop, scale);

        internal override Avalonia.Rect? SideCamera(double scale, bool right) => Place(right ? Cutout?.BoundingRectRight : Cutout?.BoundingRectLeft, scale);

        private Android.Views.DisplayCutout? Cutout => activity.Window?.DecorView.RootWindowInsets?.DisplayCutout;

        private static Avalonia.Rect? Place(Android.Graphics.Rect? hole, double scale) => hole is { IsEmpty: false }
            ? new(hole.Left / scale, hole.Top / scale, hole.Width() / scale, hole.Height() / scale) : null;

        internal override void HideFromSwitcher(bool hide)
        {
            if (OperatingSystem.IsAndroidVersionAtLeast(33)) { activity.SetRecentsScreenshotEnabled(!hide); return; }
            // Android 10 to 12 have no switch for the recents picture alone. Secure blanks it, and
            // screenshots with it, for as long as a calendar with a password is open.
            if (hide) activity.Window?.AddFlags(Android.Views.WindowManagerFlags.Secure);
            else activity.Window?.ClearFlags(Android.Views.WindowManagerFlags.Secure);
        }

        private void Send(string path, string mime)
        {
            var file = FileProvider.GetUriForFile(activity, activity.PackageName + ".files", new Java.IO.File(path));
            var send = new Intent(Intent.ActionSend);
            send.SetType(mime);
            send.PutExtra(Intent.ExtraStream, file);
            send.AddFlags(ActivityFlags.GrantReadUriPermission);
            send.ClipData = ClipData.NewRawUri("", file);   // the permission goes to whichever app is picked
            var choice = Intent.CreateChooser(send, (string?)null)!;
            choice.PutExtra(Intent.ExtraExcludeComponents, new Android.OS.IParcelable[] { activity.ComponentName! });   // this app takes calendar files too
            activity.StartActivity(choice);
        }

        // ---- Reminders ----

        private const string Asked = "AskedAndroidToNotify";
        private const int Question = 1;

        internal override void Remind() => ReminderAlarms.Update(activity.ApplicationContext!);

        internal override bool? MayRemind => ReminderAlarms.MayShow(activity);

        internal override void AskToRemind()
        {
            // Android asks twice at most, and then says no by itself without showing anything.
            if (OperatingSystem.IsAndroidVersionAtLeast(33) && activity.CheckSelfPermission(Manifest.Permission.PostNotifications) != Permission.Granted
                && (!Options.Is(Asked) || activity.ShouldShowRequestPermissionRationale(Manifest.Permission.PostNotifications)))
            {
                Options.Set(Asked, true);
                activity.RequestPermissions([Manifest.Permission.PostNotifications], Question);
                return;
            }
            // Before Android 13 notifications are on until they are turned off, so there is nothing to ask at first.
            activity.StartActivity(new Intent(SystemSettings.ActionAppNotificationSettings).PutExtra(SystemSettings.ExtraAppPackage, activity.PackageName));
        }
    }
}
