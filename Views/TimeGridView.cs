using System.Windows.Media.Effects;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Controls.Primitives;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Killendar.Models;
using Killendar.Services;

namespace Killendar.Views
{
    /// <summary>
    /// The hour-grid view behind both Week and Day. Built entirely in code (no XAML) because the
    /// layout is a computed grid, not a designed one: a time gutter, N day columns, and a Canvas
    /// per day where appointments are positioned by offset from midnight.
    ///
    /// Overlapping appointments are laid out side by side in "lanes" so neither disappears behind
    /// the other, which is the whole reason this is a Canvas rather than a StackPanel.
    /// </summary>
    internal abstract partial class TimeGridView : UserControl, ICalendarView
    {
        // Hover band opacity at rest and while the button is down. RowHoverBrush at full strength
        // is too close to an event chip - the point is to hint at a target, not look like content.
        private const double HoverRest = 0.55;
        private const double HoverPress = 1.0;

        private readonly int _dayCount;
        private EventStore? _store;
        private DateTime _anchor = DateTime.Today;

        private Grid _headerRow = null!;
        private RowDefinition _headerDefinition = null!;
        private Grid _allDayStrip = null!;
        private Border _allDayHost = null!;
        private Grid _bodyGrid = null!;
        private Border _bodyClip = null!;
        private ToggleButton _workHoursBtn = null!;
        // First and last hour on screen: 0 to 24, or the work-hours band (ApplyShownHours).
        private (int First, int Last) _shown = (0, 24);
        private Border _bodySurface = null!;
        private Border _bodyGrain = null!;
        private ScrollViewer _scroller = null!;
        // The day columns' side of each row, right of the gutter. They hold the pages of days, and
        // clip them while the hand slides them (TimeGridView.Pan.cs).
        private readonly Grid _headerDays = new(), _allDayDays = new(), _bodyDays = new();

        public event Action<CalendarEvent>? EventSelected;
        public event Action<DateTime>? DaySelected;
        public event Action<DateTime>? SlotSelected;
        public event Action<int>? DensityStepped;

        /// <summary>A chip was dragged to a new slot: the appointment and the start it was
        /// dropped on. The controller commits it - for a series date that means an override,
        /// never the series (2026-07-31).</summary>
        public event Action<CalendarEvent, DateTime>? EventDropped;

        protected TimeGridView(int dayCount)
        {
            _dayCount = dayCount;
            BuildSkeleton();
            Loaded += (_, _) => RefreshBodyShadow();
            Loaded += (_, _) => RefreshBodyCorners();
            Loaded += (_, _) => SystemParameters.StaticPropertyChanged += OnSystemContrastChanged;
            Unloaded += (_, _) => SystemParameters.StaticPropertyChanged -= OnSystemContrastChanged;
            ThemeManager.ThemeChanged += RefreshBodyShadow;
            ThemeManager.ThemeChanged += RefreshBodyCorners;

            // Ctrl+wheel changes density; plain wheel keeps scrolling the day. Preview, so it is
            // seen before the ScrollViewer consumes it, and Handled so the grid does not also
            // scroll while zooming.
            PreviewMouseWheel += (_, e) =>
            {
                if (Keyboard.Modifiers != ModifierKeys.Control) return;
                e.Handled = true;
                DensityStepped?.Invoke(e.Delta > 0 ? +1 : -1);
            };
        }

        private void OnSystemContrastChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs args)
        {
            if (args.PropertyName == nameof(SystemParameters.HighContrast))
                Dispatcher.BeginInvoke(new Action(Rebuild));
        }

        /// <summary>First day shown. Week starts on the culture's first day; Day is just the anchor.</summary>
        protected abstract DateTime FirstVisibleDay(DateTime anchor);

        /// <summary>How many day columns to build. Virtual, and read on every rebuild rather than
        /// captured, so WeekView can answer 5 or 7 as the work-week toggle changes without the
        /// view being reconstructed.</summary>
        protected virtual int Days => _dayCount;

        /// <summary>True where the work-week toggle belongs in the header corner - Week only.</summary>
        protected virtual bool OffersWorkWeekToggle => false;

