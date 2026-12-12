using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Killendar.Views
{
    // ============================================================
    // What the hand tool (PanHand.cs) does to Agenda, the same as to Week and Day: sideways it
    // slides to the next or the previous stretch of dates, the ones the arrows go to, and up and
    // down it scrolls the list. The way the drag starts decides which, and it keeps to that.
    // ============================================================
    internal sealed partial class AgendaView : IPannedView
    {
        private sealed class PanState
        {
            public DateTime Anchor;   // where the view was, for Escape
            public double Top;        // and how far down the list it was scrolled
            public int Day;           // the day of the month the pages keep to (Step)
            public bool Sideways;
        }

        public event Action<DateTime>? Panned;

        /// <summary>The hand; its position is in pages from where the drag began.</summary>
        internal PanHand Hand { get; private set; } = null!;
        private PanState? _pan;

        // Lists by how many pages they are from the one the view, or the drag, is anchored on.
        private readonly Dictionary<int, Page> _pages = [];

        private void InitPan() => Hand = new PanHand(this, _host)
        {
            CanGrab = () => _store != null && _host.ActualWidth > 0,
            Dragged = PanTo,
            Moved = ApplyPan,
            Released = EndPanDrag,
            Settled = () => ClosePan(restore: false),
        };

        /// <summary>The anchor of the page <paramref name="index"/> pages on.</summary>
        private DateTime PageAnchor(int index)
        {
            if (_pan == null) return _anchor;
            var at = _pan.Anchor;
            for (int i = 0; i < Math.Abs(index); i++) at = StepOnDay(at, Math.Sign(index), _pan.Day);
            return at;
        }

        /// <summary>Keeps the drag inside the supported dates, with room for a whole page at each end.</summary>
        private double ClampPages(double at)
        {
            int longest = Math.Min(WindowDays, 31);
            double first = -Math.Floor(((_pan!.Anchor - DateTime.MinValue).TotalDays - 31) / longest);
            double last = Math.Floor(((DateTime.MaxValue - _pan.Anchor).TotalDays - 31 - WindowDays) / longest);
            return Math.Max(Math.Min(0, first), Math.Min(Math.Max(0, last), at));
        }

        internal void PanTo(Vector by)
        {
            if (_pan == null)
            {
                bool sideways = Math.Abs(by.X) > Math.Abs(by.Y);
                if (sideways ? Math.Abs(by.X) < SystemParameters.MinimumHorizontalDragDistance
                             : Math.Abs(by.Y) < SystemParameters.MinimumVerticalDragDistance) return;
                _pan = new PanState
                {
                    Anchor = _anchor, Top = Scroller.VerticalOffset, Sideways = sideways,
                    Day = _lastPage == _anchor.Date ? _pageDay : _anchor.Day,
                };
                _host.ClipToBounds = sideways;
            }
            if (!_pan.Sideways) Scroller.ScrollToVerticalOffset(_pan.Top - by.Y);
            else if (_host.ActualWidth > 0) Hand.Position = ClampPages(-by.X / _host.ActualWidth);
        }

        private void ApplyPan(double at)
        {
            if (_pan == null) return;
            int left = (int)Math.Floor(at), right = (int)Math.Ceiling(at);
            foreach (int far in _pages.Keys.Where(i => i < left - 1 || i > right + 1).ToList())
            {
                _host.Children.Remove(_pages[far].Scroller);
                _pages.Remove(far);
            }
            for (int i = left; i <= right; i++)
                if (!_pages.ContainsKey(i)) BuildPage(i);
            PlacePages();

            // The title names the dates that letting go here would land on.
            var anchor = PageAnchor(PanHand.Rest(at));
            if (anchor == _anchor) return;
            _anchor = anchor;
            Panned?.Invoke(_anchor);
        }

        private void PlacePages()
        {
            if (_pan is not { Sideways: true }) return;
            foreach (var kv in _pages)
            {
                if (kv.Value.Scroller.RenderTransform is not TranslateTransform slide || slide.IsFrozen)
                    kv.Value.Scroller.RenderTransform = slide = new TranslateTransform();
                slide.X = (kv.Key - Hand.Position) * _host.ActualWidth;
            }
        }

        private void EndPanDrag(bool keep)
        {
            if (_pan == null) return;   // pressed and never moved
            if (!_pan.Sideways)
            {
                if (!keep) Scroller.ScrollToVerticalOffset(_pan.Top);
                _pan = null;
                return;
            }
            if (keep) Hand.SettleAt(PanHand.Rest(Hand.Position));
            else ClosePan(restore: true);
        }

        /// <summary>Back to one list, at the dates the hand left it on or the ones it started from.</summary>
        private void ClosePan(bool restore)
        {
            if (_pan is not PanState pan) return;
            if (!pan.Sideways) { _pan = null; return; }
            int index = restore ? 0 : PanHand.Rest(Hand.Position);
            if (!_pages.ContainsKey(index)) BuildPage(index);
            var kept = _pages[index];
            _pan = null;   // first, so resetting the slide below moves no dates
            Hand.ResetPosition();

            foreach (var page in _pages.Values)
                if (page != kept) _host.Children.Remove(page.Scroller);
            _pages.Clear();
            _pages[0] = kept;
            kept.Scroller.RenderTransform = Transform.Identity;
            _host.ClipToBounds = false;
            if (restore)
            {
                _anchor = pan.Anchor;
                kept.Scroller.ScrollToVerticalOffset(pan.Top);
                Panned?.Invoke(_anchor);   // every other date was reported as it passed
            }
            else
            {
                // The arrows go on with the run of pages the hand moved along.
                _pageDay = pan.Day;
                _lastPage = _anchor.Date;
            }
        }

        /// <summary>Anything else that moves the view mid-drag wins: the hand lets go where it is.</summary>
        private void DropPan()
        {
            Hand.Drop();
            ClosePan(restore: false);
        }
    }
}
