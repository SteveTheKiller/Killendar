using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Killendar.Controls;

namespace Killendar.Views
{
    // ============================================================
    // The hand tool: Space+drag, or a drag with the middle button, slides the weeks under the
    // pointer, as Space+drag pans a page in KillerPDF. Let go and a calendar month settles on the
    // month in the middle of the view, rolling weeks on the nearest week.
    //
    // While the hand holds the grid it is built PanRows weeks taller at each end and slid inside
    // CalClip, so there is always a real week coming in. It is built again only when the month
    // named in the title changes or those weeks run out, never per mouse move.
    //
    // Space also opens the focused day or presses the focused button, so over the calendar it is
    // held back until it comes up: a drag uses it up, and a plain tap is then passed on.
    // ============================================================
    public partial class MonthView
    {
        /// <summary>Weeks built past each end of the view while the hand holds it.</summary>
        private const int PanRows = 3;

        private sealed class PanState
        {
            public DateTime Anchor;         // where the calendar was, for Escape
            public DateTime RollingStart;
            public DateTime GridStart;      // the first week on screen when the drag began
            public int Rows;                // weeks on screen, and so the row height, for the whole drag
            public int Built;               // weeks from GridStart to the first unpadded row now built
        }

        /// <summary>The pointer dragged the calendar to another date; the controller follows it.</summary>
        internal event Action<DateTime>? Panned;

        private PanState? _pan;
        private Point? _panPress;
        private bool _spaceArmed, _spaceUsed, _settling;
        private Window? _panWindow;

        /// <summary>How far the hand has moved the calendar, in weeks; later dates are positive.</summary>
        private static readonly DependencyProperty PanWeeksProperty = DependencyProperty.Register(
            "PanWeeks", typeof(double), typeof(MonthView),
            new PropertyMetadata(0.0, (d, e) => ((MonthView)d).ApplyPan((double)e.NewValue)));

        private void InitPan()
        {
            Loaded += (_, _) =>
            {
                _panWindow = Window.GetWindow(this);
                if (_panWindow == null) return;
                _panWindow.PreviewKeyDown += OnPanKeyDown;
                _panWindow.PreviewKeyUp += OnPanKeyUp;
                _panWindow.Deactivated += OnPanDeactivated;
            };
            Unloaded += (_, _) =>
            {
                ReleaseSpace();
                MonthRoot.ReleaseMouseCapture();
                FinishSettling();
                if (_panWindow == null) return;
                _panWindow.PreviewKeyDown -= OnPanKeyDown;
                _panWindow.PreviewKeyUp -= OnPanKeyUp;
                _panWindow.Deactivated -= OnPanDeactivated;
                _panWindow = null;
            };
            MouseEnter += (_, _) => ShowPanCursor();
            MouseLeave += (_, _) => ShowPanCursor();
            PreviewMouseDown += OnPanMouseDown;
            MonthRoot.MouseMove += OnPanMouseMove;
            PreviewMouseUp += OnPanMouseUp;
            // Escape, or Windows taking the mouse away, puts the calendar back where it was.
            MonthRoot.LostMouseCapture += (_, e) =>
            {
                if (e.OriginalSource == MonthRoot) EndPanDrag(keep: false);
            };
        }

        // ---- Space ----

