using System;
using System.Runtime.InteropServices;   // Marshal.SizeOf for the monitor query
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;              // CompositionTarget - the per-frame width ride
using System.Windows.Media.Animation;
using Killendar.Controls;

// The appointment panel's slide. Pure view behavior, so it stays with the window rather than
// moving into the feature: the panel is never hidden with Visibility, the SidebarCol column width
// is animated between 0 and the saved sidebar width instead, so the calendar reflows with the slide rather than
// snapping after it. The rail beside it is permanent, which is the point of a rail.
namespace Killendar.Shell
{
    public partial class MainWindow
    {
        /// <summary>Open width of the appointment panel. Matches the fixed content width in XAML.</summary>
        private const double DefaultSidebarW = 330;
        private double _sidebarWidth = DefaultSidebarW;

        /// <summary>
        /// The narrowest the CALENDAR is allowed to get. This, not the window, is the real
        /// constraint - a month grid below about this width has day cells too narrow to hold a
        /// chip, and Week's seven columns collapse into stripes.
        ///
        /// The window's own MinWidth is deliberately much smaller than sidebar + rail + this, so
        /// the app can still be made small when the panel is shut. The panel opening is what has to
        /// respect the calendar's minimum, and it does it by GROWING THE WINDOW rather than by
        /// squeezing the calendar. (2026-07-30)
        /// </summary>
        private const double CalendarMinW = 460;

        // Segoe MDL2 chevrons as escapes so this file stays pure ASCII on disk. With the panel on
        // the LEFT, closed shows E76C (points right, the direction the calendar gets pushed) and
        // open shows E76B (points left, back into the edge it folds away to). A right-hand panel
        // mirrors both (SidebarDock.cs), and so does a window that reads right to left.
        private string ChevronOpen  => _sidebarRight ? Services.SideChevrons.Back(FlowDirection) : Services.SideChevrons.Forward(FlowDirection);
        private string ChevronClose => _sidebarRight ? Services.SideChevrons.Forward(FlowDirection) : Services.SideChevrons.Back(FlowDirection);

        private bool _sidebarOpen;

        private void SidebarToggle_Click(object sender, RoutedEventArgs e)
        {
            if (_sidebarOpen) { CloseSidebar(); return; }

            // Compose a new appointment rather than just sliding the panel open. Opening it bare
            // showed an UNINITIALIZED form: SidebarTitle's XAML default text is Str_Side_New, so
            // it announced "New appointment" while the date and time boxes sat empty and Save
            // could only fail validation. NewAtAnchor fills the fields and calls OpenPanel itself,
            // which lands back in OpenSidebarPanel below - so the slide still happens exactly once.
            _calendar.NewAtAnchor();
        }

        /// <summary>Slides the panel open. Safe when already open - it just refreshes the chrome.</summary>
        private void OpenSidebarPanel()
        {
            // Only animate on a real state change. Re-running the slide every time an appointment is
            // clicked made opening a second one while the panel was already open re-play the whole
            // thing. There is deliberately no opacity fade either: fading the panel renders the
            // subtree to an intermediate surface, which drops the text off ClearType for the
            // duration and snaps it back at the end. The width slide alone is the effect.
            // Grow the window and slide the panel TOGETHER, same duration and easing. Doing the
            // grow first, as a straight assignment, made the calendar snap out to the new full
            // width and then get eaten as the panel slid in over it - the calendar visibly
            // stretched before the panel arrived. In lockstep, the extra window width appears at
            // exactly the rate the panel consumes it, so the calendar simply rides along.
            // (2026-07-30)
            // _sidebarOpen goes true FIRST: EndWidthRide reads it to know it should raise MinWidth
            // to the open minimum once the panel is fully out.
            bool was = _sidebarOpen;
            SidebarContent.IsEnabled = true;
            _sidebarOpen = true;
            Settings.Set("AppointmentSidebarOpen", "1");
            if (!was) { ShowRail(); GrowForSidebar(); SlideSidebar(_sidebarWidth); }
            else SidebarSplitter.IsEnabled = true;
            SidebarToggleBtn.Content = ChevronClose;
            SidebarToggleBtn.Tag = "on";                  // lights the rail icon in the accent
            SidebarToggleBtn.ToolTip = WithShortcut(Loc("Str_TT_PanelHide"), "Str_KS_Panel");
        }

