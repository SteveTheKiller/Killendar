using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Killendar.Models;
using Killendar.Services;

namespace Killendar.Screens
{
    /// <summary>The names are kept in the settings, so they stay as they are.</summary>
    internal enum ViewKind { Month, Week, Day, Agenda, Year }

    /// <summary>One way to look at the calendar. It draws the time around the chosen day.</summary>
    internal abstract class CalendarView(CalendarPane pane) : Border
    {
        protected CalendarPane Pane { get; } = pane;
        protected Kit K => Pane.App.Kit;
        protected Words W => Pane.App.Kit.W;

        /// <summary>What is shown, for the line at the top.</summary>
        internal abstract string Period { get; }

        /// <summary>What a screen reader calls the two arrows.</summary>
        internal abstract (string Back, string On) Steps { get; }

        /// <summary>The day that is chosen after one step on or back.</summary>
        internal abstract DateTime Step(int direction);

        /// <summary>Reads the appointments again and draws all of it.</summary>
        internal abstract void Fill();

        /// <summary>Something came from another device. Whoever is reading stays where they are.</summary>
        internal virtual void Arrived() => Fill();

        protected void KeepPlace(ScrollViewer scroll)
        {
            var at = scroll.Offset;
            Fill();
            if (at == default) return;
            UpdateLayout();
            scroll.Offset = at;
        }

        /// <summary>Another day was chosen.</summary>
        internal virtual void Choose(DateTime before) => Fill();

        /// <summary>A day as far from another as asked, or the first or last one there is.</summary>
        internal static DateTime Clamp(DateTime day, int days) =>
            new(Math.Clamp(day.Date.Ticks + days * TimeSpan.TicksPerDay, 0, DateTime.MaxValue.Date.Ticks));

        protected static DateTime FirstOfWeek(DateTime day) => Clamp(day, -(((int)day.DayOfWeek - (int)WeekStartManager.FirstDay + 7) % 7));

        /// <summary>Day and month in the order of the language, with the month shortened.</summary>
        protected static string Short(DateTime day) =>
            day.ToString(CultureInfo.CurrentCulture.DateTimeFormat.MonthDayPattern.Replace("MMMM", "MMM", StringComparison.Ordinal), CultureInfo.CurrentCulture);

        protected string Range(DateTime first, DateTime last) =>
            Short(first) + " - " + Short(last) + (first.Year == Pane.Today.Year ? "" : " " + last.Year.ToString(CultureInfo.CurrentCulture));

        /// <summary>The appointments of the open Killendar and of those shown with it.</summary>
        protected List<CalendarEvent> Read(DateTime from, DateTime to) => [.. ShownCalendars.With(Pane.App.Store.GetInRange(from, to), from, to)];
    }

    /// <summary>What is on the screen most of the time: what period it is, with the way to the next and the
    /// last one, and one of the views.</summary>
    internal sealed class CalendarPane : DockPanel
    {
        private const double HeadHeight = 50;

        private readonly Border _body = new();
        private Border? _head;
        private Tap? _panelButton;
        private Rect? _around;   // the camera that the line at the top was made to go around
        private CalendarView? _view;

        internal CalendarPane(AppView app)
        {
            App = app;
            Today = Chosen = app.Today;
            Kind = Enum.TryParse(Settings.Get("PhoneView"), out ViewKind kind) && Enum.IsDefined(kind) ? kind : ViewKind.Month;
            _clock.Tick += (_, _) => { if (!App.IsAway) NewDay(); };
        }

        internal AppView App { get; }
        internal DateTime Today { get; private set; }
        internal DateTime Chosen { get; private set; }
        internal ViewKind Kind { get; private set; }

        /// <summary>Where the hours were left, in hours from midnight. At first seven is at the top, with its label.</summary>
        internal double TopHour { get; set; } = 6.8;

        private Kit K => App.Kit;
        private Words W => App.Kit.W;

        /// <summary>The names over the month's columns, from the first day of the week on.</summary>
        internal IReadOnlyList<string> WeekdayNames => (_view as MonthView)?.WeekdayNames ?? [];

        internal void Build()
        {
            Children.Clear();
            _head = new Border { Height = HeadHeight };
            SetDock(_head, Dock.Top);
            Children.AddRange([_head, _body]);
            MakeView();
            Place();
            Refresh();
        }

        private void MakeView() => _body.Child = _view = Kind switch
        {
            ViewKind.Week => new TimeGrid(this, isWeek: true),
            ViewKind.Day => new TimeGrid(this, isWeek: false),
            ViewKind.Agenda => new AgendaView(this),
            ViewKind.Year => new YearView(this),
            _ => new MonthView(this),
        };

        /// <summary>Changes to another view, and to another day if one is given.</summary>
        internal void Show(ViewKind kind, DateTime? day = null)
        {
            if (day is { } other) Chosen = other.Date;
            if (kind != Kind)
            {
                Kind = kind;
                Settings.Set("PhoneView", kind.ToString());
                MakeView();
                App.Side.Build();
            }
            Refresh();
        }

