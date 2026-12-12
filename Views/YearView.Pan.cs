using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace Killendar.Views
{
    // ============================================================
    // What the hand tool (PanHand.cs) does to Year: it slides the years under the pointer, the next
    // one coming up from the foot. A year too tall for the view scrolls on the way, and stays where
    // it is let go while no other year shows; otherwise the hand settles on one of the two.
    // ============================================================
    internal sealed partial class YearView : IPannedView
    {
        private sealed class PanState
        {
            public DateTime Anchor;   // where the view was, for Escape
            public double Top;        // how far the year was scrolled, in pixels
            public double Height;     // a year's height, for the whole drag
            public double Room;       // the part of it that does not fit, in years
            public double From => Top / Height;
        }

        public event Action<DateTime>? Panned;

        /// <summary>The hand; its position is where the top of the view is, in years from the top of the year
        /// the drag began on.</summary>
        internal PanHand Hand { get; private set; } = null!;
        private PanState? _pan;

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
                Settled = () => ClosePan(restore: false),
            };
            // The wheel would scroll the years out from under the hand.
            PreviewMouseWheel += (_, e) => e.Handled |= _pan != null;
        }

        private void BuildPage(int index)
        {
            var months = Months((_pan?.Anchor ?? _anchor).Year + index);
            _pages[index] = months;
            _years.Children.Add(months);
        }

        internal void PanTo(double dy)
        {
            if (_pan == null)
            {
                if (Math.Abs(dy) < SystemParameters.MinimumVerticalDragDistance) return;
                double height = _years.ActualHeight;
                var pan = new PanState
                {
                    Anchor = _anchor, Top = _scroller.VerticalOffset, Height = height,
                    Room = Math.Max(0, height - _scroller.ViewportHeight) / height,
                };
                Hand.ResetPosition(pan.From);
                _pan = pan;
            }
            Hand.Position = Math.Max(1 - _pan.Anchor.Year,
                Math.Min(9999 - _pan.Anchor.Year + _pan.Room, _pan.From - dy / _pan.Height));
        }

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

            // The title names the year that letting go here would land on.
            var anchor = StepBy(_pan.Anchor, PanHand.PageOf(PanHand.Rest(at, _pan.From, _pan.Room)));
            if (anchor == _anchor) return;
            _anchor = anchor;
            Panned?.Invoke(_anchor);
        }

        private void PlacePages()
        {
            if (_pan == null) return;
            foreach (var kv in _pages)
            {
                if (kv.Value.RenderTransform is not TranslateTransform slide || slide.IsFrozen)
                    kv.Value.RenderTransform = slide = new TranslateTransform();
                slide.Y = _pan.Top + (kv.Key - Hand.Position) * _pan.Height;
            }
        }

        private void EndPanDrag(bool keep)
        {
            if (_pan == null) return;   // pressed and never moved
            if (keep) Hand.SettleAt(PanHand.Rest(Hand.Position, _pan.From, _pan.Room));
            else ClosePan(restore: true);
        }

        /// <summary>Back to one year, at the one the hand left it on or the one it started from.</summary>
        private void ClosePan(bool restore)
        {
            if (_pan is not PanState pan) return;
            double at = Hand.Position;
            _pan = null;   // first, so resetting the slide below moves no dates
            Hand.ResetPosition();
            if (restore) _anchor = pan.Anchor;
            Rebuild();
            _scroller.ScrollToVerticalOffset(restore ? pan.Top : (at - PanHand.PageOf(at)) * pan.Height);
            if (restore) Panned?.Invoke(_anchor);   // every other date was reported as it passed
        }

        /// <summary>Anything else that moves the view mid-drag wins: the hand lets go where it is.</summary>
        private void DropPan()
        {
            Hand.Drop();
            ClosePan(restore: false);
        }
    }
}