        /// <summary>Slides the panel shut and drops whatever was being edited.</summary>
        private void CloseSidebar()
        {
            // Same lockstep in reverse: the window gives back the width it borrowed at exactly the
            // rate the panel folds away, so the calendar holds still rather than snapping wider and
            // then being cut down. Without this the window simply stayed wide after a close.
            // _sidebarOpen goes false FIRST: ShrinkAfterSidebar drops MinWidth, and EndWidthRide
            // reads the flag to decide whether to raise it again at the end of the slide.
            bool was = _sidebarOpen;
            _sidebarOpen = false;
            CancelLocationLookup();
            SidebarContent.IsEnabled = false;
            // The keyboard in an autohide rail would hold it over the calendar. The window takes it, because with it nowhere
            // Windows sends no keys at all, and the shortcuts would stop.
            if (RailAutohides) Focus();
            else SidebarToggleBtn.Focus();
            Settings.Set("AppointmentSidebarOpen", "0");
            SidebarSplitter.IsEnabled = false;
            if (was) { ShrinkAfterSidebar(); SlideSidebar(0); }
            SidebarToggleBtn.Content = ChevronOpen;
            SidebarToggleBtn.Tag = null;
            SidebarToggleBtn.ToolTip = WithShortcut(Loc("Str_TT_PanelShow"), "Str_KS_Panel");

            _appointments.Clear();
            ResetDayAgenda();               // full close forgets the day agenda (DayAgendaPanel.cs)
            ClearSidebarError();
            // The day marker means "this is what the panel is talking about", so it goes when the
            // panel goes. Today's own fill comes back on its own once nothing is selected.
            _calendar.SetSelection(null, null);
        }

        private void RestoreSidebarPanel()
            => ShowDayAgenda(_calendar.Anchor.Date, null);

        // ---- window width while the panel slides ----
        //
        // The window does NOT get its own animation. Two animations on two clocks - one on a
        // GridLength, one on an HWND's width - never land on the same frame: the OS resize arrives
        // a frame behind the layout, the calendar's star column absorbs the difference, and the
        // calendar visibly breathes for the length of the slide. Subtle, but it is there, and no
        // amount of matching the duration and easing fixes it because the lag is not in the curve.
        // (2026-07-30)
        //
        // Instead the window width is DERIVED from the panel's width every frame:
        //
        //     Width = base + SidebarCol.ActualWidth
        //
        // which makes calendar = Width - panel - rail - slack = base - rail - slack, a constant,
        // by construction. There is nothing left to get out of step.

        private double _rideBase;      // window width with the panel fully shut
        private double _rideGrow;      // how much width the panel is borrowing; 0 = not riding
        private bool _riding;

        /// <summary>Window minimum with the panel shut: rail + calendar + card slack. The same while an autohide rail is
        /// away, because it takes its column back when the panel opens.</summary>
        private double ClosedMinWidth =>
            (RailWidth + CalendarMinW + WindowChromeSlack()) * _appScale;

        /// <summary>Window minimum with the panel OPEN - the panel's width on top.</summary>
        private double OpenMinWidth => ClosedMinWidth + _sidebarWidth * _appScale;

        /// <summary>
        /// Start the window riding the panel open, if the panel would otherwise push the calendar
        /// under CalendarMinW. Grows by the panel's FULL width so the calendar keeps exactly the
        /// width it has; anything less and it would still shrink, just less visibly.
        ///
        /// Never touches a maximized or snapped window - resizing one un-maximizes it, which is a
        /// ruder thing to do than a narrow calendar. Clamped to the work area, so on a display too
        /// narrow for both the calendar simply gets what is left.
        /// </summary>
        private void GrowForSidebar()
        {
            _rideGrow = 0;
            if (!_riding) _rideLeftShift = 0;   // a new borrow starts from nothing owed
            if (WindowState != WindowState.Normal) return;
            if (ActualWidth >= OpenMinWidth) return;      // already room; the calendar can just shrink
            if (InSnapSlot()) return;                     // a snapped window reports Normal too

            var (grow, moved) = SidebarGrowFit(CurrentWorkArea(), LeftEdge, ActualWidth,
                                               _sidebarWidth * _appScale);
            if (grow <= 0) return;

            _rideBase = ActualWidth;
            _rideGrow = grow;
            StartWidthRide();

            if (Math.Abs(moved - LeftEdge) > 0.01)
            {
                _rideLeftShift = LeftEdge - moved;   // remembered so closing puts the window back
                LeftEdge = moved;
            }
        }

        /// <summary>The window's left edge in the app's units, as the work area and the widths are. Linux places
        /// windows in screen pixels, and at 200% there are two to a unit.</summary>
#if NET48
        private double LeftEdge { get => Left; set => Left = value; }
#else
        private double LeftEdge
        {
            get => Position.X / DesktopScaling;
            set => Position = new((int)Math.Round(value * DesktopScaling), Position.Y);
        }
#endif

