using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Killendar.Views
{
    // ============================================================
    // What the hand tool (PanHand.cs) does to Month: it slides the weeks under the pointer. Let go
    // and it stays there, on the nearest week. A calendar month then starts partway through, until
    // anything else picks a date and shows that month whole again.
    //
    // While the hand holds the grid it is built PanRows weeks taller at each end and slid inside
    // CalClip, so there is always a real week coming in. A week passing builds only the one that
    // comes in, and a new month in the title only repaints the days, so no frame waits for a whole grid.
    // ============================================================
    public partial class MonthView : IPannedView
    {
        /// <summary>Weeks built past each end of the view while the hand holds it.</summary>
        private const int PanRows = 1;

        private sealed class PanState
        {
            public DateTime Anchor;         // where the calendar was, for Escape
            public DateTime RollingStart;
            public DateTime GridStart;      // the first week on screen when the drag began
            public int Rows;                // weeks on screen, and so the row height, for the whole drag
            public int Built;               // weeks from GridStart to the first unpadded row now built
        }

        public event Action<DateTime>? Panned;

        /// <summary>The hand; its position is in weeks from where the drag began.</summary>
        internal PanHand Hand { get; private set; } = null!;
        private PanState? _pan;

        /// <summary>Where the hand left a calendar month: its first week and how many show. Null for a whole month.</summary>
        private (DateTime Start, int Rows)? _left;

        private void InitPan() => Hand = new PanHand(this, MonthRoot)
        {
            CanGrab = () => CalGrid.ActualHeight > 0 && _gridRows > 0,
            Dragged = by => PanTo(by.Y),
            Moved = ApplyPan,
            Released = EndPanDrag,
            Settled = () => ClosePan(restore: false),
        };

        // ---- the drag ----

        /// <summary>Slides the weeks so the one grabbed stays under the pointer, dy below where it was.</summary>
        internal void PanTo(double dy)
        {
            if (_pan == null)
            {
                if (Math.Abs(dy) < SystemParameters.MinimumVerticalDragDistance || !BeginPan()) return;
            }
            double row = CalClip.ActualHeight / _pan!.Rows;
            if (row > 0) Hand.Position = ClampWeeks(-dy / row);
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
                bool inMonth = date.Month == _anchor.Month;
                day.Cell.BorderThickness = DayLines(date);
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

            if (near != _pan.Built) SlideWeeks(near);
            if (was.Year != _anchor.Year || was.Month != _anchor.Month) RepaintMonth();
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

        private void EndPanDrag(bool keep)
        {
            if (_pan == null) return;   // pressed and never moved
            if (!keep) { ClosePan(restore: true); return; }
            Hand.SettleAt(ClampWeeks(PanHand.RestOnWeek(Hand.Position)));
        }

        /// <summary>Back to the ordinary grid, at the date the hand left it on or the one it started from.</summary>
        private void ClosePan(bool restore)
        {
            if (_pan is not PanState pan) return;
            _pan = null;   // first, so resetting the slide below moves no dates
            _panShift = 0;
            Hand.ResetPosition();
            if (restore)
            {
                _anchor = pan.Anchor;
                _rollingStart = pan.RollingStart;
            }
            else if (_visibleWeeks <= 0)
            {
                var start = AddDaysClamped(pan.GridStart, pan.Built * 7);
                _left = start == StartOfGrid(_anchor) ? null : (start, pan.Rows);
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
            Hand.Drop();
            ClosePan(restore: false);
        }
    }
}
