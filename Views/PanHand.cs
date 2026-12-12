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
    /// <summary>A view the hand tool can move to another date.</summary>
    internal interface IPannedView
    {
        /// <summary>The pointer dragged the view to another date; the controller follows it.</summary>
        event Action<DateTime> Panned;
    }

    // ============================================================
    // The hand tool's input, shared by the five views: Space+drag, or a drag with the middle
    // button, as Space+drag pans a page in KillerPDF. The view says what a drag moves; this says
    // when one starts, where the pointer is and how it ended, and runs the slide into place.
    //
    // Space also opens the focused day or presses the focused button, so over the calendar it is
    // held back until it comes up: a drag uses it up, and a plain tap is then passed on.
    // ============================================================
    internal sealed class PanHand : Animatable
    {
        private readonly FrameworkElement _view;
        private readonly FrameworkElement _surface;   // what holds the mouse, and what distances are measured in
        private Window? _window;
        private Point? _press;
        private Point? _moved;   // where the pointer went since the last frame
        private bool _spaceArmed, _spaceUsed, _shown;
        private bool _releaseOwed;   // the drag ended with its button still down
        private double _settleAt;

        /// <summary>Whether Space is physically down.</summary>
        internal static Func<bool> SpaceIsDown { private get; set; } = () => Keyboard.IsKeyDown(Key.Space);

        /// <summary>Whether there is anything to drag just now.</summary>
        internal Func<bool> CanGrab { private get; set; } = () => true;

        /// <summary>The pointer's travel since the press.</summary>
        internal Action<Vector> Dragged { private get; set; } = _ => { };

        /// <summary>The button came up (true), or Escape or Windows ended the drag (false).</summary>
        internal Action<bool> Released { private get; set; } = _ => { };

        /// <summary><see cref="Position"/> changed, by the pointer or by the slide into place.</summary>
        internal Action<double> Moved { private get; set; } = _ => { };

        /// <summary>The slide into place is over.</summary>
        internal Action Settled { private get; set; } = () => { };

        internal bool IsHeld => _press != null;
        internal bool IsSettling { get; private set; }

        internal PanHand(FrameworkElement view, FrameworkElement surface)
        {
            _view = view;
            _surface = surface;
            view.Loaded += (_, _) =>
            {
                _window = Window.GetWindow(view);
                if (_window == null) return;
                _window.PreviewKeyDown += OnKeyDown;
                _window.PreviewKeyUp += OnKeyUp;
                _window.Deactivated += OnDeactivated;
            };
            view.Unloaded += (_, _) =>
            {
                ReleaseSpace();
                LetGo(keep: false);
                FinishSettling();
                if (_window == null) return;
                _window.PreviewKeyDown -= OnKeyDown;
                _window.PreviewKeyUp -= OnKeyUp;
                _window.Deactivated -= OnDeactivated;
                _window = null;
            };
            view.MouseEnter += (_, _) => { DropStaleSpace(); ShowCursor(); };
            view.MouseLeave += (_, _) => ShowCursor();
            view.PreviewMouseDown += OnMouseDown;
            surface.MouseMove += (_, e) =>
            {
                if (_press == null || !_surface.IsMouseCaptured) return;
                if (_moved == null) CompositionTarget.Rendering += OnFrame;
                _moved = e.GetPosition(_surface);
            };
            view.PreviewMouseUp += OnMouseUp;
            // Escape, or Windows taking the mouse away, puts the view back where it was.
            surface.LostMouseCapture += (_, e) =>
            {
                if (e.OriginalSource == _surface) LetGo(keep: false);
            };
        }

        // Never cloned: it belongs to one view.
        protected override Freezable CreateInstanceCore() => throw new NotSupportedException();

        // ---- Space ----

        private void OnKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key != Key.Space || e.Handled) return;
            if (_spaceArmed && e.IsRepeat) { e.Handled = true; return; }
            if (e.IsRepeat || Keyboard.Modifiers != ModifierKeys.None || !_view.IsMouseOver || TypesSpace(Keyboard.FocusedElement)) return;
            e.Handled = true;
            _spaceArmed = true;
            _spaceUsed = IsHeld;
            ShowCursor();
        }

        private void OnKeyUp(object sender, KeyEventArgs e)
        {
            if (e.Key != Key.Space || !_spaceArmed) return;
            e.Handled = true;
            bool tap = !_spaceUsed;
            ReleaseSpace();
            if (tap) PassSpaceOn(Keyboard.FocusedElement as UIElement, e);
        }

        private void OnDeactivated(object? sender, EventArgs e) => ReleaseSpace();

        private void ReleaseSpace()
        {
            _spaceArmed = _spaceUsed = false;
            ShowCursor();
        }

        /// <summary>A menu that is open takes the keyboard, so Space can come up without the window hearing of it.</summary>
        private void DropStaleSpace()
        {
            if (_spaceArmed && !IsHeld && !SpaceIsDown()) ReleaseSpace();
        }

        /// <summary>True when the focused control takes Space as text, so the hand never does.</summary>
        internal static bool TypesSpace(object? focused) =>
            focused is TextBoxBase or PasswordBox or ComboBox { IsEditable: true };

        /// <summary>The Space the focused control would have had, now that no drag came of it.</summary>
        internal static void PassSpaceOn(UIElement? focused, KeyEventArgs from)
        {
            if (focused == null || from.InputSource == null) return;
            foreach (var routed in new[] { Keyboard.KeyDownEvent, Keyboard.KeyUpEvent })
                focused.RaiseEvent(new KeyEventArgs(from.KeyboardDevice, from.InputSource, from.Timestamp, Key.Space) { RoutedEvent = routed });
        }

        private void ShowCursor()
        {
            bool hand = IsHeld || _spaceArmed && _view.IsMouseOver;
            if (IsHeld) DragCursors.BeginDrag();
            else if (hand) DragCursors.BeginDrag(DragCursors.Open);
            else if (_shown) DragCursors.EndDrag();   // never the cursor of an appointment being dragged
            _shown = hand;
        }

        // ---- the drag ----

        private void OnMouseDown(object sender, MouseButtonEventArgs e)
        {
            if (IsHeld) { e.Handled = true; return; }
            _releaseOwed = false;
            DropStaleSpace();
            bool hand = e.ChangedButton == MouseButton.Middle || e.ChangedButton == MouseButton.Left && _spaceArmed;
            if (!hand)
            {
                // A click while the view is still settling lands on the date it settles on.
                if (IsSettling) { FinishSettling(); e.Handled = true; }
                return;
            }
            // An appointment already being dragged keeps the mouse.
            if (Mouse.Captured != null || !CanGrab()) return;
            e.Handled = true;
            FinishSettling();
            _spaceUsed = true;
            if (_surface.CaptureMouse()) Grab(e.GetPosition(_surface));
        }

        internal void Grab(Point at)
        {
            _press = at;
            DragCommit.BeginFor(_surface);   // Escape lets go
            ShowCursor();
        }

        private void OnMouseUp(object sender, MouseButtonEventArgs e)
        {
            bool hand = e.ChangedButton is MouseButton.Left or MouseButton.Middle;
            if (!IsHeld)
            {
                // Escape ended the drag first: this is the end of that press, not a click on what is under it now.
                if (_releaseOwed && hand) { _releaseOwed = false; e.Handled = true; }
                return;
            }
            e.Handled = true;
            // Either button that can start the drag ends it; a stray right-click does not.
            if (hand) { LetGo(keep: true); _releaseOwed = false; }
        }

        // One move a frame, the latest. Windows merges the mouse moves an app is slow to take, but not across the
        // Space repeating while it is held, so drawing each of them put the view further behind the pointer all the
        // while the drag lasted.
        private void OnFrame(object? sender, EventArgs e) => TakeMove();

        private void TakeMove()
        {
            if (_moved is not Point at) return;
            ForgetMove();
            if (_press is Point from) Dragged(at - from);
        }

        private void ForgetMove()
        {
            if (_moved == null) return;
            _moved = null;
            CompositionTarget.Rendering -= OnFrame;
        }

        internal void LetGo(bool keep)
        {
            if (keep) TakeMove();
            if (Open()) Released(keep);
        }

        /// <summary>Opens the hand without telling the view, which is already moving on to something else.</summary>
        internal void Drop()
        {
            IsSettling = false;
            Open();
        }

        private bool Open()
        {
            if (!IsHeld) return false;   // the capture let go of below comes back here
            _press = null;
            ForgetMove();
            _releaseOwed = true;
            DragCommit.EndFor(_surface);
            if (_surface.IsMouseCaptured) _surface.ReleaseMouseCapture();
            ShowCursor();
            return true;
        }

        // ---- where the view is, and the slide into place ----

        private static readonly DependencyProperty PositionProperty = DependencyProperty.Register(
            nameof(Position), typeof(double), typeof(PanHand),
            new PropertyMetadata(0.0, (d, e) => ((PanHand)d).Moved((double)e.NewValue)));

        /// <summary>How far the view has been moved, in the view's own unit; later dates are positive.</summary>
        internal double Position
        {
            get => (double)GetValue(PositionProperty);
            set => SetValue(PositionProperty, value);
        }

        internal void ResetPosition(double at = 0)
        {
            BeginAnimation(PositionProperty, null);
            Position = at;
        }

        internal void SettleAt(double rest)
        {
            double now = Position;
            if (!SystemParameters.ClientAreaAnimation || Math.Abs(rest - now) < 0.002)
            {
                Position = rest;
                Settled();
                return;
            }
            IsSettling = true;
            _settleAt = rest;
            var settle = new DoubleAnimation(now, rest, TimeSpan.FromMilliseconds(180))
            {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
            };
            settle.Completed += (_, _) => FinishSettling();
            BeginAnimation(PositionProperty, settle);
        }

        /// <summary>Ends the settling slide at once, where it was going.</summary>
        internal void FinishSettling()
        {
            if (!IsSettling) return;
            IsSettling = false;
            Position = _settleAt;
            BeginAnimation(PositionProperty, null);
            Settled();
        }

        /// <summary>
        /// Where a view made of whole pages comes to rest. <paramref name="at"/> and <paramref name="from"/> count
        /// pages, and <paramref name="room"/> is the part of a page that scrolls past the view's foot: 0 when a page
        /// fits. With two pages in view, a tenth of the way over in the direction of the drag is enough, so a short
        /// drag goes on instead of springing back.
        /// </summary>
        internal static double Rest(double at, double from, double room)
        {
            double page = Math.Floor(at + 1e-9);
            double local = at - page;
            if (local <= room + 1e-9) return at;
            double over = (local - room) / (1 - room);
            return over >= (at >= from ? Enough : 1 - Enough) ? page + 1 : page + room;
        }

        /// <summary>How much of a page or a week a drag has to cover to count.</summary>
        private const double Enough = 0.1;

        /// <summary>The week a drag of <paramref name="weeks"/> comes to rest on: the nearest, except that a short
        /// drag moves one week instead of none.</summary>
        internal static double RestOnWeek(double weeks)
        {
            double near = Math.Round(weeks);
            return near == 0 && Math.Abs(weeks) >= Enough ? Math.Sign(weeks) : near;
        }

        /// <summary>The page a resting position is on.</summary>
        internal static int PageOf(double rest) => (int)Math.Floor(rest + 1e-6);
    }
}
