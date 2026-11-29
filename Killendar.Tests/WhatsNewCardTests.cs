using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Killendar.Services;
using Killendar.Shell;
using Xunit;

namespace Killendar.Tests
{
    /// <summary>
    /// The What's new card's header is the title bar, as in KillerPDF: one row of the title bar's height
    /// with the title bar's icon and wordmark at the same size and in the same place, the box and Got it
    /// small on the right, and the notes pane dropped so the gap under the icon matches the gap over it.
    /// 98SE names the card in its caption band, so the logo drops out there. Runs the real main window
    /// off screen and opens the card with this version's notes. KILLENDAR_WHATSNEW_SHOTS names a folder
    /// for renders of the card.
    /// </summary>
    [Collection("Calendar settings")]
    public sealed class WhatsNewCardTests
    {
        [WhatsNewWindowFact]
        public void TheHeaderIsTheTitleBarOnEveryThemeAndThe98SECaptionNamesTheCard()
            => ScratchUiProcess.Run(typeof(WhatsNewCardFixture), Environment.GetEnvironmentVariable("KILLENDAR_WHATSNEW_SHOTS") is { Length: > 0 } shots ? shots : "-");
    }

    public sealed class WhatsNewWindowFactAttribute : FactAttribute
    {
        public WhatsNewWindowFactAttribute()
        {
            if (Environment.GetEnvironmentVariable("KILLENDAR_WINDOW_TESTS") != "1")
                Skip = "Requires the owned lab desktop: it shows the main window off screen.";
        }
    }

    public sealed class WhatsNewCardFixture
    {
        private const BindingFlags Any = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;

        public void Run(string shots)
        {
            Exception? failure = null;
            var thread = new Thread(() =>
            {
                try
                {
                    System.IO.Packaging.PackUriHelper.Create(new Uri("file:///whatsnew.html"));
                    Exercise(shots == "-" ? null : shots);
                }
                catch (Exception ex) { failure = ex; }
                finally { Dispatcher.CurrentDispatcher.InvokeShutdown(); }
            }) { IsBackground = true };
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            if (!thread.Join(90000)) throw new TimeoutException("The What's new card fixture exceeded its deadline.");
            if (failure != null) throw new InvalidOperationException(failure.ToString());
        }

        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        private static void Exercise(string? shots)
        {
            if (shots != null) Directory.CreateDirectory(shots);
            string version = ReleaseNotes.Normalize(AppInfo.Version);
            using var profile = new CardProfile(version);
            var home = new EventStore();
            home.Open(Path.Combine(profile.Calendars, "Home.kcal"));
            home.Close();
            var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            foreach (string resource in new[] { "Themes/Dark.xaml", "Controls/Controls.xaml", "Controls/AppStyles.xaml", "Strings/en-US.xaml" })
                app.Resources.MergedDictionaries.Add(new ResourceDictionary
                {
                    Source = new Uri("/Killendar;component/" + resource, UriKind.Relative)
                });
            AppTheme.Configure();
            ThemeManager.GetSetting = Settings.Get;
            ThemeManager.SetSetting = Settings.Set;
            ThemeManager.Apply(Theme.Dark);
            var window = new MainWindow
            {
                ShowInTaskbar = false, ShowActivated = false, WindowStartupLocation = WindowStartupLocation.Manual,
                WindowState = WindowState.Normal, Left = -30000, Top = -30000, Width = 1200, Height = 860,
            };
            var failures = new List<string>();
            try
            {
                window.Show();
                window.Left = -30000;
                window.Top = -30000;
                Settle();
                var notes = ReleaseNotes.LoadEmbedded(typeof(MainWindow).Assembly, version)
                    ?? throw new InvalidOperationException("No embedded notes for " + version + ".");
                typeof(MainWindow).GetMethod("ShowWhatsNew", Any)!.Invoke(window, new object[] { notes });
                Settle();
                foreach (var theme in new[] { Theme.Dark, Theme.Light, Theme.TrashPolka, Theme.SE98 })
                {
                    // The theme picker's step (Controls/ThemePicker.cs Theme_Checked): Apply. Its other
                    // calls only set the window's DWM border and corners.
                    ThemeManager.Apply(theme);
                    Settle();
                    Check(window, theme, failures);
                    if (shots != null) Save(window, Path.Combine(shots, "whatsnew-" + theme.ToString().ToLowerInvariant() + ".png"));
                }
            }
            finally
            {
                ThemeManager.Apply(Theme.Dark);
                window.Close();
                app.Shutdown();
            }
            if (failures.Count > 0) throw new InvalidOperationException(string.Join(Environment.NewLine, failures));
        }

