using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Killendar.Views
{
    // ============================================================
    // What the hand tool (PanHand.cs) does to Week and Day: sideways it slides the days, up and
    // down it scrolls the hours. The way the drag starts decides which, and it keeps to that, so
    // scrolling to the afternoon never drifts into next week.
    //
    // The days are built as pages, one week or one day each: a header row, an all-day row and the
    // columns, beside an hour gutter that never moves. Outside a drag there is one page. A drag
    // builds a neighbor when its edge comes into view and lets it go when it is far behind, so a
    // work week is followed by the next work week with no weekend between them.
    // ============================================================
    internal abstract partial class TimeGridView : IPannedView
    {
        private sealed class PanState
        {
            public DateTime Anchor;   // where the view was, for Escape
            public double Top;        // and how far down the day it was scrolled
            public bool Sideways;
        }

        /// <summary>One period's days: the view's own, or a neighbor the hand is sliding in.</summary>
        private sealed class Page
        {
            public DateTime First;
            public Grid Header = null!, AllDay = null!, Body = null!;
        }

        public event Action<DateTime>? Panned;

        /// <summary>The hand; its position is in pages from where the drag began.</summary>
        internal PanHand Hand { get; private set; } = null!;
        private PanState? _pan;

        // Pages by how many periods they are from the one the view, or the drag, is anchored on.
        private readonly Dictionary<int, Page> _pages = [];

        private void InitPan(FrameworkElement root)
        {
            Hand = new PanHand(this, root)
            {
                CanGrab = () => _store != null && _bodyDays.ActualWidth > 0,
                Dragged = PanTo,
                Moved = ApplyPan,
                Released = EndPanDrag,
                Settled = () => ClosePan(restore: false),
            };
            _bodyDays.SizeChanged += (_, _) => PlacePages();
            // A neighbor's all-day row can be taller. The row grows for it once and keeps that height
            // for the drag, instead of moving the hours up and down as the pages pass.
            _allDayHost.SizeChanged += (_, e) =>
            {
                if (_pan != null && e.NewSize.Height > _allDayHost.MinHeight) _allDayHost.MinHeight = e.NewSize.Height;
            };
        }

        /// <summary>The anchor of the page <paramref name="index"/> periods on.</summary>
        private DateTime PageAnchor(int index)
        {
            var from = _pan?.Anchor ?? _anchor;
            return index == 0 ? from : Step(from, index);
        }

        /// <summary>Keeps the drag inside the supported dates, with room for a whole week at each end.</summary>
        private double ClampPages(double at)
        {
            var any = new DateTime(2000, 1, 1);
            double days = (Step(any, 1) - any).TotalDays;
            double first = -Math.Floor(((_pan!.Anchor - DateTime.MinValue).TotalDays - 14) / days);
            double last = Math.Floor(((DateTime.MaxValue - _pan.Anchor).TotalDays - 14) / days);
            return Math.Max(Math.Min(0, first), Math.Min(Math.Max(0, last), at));
        }

        internal void PanTo(Vector by)
        {
            if (_pan == null)
            {
                bool sideways = Math.Abs(by.X) > Math.Abs(by.Y);
                if (sideways ? Math.Abs(by.X) < SystemParameters.MinimumHorizontalDragDistance
                             : Math.Abs(by.Y) < SystemParameters.MinimumVerticalDragDistance) return;
                _pan = new PanState { Anchor = _anchor, Top = _scroller.VerticalOffset, Sideways = sideways };
                if (sideways)
                {
                    _headerDays.ClipToBounds = _allDayDays.ClipToBounds = _bodyDays.ClipToBounds = true;
                    _allDayHost.MinHeight = _allDayHost.ActualHeight;
                }
            }
            if (!_pan.Sideways) _scroller.ScrollToVerticalOffset(_pan.Top - by.Y);
            else if (_bodyDays.ActualWidth > 0) Hand.Position = ClampPages(-by.X / _bodyDays.ActualWidth);
        }

        private void ApplyPan(double at)
        {
            if (_pan == null) return;
            int left = (int)Math.Floor(at), right = (int)Math.Ceiling(at);
            foreach (int far in _pages.Keys.Where(i => i < left - 1 || i > right + 1).ToList()) RemovePage(far);
            if (!_pages.ContainsKey(left) | !_pages.ContainsKey(right))
            {
                for (int i = left; i <= right; i++)
                    if (!_pages.ContainsKey(i)) BuildPage(i);
                ApplySelectionBand();
                ShowAllDay();
            }
            PlacePages();

            // The title names the period that letting go here would land on.
            var anchor = PageAnchor(PanHand.PageOf(PanHand.Rest(at, 0, 0)));
            if (anchor == _anchor) return;
            _anchor = anchor;
            Panned?.Invoke(_anchor);
        }

        private void PlacePages()
        {
            if (_pan is not { Sideways: true }) return;
            foreach (var kv in _pages)
            {
                double x = (kv.Key - Hand.Position) * _bodyDays.ActualWidth;
                foreach (var part in new[] { kv.Value.Header, kv.Value.AllDay, kv.Value.Body })
                {
                    if (part.RenderTransform is not TranslateTransform slide || slide.IsFrozen)
                        part.RenderTransform = slide = new TranslateTransform();
                    slide.X = x;
                }
            }
        }

        private void RemovePage(int index)
        {
            var page = _pages[index];
            _pages.Remove(index);
            _headerDays.Children.Remove(page.Header);
            _allDayDays.Children.Remove(page.AllDay);
            _bodyDays.Children.Remove(page.Body);
            for (int i = 0; i < Days; i++)
            {
                var day = page.First.AddDays(i);
                _selectionBands.Remove(day);
                if (day == DateTime.Today) ForgetToday();
            }
        }

        private void EndPanDrag(bool keep)
        {
            if (_pan == null) return;   // pressed and never moved
            if (!_pan.Sideways)
            {
                if (!keep) _scroller.ScrollToVerticalOffset(_pan.Top);
                _pan = null;
                return;
            }
            if (keep) Hand.SettleAt(PanHand.Rest(Hand.Position, 0, 0));
            else ClosePan(restore: true);
        }

        /// <summary>Back to one page, at the date the hand left it on or the one it started from.</summary>
        private void ClosePan(bool restore)
        {
            if (_pan is not PanState pan) return;
            _pan = null;   // first, so resetting the slide below moves no dates
            Hand.ResetPosition();
            if (!pan.Sideways) return;
            if (restore) _anchor = pan.Anchor;
            _headerDays.ClipToBounds = _allDayDays.ClipToBounds = _bodyDays.ClipToBounds = false;
            _allDayHost.MinHeight = 0;
            Rebuild();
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