        private void OnPanKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key != Key.Space || e.Handled) return;
            if (_spaceArmed) { e.Handled = true; return; }   // auto-repeat
            if (e.IsRepeat || Keyboard.Modifiers != ModifierKeys.None || !IsMouseOver || TypesSpace(Keyboard.FocusedElement)) return;
            e.Handled = true;
            _spaceArmed = true;
            _spaceUsed = _panPress != null;
            ShowPanCursor();
        }

        private void OnPanKeyUp(object sender, KeyEventArgs e)
        {
            if (e.Key != Key.Space || !_spaceArmed) return;
            e.Handled = true;
            bool tap = !_spaceUsed;
            ReleaseSpace();
            if (tap) PassSpaceOn(Keyboard.FocusedElement as UIElement, e);
        }

        private void OnPanDeactivated(object? sender, EventArgs e) => ReleaseSpace();

        private void ReleaseSpace()
        {
            _spaceArmed = _spaceUsed = false;
            ShowPanCursor();
        }

        /// <summary>True when the focused control takes Space as text, so the hand never does.</summary>
        internal static bool TypesSpace(object? focused) =>
            focused is TextBoxBase or PasswordBox or ComboBox { IsEditable: true };

        /// <summary>The Space the focused control would have had, now that no drag came of it.</summary>
        private static void PassSpaceOn(UIElement? focused, KeyEventArgs from)
        {
            if (focused == null || from.InputSource == null) return;
            foreach (var routed in new[] { Keyboard.KeyDownEvent, Keyboard.KeyUpEvent })
                focused.RaiseEvent(new KeyEventArgs(from.KeyboardDevice, from.InputSource, from.Timestamp, Key.Space) { RoutedEvent = routed });
        }

        private void ShowPanCursor()
        {
            bool hand = _panPress != null || _spaceArmed && IsMouseOver;
            if (_panPress != null) DragCursors.BeginDrag();
            else if (hand) DragCursors.BeginDrag(DragCursors.Open);
            else if (_handShown) DragCursors.EndDrag();   // never the cursor of an appointment being dragged
            _handShown = hand;
        }

        private bool _handShown;

        // ---- the drag ----

        private void OnPanMouseDown(object sender, MouseButtonEventArgs e)
        {
            if (_panPress != null) { e.Handled = true; return; }
            bool hand = e.ChangedButton == MouseButton.Middle || e.ChangedButton == MouseButton.Left && _spaceArmed;
            if (!hand)
            {
                // A click while the grid is still settling lands on the month it settles on.
                if (_settling) { FinishSettling(); e.Handled = true; }
                return;
            }
            // An appointment already being dragged keeps the mouse.
            if (Mouse.Captured != null || CalGrid.ActualHeight <= 0 || _gridRows <= 0) return;
            e.Handled = true;
            FinishSettling();
            _spaceUsed = true;
            if (!MonthRoot.CaptureMouse()) return;
            _panPress = e.GetPosition(MonthRoot);
            DragCommit.BeginFor(MonthRoot);   // Escape lets go
            ShowPanCursor();
        }

        private void OnPanMouseMove(object sender, MouseEventArgs e)
        {
            if (_panPress is Point from && MonthRoot.IsMouseCaptured) PanTo(e.GetPosition(MonthRoot).Y - from.Y);
        }

        private void OnPanMouseUp(object sender, MouseButtonEventArgs e)
        {
            if (_panPress == null) return;
            e.Handled = true;
            // Either button that can start the drag ends it; a stray right-click does not.
            if (e.ChangedButton is MouseButton.Left or MouseButton.Middle) EndPanDrag(keep: true);
        }

        /// <summary>Slides the weeks so the one grabbed stays under the pointer, dy below where it was.</summary>
        internal void PanTo(double dy)
        {
            if (_pan == null)
            {
                if (Math.Abs(dy) < SystemParameters.MinimumVerticalDragDistance || !BeginPan()) return;
            }
            double row = CalClip.ActualHeight / _pan!.Rows;
            if (row > 0) SetValue(PanWeeksProperty, ClampWeeks(-dy / row));
        }

        private bool BeginPan()
        {
            var pan = new PanState { Anchor = _anchor, RollingStart = _rollingStart, GridStart = _gridStart, Rows = _gridRows };
            // At the very ends of the supported dates there are no weeks to bring in.
            if (!DayExists(pan.GridStart, -PanRows * 7) || !DayExists(pan.GridStart, (pan.Rows + PanRows) * 7)) return false;
            _pan = pan;
            CalClip.ClipToBounds = true;
            Rebuild();
            PlacePannedGrid(0);
            return true;
        }

        private double ClampWeeks(double weeks)
        {
            double first = -Math.Floor((_pan!.GridStart - DateTime.MinValue).TotalDays / 7) + PanRows;
            double last = Math.Floor((DateTime.MaxValue.Date - _pan.GridStart).TotalDays / 7) - _pan.Rows - PanRows;
            return Math.Max(first, Math.Min(last, weeks));
        }

        private void ApplyPan(double weeks)
        {
            if (_pan == null) return;
            int near = (int)Math.Round(weeks);
            var was = _anchor;
            var start = _rollingStart;
            if (_visibleWeeks > 0)
            {
                _rollingStart = AddDaysClamped(_pan.GridStart, near * 7);
                _anchor = AddDaysClamped(_pan.Anchor, near * 7);
            }
            else _anchor = MonthInView(_pan, weeks);

            bool newMonth = was.Year != _anchor.Year || was.Month != _anchor.Month;
            if (newMonth || Math.Abs(weeks - _pan.Built) > PanRows)
            {
                _pan.Built = near;
                Rebuild();
            }
            PlacePannedGrid(weeks);
            if (_anchor != was || _rollingStart != start) Panned?.Invoke(_anchor);
        }

        /// <summary>The anchor moved to the month of the day in the middle of the view, keeping its day of the month.</summary>
        private static DateTime MonthInView(PanState pan, double weeks)
        {
            var middle = AddDaysClamped(pan.GridStart, (int)Math.Floor((weeks + pan.Rows / 2.0) * 7));
            return pan.Anchor.AddMonths((middle.Year - pan.Anchor.Year) * 12 + middle.Month - pan.Anchor.Month);
        }

        /// <summary>Lays the taller grid over CalClip so its rows keep their height, then slides it.</summary>
        private void PlacePannedGrid(double weeks)
        {
            double row = CalClip.ActualHeight / _pan!.Rows;
            CalGrid.Margin = new Thickness(0, -PanRows * row, 0, -PanRows * row);
            _panShift = (_pan.Built - weeks) * row;
            if (CalGrid.RenderTransform is not TranslateTransform slide || slide.IsFrozen)
                CalGrid.RenderTransform = slide = new TranslateTransform();
            slide.Y = _panShift;
            UpdateMonthSilhouette();
        }

        /// <summary>How far down the built grid is slid, in pixels.</summary>
        private double _panShift;

        // ---- letting go ----

        internal void EndPanDrag(bool keep)
        {
            if (_panPress == null) return;   // the capture this lets go of comes back here
            _panPress = null;
            DragCommit.EndFor(MonthRoot);
            if (MonthRoot.IsMouseCaptured) MonthRoot.ReleaseMouseCapture();
            ShowPanCursor();
            if (_pan == null) return;   // pressed and never moved
            if (!keep) { ClosePan(restore: true); return; }

            double now = (double)GetValue(PanWeeksProperty);
            double rest = _visibleWeeks > 0
                ? Math.Round(now)
                : ClampWeeks(Math.Round((StartOfGrid(_anchor) - _pan.GridStart).TotalDays / 7));
            if (!SystemParameters.ClientAreaAnimation || Math.Abs(rest - now) < 0.01)
            {
                SetValue(PanWeeksProperty, rest);
                ClosePan(restore: false);
                return;
            }
            _settling = true;
            var settle = new DoubleAnimation(now, rest, TimeSpan.FromMilliseconds(180))
            {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
            };
            settle.Completed += (_, _) => { if (_settling) FinishSettling(); };
            _settleAt = rest;
            BeginAnimation(PanWeeksProperty, settle);
        }

        private double _settleAt;

        /// <summary>Ends the settling slide at once, where it was going.</summary>
        private void FinishSettling()
        {
            if (!_settling) return;
            _settling = false;
            SetValue(PanWeeksProperty, _settleAt);
            BeginAnimation(PanWeeksProperty, null);
            ClosePan(restore: false);
        }

        /// <summary>Back to the ordinary grid, at the date the hand left it on or the one it started from.</summary>
        private void ClosePan(bool restore)
        {
            if (_pan is not PanState pan) return;
            _pan = null;   // first, so resetting the slide below moves no dates
            _panShift = 0;
            BeginAnimation(PanWeeksProperty, null);
            SetValue(PanWeeksProperty, 0.0);
            if (restore)
            {
                _anchor = pan.Anchor;
                _rollingStart = pan.RollingStart;
            }
            CalClip.ClipToBounds = false;
            CalGrid.Margin = new Thickness(0);
            CalGrid.RenderTransform = Transform.Identity;
            Rebuild();
            if (restore) Panned?.Invoke(_anchor);   // every other date was reported as it passed
        }

        /// <summary>Anything else that moves the calendar mid-drag wins: the hand lets go where it is. Reports no
        /// date, since the caller is about to set its own.</summary>
        private void DropPan()
        {
            if (_pan == null && _panPress == null) return;
            _settling = false;
            _panPress = null;
            DragCommit.EndFor(MonthRoot);
            if (MonthRoot.IsMouseCaptured) MonthRoot.ReleaseMouseCapture();
            ShowPanCursor();
            ClosePan(restore: false);
        }
    }
}