        public DateTime Anchor
        {
            get => _anchor;
            set { DropPan(); _anchor = value; Rebuild(); }
        }

        // date -> that column's selection band. Rebuilt with the columns.
        private readonly Dictionary<DateTime, Border> _selectionBands = [];

        // Today's decoration, when today is in range. Null otherwise.
        private Border? _todayTint;   // the column fill
        private Border? _todayEdge;   // the column's accent edges, when another day is selected
        private Border? _todayHead;   // the day header at the top of that column
        private TextBlock? _todayDow;
        private TextBlock? _todayNum;

        private DateTime? _selDay;
        private TimeSpan? _selTime;

        /// <summary>
        /// Marks the half hour the appointment panel is talking about. Needs BOTH parts: with no
        /// time (all-day, or a half-typed time box) there is no slot to mark, so the band is hidden
        /// rather than parked at midnight, which would point at a real slot nobody chose.
        /// </summary>
        public void SetSelection(DateTime? day, TimeSpan? timeOfDay)
        {
            if (day?.Date == _selDay && timeOfDay == _selTime) return;
            _selDay = day?.Date;
            _selTime = timeOfDay;
            ApplySelectionBand();
        }

        /// <summary>
        /// Shows the band on the one column that matches, hides it everywhere else. Only the two
        /// affected columns actually change, but there are at most seven and each is one Border, so
        /// this stays cheap enough to run on a keystroke.
        /// </summary>
        private void ApplySelectionBand()
        {
            int snap = CalendarChrome.SnapMinutes;
            double slot = CalendarChrome.HourHeight / CalendarChrome.Subdivisions;
            foreach (var kv in _selectionBands)
            {
                bool on = _selDay != null && _selTime != null && kv.Key == _selDay;
                if (on)
                {
                    // Snap to the visible subdivision, the same granularity a click resolves to, so
                    // the band never promises a slot different from the one the click would give.
                    int band = (int)(_selTime!.Value.TotalMinutes / snap);
                    band = Math.Max(0, Math.Min(24 * CalendarChrome.Subdivisions - 1, band));
                    Canvas.SetTop(kv.Value, band * slot);
                    kv.Value.Height = slot;
                }
                kv.Value.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
            }

            // Today's column AND its header, on Month's rule: fill only while nothing is selected,
            // otherwise the accent edge. Selecting today itself keeps the fill - it is the
            // selected day.
            bool edge = TodayEdgeShown(_selDay, DateTime.Today);
            _todayTint?.Visibility = edge ? Visibility.Collapsed : Visibility.Visible;
            _todayEdge?.Visibility = edge ? Visibility.Visible : Visibility.Collapsed;

            if (_todayHead != null)
            {
                _todayHead.Background = Brushes.Transparent;
                _todayHead.BorderThickness = new Thickness(0);
                _todayDow?.SetResourceReference(TextBlock.ForegroundProperty, "DimTextBrush");
                _todayNum?.SetResourceReference(TextBlock.ForegroundProperty, "PrimaryBrush");
            }
        }

        /// <summary>Month's today rule: the accent edge while some other day is selected, the
        /// fill (and no edge) while nothing or today itself is.</summary>
        internal static bool TodayEdgeShown(DateTime? selectedDay, DateTime today) =>
            selectedDay != null && selectedDay.Value.Date != today.Date;

        public abstract string PeriodLabel { get; }
        public abstract DateTime Step(DateTime from, int direction);

        protected DateTime RangeStart => FirstVisibleDay(_anchor);

        /// <summary>
        /// The hour at the top of the grid while this view was last on screen, or null before it
        /// has been shown. Kept in hours rather than pixels, because Ctrl+wheel density changes
        /// the hour height between visits.
        /// </summary>
        private double? _topHour;

        /// <summary>
        /// Where the grid opens: the working day (7am is above the first meeting for most) the
        /// first time, and wherever it was left on every switch back to it.
        /// </summary>
        internal static double OpeningTopHour(double? rememberedTopHour) => rememberedTopHour ?? 7;

