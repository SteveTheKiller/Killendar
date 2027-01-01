using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Reflection;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input.Platform;
using Avalonia.Platform.Storage;
using Avalonia.Themes.Simple;
using Avalonia.Threading;
using Avalonia.VisualTree;
using KillerFamily.Sync;
using Killendar.Models;
using Killendar.Services;
using Killendar.Tests;
using Xunit;

// The engine's settings and category colors are one set per process.
[assembly: CollectionBehavior(DisableTestParallelization = true)]

namespace Killendar.Screens.Tests
{
    public sealed class TestApp : Application
    {
        public override void Initialize() => Styles.Add(new SimpleTheme());

        public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<TestApp>().UseSkia().WithInterFont()
            .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false });
    }

    internal sealed class TestHost : Host
    {
        internal override string CacheFolder { get; } = Directory.CreateDirectory(Path.Combine(TestScratch.Profile, "cache")).FullName;
        internal override string Version => "2.0.0";
        internal override CultureInfo Region => CultureInfo.GetCultureInfo("en-US");
        internal bool? Clock { get; set; }
        internal override bool? Uses24Hours => Clock;
        internal (string Publisher, string Thumbprint)? Signed { get; set; }
        internal override (string Publisher, string Thumbprint)? Signature => Signed;
        internal string? App { get; set; }
        internal override string? AppFile => App;
        internal override IFingerprint? Fingerprint => Finger;
        internal override Action<string, string>? Share => (path, _) => Shared.Add(path);
        internal Thickness? Edges { get; set; }
        internal override Thickness? FullScreenEdges(double scale) => Edges;
        internal Rect? Hole { get; set; }
        internal override Rect? CameraHole(double scale) => Hole;
        /// <summary>The camera of a phone on its side.</summary>
        internal Rect? SideHole { get; set; }
        internal override Rect? SideCamera(double scale, bool right) => SideHole is { } hole && hole.X > 0 == right ? hole : null;
        internal TestFinger? Finger { get; set; }
        internal List<string> Shared { get; } = [];
        internal bool Hidden { get; private set; }
        internal List<Exception> Problems { get; } = [];
        internal override void HideFromSwitcher(bool hide) => Hidden = hide;
        internal int Reminded { get; private set; }
        internal override void Remind() => Reminded++;
        internal bool? Allowed { get; set; }
        internal override bool? MayRemind => Allowed;
        internal int Asked { get; private set; }
        internal override void AskToRemind() => Asked++;
        internal override void Log(Exception problem) => Problems.Add(problem);
        internal SyncMeans? Means { get; init; }
        internal override SyncMeans? SyncMeans => Means;
        internal override string DeviceName => "Pixel 8a";
        /// <summary>Tells the app whether there is a network. Null when it doesn't want to know.</summary>
        internal Action<bool>? Network { get; private set; }
        internal override IDisposable WatchNetwork(Action<bool> now) { (Network = now)(true); return new End(() => Network = null); }
        private sealed class End(Action end) : IDisposable { public void Dispose() => end(); }
        internal bool IsAwake { get; private set; }
        internal override void StayAwake(bool on) => IsAwake = on;
        internal List<string> Copied { get; } = [];
        internal override Task CopySecret(IClipboard clipboard, string text) { Copied.Add(text); return Task.CompletedTask; }
        /// <summary>What somebody does when they are asked where a file shall go.</summary>
        internal Func<string, Stream?> Picks { get; set; } = _ => null;
        internal override Task<Stream?> NewFile(IStorageProvider files, FilePickerSaveOptions options) => Task.FromResult(Picks(options.SuggestedFileName + "." + options.DefaultExtension));
    }

    internal sealed class TestFinger : IFingerprint
    {
        internal Dictionary<string, string> Kept { get; } = [];
        public bool IsReady => true;
        public bool Holds(string name) => Kept.ContainsKey(name);
        public Task<bool> Keep(string name, string password, string title, string cancel) { Kept[name] = password; return Task.FromResult(true); }
        internal bool Drops { get; init; }   // as a phone does after another finger was registered
        public Task<string?> Get(string name, string title, string cancel) { if (Drops) Forget(name); return Task.FromResult(Kept.GetValueOrDefault(name)); }
        public void Forget(string name) => Kept.Remove(name);
    }

    /// <summary>The whole app in a window that exists only in memory, the size of a phone, and a finger.
    /// It starts without any file. Prepare puts calendars there before the app starts.</summary>
    internal sealed class Phone
    {
        private static readonly HeadlessUnitTestSession Session = HeadlessUnitTestSession.StartNew(typeof(TestApp));

        internal TestHost Host { get; }
        internal AppView App { get; private set; }
        internal Window Window { get; private set; }
        internal DateTimeOffset Now { get; set; } = new(2026, 12, 13, 12, 0, 0, TimeSpan.Zero);

        private Phone(double width, double height, TestFinger? finger, SyncMeans? sync)
        {
            Host = new TestHost { Finger = finger, Means = sync };
            AppView.Moves = false;
            Start(width, height);
        }

        [MemberNotNull(nameof(App), nameof(Window))]
        private void Start(double width, double height)
        {
            App = new AppView(Host, () => Now);
            Window = new Window { Width = width, Height = height, Content = App };
            Window.Show();
            Settle();
        }

        /// <summary>The window goes for good, and the next one opens in the same process.</summary>
        internal void Again() { Gone(); Back(); }

        internal void Gone()
        {
            App.Ended();
            Assert.Null(App.Sync);
            Assert.Null(Host.Network);
            Window.Close();
        }

        internal void Back() => Start(Window.Width, Window.Height);

        internal static Task Run(Func<Phone, Task> test, Action? prepare = null, double width = 360, double height = 720, TestFinger? finger = null, Func<SyncMeans>? sync = null) =>
            Session.Dispatch(async () =>
            {
                Fresh();
                prepare?.Invoke();
                var phone = new Phone(width, height, finger, sync?.Invoke());
                try
                {
                    await test(phone);
                    Assert.Empty(phone.App.Kit.W.Missing);
                }
                finally { phone.App.Ended(); phone.Window.Close(); }
                return true;
            }, CancellationToken.None);

        internal static Task Run(Action<Phone> test, Action? prepare = null, double width = 360, double height = 720, TestFinger? finger = null) =>
            Run(phone => { test(phone); return Task.CompletedTask; }, prepare, width, height, finger);

        // New settings and an empty folder. The engine reads where they are once for the whole process.
        private static void Fresh()
        {
            string folder = Directory.CreateDirectory(Path.Combine(TestScratch.Profile, Guid.NewGuid().ToString("N"))).FullName;
            void Set(string field, object? value) => typeof(Settings).GetField(field, BindingFlags.NonPublic | BindingFlags.Static)!.SetValue(null, value);
            Set("Dir", folder);
            Set("FilePath", Path.Combine(folder, "settings.json"));
            Set("_cache", null);
            Settings.Set("KillendarDataDir", Path.Combine(folder, "calendars"));
            // The engine keeps the last choice for as long as the process runs.
            DateFormatManager.SetSetting = (_, _) => { };
            DateFormatManager.Apply(DateStyle.Iso);
            DateFormatManager.ApplyTime(TimeStyle.FollowWindows);
        }

        /// <summary>A calendar with these appointments in it. The last one made is the one in use.</summary>
        internal static void Calendar(string name, string? password, params CalendarEvent[] events)
        {
            string file = EventStore.CreateKillendar(name);
            EventStore.SetActive(file);
            var store = new EventStore();
            store.Open(EventStore.ActivePath);
            foreach (var one in events) store.Add(one);
            if (password != null) store.SetPassword(password);
            store.Close();
        }

        /// <summary>What is in the file in use, also while the app has it open.</summary>
        internal static byte[] Bytes()
        {
            using var file = new FileStream(EventStore.ActivePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            byte[] all = new byte[file.Length];
            file.ReadExactly(all);
            return all;
        }

        internal static CalendarEvent At(int day, int hour, string title, int minutes = 60, int month = 12, string place = "", string category = "", int year = 2026) => new()
        {
            Title = title, Location = place, Categories = category,
            Start = new DateTime(year, month, day, hour, 0, 0), End = new DateTime(year, month, day, hour, 0, 0).AddMinutes(minutes),
        };

        internal static CalendarEvent Days(int first, int count, string title, string category = "") => new()
        {
            Title = title, AllDay = true, Categories = category, Start = new DateTime(2026, 12, first), End = new DateTime(2026, 12, first).AddDays(count),
        };

        internal void Settle()
        {
            for (int i = 0; i < 4; i++) { Dispatcher.UIThread.RunJobs(); Window.UpdateLayout(); }
        }

        /// <summary>Lets work on another thread come back, such as opening a calendar.</summary>
        internal async Task Until(Func<bool> done, int seconds = 20)
        {
            for (var end = DateTime.UtcNow.AddSeconds(seconds); !done() && DateTime.UtcNow < end;) { await Task.Delay(20); Settle(); }
            Settle();
            if (!done()) throw new TimeoutException("It never happened. On the screen: " + string.Join(" | ", Texts()) + string.Concat(Host.Problems.Select(p => "\nLogged: " + p)));
        }

        /// <summary>What somebody sees of a button's icon, without the empty part of its box: a Killer icon with its outline, or 98SE's lines.</summary>
        internal Rect Drawn(Control button)
        {
            if (button.GetVisualDescendants().OfType<KillerIcon>().SingleOrDefault() is { } icon)
            {
                // The icon is fitted to the pixels it is shown on, so it is measured at that size.
                var place = icon.TransformToVisual(Window)!.Value;
                string name = (string)typeof(KillerIcon).GetField("_name", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(icon)!;
                int pixels = (int)Math.Round(icon.Bounds.Width * Window.RenderScaling * Math.Sqrt(place.M11 * place.M11 + place.M12 * place.M12));
                var fitted = KillerFamily.Controls.KillerIconFit.For(name, pixels);
                var seen = Avalonia.Media.Geometry.Parse(fitted.Shape.Body).Bounds;
                if (fitted.Shape.Over.Length > 0) seen = seen.Union(Avalonia.Media.Geometry.Parse(fitted.Shape.Over).Bounds);
                return (seen.Inflate(fitted.Outline) * (icon.Bounds.Width / pixels)).TransformToAABB(place);
            }
            var line = button.GetVisualDescendants().OfType<Avalonia.Controls.Shapes.Path>().First(p => p.Data != null);
            return line.Data!.Bounds.Inflate(line.StrokeThickness / 2).TransformToAABB(line.TransformToVisual(Window)!.Value);
        }

        /// <summary>A picture of the screen, when KD_SCREENS_PNG_DIR says where to.</summary>
        internal void Picture(string name)
        {
            Settle();
            using var frame = Window.CaptureRenderedFrame();
            if (Environment.GetEnvironmentVariable("KD_SCREENS_PNG_DIR") is not { Length: > 0 } folder || frame == null) return;
            Directory.CreateDirectory(folder);
            frame.Save(Path.Combine(folder, name + ".png"), Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default);
        }

        internal IEnumerable<string> Texts() => App.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible && t.Text?.Length > 0).Select(t => t.Text!);
        internal bool Shows(string text) => Texts().Any(t => t.Contains(text, StringComparison.Ordinal));

        /// <summary>The button a screen reader would find under this name, in front of everything else.</summary>
        internal Control Find(string name)
        {
            var all = App.GetVisualDescendants().OfType<Control>().Where(c => c is Button or TextBox && c.IsEffectivelyVisible && AutomationProperties.GetName(c) == name).ToList();
            return all.Count > 0 ? all[^1] : throw new InvalidOperationException($"No \"{name}\". On the screen: " + string.Join(" | ", Texts()));
        }

        /// <summary>The date in the month that a screen reader reads as this day of December 2026.</summary>
        internal Control Day(int day, int month = 12) => App.GetVisualDescendants().OfType<Button>().Single(b => b.Tag is DateTime d && d == new DateTime(2026, month, day));

        internal Point Middle(Control control) => control.TranslatePoint(new(control.Bounds.Width / 2, control.Bounds.Height / 2), Window)!.Value;

        /// <summary>Taps where the thing is, so something in front of it gets the tap, as on a phone.</summary>
        internal void Tap(string name) => Tap(Find(name));

        internal void Tap(Control target)
        {
            target.BringIntoView();   // a person scrolls to it first
            Settle();
            Tap(Middle(target));
        }

        internal void Tap(Point at)
        {
            Window.TouchEnd(Window.TouchBegin(at), at);
            Settle();
        }

        internal void Swipe(Point from, Point to)
        {
            var finger = Window.TouchBegin(from);
            for (int i = 1; i <= 10; i++) Window.TouchMove(finger, new(from.X + (to.X - from.X) * i / 10, from.Y + (to.Y - from.Y) * i / 10));
            Window.TouchEnd(finger, to);
            Settle();
        }

        /// <summary>Moves what is under the finger and lets go of it standing still, so that nothing rolls on.</summary>
        internal async Task Drag(Point from, Point to)
        {
            var finger = Window.TouchBegin(from);
            for (int i = 1; i <= 10; i++)
            {
                await Task.Delay(15);
                Window.TouchMove(finger, new(from.X + (to.X - from.X) * i / 10, from.Y + (to.Y - from.Y) * i / 10));
            }
            await Task.Delay(250);
            Window.TouchMove(finger, to);
            Window.TouchEnd(finger, to);
            Settle();
        }

        internal void OpenPanel() => Swipe(new(20, 300), new(300, 300));

        internal void Type(string into, string text)
        {
            var box = App.GetVisualDescendants().OfType<TextBox>().Last(b => b.IsEffectivelyVisible && AutomationProperties.GetName(b) == into);
            box.Focus();
            box.Text = text;
            Settle();
        }
    }
}
