using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Killendar.Controls;
using Xunit;

namespace Killendar.Tests
{
    // A line in a window that is open while Windows' scaling changes stays whole pixels, as in one that opens at the new
    // scaling (Controls/SharpEdges.cs). Windows' own message is sent to a real window of a process that asked for it.
    public sealed class ScalingChangeTests
    {
        [Fact]
        public void LinesAreWholePixelsAfterTheScalingChanged() => ScratchUiProcess.Run(typeof(ScalingChangeFixture));
    }

    public sealed class ScalingChangeFixture
    {
        [DllImport("user32.dll")] private static extern bool SetProcessDpiAwarenessContext(IntPtr context);

        // Both have to be said before WPF starts, so nothing here names one of its types.
        public void Run()
        {
            AppContext.SetSwitch("Switch.System.Windows.DoNotScaleForDpiChanges", false);
            if (!SetProcessDpiAwarenessContext((IntPtr)(-4))) throw new InvalidOperationException("The process has no scaling of its own.");
            ScalingChangeWindow.Check();
        }
    }

    internal static class ScalingChangeWindow
    {
        [StructLayout(LayoutKind.Sequential)] private struct Bounds { public int Left, Top, Right, Bottom; }
        [DllImport("user32.dll")] private static extern IntPtr SendMessage(IntPtr window, int message, IntPtr dpi, ref Bounds place);

        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void Check()
        {
            Exception? failure = null;
            var thread = new Thread(() =>
            {
                try { Lines(); }
                catch (Exception ex) { failure = ex; }
                finally { Dispatcher.CurrentDispatcher.InvokeShutdown(); }
            }) { IsBackground = true };
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            Assert.True(thread.Join(60000), "The scaling fixture exceeded its deadline.");
            if (failure != null) throw new InvalidOperationException(failure.ToString());
        }

        private static void Lines()
        {
            RuntimeHelpers.RunClassConstructor(typeof(App).TypeHandle);   // as the app starts
            var page = new StackPanel { Background = Brushes.White };
            page.Children.Add(new Border { BorderThickness = new Thickness(1), Width = 80, Height = 24, Margin = new Thickness(8), BorderBrush = Brushes.Black });
            page.Children.Add(new Border { BorderThickness = new Thickness(1, 1, 0, 0), Width = 80, Height = 24, Margin = new Thickness(8), BorderBrush = Brushes.Black });
            page.Children.Add(new PickerBorder { BorderThickness = new Thickness(1), Width = 80, Height = 24, Margin = new Thickness(8), BorderBrush = Brushes.Black });
            var window = new Window
            {
                Content = page, Width = 160, Height = 160, Left = -30000, Top = -30000, WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize,
                ShowInTaskbar = false, ShowActivated = false, UseLayoutRounding = true, SnapsToDevicePixels = true,
            };
            var soft = new List<string>();
            try
            {
                window.Show();
                Settle();
                IntPtr handle = new WindowInteropHelper(window).Handle;
                foreach (int percent in new[] { 100, 125, 150, 125, 100 })
                {
                    int dpi = 96 * percent / 100, size = 160 * percent / 100;
                    var place = new Bounds { Left = -30000, Top = -30000, Right = -30000 + size, Bottom = -30000 + size };
                    SendMessage(handle, 0x02E0 /* WM_DPICHANGED */, (IntPtr)(dpi | dpi << 16), ref place);
                    Settle();
                    Assert.Equal(percent / 100.0, VisualTreeHelper.GetDpi(page).DpiScaleX);
                    int width = (int)Math.Round(page.ActualWidth * percent / 100), height = (int)Math.Round(page.ActualHeight * percent / 100);
                    var picture = new RenderTargetBitmap(width, height, dpi, dpi, PixelFormats.Pbgra32);
                    picture.Render(page);
                    var pixels = new byte[width * height * 4];
                    picture.CopyPixels(pixels, width * 4, 0);
                    int black = 0, gray = 0;
                    for (int i = 0; i < pixels.Length; i += 4) { if (pixels[i] == 0) black++; else if (pixels[i] != 255) gray++; }
                    Assert.True(black > 200, $"{percent} percent: only {black} black pixels");
                    if (gray > 0) soft.Add($"{percent} percent: {gray} gray pixels beside {black} black ones");
                }
            }
            finally { window.Close(); }
            Assert.True(soft.Count == 0, string.Join("\n", soft));
        }

        private static void Settle()
        {
            for (int i = 0; i < 5; i++) Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
        }
    }
}
