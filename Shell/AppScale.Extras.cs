using System;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace Killendar.Shell
{
    /// <summary>
    /// APP-OWNED: Killendar's side of the family app size (Shell/AppScale.cs). Killendar keeps its
    /// 80 to 150% range, ClearType text at every size, layout rounding only at 100%, a minimum
    /// window size that follows the scale, a readout that leaves a newer status line alone, and no
    /// wheel while the sidebar slides.
    /// </summary>
    public partial class MainWindow
    {
        private const double BaseContentMinHeight = 400;
        private const double ChromeHeight = 60;   // 36 title + 24 footer, which grow with the page

        partial void ConfigureAppScale(ref double min, ref double max, ref double step, ref bool smoothText)
        {
            min = 0.80;
            max = 1.50;
            step = 0.02;
            smoothText = false;   // ApplyAppScaleTo sets the formatting mode itself
        }

        /// <summary>Call from the constructor right after InitAppScale.</summary>
        private void InitAppScaleExtras()
        {
            // A window-level tunnel runs before the wordmark's own wheel handler, which then skips
            // the handled event, so a wheel notch during the sidebar slide does nothing.
            PreviewMouseWheel += (_, e) =>
            {
                if (_riding && e.OriginalSource is DependencyObject d && IsInLogoBar(d)) e.Handled = true;
            };
            // No saved size: still apply 1.0 so the minimum size and text mode are set.
            if (Services.ThemeManager.GetSetting("AppScale") is null) ApplyAppScale(1.0);
        }

        private bool IsInLogoBar(DependencyObject? d)
        {
            for (; d != null; d = d is Visual ? VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d))
                if (ReferenceEquals(d, LogoMark)) return true;
            return false;
        }

        private void SizeWindowMinimum() =>
            (MinWidth, MinHeight) = ClampMinSize(_sidebarOpen ? OpenMinWidth : ClosedMinWidth,
                (ChromeHeight + BaseContentMinHeight) * _appScale, CurrentWorkArea());

        partial void ApplyAppScaleTo(double scale, ref bool handled)
        {
            ScaleHost.UseLayoutRounding = scale == 1.0;
            TextOptions.SetTextFormattingMode(ScaleHost,
                scale == 1.0 ? TextFormattingMode.Display : TextFormattingMode.Ideal);
            // The title bar and the footer are outside ScaleHost. They grow too, with the tabs in the bar (TitleBarToolbar.cs, Footer.cs).
            GrowTitleBar();
            SizeFooter();
            QueueTitleBarSize();
            FitReminders();

            SizeWindowMinimum();

            if (WindowState == WindowState.Normal)
            {
                double currentWidth = ActualWidth > 0 ? ActualWidth : Width;
                double currentHeight = ActualHeight > 0 ? ActualHeight : Height;
                Width = Math.Max(currentWidth, MinWidth);
                Height = Math.Max(currentHeight, MinHeight);
                // Keep the grown window inside its own monitor's work area. Before the HWND exists
                // (the constructor restoring the saved scale) the SourceInitialized fit does this.
                if (PresentationSource.FromVisual(this) != null)
                    KillerFamily.Windowing.WorkAreaFit.Fit(this, keepMargin: false);
            }
        }

        /// <summary>The window's minimum size held inside <paramref name="area"/>, the work area of
        /// the monitor the window is on. Taking the area as input keeps a window on a smaller second
        /// monitor from being clamped to the primary one's.</summary>
        internal static (double Width, double Height) ClampMinSize(double minWidth, double minHeight, Rect area) =>
            (Math.Min(minWidth, area.Width), Math.Min(minHeight, area.Height));

        private DispatcherTimer? _scaleReadoutHide;
        private string? _statusBeforeScale;
        private string _scaleReadout = string.Empty;

        partial void ShowAppScaleReadout(double scale, ref bool handled)
        {
            handled = true;
            if (_scaleReadoutHide == null)
            {
                _scaleReadoutHide = new DispatcherTimer(DispatcherPriority.Normal)
                    { Interval = TimeSpan.FromSeconds(5) };
                _scaleReadoutHide.Tick += (_, _) =>
                {
                    _scaleReadoutHide.Stop();
                    string? restore = AppScaleReadout.Restore(StatusText.Text ?? "",_scaleReadout, _statusBeforeScale, Loc("Str_Status_Ready"));
                    if (restore != null) StatusText.Text = restore;
                    _statusBeforeScale = null;
                };
            }

            if (!_scaleReadoutHide.IsEnabled) _statusBeforeScale = StatusText.Text;
            _scaleReadoutHide.Stop();
            _scaleReadout = AppScaleReadout.Text(TryFindResource("Str_St_AppSize") as string, scale);
            StatusText.Text = _scaleReadout;
            _scaleReadoutHide.Start();
        }
    }

    /// <summary>The app-size readout's wording and its timeout, kept free of the window.</summary>
    internal static class AppScaleReadout
    {
        /// <summary>The readout in the language's own wording, or the family wording when the
        /// language has none.</summary>
        internal static string Text(string? format, double scale)
            => string.Format(System.Globalization.CultureInfo.CurrentCulture, format ?? "App size {0}%", (int)Math.Round(scale * 100));

        /// <summary>What the status line shows when the readout times out: the line from before
        /// the readout, or null to keep a newer line written in the meantime.</summary>
        internal static string? Restore(string current, string readout, string? before, string ready)
            => current == readout ? before ?? ready : null;
    }
}