        /// <summary>Keeps clear of what the system draws over, on the sides where nothing else does.</summary>
        internal void Place()
        {
            var safe = App.Safe;
            Margin = new(App is { IsWide: true, IsPanelOpen: true } ? 0 : safe.Left, App.HeadTop, safe.Right, safe.Bottom);
            if (App.Hole != _around && _head != null) FillHead(); else PlaceButton();
        }

        // Beside the open panel it has nothing to do. Under the panel it stays, so that the line does not move.
        private void PlaceButton()
        {
            if (_panelButton != null) _panelButton.IsVisible = App is not { IsWide: true, IsPanelOpen: true };
        }

        internal void GoTo(DateTime day)
        {
            var before = Chosen;
            Chosen = day.Date;
            FillHead();
            if (App.Store.IsOpen) _view?.Choose(before);
        }

        internal void Turn(int direction)
        {
            if (_view != null) GoTo(_view.Step(direction));
        }

        // Midnight can pass while somebody is looking.
        private readonly DispatcherTimer _clock = new() { Interval = TimeSpan.FromMinutes(1) };

        protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
        {
            base.OnAttachedToVisualTree(e);
            _clock.Start();
        }

        protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
        {
            _clock.Stop();
            base.OnDetachedFromVisualTree(e);
        }

        /// <summary>The app is looked at again, maybe on another day than it was left, or a new day has begun.</summary>
        internal void NewDay()
        {
            if (Today == App.Today) return;
            bool wasToday = Chosen == Today;
            Today = App.Today;
            if (wasToday) Chosen = Today;
            Refresh();
        }

        /// <summary>Reads the appointments again and draws all of it. Empty while nothing is open.</summary>
        internal void Refresh()
        {
            if (_head == null) return;
            FillHead();
            if (App.Store.IsOpen) _view!.Fill();
            else MakeView();
        }

        internal void Arrived() { if (_head != null && App.Store.IsOpen) _view!.Arrived(); }

        private void FillHead()
        {
            _around = App.Hole;
            _head!.Child = null;
            if (!App.Store.IsOpen || _view == null) return;
            var name = K.Painted(_view.Period, 25, "PeriodLabelBrush");
            AutomationProperties.SetHeadingLevel(name, 1);
            var row = new DockPanel { Margin = new(4, 0) };
            void Put(Control control, Dock side) { SetDock(control, side); row.Children.Add(control); }
            // Android keeps a swipe from the edge for itself, as Back, and a tablet has no swipe for the panel.
            // The ring tells its arrow from the two that change the period.
            _panelButton = K.IconButton("right", W["TT_PanelShow"], App.OpenPanel, 15, 42);
            (_panelButton.Width, _panelButton.Height, _panelButton.Margin) = (42, 42, new((Kit.Finger - 42) / 2));
            (_panelButton.CornerRadius, _panelButton.BorderThickness, _panelButton.BorderBrush) = (K.Round(21), new(1), K.Veil(0.3));
            _panelButton.Colors(K.Over(K.P.Color("TextBrush"), 0.09), K.P.Flat("RowHoverBrush"));
            Put(_panelButton, Dock.Left);
            PlaceButton();
            Put(K.IconButton("left", _view.Steps.Back, () => Turn(-1), 17), Dock.Left);
            // With a camera in the line, every button is on one side of it and the name has the other.
            var end = _around == null ? Dock.Right : Dock.Left;
            Put(K.IconButton("right", _view.Steps.On, () => Turn(1), 17), end);
            if (Chosen != Today) Put(K.Act("today", W["Btn_Today"], () => GoTo(Today)), end);
            var period = new Viewbox { StretchDirection = StretchDirection.DownOnly, HorizontalAlignment = HorizontalAlignment.Left, Margin = new(4, 0), Child = name };
            row.Children.Add(period);
            if (_around is { } hole)
            {
                double taken = row.Margin.Left + (Chosen != Today ? 4 : 3) * Kit.Finger;
                period.Margin = new(Math.Max(4, hole.Right + 4 - taken), 0, 4, 0);
            }
            _head.Child = row;
        }

        /// <summary>A new appointment at this time or, as in the Windows app, at nine on the chosen day.</summary>
        internal void New(DateTime? at = null)
        {
            if (App.Store.IsOpen) App.Show(new EditorPage(App, Draft.New(App.Store, at ?? Chosen.AddHours(9))));
        }

        internal void Open(CalendarEvent one)
        {
            if (one.SourceCalendar.Length > 0) App.Toast(W.Of("Status_OtherCalendar", one.SourceCalendar));
            else App.Show(new EditorPage(App, Draft.Of(App.Store, one)));
        }

        // ---- How an appointment looks, the same in every view ----