        public void Initialize(EventStore store)
        {
            _store = store;
            // Read before Rebuild and before the view is laid out again, either of which can
            // report an interim offset.
            double topHour = OpeningTopHour(_topHour);
            Rebuild();
            double target = Math.Max(0, topHour - _shown.First) * CalendarChrome.HourHeight;
            Dispatcher.BeginInvoke((Action)(() => _scroller.ScrollToVerticalOffset(target)));
        }

        /// <summary>Remembers the top hour only while the grid is on screen with content, so a
        /// detached view or a half-built one cannot overwrite it with zero.</summary>
        private void RememberTopHour()
        {
            if (!IsLoaded || !IsVisible || _scroller.ExtentHeight <= 0) return;
            _topHour = _scroller.VerticalOffset / CalendarChrome.HourHeight + _shown.First;
        }

        public void Refresh() => Rebuild();

        /// <summary>The surface fills the whole pane under the toolbar, day headers included, so its
        /// corners follow the card's below the toolbar (Shell/TitleBarToolbar.cs UpdateCardCorners).</summary>
        private void RefreshBodyCorners()
        {
            _bodySurface.SetResourceReference(Border.CornerRadiusProperty, "CalendarBodyCornerRadius");
            _bodyGrain.SetResourceReference(Border.CornerRadiusProperty, "CalendarBodyCornerRadius");
        }

        private void RefreshBodyShadow()
        {
            _bodySurface.Effect = ThemeManager.Current == Services.Theme.SE98 ? null
                : new DropShadowEffect
                {
                    Color = Colors.Black,
                    BlurRadius = 16,
                    ShadowDepth = 0,
                    Opacity = TryFindResource("PaneShadowOpacity") is double opacity ? opacity : 0.6,
                };
        }