        /// <summary>True when Windows has the window in a snap slot. Any failure reads as not
        /// snapped, which keeps the old behavior.</summary>
#if !NET48
        private bool InSnapSlot() => false;
#else
        private bool InSnapSlot()
        {
            try
            {
                if (PresentationSource.FromVisual(this) is not HwndSource source) return false;
                var placement = new WINDOWPLACEMENT { length = Marshal.SizeOf<WINDOWPLACEMENT>() };
                IntPtr monitor = MonitorFromWindow(source.Handle, MONITOR_DEFAULTTONEAREST);
                var info = new MONITORINFO { cbSize = Marshal.SizeOf<MONITORINFO>() };
                if (!GetWindowPlacement(source.Handle, ref placement) || !GetWindowRect(source.Handle, out RECT window) ||
                    monitor == IntPtr.Zero || !GetMonitorInfo(monitor, ref info))
                    return false;
                return IsSnapped(ToRect(window), ToRect(placement.rcNormalPosition), ToRect(info.rcWork), ToRect(info.rcMonitor));
            }
            catch { return false; }
        }

        private static Rect ToRect(RECT r) => new(r.left, r.top, r.right - r.left, r.bottom - r.top);

#endif

        /// <summary>
        /// Whether a window showing <paramref name="window"/> (screen pixels) is snapped, given its
        /// restore rectangle <paramref name="normal"/> as GetWindowPlacement reports it, in
        /// workspace coordinates (offset by the work area's corner within the monitor). A window in
        /// a snap slot keeps its pre-snap restore rectangle; any other normal window sits on it.
        /// </summary>
        internal static bool IsSnapped(Rect window, Rect normal, Rect work, Rect monitor)
        {
            normal = new Rect(normal.X + work.Left - monitor.Left, normal.Y + work.Top - monitor.Top, normal.Width, normal.Height);   // workspace -> screen
            const double slack = 1;   // a pixel of rounding
            return Math.Abs(window.Left - normal.Left) > slack || Math.Abs(window.Top - normal.Top) > slack ||
                   Math.Abs(window.Width - normal.Width) > slack || Math.Abs(window.Height - normal.Height) > slack;
        }

#if NET48
        [StructLayout(LayoutKind.Sequential)]
        private struct WINDOWPLACEMENT
        {
            public int length, flags, showCmd;
            public POINT ptMinPosition, ptMaxPosition;
            public RECT rcNormalPosition;
        }

        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GetWindowPlacement(IntPtr hWnd, ref WINDOWPLACEMENT placement);

        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GetWindowRect(IntPtr hWnd, out RECT rect);
#endif

        /// <summary>
        /// How much a window at <paramref name="left"/> and <paramref name="width"/> can grow toward
        /// <paramref name="want"/> inside <paramref name="area"/>, and where its left edge has to
        /// go so the grown width stays on screen. Pure, so it can be checked without a monitor.
        /// </summary>
        internal static (double grow, double left) SidebarGrowFit(Rect area, double left, double width,
                                                                   double want)
        {
            double grow = Math.Min(want, area.Width - width);
            if (grow <= 0) return (0, left);

            // Growing from a window already near the right edge would otherwise hang the new
            // width off the side of the work area.
            double target = width + grow;
            if (left + target > area.Right) left = Math.Max(area.Left, area.Right - target);
            return (grow, left);
        }

        /// <summary>
        /// Work area of the monitor the window is on, in this window's DIPs.
        /// SystemParameters.WorkArea is the primary monitor only, which would pull a window on
        /// another monitor back to the primary.
        /// </summary>
#if !NET48
        private Rect CurrentWorkArea() => SystemParameters.WorkArea;
#else
        private Rect CurrentWorkArea()
        {
            try
            {
                var source = PresentationSource.FromVisual(this) as HwndSource;
                if (source?.CompositionTarget != null)
                {
                    double sx = source.CompositionTarget.TransformToDevice.M11;
                    double sy = source.CompositionTarget.TransformToDevice.M22;
                    IntPtr monitor = MonitorFromWindow(source.Handle, MONITOR_DEFAULTTONEAREST);
                    var info = new MONITORINFO { cbSize = Marshal.SizeOf<MONITORINFO>() };
                    if (sx > 0 && sy > 0 && monitor != IntPtr.Zero && GetMonitorInfo(monitor, ref info))
                    {
                        RECT w = info.rcWork;
                        return new Rect(w.left / sx, w.top / sy,
                                        (w.right - w.left) / sx, (w.bottom - w.top) / sy);
                    }
                }
            }
            catch { /* fall back to the primary work area below */ }
            return SystemParameters.WorkArea;   // monitor interop is declared in Chrome.cs
        }
#endif

