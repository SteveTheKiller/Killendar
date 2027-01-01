using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Automation.Provider;
using System.Windows.Automation.Peers;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Killendar.Controls;
using Killendar.Models;
using Killendar.Services;

namespace Killendar.Views
{
    /// <summary>
    /// Twelve months on one screen. A day with appointments is shaded in the accent color, darker
    /// the more it holds, so a busy stretch reads at a glance. Previous and next move a year, and
    /// a click on a day opens that day in the Day view.
    /// </summary>
    internal sealed partial class YearView : UserControl, ICalendarView
    {
        /// <summary>The darkest shade; a day with this many appointments or more gets it.</summary>
        internal const int MaxLevel = 4;

        private static readonly Thickness MonthMargin = new(8, 6, 8, 10);

        private EventStore? _store;
        private DateTime _anchor = DateTime.Today;
        private DateTime? _selectedDay;
        private readonly Grid _years = new();   // the year shown, and its neighbors while the hand slides them
        private readonly ScrollViewer _scroller;
        private int _columns = 4;

        public event Action<CalendarEvent>? EventSelected { add { } remove { } }
        public event Action<DateTime>? DaySelected;
        public event Action<DateTime>? SlotSelected { add { } remove { } }
        public event Action<int>? DensityStepped { add { } remove { } }

        /// <summary>A day was clicked. The shell opens it in the Day view.</summary>
        internal event Action<DateTime>? DayOpened;

        public YearView()
        {
            _scroller = new ScrollViewer
            {
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                Content = _years,
            };
            ScrollFade.SetEdges(_scroller, FadeEdges.Top | FadeEdges.Bottom);
            Content = _scroller;
            InitPan();
            SizeChanged += (_, e) =>
            {
                _columns = e.NewSize.Width < 700 ? 3 : 4;
                foreach (UniformGrid months in _years.Children)
                {
                    months.Columns = _columns;
                    months.Rows = RowsFor(_columns);
                    months.InvalidateVisual();   // the rules between the rows move with them
                }
            };
            SetResourceReference(AutomationProperties.NameProperty, "Str_View_Year");
            // Today and the current month move along while the view stays open.
            var clock = new DispatcherTimer { Interval = TimeSpan.FromMinutes(1) };
            clock.Tick += (_, _) => SeeDay(DateTime.Today);
            Loaded += (_, _) => { SeeDay(DateTime.Today); clock.Start(); };
            Unloaded += (_, _) => clock.Stop();
        }

        private DateTime _today = DateTime.Today;

        /// <summary>What day it is. The year is drawn again when that has changed.</summary>
        internal void SeeDay(DateTime today)
        {
            if (_today == today) return;
            _today = today;
            Rebuild();
        }

        public DateTime Anchor
        {
            get => _anchor;
            set { DropPan(); _anchor = value; Rebuild(); }
        }

        public void SetSelection(DateTime? day, TimeSpan? timeOfDay)
        {
            if (_selectedDay == day?.Date) return;
            _selectedDay = day?.Date;
            Rebuild();
        }

        /// <summary>A Thai year has the same twelve months, so there it is the year that Month shows. Other calendars begin theirs at another time.</summary>
        internal static string YearOf(DateTime day) => CultureInfo.CurrentCulture.DateTimeFormat.Calendar is ThaiBuddhistCalendar
            ? day.ToString("yyyy", CultureInfo.CurrentCulture) : day.Year.ToString(CultureInfo.CurrentCulture);

        public string PeriodLabel => YearOf(_anchor);

        public DateTime Step(DateTime from, int direction) => StepBy(from, direction);

        /// <summary>One year back or forward, held inside the years DateTime can show.</summary>
        internal static DateTime StepBy(DateTime from, int direction)
        {
            int year = from.Year + direction;
            if (year < 1 || year > 9999) return from;
            return from.AddYears(direction);
        }

        /// <summary>Rows that fit all twelve months at the given column count.</summary>
        internal static int RowsFor(int columns) => (12 + columns - 1) / columns;

        public void Initialize(EventStore store)
        {
            _store = store;
            Rebuild();
        }

