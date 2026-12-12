using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Killendar.Views
{
    // ============================================================
    // What the hand tool (PanHand.cs) does to Month: it slides the weeks under the pointer, and they
    // stay exactly where they are let go, partway through a week or a month. Anything that picks a
    // date (Today, the arrows, another view) shows the month, or the rolling weeks, whole again.
    //
    // From the first drag until then the grid is built PanRows weeks taller at each end and slid
    // inside CalClip, so there is always a real week coming in. A week passing builds only the one
    // that comes in, and a new month in the title only repaints the days, so no frame waits for a
    // whole grid.
    // ============================================================
    public partial class MonthView : IPannedView
    {
        /// <summary>Weeks built past each end of the view once the hand has moved it.</summary>
        private const int PanRows = 1;

        private sealed class PanState
        {
            public DateTime Anchor;         // where the calendar was before the first drag, for Escape
            public DateTime RollingStart;
            public DateTime GridStart;      // the first week on screen then
            public int Rows;                // weeks on screen, and so the row height, until it ends
            public int Built;               // weeks from GridStart to the first unpadded row now built
            public double From;             // the hand's position when the drag now under way began
            public double Travel;           // the pointer's travel in it so far, in pixels
            public double Grip;             // the position that travel is counted from: From, until the view changes size
        }

        public event Action<DateTime>? Panned;

        /// <summary>The hand; its position is in weeks from where the first drag began.</summary>
        internal PanHand Hand { get; private set; } = null!;
        private PanState? _pan;     // kept while the weeks rest where the hand left them
        private bool _dragging;

        private void InitPan()
        {
            Hand = new PanHand(this, MonthRoot)
            {
                CanGrab = () => CalGrid.ActualHeight > 0 && _gridRows > 0,
                Dragged = by => PanTo(by.Y),
                Moved = ApplyPan,
                Released = EndPanDrag,
            };
            CalGrid.GotKeyboardFocus += (_, e) => ShowFocusedWeek(e.OriginalSource as DependencyObject);
        }

        // ---- the drag ----

        /// <summary>Slides the weeks so the one grabbed stays under the pointer, dy below where it was.</summary>
        internal void PanTo(double dy)
        {
            if (!_dragging)
            {
                if (Math.Abs(dy) < SystemParameters.MinimumVerticalDragDistance || _pan == null && !BeginPan()) return;
                _dragging = true;
                _pan!.From = _pan.Grip = Hand.Position;
            }
            _pan!.Travel = dy;
            double row = CalClip.ActualHeight / _pan.Rows;
            if (row > 0) Hand.Position = ClampWeeks(_pan.Grip - dy / row);
        }

        private bool BeginPan()
        {
            var pan = new PanState { Anchor = _anchor, RollingStart = _rollingStart, GridStart = _gridStart, Rows = _gridRows };
            // At the very ends of the supported dates there are no weeks to bring in.
            if (!DayExists(pan.GridStart, -PanRows * 7) || !DayExists(pan.GridStart, (pan.Rows + PanRows) * 7)) return false;
            _pan = pan;
            CalClip.ClipToBounds = true;
            SlideWeeks(0);
            RepaintMonth();
            PlacePannedGrid(0);
            return true;
        }

        /// <summary>Moves the built grid to <paramref name="built"/> weeks from where the drag began: the weeks in both
        /// stay as they are, and only the new ones are built.</summary>
        private void SlideWeeks(int built)
        {
            _pan!.Built = built;
            var start = AddDaysClamped(_pan.GridStart, (built - PanRows) * 7);
            int rows = _pan.Rows + PanRows * 2, had = _gridRows;
            int by = (int)Math.Round((start - _gridStart).TotalDays / 7);
            if (_store == null || Math.Abs(by) >= rows) { Rebuild(); return; }

            for (int i = CalGrid.Children.Count - 1; i >= 0; i--)
            {
                int row = Grid.GetRow(CalGrid.Children[i]) - by;
                if (row < 0 || row >= rows) CalGrid.Children.RemoveAt(i);
                else Grid.SetRow(CalGrid.Children[i], row);
            }
            while (CalGrid.RowDefinitions.Count < rows)
                CalGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            _gridStart = start;
            _gridRows = rows;
            var end = start.AddDays(rows * 7);
            foreach (var gone in _cells.Keys.Where(d => d < start || d >= end).ToList())
            {
                _cells.Remove(gone);
                _rings.Remove(gone);
            }
            _chipRebuilds.RemoveAll(c => c.Day < start || c.Day >= end);
            _barTitles.RemoveAll(b => b.Day < start || b.Day >= end);
            // The weeks before the ones kept, then the weeks after them.
            BuildWeeks(0, Math.Max(0, -by));
            int after = Math.Min(rows, had - by);
            BuildWeeks(after, rows - after);
        }

        /// <summary>Every built day as it looks in the month now named: its lines, its fill and its number.</summary>
        private void RepaintMonth()
        {
            foreach (var date in _cells.Keys.ToList())
            {
                var day = _cells[date];
                bool inMonth = date.Month == _litMonth;
                DrawLines(day.Cell, date);
                _cells[date] = (day.Cell, day.DayNum, inMonth, day.IsToday, RestBrushOf(date, inMonth));
                RepaintDay(date);
            }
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
            int lit = _litMonth;
            _litMonth = MonthToLight();

            if (near != _pan.Built) SlideWeeks(near);
            if (lit != _litMonth) RepaintMonth();
            PlacePannedGrid(weeks);
            if (_anchor != was || _rollingStart != start) Panned?.Invoke(_anchor);
        }

        /// <summary>The anchor moved to the month of the day in the middle of the view, keeping its day of the month.</summary>
        private static DateTime MonthInView(PanState pan, double weeks)
        {
            var middle = MiddleDay(pan.GridStart, weeks, pan.Rows);
            return pan.Anchor.AddMonths((middle.Year - pan.Anchor.Year) * 12 + middle.Month - pan.Anchor.Month);
        }

        /// <summary>The day in the middle of <paramref name="rows"/> weeks that begin <paramref name="weeks"/> after
        /// <paramref name="start"/>.</summary>
        private static DateTime MiddleDay(DateTime start, double weeks, int rows) =>
            AddDaysClamped(start, (int)Math.Floor((weeks + rows / 2.0) * 7));

        /// <summary>The month whose days stand out: the calendar month, or with rolling weeks the one in the middle of the
        /// view. The anchor is no guide there, since it can be any day of the first week.</summary>
        private int MonthToLight() =>
            _visibleWeeks <= 0 ? _anchor.Month
            : _pan == null ? MiddleDay(_rollingStart, 0, _visibleWeeks).Month
            : MiddleDay(_pan.GridStart, Hand.Position, _pan.Rows).Month;

        /// <summary>Lays the taller grid over CalClip so its rows keep their height, then slides it.</summary>
        private void PlacePannedGrid(double weeks)
        {
            double row = CalClip.ActualHeight / _pan!.Rows;
            CalGrid.Margin = new Thickness(0, -PanRows * row, 0, -PanRows * row);
            // Whole device pixels, so the text stays sharp where the weeks come to rest.
            double scale = VisualTreeHelper.GetDpi(this).DpiScaleY;
            _panShift = Math.Round((_pan.Built - weeks) * row * scale) / scale;
            if (CalGrid.RenderTransform is not TranslateTransform slide || slide.IsFrozen)
                CalGrid.RenderTransform = slide = new TranslateTransform();
            slide.Y = _panShift;
            UpdateMonthSilhouette();
        }

        /// <summary>How far down the built grid is slid, in pixels.</summary>
        private double _panShift;

        // ---- letting go ----

        private void EndPanDrag(bool keep)
        {
            if (!_dragging) return;   // pressed and never moved
            _dragging = false;
            if (!keep && _pan!.From == 0) { ClosePan(restore: true); return; }
            if (!keep) Hand.Position = _pan!.From;
            RetitleBars();
        }

        /// <summary>The weeks came to rest somewhere else: the bars that run on from weeks now out of view.</summary>
        private void RetitleBars()
        {
            foreach (var bar in _barTitles) bar.Retitle();
        }

        /// <summary>The first day whose week shows enough of itself to title the bars running on into it, or null
        /// while the hand is moving the weeks, when that day changes all the time.</summary>
        private DateTime? FirstTitledDay =>
            _pan == null ? _gridStart
            : _dragging ? null
            : AddDaysClamped(_pan.GridStart, (int)Math.Ceiling(Hand.Position - 0.15) * 7);

        /// <summary>The day whose bar has the title of an appointment that spans days: its first, or the first day in
        /// view when it began before that. One that ends in the week partly out of view above has it there.</summary>
        private DateTime TitleDay(Models.CalendarEvent spanning)
        {
            var first = spanning.Start.Date;
            if (FirstTitledDay is not DateTime top || first >= top) return first;
            if (spanning.End > top) return top;
            var above = AddDaysClamped(top, -7);
            return first > above ? first : above;
        }

        /// <summary>The weeks resting where the hand left them move just far enough to show the one the keyboard
        /// moved into.</summary>
        private void ShowFocusedWeek(DependencyObject? focused)
        {
            if (_pan == null || _dragging || InputManager.Current.MostRecentInputDevice is not KeyboardDevice) return;
            while (focused != null && VisualTreeHelper.GetParent(focused) != CalGrid) focused = VisualTreeHelper.GetParent(focused);
            if (focused is not UIElement child) return;
            int week = _pan.Built - PanRows + Grid.GetRow(child);
            double at = Hand.Position, last = week - _pan.Rows + 1;
            if (week < at) Hand.Position = ClampWeeks(week);
            else if (last > at) Hand.Position = ClampWeeks(last);
            if (Hand.Position != at) RetitleBars();
        }

        /// <summary>Back to the ordinary grid, at the date the hand left it on or the one it started from.</summary>
        private void ClosePan(bool restore)
        {
            _dragging = false;
            if (_pan is not PanState pan) return;
            _pan = null;   // first, so resetting the slide below moves no dates
            _panShift = 0;
            Hand.ResetPosition();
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

        /// <summary>Anything else that picks a date wins: the hand lets go and the month shows whole. Reports no
        /// date, since the caller is about to set its own.</summary>
        private void DropPan()
        {
            Hand.Drop();
            ClosePan(restore: false);
        }

        /// <summary>The view changed size: the weeks stay where they are at their new height, and a drag goes on from
        /// there.</summary>
        private void ResizePan()
        {
            if (_pan == null) return;
            double row = CalClip.ActualHeight / _pan.Rows;
            if (_dragging && row > 0) _pan.Grip = Hand.Position + _pan.Travel / row;
            PlacePannedGrid(Hand.Position);
        }

        /// <summary>The week may start on another day now; the weeks the hand counts from follow.</summary>
        private void RealignPan()
        {
            if (_pan == null) return;
            _pan.GridStart = StartOfWeek(AddDaysClamped(_pan.GridStart, 3));
            _pan.RollingStart = StartOfWeek(AddDaysClamped(_pan.RollingStart, 3));
        }
    }
}