        private static void Check(MainWindow window, Theme theme, List<string> failures)
        {
            var header = (FrameworkElement)window.FindName("WhatsNewHeader");
            var logo = (FrameworkElement)window.FindName("WhatsNewLogo");
            var actions = (FrameworkElement)window.FindName("WhatsNewActions");
            var notes = (FrameworkElement)window.FindName("WhatsNewNotes");
            var gotIt = (FrameworkElement)window.FindName("WhatsNewGotIt");
            var caption = (FrameworkElement)window.FindName("WhatsNewCaption");
            double bar = window.TryFindResource("TitleBarHeight") is double b ? b : 29;
            string when = theme.ToString();
            Rect h = Bounds(header, window), n = Bounds(notes, window), a = Bounds(actions, window);
            if (Math.Abs(h.Height - bar) > 0.5) failures.Add($"{when}: the header is {h.Height:0.#} tall, want the title bar's {bar:0.#}.");
            if (gotIt.ActualHeight > 24.5) failures.Add($"{when}: Got it is {gotIt.ActualHeight:0.#} tall, want KillerPDF's small button.");
            if (a.Right > h.Right + 0.5) failures.Add($"{when}: the buttons run past the header.");
            if (theme == Theme.SE98)
            {
                if (!caption.IsVisible) failures.Add("98SE: the card has no caption band.");
                if (logo.IsVisible) failures.Add("98SE: the header repeats the icon and wordmark under the caption band.");
                if (Math.Abs(n.Top - h.Bottom) > 0.5) failures.Add($"98SE: the notes sit {n.Top - h.Bottom:0.#} under the header, want 0.");
                return;
            }
            if (caption.IsVisible) failures.Add($"{when}: the 98SE caption band shows.");
            if (!logo.IsVisible) { failures.Add($"{when}: the header has no logo."); return; }
            // The card's icon and wordmark sit where the title bar's do, measured from each row's top-left.
            var logoBar = (Panel)window.FindName("LogoBar");
            var titleRow = (FrameworkElement)logoBar.Parent;
            var titleIcon = (FrameworkElement)window.FindName("WordmarkTitleIcon");
            var titleWord = (FrameworkElement)logoBar.Children[1];
            var cardIcon = (FrameworkElement)((Panel)logo).Children[0];
            var cardWord = (FrameworkElement)((Panel)logo).Children[1];
            Rect t = Bounds(titleRow, window);
            foreach (var (mine, theirs, name) in new[] { (cardIcon, titleIcon, "icon"), (cardWord, titleWord, "wordmark") })
            {
                Rect m = Bounds(mine, window), r = Bounds(theirs, window);
                Vector d = (m.TopLeft - h.TopLeft) - (r.TopLeft - t.TopLeft);
                if (Math.Abs(d.X) > 0.5 || Math.Abs(d.Y) > 0.5) failures.Add($"{when}: the card's {name} sits {d.X:0.#},{d.Y:0.#} off the title bar's.");
                if (Math.Abs(m.Width - r.Width) > 0.5 || Math.Abs(m.Height - r.Height) > 0.5)
                    failures.Add($"{when}: the card's {name} is {m.Width:0.#}x{m.Height:0.#}, the title bar's {r.Width:0.#}x{r.Height:0.#}.");
            }
            if (cardIcon is Killendar.Controls.AppIcon icon && icon.Source == null)
                failures.Add($"{when}: the card's icon has no image.");
            // The gap under the icon down to the notes matches the gap over it.
            Rect ic = Bounds(cardIcon, window);
            double over = ic.Top - h.Top, under = n.Top - ic.Bottom;
            if (Math.Abs(over - under) > 1) failures.Add($"{when}: {over:0.#} over the icon and {under:0.#} under it to the notes.");
        }

