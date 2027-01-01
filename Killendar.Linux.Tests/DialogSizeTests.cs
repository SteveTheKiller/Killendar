using System.Globalization;
using System.Reflection;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Killendar.Controls;
using Killendar.Services;
using Killendar.Shell;
using KillerFamily.Windowing;
using Xunit;

namespace Killendar.Linux.Tests
{
    /// <summary>The shared dialogs are drawn at the app's size on Linux too. Killendar.Tests asks the same on Windows.</summary>
    public sealed class DialogSizeTests
    {
        [Fact]
        public Task TheQuestionBoxAndTheFilePickerFollowTheAppSize() => RealWindow.Run(async real =>
        {
            double before = DialogScale.Of(real.Window);
            string? wide = ThemeManager.GetSetting("FileDlgW"), high = ThemeManager.GetSetting("FileDlgH");
            try
            {
                DialogScale.SetAppSize(real.Window, 1);
                Size asked = await Closed(Question(real), "dialog-question-100");
                DialogScale.SetAppSize(real.Window, 1.5);
                Size grown = await Closed(Question(real), "dialog-question-150");
                Assert.InRange(grown.Height / asked.Height, 1.45, 1.52);
                Assert.InRange(grown.Width / asked.Width, 1.45, 1.52);

                ThemeManager.SetSetting("FileDlgW", "720"); ThemeManager.SetSetting("FileDlgH", "520");
                // Twice, because a size kept as it was drawn would grow at every opening.
                for (int i = 0; i < 2; i++)
                {
                    DialogScale.SetAppSize(real.Window, 1.25);
                    Size opened = await Closed(Picker(real), i == 0 ? "dialog-picker-125" : "");
                    Assert.Equal((900, 650), (Math.Round(opened.Width), Math.Round(opened.Height)));
                    Assert.Equal((720, 520), (Number("FileDlgW"), Number("FileDlgH")));
                }
            }
            finally
            {
                DialogScale.SetAppSize(real.Window, before);
                ThemeManager.SetSetting("FileDlgW", wide ?? ""); ThemeManager.SetSetting("FileDlgH", high ?? "");
            }
        });

        /// <summary>Killendar's own windows, each opened by the app itself.</summary>
        [Theory]
        [InlineData("ShowAppSettings")]
        [InlineData("OpenCategoriesDialog")]
        [InlineData("OpenSearch")]
        [InlineData("OpenQuickAdd")]
        [InlineData("OpenFreeTime")]
        [InlineData("ShowKillendars")]
        [InlineData("ToggleLock")]
        [InlineData("NewColorSwatch_Click")]
        [InlineData("ReminderWindow")]
        public Task EveryWindowFollowsTheAppSize(string opens) => RealWindow.Run(async real =>
        {
            const BindingFlags inside = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
            double before = DialogScale.Of(real.Window);
            async Task<Size> At(double scale)
            {
                DialogScale.SetAppSize(real.Window, scale);
                Exception? wrong = null; Size size = default; bool done = false; object? made = null;
                object from = opens is "ShowKillendars" or "ToggleLock" ? typeof(MainWindow).GetField("_security", inside)!.GetValue(real.Window)! : real.Window;
                CategoriesDialog? under = null;
                if (opens == "NewColorSwatch_Click")
                {
                    from = under = new CategoriesDialog((Killendar.Services.EventStore)typeof(MainWindow).GetField("_store", inside)!.GetValue(real.Window)!) { Owner = real.Window };
                    under.Show(real.Window); RealWindow.Settle();
                }
                Dispatcher.UIThread.Post(async () =>
                {
                    Window? open = null;
                    try
                    {
                        Window owner = under ?? (Window)real.Window;
                        // The reminders have no owner, because they come while the app is in the tray too.
                        await RealWindow.Until(() => (open = made as RemindersWindow ?? owner.OwnedWindows.FirstOrDefault(w => w.IsVisible)) != null, opens);
                        for (int i = 0; i < 12; i++) { RealWindow.Settle(); await Task.Delay(50); }
                        size = open!.ClientSize;
                        Assert.Equal(scale, DialogScale.Drawn((KillerFamily.Compat.Window)open));
                        InItsOwnColors(open);
                        RealWindow.Shoot(open, $"size-{opens}-{scale * 100}");
                    }
                    catch (Exception ex) { wrong = ex; }
                    open?.Close(); done = true;
                });
                var method = from.GetType().GetMethods(inside).First(m => m.Name == opens && m.GetParameters().Length == (opens == "NewColorSwatch_Click" ? 2 : 0));
                made = method.Invoke(from, method.GetParameters().Length == 2 ? [from, null] : []);
                await RealWindow.Until(() => done, "it to be measured");
                under?.Close();
                // They fade out, and the next one mustn't be taken for this.
                await RealWindow.Until(() => made is not RemindersWindow { IsVisible: true } && !real.Window.OwnedWindows.Any(w => w.IsVisible), "all of them to be gone");
                if (wrong != null) throw new InvalidOperationException(wrong.Message, wrong);
                return size;
            }
            try
            {
                Size plain = await At(1), large = await At(1.5);
                Assert.Equal(plain.Width * 1.5, large.Width, 2.0);
                Assert.Equal(plain.Height * 1.5, large.Height, 3.0);
            }
            finally { DialogScale.SetAppSize(real.Window, before); }
        });

