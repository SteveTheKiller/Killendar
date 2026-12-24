using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.OS;
using Android.Provider;
using Android.Runtime;
using Android.Views;
using Avalonia;
using Avalonia.Android;
using Avalonia.Themes.Simple;
using Killendar.Screens;

namespace Killendar.Phone
{
    [Android.App.Application]
    public sealed class PhoneApplication(nint handle, JniHandleOwnership transfer) : AvaloniaAndroidApplication<PhoneApp>(handle, transfer)
    {
        // Before anything of the engine is used, because it looks once for where its files are. A reminder
        // starts the app without its window, so this cannot wait for that.
        public override void OnCreate()
        {
            System.Environment.SetEnvironmentVariable(AppPaths.ProfileRootVariable, FilesDir!.AbsolutePath);
            base.OnCreate();
        }
    }

    public sealed class PhoneApp : Avalonia.Application
    {
        public override void Initialize() => Styles.Add(new SimpleTheme());
    }

    /// <summary>The app's only window. Turning the phone or changing its settings leaves it as it is.</summary>
    [Activity(Name = "net.killendar.Main", Label = "Killendar", MainLauncher = true, Exported = true, Theme = "@style/App", LaunchMode = LaunchMode.SingleTask,
        ConfigurationChanges = ConfigChanges.Orientation | ConfigChanges.ScreenSize | ConfigChanges.SmallestScreenSize | ConfigChanges.ScreenLayout | ConfigChanges.UiMode
            | ConfigChanges.Keyboard | ConfigChanges.KeyboardHidden | ConfigChanges.Navigation | ConfigChanges.Density | ConfigChanges.FontScale | ConfigChanges.Locale | ConfigChanges.LayoutDirection)]
    // A Killendar has no type of its own, so other apps hand it on as plain bytes.
    [IntentFilter([Intent.ActionView, Intent.ActionSend], Categories = [Intent.CategoryDefault], DataMimeTypes = ["text/calendar", "text/x-vcalendar", "application/ics", "application/octet-stream"])]
    // The code that another device shows for sync. Android only gives this app the website's links if the site names its signing key.
    [IntentFilter([Intent.ActionView], Categories = [Intent.CategoryDefault, Intent.CategoryBrowsable], DataScheme = "https", DataHost = "killendar.net", DataPath = "/join", AutoVerify = true)]
    public sealed class MainActivity : AvaloniaMainActivity
    {
        private AppView? _app;
        private ScreenOff? _screen;

        // Avalonia reads the Back key as Escape, and then Android reports Back as well: one press would close
        // two things, or close a page and leave the app. Only Android's report is let through.
        public override bool DispatchKeyEvent(KeyEvent? e) =>
            e is { KeyCode: Keycode.Back } ? e.Dispatch(this, Window?.DecorView.KeyDispatcherState, this) : base.DispatchKeyEvent(e);

        protected override void OnCreate(Bundle? savedInstanceState)
        {
            base.OnCreate(savedInstanceState);
            _app = new AppView(new PhoneHost(this));
            Content = _app;
            _screen = new ScreenOff(_app.ScreenLocked);
            RegisterReceiver(_screen, new IntentFilter(Intent.ActionScreenOff));
            // Opened again from the list of apps, Android hands over once more what it was first opened with.
            if (savedInstanceState == null && Intent is { } first && !first.Flags.HasFlag(ActivityFlags.LaunchedFromHistory)) Take(first);
        }

        protected override void OnNewIntent(Intent? intent)
        {
            base.OnNewIntent(intent);
            if (intent != null) Take(intent);
        }

        // A tapped reminder, the code from another device's screen, or a file from another app.
        private async void Take(Intent intent)
        {
            if (_app is not { } app) return;
            try
            {
                if (intent.GetStringExtra(ReminderAlarms.Key) is { } reminder) { app.OpenReminder(reminder); return; }
                if (intent is { Action: Intent.ActionView, Data: { Scheme: "https" } link }) { app.OpenLink(link.ToString() ?? ""); return; }
                var file = intent.Action switch
                {
                    Intent.ActionView => intent.Data,
                    Intent.ActionSend => OperatingSystem.IsAndroidVersionAtLeast(33)
                        ? (Android.Net.Uri?)intent.GetParcelableExtra(Intent.ExtraStream, Java.Lang.Class.FromType(typeof(Android.Net.Uri)))
                        : (Android.Net.Uri?)intent.GetParcelableExtra(Intent.ExtraStream),
                    _ => null,
                };
                // Only what another app gives. A path could name one of this app's own files.
                if (file is not { Scheme: ContentResolver.SchemeContent } || file.Authority == PackageName + ".files" || ContentResolver?.OpenInputStream(file) is not { } from) return;
                await using (from) await Transfer.Receive(app, from, NameOf(file));
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                app.Host.Log(ex);
                app.Toast(app.Kit.W.Of("Status_ImportFailed", ex.Message));
            }
        }

        private string NameOf(Android.Net.Uri file)
        {
            using var found = ContentResolver!.Query(file, [IOpenableColumns.DisplayName], null, null, null);
            string? name = found?.MoveToFirst() == true ? found.GetString(0) : null;
            return Path.GetFileName(name ?? file.LastPathSegment ?? "");   // the name comes from another app
        }

        // Android before 11 brings the bars back for a question such as the one about notifications, and
        // then leaves them there, over the app.
        public override void OnWindowFocusChanged(bool hasFocus)
        {
            base.OnWindowFocusChanged(hasFocus);
            if (hasFocus && Options.Is("FullScreen")) _app?.ApplyFullScreen();
        }

        protected override void OnStart()
        {
            base.OnStart();
            _app?.Returned();
            _app?.FollowPhone();
        }

        protected override void OnStop()
        {
            _app?.Left();
            base.OnStop();
        }

        protected override void OnDestroy()
        {
            if (_screen != null) UnregisterReceiver(_screen);
            // Android can keep the process, and the next window starts from the beginning.
            _app?.Ended();
            (_screen, _app) = (null, null);
            base.OnDestroy();
        }

        private sealed class ScreenOff(Action off) : BroadcastReceiver
        {
            public override void OnReceive(Context? context, Intent? intent) => off();
        }
    }
}