        internal string TitleOf(CalendarEvent one) => string.IsNullOrWhiteSpace(one.Title) ? W["Cal_NoTitle"] : one.Title;

        /// <summary>All-day ones first, then by the clock.</summary>
        internal static IEnumerable<CalendarEvent> Sorted(IEnumerable<CalendarEvent> all) => all.OrderBy(e => !e.AllDay).ThenBy(e => e.Start).ThenBy(e => e.End);

        // One of another calendar has that calendar's color. One without a category has none.
        private static Color? Own(CalendarEvent one) =>
            Color.TryParse(one.SourceCalendar.Length > 0 ? one.SourceColor : CategoryDefinitions.PrimaryOf(one) is { } category ? CategoryDefinitions.HexOf(category) : null, out var color) ? color : null;

        internal IBrush ColorOf(CalendarEvent one) => Own(one) is { } color ? new SolidColorBrush(color) : K.P["PrimaryBrush"];

        /// <summary>What a screen reader says: the title, the time and the place.</summary>
        private string Heard(CalendarEvent one) =>
            string.Join(", ", new[] { TitleOf(one), one.TimeLabel, one.Location, one.SourceCalendar }.Where(t => t.Length > 0));

        /// <summary>The card of an appointment. Like in the Windows app it is filled with its category's
        /// color, or has the theme's own fill and the accent at its edge. Tapping it opens it.</summary>
        /// <param name="level">In the hours: its top and bottom are exactly on the time.</param>
        /// <param name="wentBefore">It began before what is shown here.</param>
        /// <param name="goesOn">It goes on after what is shown here.</param>
        internal Tap Chip(CalendarEvent one, Func<IBrush, IBrush, Control> content, double edge = 4, bool level = false, bool wentBefore = false, bool goesOn = false)
        {
            var own = Own(one);
            IBrush text = own is { } fill ? new SolidColorBrush(Palette.On(fill)) : K.P.Flat("TextBrush");
            var chip = new Tap
            {
                Content = content(text, own == null ? K.P.Flat("MutedTextBrush") : text), ClipToBounds = true,
                BorderBrush = ColorOf(one), BorderThickness = new(edge, 0, 0, 0),
                HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Stretch, VerticalContentAlignment = VerticalAlignment.Stretch,
            };
            var down = own is { } color ? Palette.Mix(color, Palette.On(color), 0.2) : Palette.Mix(K.P.Color("ChipBrush"), K.P.Color("TextBrush"), 0.2);
            chip.Colors(own == null ? K.P["ChipBrush"] : ColorOf(one), new SolidColorBrush(down));
            if (K.P.IsCut)
            {
                Piece.CutOut(chip, one, level, wentBefore, goesOn);
                if (own == null)
                {
                    // The edge leans with the side it is on, so it is drawn and is no border.
                    var words = (Control)chip.Content!;
                    chip.Content = null;
                    chip.Content = new Panel { Children = { new Piece.Edge(ColorOf(one), edge, one, level, wentBefore, goesOn) { Margin = new(-edge, 0, 0, 0) }, words } };
                    chip.BorderBrush = Brushes.Transparent;
                }
            }
            chip.Click += (_, _) => Open(one);
            AutomationProperties.SetName(chip, Heard(one));
            return chip;
        }

        internal TextBlock Text(string text, double size, IBrush color, TextWrapping wrap = TextWrapping.Wrap)
        {
            var block = K.Text(text, size, wrap: wrap);
            block.Foreground = color;
            return block;
        }

        /// <summary>An appointment as a row of a list: when, what and where.</summary>
        internal Tap Row(CalendarEvent one, DateTime day)
        {
            var chip = Chip(one, (text, muted) =>
            {
                // One that began or ends on another day says which.
                DateTime next = CalendarView.Clamp(day, 1);
                string from = one.Start >= day ? DateFormatManager.Time(one.Start) : DateFormatManager.MonthDay(one.Start);
                string to = one.End <= next ? DateFormatManager.Time(one.End) : DateFormatManager.MonthDay(one.End);
                var times = new StackPanel { Width = 74, VerticalAlignment = VerticalAlignment.Center };
                if (one.AllDay) times.Children.Add(Text(W["Cal_AllDay"], 13.5, muted));
                else
                {
                    times.Children.Add(Text(from, 13.5, text));
                    if (one.End > one.Start) times.Children.Add(Text(to, 13.5, muted));
                }
                var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new(8, 0, 0, 0), Children = { Text(TitleOf(one), 16, text) } };
                if (one.Location.Length > 0) words.Children.Add(Text(one.Location, 13.5, muted));
                if (one.SourceCalendar.Length > 0) words.Children.Add(Text(one.SourceCalendar, 12.5, muted));
                SetDock(times, Dock.Left);
                return new DockPanel { Margin = new(10, 6), Children = { times, words } };
            });
            chip.MinHeight = Kit.Finger;
            return chip;
        }
    }
}