        /// <summary>How far left the window had to be nudged to fit the grown width on screen.
        /// Given back when the panel closes, or the window creeps left every open/close cycle.</summary>
        private double _rideLeftShift;

        /// <summary>Ride the panel closed, handing back exactly what was borrowed.</summary>
        private void ShrinkAfterSidebar()
        {
            // Drop the minimum FIRST, or the window cannot be narrowed back past the open minimum.
            MinWidth = ClosedMinWidth;

            if (_rideGrow <= 0) { if (!_riding) _rideLeftShift = 0; return; }
            // Not giving anything back also means not moving the window later: a shift left over
            // here would be applied by some other ride's end.
            if (WindowState != WindowState.Normal) { _rideGrow = 0; _rideLeftShift = 0; return; }

            // Closed while the open ride is still running: the width is already following the
            // panel column every frame, so the same ride carries it back down. Treating the
            // in-between width as a user resize dropped the borrow and snapped the window.
            // If the user resized the window themselves while the panel was open, their width wins
            // and there is nothing to give back. 2px tolerance for fractional DPI rounding.
            if (!_riding && Math.Abs(ActualWidth - (_rideBase + _rideGrow)) > 2)
            {
                _rideGrow = 0;
                _rideLeftShift = 0;
                return;
            }

            StartWidthRide();
        }

        private void StartWidthRide()
        {
            if (_riding) return;
            _riding = true;
            CompositionTarget.Rendering += RideWidth;
        }

        private void RideWidth(object? sender, EventArgs e)
        {
            // Same frame as the layout that produced ActualWidth, so the two cannot separate.
            Width = _rideBase + SidebarCol.ActualWidth * (_rideGrow / _sidebarWidth);
        }

        /// <summary>Detach the per-frame sync and settle on an exact value. Called when the slide
        /// finishes, in both directions.</summary>
        private void EndWidthRide(double sidebarWidth)
        {
            if (_riding)
            {
                CompositionTarget.Rendering -= RideWidth;
                _riding = false;
                Width = _rideBase + sidebarWidth * (_rideGrow / _sidebarWidth);

                // Put the window back where it was if growing had to nudge it off the right edge.
                // Without this it walks left a little on every open/close.
                if (!_sidebarOpen && _rideLeftShift != 0)
                {
                    LeftEdge += _rideLeftShift;
                    _rideLeftShift = 0;
                }
            }

            // Raise the floor only once the panel is fully out. Setting it while the window is
            // still narrow makes WPF snap the width up instantly, which is the jump this whole
            // mechanism exists to avoid.
            if (_sidebarOpen)
                MinWidth = Math.Min(OpenMinWidth, CurrentWorkArea().Width);
            else
                _rideGrow = 0;
        }

        /// <summary>
        /// Width the window spends on things that are neither rail nor calendar nor panel: the
        /// 1px card border either side and the card's 8px right margin. Small, but leaving it out
        /// makes the calendar land a few px under its minimum, which defeats the point.
        /// </summary>
        private static double WindowChromeSlack() => 10;

        private void ClearSidebarError()
        {
            SidebarError.Text = "";
            SidebarError.Visibility = Visibility.Collapsed;
        }

        private void SlideSidebar(double to)
        {
            SidebarSplitter.IsEnabled = false;
            double from = SidebarCol.ActualWidth;
            var anim = new GridLengthAnimation
            {
                From = from,
                To = to,
                Duration = new Duration(TimeSpan.FromMilliseconds(Anim.FadeMs)),
                EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut }
            };

            // Hand the final value back to the property and detach the clock. A held animation keeps
            // ownership of Width forever, so the next slide reads a stale ActualWidth and starts from
            // the wrong place - which looks like a jump partway through.
            anim.Completed += (_, _) =>
            {
                SidebarCol.BeginAnimation(ColumnDefinition.WidthProperty, null);
                SidebarCol.Width = new GridLength(to);
                SidebarContent.Width = _sidebarWidth;
                SidebarSplitter.IsEnabled = _sidebarOpen;
                // The window has been deriving its width from this column every frame; settle it
                // on the exact final value and detach. (See the width-ride block above.)
                EndWidthRide(to);
                HideRail(shown: true);   // an autohide rail, once the panel is closed
            };

            SidebarCol.BeginAnimation(ColumnDefinition.WidthProperty, anim);
        }
    }
}
