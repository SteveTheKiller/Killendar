using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Killendar.Controls;
using Killendar.Services;
using KillerFamily.Accessibility;
using KillerFamily.Controls;
using Xunit;

namespace Killendar.Tests
{
    // The shared controls in a window that reads right to left, and the danger button under a contrast theme.
    public sealed class RightToLeftControlTests
    {
        [Theory]
        [InlineData("FileDialogEdges")]
        [InlineData("FileDialogEdgesLtr")]
        [InlineData("SubmenuArrow")]
        [InlineData("CalendarArrows")]
        [InlineData("TileArrow")]
        [InlineData("DrawerSide")]
        [InlineData("DangerButton")]
        public void SharedControlsFollowTheWindow(string scenario) =>
            ScratchUiProcess.Run(typeof(RightToLeftControlFixture), scenario);

        [Theory]
        [InlineData(Key.Left, FlowDirection.LeftToRight, -1)]
        [InlineData(Key.Right, FlowDirection.LeftToRight, 1)]
        [InlineData(Key.Left, FlowDirection.RightToLeft, 1)]
        [InlineData(Key.Right, FlowDirection.RightToLeft, -1)]
        [InlineData(Key.Up, FlowDirection.RightToLeft, -3)]
        [InlineData(Key.Down, FlowDirection.RightToLeft, 3)]
        [InlineData(Key.Home, FlowDirection.RightToLeft, 0)]
        public void ACardTileMovesTheWayTheArrowPoints(Key key, FlowDirection flow, int by) =>
            Assert.Equal(by, CardBuilder.TileStep(key, 3, flow));

        [Theory]
        [InlineData(Key.Left, FlowDirection.LeftToRight, true)]
        [InlineData(Key.Right, FlowDirection.LeftToRight, false)]
        [InlineData(Key.Left, FlowDirection.RightToLeft, false)]
        [InlineData(Key.Right, FlowDirection.RightToLeft, true)]
        [InlineData(Key.Escape, FlowDirection.RightToLeft, true)]
        public void TheArrowPointingAtTheCardLeavesItsFlyout(Key key, FlowDirection flow, bool leaves) =>
            Assert.Equal(leaves, CardBuilder.LeavesFlyout(key, flow));
    }

    // A motif file that will not decode is cleared, so the next save of the same picture lands.
    [Collection("Calendar settings")]
    public sealed class MotifDiskCacheTests
    {
        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void ADamagedFileIsReplacedByTheNextSave(bool wrongSize)
        {
            string root = Path.Combine(TestScratch.Root, "motif-cache", Guid.NewGuid().ToString("N"), "Motif");
            var rootField = typeof(MotifDiskCache).GetField("_root", BindingFlags.NonPublic | BindingFlags.Static)!;
            var setField = typeof(MotifDiskCache).GetField("_rootSet", BindingFlags.NonPublic | BindingFlags.Static)!;
            object? oldRoot = rootField.GetValue(null), oldSet = setField.GetValue(null);
            MotifDiskCache.Root = root;
            try
            {
                var pixels = Enumerable.Range(0, 16).Select(i => (byte)i).ToArray();
                if (wrongSize) MotifDiskCache.Write("v1", "key", "ink", new byte[4], 2, 2, 1);
                else
                {
                    Directory.CreateDirectory(Path.Combine(root, "v1"));
                    File.WriteAllText(Path.Combine(root, "v1", "key.ink.png"), "not a picture");
                }
                Assert.Null(MotifDiskCache.TryRead("v1", "key", "ink", 4, 4, 1));
                MotifDiskCache.Write("v1", "key", "ink", pixels, 4, 4, 1);
                Assert.Equal(pixels, MotifDiskCache.TryRead("v1", "key", "ink", 4, 4, 1));
            }
            finally
            {
                rootField.SetValue(null, oldRoot);
                setField.SetValue(null, oldSet);
                Directory.Delete(Path.GetDirectoryName(root)!, true);
            }
        }