        private static Rect Bounds(FrameworkElement element, Visual root) =>
            element.TransformToAncestor(root).TransformBounds(new Rect(element.RenderSize));

        private static void Save(MainWindow window, string path)
        {
            var root = (FrameworkElement)window.Content;
            var card = (FrameworkElement)window.FindName("WhatsNewHeader");
            // The card's outer grid: header < row grid < border < card grid.
            var outer = (FrameworkElement)((FrameworkElement)((FrameworkElement)card.Parent).Parent).Parent;
            Rect r = Bounds(outer, root);
            var back = new DrawingVisual();
            using (var dc = back.RenderOpen()) dc.DrawRectangle(window.Background ?? Brushes.Black, null, new Rect(0, 0, root.ActualWidth, root.ActualHeight));
            var bitmap = new RenderTargetBitmap((int)root.ActualWidth, (int)root.ActualHeight, 96, 96, PixelFormats.Pbgra32);
            bitmap.Render(back);
            bitmap.Render(root);
            int left = (int)Math.Max(0, r.Left - 12), top = (int)Math.Max(0, r.Top - 12);
            int width = (int)Math.Min(r.Width + 24, root.ActualWidth - left), height = (int)Math.Min(200, root.ActualHeight - top);
            var png = new PngBitmapEncoder();
            png.Frames.Add(BitmapFrame.Create(new CroppedBitmap(bitmap, new Int32Rect(left, top, width, height))));
            using var file = File.Create(path);
            png.Save(file);
        }

        /// <summary>Long enough for the fades and the theme change's queued respacing to finish.</summary>
        private static void Settle()
        {
            for (int i = 0; i < 20; i++)
            {
                var frame = new DispatcherFrame();
                Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(() => frame.Continue = false));
                Dispatcher.PushFrame(frame);
                Thread.Sleep(50);
            }
        }

        private sealed class CardProfile : IDisposable
        {
            private readonly string _root = Path.Combine(TestScratch.Root + @"\whatsnew", Guid.NewGuid().ToString("N"));
            private readonly FieldInfo _dir = typeof(Settings).GetField("Dir", BindingFlags.NonPublic | BindingFlags.Static)!;
            private readonly FieldInfo _path = typeof(Settings).GetField("FilePath", BindingFlags.NonPublic | BindingFlags.Static)!;
            private readonly FieldInfo _cache = typeof(Settings).GetField("_cache", BindingFlags.NonPublic | BindingFlags.Static)!;
            public string Calendars => Path.Combine(_root, "calendars");
            public CardProfile(string version)
            {
                Directory.CreateDirectory(Calendars);
                _dir.SetValue(null, _root);
                _path.SetValue(null, Path.Combine(_root, "settings.json"));
                _cache.SetValue(null, new Dictionary<string, string>
                {
                    ["KillendarDataDir"] = Calendars,
                    ["ActiveKillendar"] = "Home.kcal",
                    ["CheckForUpdatesOnStartup"] = "0",
                    ["CloseToTray"] = "0",
                    ["Theme"] = "Dark",
                    // Seen already, so Loaded does not open the card on its own; the fixture opens it.
                    ["WhatsNewSeen"] = version,
                });
            }
            public void Dispose()
            {
                Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
                try { Directory.Delete(_root, true); } catch (IOException) { }
            }
        }
    }
}