        private void BuildSkeleton()
        {
            var root = new Grid();
            _headerDefinition = new RowDefinition { Height = new GridLength(30) };
            root.RowDefinitions.Add(_headerDefinition);                                  // day headers
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });      // all-day strip
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            // Week/Day use Month's surface rule: labels live directly on the app background,
            // while the actual calendar body owns the pane fill and grain beneath them.
            _bodySurface = new Border { BorderThickness = new Thickness(0) };
            // ContentPaneBrush (PaneBrush unless a theme states its own), like Month and Agenda.
            _bodySurface.SetResourceReference(Border.BackgroundProperty, "ContentPaneBrush");
            // Trash Polka: the body is the calendar card, so it carries the pane ink as a whole,
            // under the hour lines and appointment blocks.
            Controls.ThemeMotif.SetBaseBrush(_bodySurface, "ContentPaneBrush");
            Controls.ThemeMotif.SetPart(_bodySurface, Controls.MotifPart.Window);
            // From the day headers down: the pane outline wraps the headers too, and an unfilled
            // header row inside it read as an empty box.
            Grid.SetRow(_bodySurface, 0);
            Grid.SetRowSpan(_bodySurface, 3);
            root.Children.Add(_bodySurface);

            var bodyGrain = _bodyGrain = new Border { IsHitTestVisible = false };
            bodyGrain.SetResourceReference(Border.BackgroundProperty, "GrainTileBrush");
            bodyGrain.SetResourceReference(OpacityProperty, "GrainOpacity");
            Grid.SetRow(bodyGrain, 0);
            Grid.SetRowSpan(bodyGrain, 3);
            root.Children.Add(bodyGrain);

            // Like Month, weekday names are a quiet axis on the window surface rather than a
            // second card sitting on top of the time grid.
            _headerRow = new Grid();
            var headerHost = new Border
            {
                Child           = _headerRow,
                Background      = Brushes.Transparent,
                BorderThickness = new Thickness(0),
            };
            Grid.SetRow(headerHost, 0);
            root.Children.Add(headerHost);

            _allDayStrip = new Grid { Margin = new Thickness(0, 2, 0, 2) };
            _allDayStrip.Children.Add(_allDayDays);
            foreach (var days in new[] { _headerDays, _allDayDays, _bodyDays }) Grid.SetColumn(days, 1);
            _allDayHost = new Border { Child = _allDayStrip, BorderThickness = new Thickness(0, 0, 0, 1), Visibility = Visibility.Collapsed };
            _allDayHost.Themed(Border.BorderBrushProperty, "CardBorderBrush");
            Grid.SetRow(_allDayHost, 1);
            root.Children.Add(_allDayHost);

            // The full 24 hours are always built; with work hours on, the clip shows only the
            // band of them (ApplyShownHours), so every click, drag and placement keeps measuring
            // from midnight.
            _bodyGrid = new Grid { VerticalAlignment = VerticalAlignment.Top };
            _bodyClip = new Border { ClipToBounds = true, Child = _bodyGrid, VerticalAlignment = VerticalAlignment.Top };
            _scroller = new ScrollViewer
            {
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                Content = _bodyClip
            };
            Grid.SetRow(_scroller, 2);
            root.Children.Add(_scroller);

            // The work-hours toggle, pinned over the gutter's top corner where no hour label sits,
            // so Day has it as well as Week and it stays put while the hours scroll.
            _workHoursBtn = new ToggleButton
            {
                FontSize = 10,
                Padding = new Thickness(2, 1, 2, 1),
                Margin = new Thickness(3, 3, 3, 0),
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Top,
                ToolTip = LocaleManager.Loc("Str_TT_WorkHours"),
            };
            _workHoursBtn.SetResourceReference(FrameworkElement.StyleProperty, "SurfaceToggle");
            _workHoursBtn.Click += (_, _) => CalendarChrome.WorkHoursToggle?.Invoke();
            Grid.SetRow(_workHoursBtn, 2);
            root.Children.Add(_workHoursBtn);

            // The body scrolls vertically and its scrollbar is effectively always visible (24h of
            // rows), which makes the body's star columns narrower than the header's by exactly the
            // bar's width - every day boundary drifted right of its header, worst at SAT. The
            // header grid gets a matching right inset, measured from the themed bar itself rather
            // than SystemParameters (the template is not the system metric - KillerShell's rule).
            _scroller.ScrollChanged += (_, _) => SyncHeaderInset();
            _scroller.ScrollChanged += (_, _) => RememberTopHour();
            _scroller.SizeChanged   += (_, _) => SyncHeaderInset();
            _scroller.Loaded        += (_, _) => SyncHeaderInset();

            Content = root;
            InitPan(root);
        }

        private void SyncHeaderInset()
        {
            double inset = 0;
            if (_scroller.ComputedVerticalScrollBarVisibility == Visibility.Visible)
            {
                var bar = FindVerticalBar(_scroller);
                inset = bar?.ActualWidth ?? SystemParameters.VerticalScrollBarWidth;
            }
            ApplyRightInset(inset);
        }

        internal void ApplyRightInset(double inset)
        {
            // The all-day strip sits above the scroller too; without the same inset its bars
            // landed a scrollbar's width right of their day columns.
            foreach (var g in new[] { _headerRow, _allDayStrip })
            {
                var m = g.Margin;
                if (Math.Abs(m.Right - inset) < 0.5) continue;   // no churn on every layout pass
                g.Margin = new Thickness(m.Left, m.Top, inset, m.Bottom);
            }
        }

        // A ScrollViewer has two scrollbars, so the orientation is checked rather than assumed.
        private static ScrollBar? FindVerticalBar(DependencyObject root)
        {
            int n = System.Windows.Media.VisualTreeHelper.GetChildrenCount(root);
            for (int i = 0; i < n; i++)
            {
                var c = System.Windows.Media.VisualTreeHelper.GetChild(root, i);
                if (c is ScrollBar sb &&
                    sb.Orientation == Orientation.Vertical) return sb;
                var deeper = FindVerticalBar(c);
                if (deeper != null) return deeper;
            }
            return null;
        }

        /// <summary>The appointments in the columns shown, read once per rebuild.</summary>
        private Dictionary<DateTime, List<CalendarEvent>> _gridDays = [];

        /// <summary>The time gutter, then everything right of it.</summary>
        private static void ApplyColumns(Grid g)
        {
            g.ColumnDefinitions.Clear();
            // The time gutter, twice as wide when a second zone's hours sit beside this computer's.
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(TimeZones.Second != null ? 92 : 46) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        }
    }
}
