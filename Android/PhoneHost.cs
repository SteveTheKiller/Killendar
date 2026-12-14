using System.Globalization;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Android;
using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.Text.Format;
using AndroidX.Core.Content;
using Killendar.Screens;
using SystemSettings = Android.Provider.Settings;

namespace Killendar.Phone
{
    /// <summary>What the screens ask of Android.</summary>
    internal sealed class PhoneHost(Activity activity) : Host
    {
        internal override string CacheFolder { get; } = activity.CacheDir!.AbsolutePath;
        internal override string Version { get; } = activity.PackageManager!.GetPackageInfo(activity.PackageName!, 0)!.VersionName ?? "";
        internal override string? AppFile => activity.ApplicationInfo?.SourceDir;

        // Asked of Android each time. The app sets .NET's own to the language that is chosen in it.
        internal override CultureInfo Region
        {
            get
            {
                string? tag = activity.Resources?.Configuration?.Locales?.Get(0)?.ToLanguageTag();
                try { return tag == null ? base.Region : CultureInfo.GetCultureInfo(tag); }
                catch (CultureNotFoundException) { return base.Region; }
            }
        }

        internal override bool? Uses24Hours => DateFormat.Is24HourFormat(activity);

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

        internal override IFingerprint? Fingerprint { get; } = new Fingerprint(activity);
        internal override Action<string, string>? Share => Send;

        internal override Avalonia.Thickness? FullScreenEdges(double scale)
        {
            if (OperatingSystem.IsAndroidVersionAtLeast(30)) return null;
            return activity.Window?.DecorView.RootWindowInsets?.DisplayCutout is { } cut
                ? new(cut.SafeInsetLeft / scale, cut.SafeInsetTop / scale, cut.SafeInsetRight / scale, cut.SafeInsetBottom / scale) : default(Avalonia.Thickness);
        }

        internal override void HideFromSwitcher(bool hide)
        {
            if (OperatingSystem.IsAndroidVersionAtLeast(33)) activity.SetRecentsScreenshotEnabled(!hide);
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

        internal override void Log(Exception problem) => Android.Util.Log.Error("Killendar", problem.ToString());
    }
}
