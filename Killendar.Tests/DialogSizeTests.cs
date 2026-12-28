using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using KillerFamily.Windowing;
using Killendar.Controls;
using Killendar.Services;
using Xunit;

namespace Killendar.Tests
{
    /// <summary>The shared dialogs are drawn at the app's size. With KILLENDAR_SNAPSHOTS set to a folder they are drawn there.</summary>
    [Collection("Calendar settings")]
    public sealed class DialogSizeTests
    {
        // Real dialogs, so this runs only where a hidden desktop or a lab VM sets KILLENDAR_WINDOW_TESTS=1.
        [Fact]
        public void TheQuestionBoxAndTheFilePickerFollowTheAppSize()
        {
            if (Environment.GetEnvironmentVariable("KILLENDAR_WINDOW_TESTS") != "1") return;
            ScratchUiProcess.Run(typeof(DialogSizeFixture), Environment.GetEnvironmentVariable("KILLENDAR_SNAPSHOTS") ?? "");
        }
    }

    public sealed class DialogSizeFixture
    {
        private readonly Dictionary<string, string> _settings = new();
        private string _shots = "";

        public void Run(string shots) => KitTestHost.Themed(app => { _shots = shots; Check(app); }, seconds: 180);

        private void Check(Application app)
        {
            SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext());
            ThemeManager.GetSetting = key => _settings.TryGetValue(key, out var value) ? value : null;
            ThemeManager.SetSetting = (key, value) => _settings[key] = value;
            ThemeManager.Apply(Theme.Dark);
            var main = new Window { Width = 900, Height = 600, Left = 60, Top = 60, WindowStartupLocation = WindowStartupLocation.Manual, ShowInTaskbar = false };
            main.Show();

            var plain = Question(main);
            Size asked = Closed(plain, "question-100");
            DialogScale.SetAppSize(main, 1.5);
            var large = Question(main);
            Assert.Equal(1.5, DialogScale.Drawn(large));
            Size grown = Closed(large, "question-150");
            Assert.InRange(grown.Height / asked.Height, 1.40, 1.52);
            Assert.InRange(grown.Width / asked.Width, 1.40, 1.52);

            DialogScale.SetAppSize(main, 1);
            Assert.Equal(new Size(720, 520), Closed(Picker(main), "picker-100"));
            Assert.Equal(("720", "520"), (_settings["FileDlgW"], _settings["FileDlgH"]));
            DialogScale.SetAppSize(main, 1.25);
            // Three times, because a size kept as it was drawn would grow at every opening.
            for (int i = 0; i < 3; i++)
            {
                Assert.Equal(new Size(900, 650), Closed(Picker(main), i == 0 ? "picker-125" : ""));
                Assert.Equal(("720", "520"), (_settings["FileDlgW"], _settings["FileDlgH"]));
            }
            var resized = Picker(main);
            resized.Width = 1000;
            Settle();
            Closed(resized, "");
            Assert.Equal(800, double.Parse(_settings["FileDlgW"], CultureInfo.InvariantCulture), 1);

            // Everything of it stays on the screen, and the buttons in it.
            DialogScale.SetAppSize(main, 2.5);
            var huge = Picker(main);
            Assert.True(huge.ActualWidth <= SystemParameters.WorkArea.Width + 1 && huge.ActualHeight <= SystemParameters.WorkArea.Height + 1);
            var accept = (FrameworkElement)huge.FindName("AcceptButton");
            Rect button = accept.TransformToAncestor(huge).TransformBounds(new Rect(accept.RenderSize));
            Assert.True(new Rect(huge.RenderSize).Contains(button), $"{button} in {huge.RenderSize}");
            Closed(huge, "picker-250");
            Assert.Equal(800, double.Parse(_settings["FileDlgW"], CultureInfo.InvariantCulture), 1);

            // The edge to drag is where it is seen.
            DialogScale.SetAppSize(main, 1.5);
            var edges = Picker(main);
            var halo = ((FrameworkElement)edges.FindName("RootBorder")).Margin;
            var hit = typeof(FileDialog).GetMethod("HitTestEdge", BindingFlags.NonPublic | BindingFlags.Instance)!;
            int At(double x) => (int)hit.Invoke(edges, [new Point(x, edges.ActualHeight / 2)])!;
            Assert.Equal((10, 0, 11, 0), (At((halo.Left + 2) * 1.5), At((halo.Left + 6) * 1.5), At(edges.ActualWidth - (halo.Right + 2) * 1.5), At(edges.ActualWidth - (halo.Right + 6) * 1.5)));
            Closed(edges, "");
            OwnWindows(main);
            main.Close();
        }