        [Fact]
        public void AFileThatCannotBeOpenedIsLeftAlone()
        {
            string root = Path.Combine(TestScratch.Root, "motif-cache", Guid.NewGuid().ToString("N"), "Motif");
            var rootField = typeof(MotifDiskCache).GetField("_root", BindingFlags.NonPublic | BindingFlags.Static)!;
            var setField = typeof(MotifDiskCache).GetField("_rootSet", BindingFlags.NonPublic | BindingFlags.Static)!;
            object? oldRoot = rootField.GetValue(null), oldSet = setField.GetValue(null);
            MotifDiskCache.Root = root;
            try
            {
                MotifDiskCache.Write("v1", "key", "ink", new byte[16], 4, 4, 1);
                string path = Path.Combine(root, "v1", "key.ink.png");
                using (new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Delete))
                    Assert.Null(MotifDiskCache.TryRead("v1", "key", "ink", 4, 4, 1));
                Assert.NotNull(MotifDiskCache.TryRead("v1", "key", "ink", 4, 4, 1));
            }
            finally
            {
                rootField.SetValue(null, oldRoot);
                setField.SetValue(null, oldSet);
                Directory.Delete(Path.GetDirectoryName(root)!, true);
            }
        }
    }

    public sealed class RightToLeftControlFixture
    {
        private const BindingFlags HiddenStatic = BindingFlags.NonPublic | BindingFlags.Static;

        public void Run(string scenario)
        {
            Exception? failure = null;
            var thread = new Thread(() =>
            {
                try
                {
                    System.IO.Packaging.PackUriHelper.Create(new Uri("file:///controls.html"));   // registers pack: before any theme code
                    Exercise(scenario);
                }
                catch (Exception ex) { failure = ex; }
                finally { Dispatcher.CurrentDispatcher.InvokeShutdown(); }
            }) { IsBackground = true };
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            if (!thread.Join(60000)) throw new TimeoutException("The right-to-left control fixture exceeded its deadline.");
            if (failure != null) throw new InvalidOperationException(failure.ToString());
        }

        private static void Exercise(string scenario)
        {
            string root = Path.Combine(TestScratch.Root, "rtl-controls", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            typeof(Settings).GetField("Dir", HiddenStatic)!.SetValue(null, root);
            typeof(Settings).GetField("FilePath", HiddenStatic)!.SetValue(null, Path.Combine(root, "settings.json"));
            typeof(Settings).GetField("_cache", HiddenStatic)!.SetValue(null, new System.Collections.Generic.Dictionary<string, string>());
            var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            foreach (string resource in new[] { "Themes/Dark.xaml", "Controls/Controls.xaml", "Controls/AppStyles.xaml", "Strings/en-US.xaml" })
                app.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("/Killendar;component/" + resource, UriKind.Relative) });
            AppTheme.Configure();
            ThemeManager.GetSetting = Settings.Get;
            ThemeManager.SetSetting = Settings.Set;
            ThemeManager.Apply(Theme.Dark);
            try
            {
                switch (scenario)
                {
                    case "FileDialogEdges": FileDialogEdges(root, FlowDirection.RightToLeft); break;
                    case "FileDialogEdgesLtr": FileDialogEdges(root, FlowDirection.LeftToRight); break;
                    case "SubmenuArrow": SubmenuArrow(); break;
                    case "CalendarArrows": CalendarArrows(); break;
                    case "TileArrow": TileArrow(); break;
                    case "DrawerSide": DrawerSide(); break;
                    case "DangerButton": DangerButton(); break;
                    default: throw new ArgumentOutOfRangeException(nameof(scenario), scenario, null);
                }
            }
            finally
            {
                app.Shutdown();
                try { Directory.Delete(root, true); } catch (IOException) { }
            }
        }

        // The edge under the real pointer is the one Windows is asked to size, whichever way the dialog reads.
        private static void FileDialogEdges(string folder, FlowDirection flow)
        {
            var dialog = new FileDialog(FileDialogMode.Open)
            {
                InitialDirectory = folder, FlowDirection = flow, ShowInTaskbar = false, ShowActivated = false,
                WindowStartupLocation = WindowStartupLocation.Manual, Left = 100, Top = 100,
            };
            dialog.Show();
            try
            {
                Settle();
                Assert.Equal(flow, dialog.FlowDirection);
                var card = (FrameworkElement)dialog.FindName("RootBorder");
                var a = card.PointToScreen(new Point(0, 0));
                var b = card.PointToScreen(new Point(card.ActualWidth, card.ActualHeight));
                double left = Math.Min(a.X, b.X) + 1, right = Math.Max(a.X, b.X) - 2, middle = (a.Y + b.Y) / 2, bottom = Math.Max(a.Y, b.Y) - 2;
                const int HtLeft = 10, HtRight = 11, HtBottomLeft = 16, HtBottomRight = 17;
                Assert.Equal(HtLeft, EdgeAt(dialog, new Point(left, middle)));
                Assert.Equal(HtRight, EdgeAt(dialog, new Point(right, middle)));
                Assert.Equal(HtBottomLeft, EdgeAt(dialog, new Point(left, bottom)));
                Assert.Equal(HtBottomRight, EdgeAt(dialog, new Point(right, bottom)));
            }
            finally { dialog.Close(); }
        }

        private static int EdgeAt(FileDialog dialog, Point screen)
        {
            HandPanFixture.PointerIsInside(dialog);
            HandPanFixture.Send(dialog, "Activate, AbsoluteMove", screen);
            return (int)typeof(FileDialog).GetMethod("HitTestEdge", BindingFlags.NonPublic | BindingFlags.Instance)!
                .Invoke(dialog, new object[] { Mouse.GetPosition(dialog) });
        }

        private static void SubmenuArrow()
        {
            foreach (var flow in new[] { FlowDirection.LeftToRight, FlowDirection.RightToLeft })
            {
                var item = new MenuItem { Header = "More", FlowDirection = flow };
                item.Items.Add(new MenuItem { Header = "Inside" });
                var menu = new ContextMenu { FlowDirection = flow };
                menu.Items.Add(item);
                Show(menu.Items.Count > 0 ? Detached(menu, item) : item, flow, () =>
                    Assert.Equal(Onward(flow), ((TextBlock)item.Template.FindName("SubArrow", item)).Text));
            }
        }

        private static UIElement Detached(ItemsControl from, MenuItem item)
        {
            from.Items.Remove(item);
            return item;
        }

        private static void CalendarArrows()
        {
            foreach (var flow in new[] { FlowDirection.LeftToRight, FlowDirection.RightToLeft })
            {
                var item = new CalendarItem { Style = (Style)Application.Current.FindResource("GrungeCalendarItem") };
                Show(item, flow, () =>
                {
                    Assert.Equal(Onward(flow), ((Button)item.Template.FindName("PART_NextButton", item)).Content);
                    Assert.Equal(Onward(flow == FlowDirection.LeftToRight ? FlowDirection.RightToLeft : FlowDirection.LeftToRight),
                        ((Button)item.Template.FindName("PART_PreviousButton", item)).Content);
                });
            }
        }

        private static void TileArrow()
        {
            foreach (var flow in new[] { FlowDirection.LeftToRight, FlowDirection.RightToLeft })
            {
                var cell = (Grid)typeof(CardBuilder).GetMethod("WithFlyoutChevron", HiddenStatic)!.Invoke(null, new object[] { new Button() });
                Show(cell, flow, () => Assert.Equal(Onward(flow), cell.Children.OfType<TextBlock>().Single().Text));
            }
        }

        // A card's drawer opens past the end of its layout, which is on the left in a right-to-left window.
        private static void DrawerSide()
        {
            var fits = typeof(CardBuilder).GetMethod("FitsRightOfCard", HiddenStatic)!;
            foreach (var flow in new[] { FlowDirection.LeftToRight, FlowDirection.RightToLeft })
            {
                var card = new Border();
                Show(card, flow, () => Assert.Equal(flow == FlowDirection.LeftToRight,
                    (bool)fits.Invoke(null, new object[] { card, card.ActualWidth, 200.0 })));
            }
        }

        private static void DangerButton()
        {
            // Red, but not in a Windows contrast theme, which keeps its own colors.
            foreach (bool contrast in new[] { false, true })
            {
                var button = new Button();
                HighContrastResources.SetIsActive(button, contrast);
                KillerFamily.Theming.DangerButton.Paint(button);
                Assert.Equal(!contrast, button.Resources.Contains("PrimaryButtonFaceBrush"));
                Assert.Same(button.FindResource(contrast ? "OutlineButton" : "PrimaryButton"), button.Style);
            }
        }

        private static string Onward(FlowDirection flow) =>
            char.ConvertFromUtf32(flow == FlowDirection.RightToLeft ? 0xE76B : 0xE76C);

        private static void Show(UIElement content, FlowDirection flow, Action check)
        {
            var window = new Window
            {
                Content = content, FlowDirection = flow, WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize,
                ShowInTaskbar = false, ShowActivated = false, WindowStartupLocation = WindowStartupLocation.Manual,
                Left = 0, Top = 0, Width = 300, Height = 200,
            };
            window.Show();
            try { Settle(); check(); }
            finally { window.Content = null; window.Close(); }
        }

        private static void Settle() =>
            Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ContextIdle);
    }
}