        public void Refresh() => Rebuild();

        /// <summary>How many appointments touch each day of <paramref name="year"/>, capped at
        /// <see cref="MaxLevel"/>. Days with none are left out. An appointment that ends exactly
        /// at midnight does not count on the day after.</summary>
        internal static Dictionary<DateTime, int> BusyLevels(IEnumerable<CalendarEvent> events, int year)
        {
            var first = new DateTime(year, 1, 1);
            var last = year < 9999 ? first.AddYears(1) : DateTime.MaxValue;
            var levels = new Dictionary<DateTime, int>();
            foreach (var ev in events)
            {
                var end = ev.End > ev.Start ? ev.End : (ev.Start < DateTime.MaxValue.AddMinutes(-1) ? ev.Start.AddMinutes(1) : DateTime.MaxValue);
                for (var day = ev.Start.Date < first ? first : ev.Start.Date; day < end && day < last; )
                {
                    levels.TryGetValue(day, out int n);
                    levels[day] = Math.Min(MaxLevel, n + 1);
                    if (day.Date == DateTime.MaxValue.Date) break;
                    day = day.AddDays(1);
                }
            }
            return levels;
        }

        private void Rebuild()
        {
            if (_store == null) return;
            // One year, or every year the hand has brought in (YearView.Pan.cs).
            var built = _pan != null ? _pages.Keys.ToList() : [0];
            _pages.Clear();
            _years.Children.Clear();
            foreach (int index in built) BuildPage(index);
            PlacePages();
        }

        /// <summary>The twelve months of <paramref name="year"/>.</summary>
        private UniformGrid Months(int year)
        {
            var months = new MonthGrid { Columns = _columns, Rows = RowsFor(_columns), Margin = new Thickness(12, 8, 12, 12) };
            // One tab stop for the whole year; the arrows move between days inside it.
            KeyboardNavigation.SetTabNavigation(months, KeyboardNavigationMode.Once);
            KeyboardNavigation.SetDirectionalNavigation(months, KeyboardNavigationMode.Contained);
            var from = new DateTime(year, 1, 1);
            var to = year < 9999 ? from.AddYears(1) : DateTime.MaxValue;
            var levels = BusyLevels(ShownCalendars.With(_store!.GetInRange(from, to), from, to), year);
            for (int m = 1; m <= 12; m++)
                months.Children.Add(Month(new DateTime(year, m, 1), levels));
            return months;
        }

        private FrameworkElement Month(DateTime first, Dictionary<DateTime, int> levels)
        {
            bool cut = CalendarChrome.IsCut;
            // On a card the words stand clear of its slanted edges, and of the stroke behind the current month's name.
            var panel = new StackPanel { Margin = cut ? new Thickness(12, 10, 12, 8) : MonthMargin };
            var title = new TextBlock
            {
                Text = first.ToString("MMMM", CultureInfo.CurrentCulture),
                FontSize = 13, FontWeight = FontWeights.SemiBold, Margin = new Thickness(2, 0, 0, 4),
            };
            title.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");
            if (first.Year == _today.Year && first.Month == _today.Month)
            {
                // The stroke takes no room of its own, so nothing moves for it. 98SE and a contrast theme have none.
                KillerFamily.Theming.Marker.SetEnabled(title, true);
                AutomationProperties.SetName(title, title.Text + ", " + LocaleManager.Loc("Str_Cal_CurrentMonth"));
            }
            panel.Children.Add(title);

            var grid = new UniformGrid { Columns = 7 };
            var firstDay = WeekStartManager.FirstDay;
            var names = CultureInfo.CurrentCulture.DateTimeFormat.ShortestDayNames;
            for (int i = 0; i < 7; i++)
            {
                var head = new TextBlock
                {
                    Text = names[((int)firstDay + i) % 7], FontSize = 9.5,
                    HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 0, 0, 2),
                };
                head.SetResourceReference(TextBlock.ForegroundProperty, "MutedTextBrush");
                grid.Children.Add(head);
            }