        /// <summary>One that is too tall for the screen is drawn smaller than the app. It is as wide as that size says and in the middle of its owner.</summary>
        [Fact]
        public Task ADialogThatIsTooTallIsAsWideAsItsSizeSays() =>RealWindow.Run(async real =>
        {
            double before = DialogScale.Of(real.Window);
            var monitors = WorkAreaFit.Monitors;
            try
            {
                WorkAreaFit.Monitors = _ => [new(new PixelRect(0, 0, 1920, 1080), new PixelRect(0, 0, 1920, 1040), 1)];
                DialogScale.SetAppSize(real.Window, 2.5);
                var page = new KillerFamily.Compat.Grid();
                page.Children.Add(new Border { Height = 492 });   // 520 with room for a frame: twice that fills the screen
                var dialog = new KillerFamily.Compat.Window
                {
                    Width = 440, SizeToContent = SizeToContent.Height, Content = page, Owner = real.Window, WindowStartupLocation = WindowStartupLocation.CenterOwner,
                };
                DialogScale.Apply(dialog);
                PixelPoint at = default;
                dialog.PositionChanged += (_, e) => at = e.Point;
                Size size = await Closed(dialog, "");
                Assert.Equal((2.0, 880.0, 984.0), (DialogScale.Drawn(dialog), Math.Round(size.Width), Math.Round(size.Height)));
                Assert.Equal(real.Window.Position.X + real.Window.ClientSize.Width / 2, at.X + size.Width / 2, 2.0);
            }
            finally { WorkAreaFit.Monitors = monitors; DialogScale.SetAppSize(real.Window, before); }
        });

