using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace Killendar.Views
{
    // ============================================================
    // What the hand tool (PanHand.cs) does to Year: it slides the years under the pointer, the next
    // one coming up from the foot, and they stay exactly where they are let go, partway between two
    // years too. Within one year the view then scrolls as usual. Anything that picks a date shows
    // its year whole again.
    // ============================================================
    internal sealed partial class YearView : IPannedView
    {
        private sealed class PanState
        {
            public DateTime Anchor;   // where the view was before the first drag, for Escape
            public double Top;        // how far the year was scrolled then, in pixels
            public double Height;     // a year's height
            public double Room;       // the part of it that does not fit, in years
            public double From;       // the hand's position when the drag now under way began
            public double Travel;     // the pointer's travel in it so far, in pixels
            public double Grip;       // the position that travel is counted from: From, until the view changes size
            public bool Rested;       // the hand has let go between two years since
        }

        public event Action<DateTime>? Panned;

        /// <summary>The hand; its position is where the top of the view is, in years from the top of the year
        /// the first drag began on.</summary>
        internal PanHand Hand { get; private set; } = null!;
        private PanState? _pan;     // kept while the view rests between two years
        private bool _dragging;

        // Years by how many they are from the one the view, or the drag, is anchored on.
        private readonly Dictionary<int, UniformGrid> _pages = [];

        private void InitPan()
        {
            Hand = new PanHand(this, _scroller)
            {
                CanGrab = () => _store != null && _years.ActualHeight > 0,
                Dragged = by => PanTo(by.Y),
                Moved = ApplyPan,
                Released = EndPanDrag,
            };
            PreviewMouseWheel += (_, e) =>
            {
                if (_pan == null) return;
                // The wheel would scroll the years out from under the hand. Resting between two, it moves them.
                if (_dragging) e.Handled = true;
                else if (Keyboard.Modifiers == ModifierKeys.None)
                {
                    e.Handled = true;
                    WheelYears(e.Delta, SystemParameters.WheelScrollLines);
                }
            };
            _scroller.ScrollChanged += (_, e) =>
            {
                if (_pan == null || e.OriginalSource != _scroller) return;
                if (e.ExtentHeightChange != 0 || e.ViewportHeightChange != 0)
                {
                    MeasureYear();
                    // The years stay where they are at their new height, and a drag goes on from there.
                    _pan.Grip = Hand.Position + _pan.Travel / _pan.Height;
                    ApplyPan(Hand.Position);
                }
                else if (!_dragging && e.VerticalChange != 0)
                {
                    Hand.Position = ClampYears(Hand.Position + e.VerticalChange / _pan.Height);
                    PlacePages();
                }
            };
            _years.GotKeyboardFocus += (_, e) => ShowFocusedDay(e.OriginalSource as FrameworkElement);
            // ShowFocusedDay does this once the hand has moved the years.
            _years.RequestBringIntoView += (_, e) => e.Handled |= _pan != null;
        }

        /// <summary>The wheel over years resting between two: as far as it scrolls an ordinary year.</summary>
        internal void WheelYears(int delta, int lines)
        {
            double step = KillerFamily.Controls.WheelScroll.Step(delta, lines, _scroller.ViewportHeight);
            Hand.Position = ClampYears(Hand.Position - step / _pan!.Height);
            Rest();
        }

        private void BuildPage(int index)
        {
            var months = Months((_pan?.Anchor ?? _anchor).Year + index);
            _pages[index] = months;
            _years.Children.Add(months);
        }

        internal void PanTo(double dy)
        {
            if (!_dragging)
            {
                if (Math.Abs(dy) < SystemParameters.MinimumVerticalDragDistance) return;
                if (_pan == null)
                {
                    double top = _scroller.VerticalOffset;
                    Hand.ResetPosition(top / _years.ActualHeight);   // before there is a drag to apply it to
                    _pan = new PanState { Anchor = _anchor, Top = top };
                    MeasureYear();
                }
                _dragging = true;
                _pan.From = _pan.Grip = Hand.Position;
            }
            _pan!.Travel = dy;
            Hand.Position = ClampYears(_pan.Grip - dy / _pan.Height);
        }

        private void MeasureYear()
        {
            _pan!.Height = _years.ActualHeight;
            _pan.Room = Math.Max(0, _pan.Height - _scroller.ViewportHeight) / _pan.Height;
        }

        private double ClampYears(double at) =>
            Math.Max(1 - _pan!.Anchor.Year, Math.Min(9999 - _pan.Anchor.Year + _pan.Room, at));

        private void ApplyPan(double at)
        {
            if (_pan == null) return;
            int first = (int)Math.Floor(at);
            int last = Math.Max(first, (int)Math.Ceiling(at + 1 - _pan.Room - 1e-9) - 1);
            foreach (int far in _pages.Keys.Where(i => i < first - 1 || i > last + 1).ToList())
            {
                _years.Children.Remove(_pages[far]);
                _pages.Remove(far);
            }
            for (int i = first; i <= last; i++)
                if (!_pages.ContainsKey(i)) BuildPage(i);
            PlacePages();

            // The title names the year in the middle of the view.
            var anchor = StepBy(_pan.Anchor, (int)Math.Floor(at + (1 - _pan.Room) / 2 + 1e-9));
            if (anchor == _anchor) return;
            _anchor = anchor;
            Panned?.Invoke(_anchor);
        }

        private void PlacePages()
        {
            if (_pan == null) return;
            // Whole device pixels, so the text stays sharp where the years come to rest.
            double scale = VisualTreeHelper.GetDpi(this).DpiScaleY;
            double first = Math.Round((_scroller.VerticalOffset - Hand.Position * _pan.Height) * scale) / scale;
            foreach (var kv in _pages)
            {
                if (kv.Value.RenderTransform is not TranslateTransform slide || slide.IsFrozen)
                    kv.Value.RenderTransform = slide = new TranslateTransform();
                slide.Y = first + kv.Key * _pan.Height;
            }
        }

        private void EndPanDrag(bool keep)
        {
            if (!_dragging) return;   // pressed and never moved
            _dragging = false;
            if (!keep && !_pan!.Rested) { ClosePan(restore: true); return; }
            if (!keep) Hand.Position = _pan!.From;
            Rest();
        }

        /// <summary>Leaves the years where they are. With only one in view that is an ordinary scrolled year.</summary>
        private void Rest()
        {
            double pixel = 1 / _pan!.Height;
            double local = Hand.Position - Math.Floor(Hand.Position + pixel);
            if (local <= _pan.Room + pixel) ClosePan(restore: false);
            else _pan.Rested = true;
        }

        /// <summary>The years resting where the hand left them move just far enough to show the day the keyboard
        /// moved to.</summary>
        private void ShowFocusedDay(FrameworkElement? day)
        {
            if (_pan == null || _dragging || day == null || InputManager.Current.MostRecentInputDevice is not KeyboardDevice) return;
            double top = day.TranslatePoint(new Point(0, 0), _scroller).Y, foot = top + day.ActualHeight;
            double by = top < 0 ? top : Math.Max(0, foot - _scroller.ViewportHeight);
            if (by != 0) Hand.Position = ClampYears(Hand.Position + by / _pan.Height);
        }

        /// <summary>Back to one year, at the one the hand left it on or the one it started from.</summary>
        private void ClosePan(bool restore)
        {
            _dragging = false;
            if (_pan is not PanState pan) return;
            double into = Hand.Position - (_anchor.Year - pan.Anchor.Year);
            _pan = null;   // first, so resetting the slide below moves no dates
            Hand.ResetPosition();
            if (restore) _anchor = pan.Anchor;
            Rebuild();
            _scroller.ScrollToVerticalOffset(restore ? pan.Top : Math.Max(0, Math.Min(pan.Room, into)) * pan.Height);
            if (restore) Panned?.Invoke(_anchor);   // every other date was reported as it passed
        }

        /// <summary>Anything else that picks a date wins: the hand lets go and the year shows whole.</summary>
        private void DropPan()
        {
            Hand.Drop();
            ClosePan(restore: false);
        }
    }
}