        /// <summary>Killendar's own windows. Killendar.Linux.Tests opens them through the app, here each one has to fit the screen
        /// with its buttons.</summary>
        private void OwnWindows(Window main)
        {
            string folder = Path.Combine(TestScratch.Root, "dialog-size-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            var store = new EventStore();
            try
            {
                EventStore.SetDataDir(folder);
                EventStore.SetActive(EventStore.CreateKillendar("Original"));
                store.Open(Path.Combine(folder, "windows.kcal"));
                var windows = new Dictionary<string, Func<Window>>
                {
                    ["settings"] = () => new AppSettingsDialog(),
                    ["search"] = () => new SearchDialog(store),
                    ["quick"] = () => new QuickAddDialog(),
                    ["free"] = () => new FreeTimeDialog((_, _) => []),
                    ["killendars"] = () => new KillendarsDialog(),
                    ["categories"] = () => new CategoriesDialog(store),
                    ["password"] = () => new PasswordDialog("Set a password", "Killendar asks for it when you open the calendar.", "Set password", showConfirm: true, showHint: true),
                    ["color"] = () => new ColorPickerDialog(null, Colors.SteelBlue),
                };
                foreach (var window in windows)
                {
                    Size plain = default;
                    foreach (double scale in new[] { 1, 1.5, 2.5 })
                    {
                        DialogScale.SetAppSize(main, scale);
                        var dialog = window.Value();
                        dialog.Owner = main;
                        DialogScale.Apply(dialog);
                        dialog.Show();
                        Settle();
                        Settle();
                        if (scale == 1) plain = dialog.RenderSize;
                        double drawn = DialogScale.Drawn(dialog);
                        Assert.True(scale == 2.5 || drawn == scale, $"{window.Key} at {scale} is drawn at {drawn}");
                        // Lines of text are rounded to whole pixels at 100% only.
                        Assert.True(Math.Abs(dialog.ActualHeight / (plain.Height * drawn) - 1) < .04 && Math.Abs(dialog.ActualWidth / (plain.Width * drawn) - 1) < .04,
                            $"{window.Key} at {scale}: {dialog.RenderSize}, {plain} at 100%, drawn at {drawn}");
                        var area = SystemParameters.WorkArea;
                        Assert.True(dialog.ActualHeight <= area.Height + 1 && dialog.ActualWidth <= area.Width + 1, $"{window.Key} at {scale} is {dialog.RenderSize}");
                        // Only one that is too tall for the screen is drawn smaller than the app.
                        Assert.True(drawn == scale || dialog.ActualHeight > area.Height * .9, $"{window.Key} at {scale} is drawn at {drawn} and only {dialog.ActualHeight} tall");
                        Closed(dialog, $"{window.Key}-{scale * 100}");
                    }
                }
            }
            finally
            {
                store.Close();
                Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
                try { Directory.Delete(folder, true); } catch { /* best effort */ }
            }
        }

        private static ConfirmDialog Question(Window owner)
        {
            var dialog = new ConfirmDialog("Delete this calendar?", "It has 12 appointments. They can't be brought back.", "Delete") { Owner = owner };
            dialog.FitAppSize();
            dialog.Show();
            Settle();
            return dialog;
        }

        private static FileDialog Picker(Window owner)
        {
            var dialog = new FileDialog(FileDialogMode.Save) { InitialDirectory = Path.GetTempPath(), FileName = "week.ics", Filter = "Calendar|*.ics", Owner = owner };
            dialog.Prepare();
            dialog.Show();
            Settle();
            return dialog;
        }

        private Size Closed(Window dialog, string picture)
        {
            var size = new Size(dialog.ActualWidth, dialog.ActualHeight);
            if (_shots.Length > 0 && picture.Length > 0)
            {
                for (int i = 0; i < 10; i++) Settle();
                var drawn = new RenderTargetBitmap((int)size.Width, (int)size.Height, 96, 96, PixelFormats.Pbgra32);
                drawn.Render(dialog);
                var png = new PngBitmapEncoder { Frames = { BitmapFrame.Create(drawn) } };
                Directory.CreateDirectory(_shots);
                using var file = File.Create(Path.Combine(_shots, picture + ".png"));
                png.Save(file);
            }
            dialog.Close();
            for (int i = 0; i < 100 && dialog.IsVisible; i++) Settle();
            Assert.False(dialog.IsVisible);
            return size;
        }

        private static void Settle()
        {
            var frame = new DispatcherFrame();
            var timer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(60) };
            timer.Tick += (_, _) => { timer.Stop(); frame.Continue = false; };
            timer.Start();
            Dispatcher.PushFrame(frame);
        }
    }
}