        /// <summary>A tooltip is a window of its own as well, and is drawn at the app's size.</summary>
        [Fact]
        public Task ATooltipFollowsTheAppSize() => RealWindow.Run(async real =>
        {
            var owner = real.Named<Button>("KillendarsButton");
            object? kept = ToolTip.GetTip(owner);
            var monitors = WorkAreaFit.Monitors;
            ToolTip? shown = null;
            // The pointer is still where the test before left it, and what is under it can show a tooltip too.
            string asked = "";
            using var seen = Control.LoadedEvent.AddClassHandler<ToolTip>((tip, _) => { if ((tip.Content as string ?? (tip.Content as TextBlock)?.Text) == asked) shown = tip; });
            try
            {
                WorkAreaFit.Monitors = _ => [new(new PixelRect(0, 0, 1920, 1080), new PixelRect(0, 0, 1920, 1040), 1)];
                Size plain = await Tip("Delete the calendar"), again = await Tip("Delete the calendar");
                Assert.Equal(plain, again);
                foreach (double scale in new[] { 1.5, 2.5 })
                {
                    DialogScale.SetAppSize(real.Window, scale);
                    foreach (string _ in new[] { "first", "opened again" })
                    {
                        Size large = await Tip("Delete the calendar");
                        Assert.True(Math.Abs(large.Width - plain.Width * scale) < 3 && Math.Abs(large.Height - plain.Height * scale) < 3, $"{large} at {scale}, {plain} at 100%");
                    }
                }
                Size most = await Tip(string.Join(" ", Enumerable.Repeat("Every appointment in it goes too.", 45)));
                Assert.True(most.Height <= 1040 && most.Width <= 1920, $"{most} doesn't fit the screen");
                DialogScale.SetAppSize(real.Window, 1);
                Assert.Equal(plain, await Tip("Delete the calendar"));
            }
            finally { WorkAreaFit.Monitors = monitors; ToolTip.SetIsOpen(owner, false); ToolTip.SetTip(owner, kept); }

            async Task<Size> Tip(string text)
            {
                (shown, asked) = (null, text);
                ToolTip.SetTip(owner, text);
                ToolTip.SetIsOpen(owner, true);
                await RealWindow.Until(() => shown != null, "the tooltip");
                for (int i = 0; i < 6; i++) { RealWindow.Settle(); await Task.Delay(20); }
                Size size = shown!.Bounds.Size;
                RealWindow.Settle();
                ToolTip.SetIsOpen(owner, false);
                RealWindow.Settle();
                return size;
            }
        });

        private static double Number(string key) => Math.Round(double.Parse(ThemeManager.GetSetting(key)!, CultureInfo.InvariantCulture));

        private static ConfirmDialog Question(RealWindow real)
        {
            var dialog = new ConfirmDialog("Delete this calendar?", "It has 12 appointments. They can't be brought back.", "Delete") { Owner = real.Window };
            dialog.FitAppSize();
            return dialog;
        }

        private static FileDialog Picker(RealWindow real)
        {
            var dialog = new FileDialog(FileDialogMode.Save) { InitialDirectory = Path.GetTempPath(), FileName = "week.ics", Filter = "Calendar|*.ics", Owner = real.Window };
            dialog.Prepare();
            return dialog;
        }

        /// <summary>Text that was measured before it was in a window would be drawn black.</summary>
        private static void InItsOwnColors(Window dialog)
        {
            var wrong = dialog.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible && t.Text is { Length: > 0 } && t.TextLayout.TextLines.Count > 0)
                .Where(t => t.TextLayout.TextLines[0].TextRuns.FirstOrDefault()?.Properties?.ForegroundBrush is Avalonia.Media.ISolidColorBrush ink
                    && t.Foreground is Avalonia.Media.ISolidColorBrush own && ink.Color != own.Color).Select(t => t.Text).ToList();
            Assert.True(wrong.Count == 0, "In the wrong color: " + string.Join(", ", wrong));
        }

        private static async Task<Size> Closed(Window dialog, string picture)
        {
            dialog.Show();
            for (int i = 0; i < 12; i++) { RealWindow.Settle(); await Task.Delay(50); }
            Size size = dialog.ClientSize;
            // Everything in it is inside it, the buttons too.
            foreach (var button in dialog.GetVisualDescendants().OfType<Button>().Where(b => b.IsEffectivelyVisible && b.Bounds.Width > 0))
                Assert.True(new Rect(size).Inflate(1).Contains(button.Bounds.TransformToAABB(((Visual)button.GetVisualParent()!).TransformToVisual(dialog)!.Value)), $"{button.Name} is outside at {size}");
            InItsOwnColors(dialog);
            if (picture.Length > 0) RealWindow.Shoot(dialog, picture);
            dialog.Close();
            await RealWindow.Until(() => !dialog.IsVisible, "it to close");
            return size;
        }
    }
}