            int lead = ((int)first.DayOfWeek - (int)firstDay + 7) % 7;
            for (int i = 0; i < lead; i++) grid.Children.Add(new Border());
            int days = DateTime.DaysInMonth(first.Year, first.Month);
            for (int d = 1; d <= days; d++)
                grid.Children.Add(DayCell(first.AddDays(d - 1), levels.TryGetValue(first.AddDays(d - 1), out int n) ? n : 0));
            // Six week rows always, so every month in the grid has the same height.
            for (int i = lead + days; i < 42; i++) grid.Children.Add(new Border { Height = 22 });

            panel.Children.Add(grid);
            if (!cut) return panel;
            var card = new Grid { Margin = new Thickness(4) };
            card.Children.Add(Paper(first.Month, "MonthCardBrush"));
            // Only the days on it can be clicked, so the card is a surface and has the film grain.
            var grain = Paper(first.Month, "GrainTileBrush");
            grain.SetResourceReference(OpacityProperty, "GrainOpacity");
            card.Children.Add(grain);
            card.Children.Add(panel);
            return card;
        }

        /// <summary>One layer of a month's card. Its box is the whole place the month has, so the cards of a row are equally
        /// high, and it is cut by the month, so it keeps its shape.</summary>
        private static CutFace Paper(int month, string fill)
        {
            var paper = new CutFace { Grows = true, Apart = true, IsHitTestVisible = false };
            CutTab.SetPlace(paper, month);
            paper.SetResourceReference(Border.BackgroundProperty, fill);
            return paper;
        }

        private FrameworkElement DayCell(DateTime day, int level)
        {
            // The clear fill makes the whole day clickable, not only its number.
            var cell = new DayCellGrid(() => Open(day))
            {
                Height = 22, Margin = new Thickness(1), Cursor = Cursors.Hand, Focusable = true, Background = Brushes.Transparent,
            };
            if (level > 0)
            {
                var shade = new Border { Opacity = 0.18 + 0.18 * level };
                shade.SetResourceReference(Border.BackgroundProperty, "AccentFillBrush");
                shade.SetResourceReference(Border.CornerRadiusProperty, "SmallCornerRadius");
                cell.Children.Add(shade);
            }
            bool today = day == _today;
            if (today || day == _selectedDay)
            {
                var ring = new Border { BorderThickness = new Thickness(today ? 1.5 : 1) };
                ring.SetResourceReference(Border.CornerRadiusProperty, "SmallCornerRadius");
                ring.SetResourceReference(Border.BorderBrushProperty, today ? "SelectionAccent" : "TextBrush");
                cell.Children.Add(ring);
            }
            var label = new TextBlock
            {
                Text = day.Day.ToString(CultureInfo.CurrentCulture), FontSize = 11,
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
                FontWeight = today ? FontWeights.Bold : FontWeights.Normal,
            };
            label.SetResourceReference(TextBlock.ForegroundProperty, level >= 3 ? "SelectionFg" : "TextBrush");
            cell.Children.Add(label);
            AutomationProperties.SetName(cell, day.ToString("D", CultureInfo.CurrentCulture));

            cell.MouseLeftButtonUp += (_, e) => { cell.Open(); e.Handled = true; };
            cell.KeyDown += (_, e) =>
            {
                if (e.Key != Key.Enter && e.Key != Key.Space) return;
                cell.Open();
                e.Handled = true;
            };
            return cell;
        }

        private void Open(DateTime day)
        {
            if (DayOpened != null) DayOpened(day);
            else DaySelected?.Invoke(day);
        }

        /// <summary>Where the rule under a row of months goes: halfway between the foot of its last week
        /// and the month names of the next row.</summary>
        /// <param name="row">The row above the rule, from 0.</param>
        /// <param name="rowHeight">A row's height.</param>
        /// <param name="monthHeight">A month's own height, its margins included.</param>
        internal static double RuleTop(int row, double rowHeight, double monthHeight)
        {
            double foot = row * rowHeight + monthHeight - MonthMargin.Bottom;
            double next = (row + 1) * rowHeight + MonthMargin.Top;
            return Math.Round((foot + next - 1) / 2);
        }

        /// <summary>The twelve months. Where they have no cards, a faint rule between the rows fades out at both ends.</summary>
        private sealed class MonthGrid : UniformGrid
        {
            private static readonly DependencyProperty RuleBrushProperty = DependencyProperty.Register(
                "RuleBrush", typeof(Brush), typeof(MonthGrid),
                new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

            public MonthGrid() { if (!CalendarChrome.IsCut) this.SetResourceReference(RuleBrushProperty, "PaneBorderBrush"); }

#if NET48
            protected override void OnRender(DrawingContext dc)
            {
                base.OnRender(dc);
                if (Rows < 2 || InternalChildren.Count == 0 || GetValue(RuleBrushProperty) is not Brush brush) return;
                double month = InternalChildren[0].DesiredSize.Height;
                for (int row = 0; row < Rows - 1; row++)
                {
                    double top = RuleTop(row, RenderSize.Height / Rows, month);
                    dc.PushGuidelineSet(new GuidelineSet(null, [top, top + 1]));
                    dc.PushOpacityMask(KillerFamily.Controls.CardBuilder.DividerFade);
                    dc.DrawRectangle(brush, null, new Rect(0, top, RenderSize.Width, 1));
                    dc.Pop();
                    dc.Pop();
                }
            }
#else
            // Avalonia lets no panel draw. So the rules are an element of their own over the whole grid, which isn't one of its cells.
            private readonly Rules _rules = new();

            protected override void OnInitialized()
            {
                base.OnInitialized();
                VisualChildren.Add(_rules);
                _rules.Bind(Rules.BrushProperty, this.GetObservable(RuleBrushProperty));
            }

            protected override Size ArrangeOverride(Size finalSize)
            {
                var size = base.ArrangeOverride(finalSize);
                _rules.Tops = Rows < 2 || Children.Count == 0 ? [] : [.. Enumerable.Range(0, Rows - 1).Select(row => RuleTop(row, size.Height / Rows, Children[0].DesiredSize.Height))];
                _rules.Measure(size);
                _rules.Arrange(new Rect(size));
                return size;
            }

            private sealed class Rules : Avalonia.Controls.Control
            {
                internal static readonly Avalonia.StyledProperty<object?> BrushProperty = Avalonia.AvaloniaProperty.Register<Rules, object?>("Brush");
                static Rules() => AffectsRender<Rules>(BrushProperty);
                public Rules() => IsHitTestVisible = false;
                internal double[] Tops { get; set { if (!field.SequenceEqual(value)) { field = value; InvalidateVisual(); } } } = [];

                public override void Render(Avalonia.Media.DrawingContext context)
                {
                    if (GetValue(BrushProperty) is not Avalonia.Media.IBrush brush) return;
                    foreach (double top in Tops)
                    {
                        var rule = new Rect(0, top, Bounds.Width, 1);
                        using (context.PushOpacityMask(KillerFamily.Controls.CardBuilder.DividerFade, rule)) context.FillRectangle(brush, rule);
                    }
                }
            }
#endif
        }

        /// <summary>A day in the year grid. Its own type lets the shell leave the arrow keys to
        /// it, and screen readers hear it as a button.</summary>
        internal sealed class DayCellGrid(Action open) : Grid
        {
            internal void Open() => open();
            protected override AutomationPeer OnCreateAutomationPeer() => new Peer(this);

            private sealed class Peer : FrameworkElementAutomationPeer,
                IInvokeProvider
            {
                public Peer(DayCellGrid owner) : base(owner) { }
                protected override AutomationControlType GetAutomationControlTypeCore() =>
                    AutomationControlType.Button;
                protected override string GetClassNameCore() => "YearDay";
                protected override bool IsControlElementCore() => true;
                protected override bool IsContentElementCore() => true;
                public override object? GetPattern(PatternInterface patternInterface) =>
                    patternInterface == PatternInterface.Invoke ? this : base.GetPattern(patternInterface);

                void IInvokeProvider.Invoke()
                {
                    if (!IsEnabled()) throw new ElementNotEnabledException();
                    ((DayCellGrid)Owner).Open();
                }
            }
        }
    }
}
