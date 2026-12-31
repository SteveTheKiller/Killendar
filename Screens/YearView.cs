using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Killendar.Services;

namespace Killendar.Screens
{
    /// <summary>Twelve months on one screen, each day darker the more is on it. A day is too small for a
    /// finger here, so a tap opens the month.</summary>
    internal sealed class YearView : CalendarView
    {
        private readonly UniformGrid _months = new() { Margin = new(4, 0) };

        internal YearView(CalendarPane pane) : base(pane)
        {
            Child = _months;
            // A whole month is one button, so its card is cut like a button and has no grain.
            if (!K.P.IsCut) return;
            Cut.SetIsOn(_months, true);
            _months.Margin = new(1, 0);
        }

        internal override string Period => Pane.Chosen.Year.ToString(CultureInfo.CurrentCulture);
        internal override (string Back, string On) Steps => (W["TT_Prev"], W["TT_Next"]);

        internal override DateTime Step(int direction) =>
            Pane.Chosen.Year + direction is < 1 or > 9999 ? Pane.Chosen : Pane.Chosen.AddYears(direction);

        protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
        {
            base.OnPropertyChanged(change);
            if (change.Property != BoundsProperty || Bounds.Height <= 0) return;
            _months.Columns = Bounds.Width > Bounds.Height * 1.8 ? 6 : Bounds.Width > Bounds.Height * 1.1 ? 4 : 3;
            _months.Rows = 12 / _months.Columns;
        }

        internal override void Fill()
        {
            _months.Children.Clear();
            var first = new DateTime(Pane.Chosen.Year, 1, 1);
            var last = new DateTime(first.Year, 12, 31);
            int days = (last - first).Days + 1;
            var busy = CalendarLayout.ByDay(Read(first, Clamp(first, days)), first, days);
            for (int i = 0; i < 12; i++)
            {
                var month = first.AddMonths(i);
                bool isCurrent = (month.Year, month.Month) == (Pane.Today.Year, Pane.Today.Month), isCut = K.P.IsCut;
                string called = month.ToString("MMMM", CultureInfo.CurrentCulture);
                var name = isCurrent && isCut
                    ? new StrokedName { Text = called, FontSize = 13, Ink = K.P["TabMarkerBrush"], Foreground = K.P["TabMarkerTextBrush"], VerticalAlignment = VerticalAlignment.Center }
                    : K.Text(called, 13, isCurrent ? "PrimaryBrush" : "TextBrush", TextWrapping.NoWrap);
                name.Margin = isCut ? new(6, 4, 3, 2) : new(3, 2, 3, 0);
                DockPanel.SetDock(name, Dock.Top);
                var tap = K.Button(new DockPanel { Children = { name, new YearMonth(K.P, month, Pane.Today, d => busy.TryGetValue(d, out var all) ? all.Count : 0) } },
                    month.ToString("Y", CultureInfo.CurrentCulture) + (isCurrent ? ", " + W["Cal_CurrentMonth"] : ""),
                    () => Pane.Show(ViewKind.Month, isCurrent ? Pane.Today : month), 0);
                (tap.HorizontalAlignment, tap.VerticalAlignment) = (HorizontalAlignment.Stretch, VerticalAlignment.Stretch);
                (tap.HorizontalContentAlignment, tap.VerticalContentAlignment, tap.Padding) = (HorizontalAlignment.Stretch, VerticalAlignment.Stretch, new(3));
                if (isCut)
                {
                    // The pieces reach a little past their boxes and still stand clear of each other.
                    tap.Margin = new(5);
                    tap.Colors(K.P["MonthCardBrush"], K.Pressed(K.P["MonthCardBrush"]));
                }
                _months.Children.Add(tap);
            }
        }
    }

    /// <summary>The dates of one month, drawn and not built, because there are 365 of them.</summary>
    internal sealed class YearMonth(Palette colors, DateTime month, DateTime today, Func<DateTime, int> count) : Control
    {
        private const int Most = 4;

        /// <summary>How dark a day is: how many appointments it has, up to four.</summary>
        internal int LevelOf(int day) => Math.Min(Most, count(month.AddDays(day - 1)));

        public override void Render(DrawingContext drawing)
        {
            var culture = CultureInfo.CurrentCulture;
            double width = Bounds.Width / 7, height = Math.Min(Bounds.Height / 7, width * 1.25), size = Math.Clamp(Math.Min(width * 0.62, height * 0.66), 7, 15);
            var face = new Typeface(Kit.Sans);
            void Write(string text, int column, int row, IBrush color, Typeface typeface)
            {
                var words = new FormattedText(text, culture, FlowDirection.LeftToRight, typeface, size, color);
                var at = new Point((column + 0.5) * width - words.Width / 2, (row + 0.5) * height - words.Height / 2);
                // In a mirrored app only the place is mirrored, never the digits.
                using (FlowDirection == FlowDirection.RightToLeft ? drawing.PushTransform(new Matrix(-1, 0, 0, 1, 2 * at.X + words.Width, 0)) : default)
                    drawing.DrawText(words, at);
            }
            for (int i = 0; i < 7; i++)
                Write(culture.DateTimeFormat.ShortestDayNames[((int)WeekStartManager.FirstDay + i) % 7], i, 0, colors.Flat("DimTextBrush"), face);
            int lead = ((int)month.DayOfWeek - (int)WeekStartManager.FirstDay + 7) % 7;
            Color pane = colors.Color(colors.IsCut ? "MonthCardBrush" : "PaneBrush"), accent = colors.FillColor, text = colors.Color("TextBrush");
            for (int day = 1; day <= DateTime.DaysInMonth(month.Year, month.Month); day++)
            {
                int cell = lead + day - 1, column = cell % 7, row = cell / 7 + 1, level = LevelOf(day);
                var place = new Rect(column * width, row * height, width, height).Deflate(0.5);
                var fill = level == 0 ? pane : Palette.Mix(pane, accent, 0.18 + 0.18 * level);
                if (level > 0) drawing.DrawRectangle(new SolidColorBrush(fill), null, place);
                bool isToday = month.AddDays(day - 1) == today;
                if (isToday) drawing.DrawRectangle(null, new Pen(colors.Flat("PrimaryBrush"), 1.5), place.Deflate(0.5));
                var color = Palette.Contrast(text, fill) >= 4.5 ? text : Palette.On(fill);
                Write(day.ToString(culture), column, row, new SolidColorBrush(color), isToday ? new Typeface(Kit.Sans, weight: FontWeight.Bold) : face);
            }
        }
    }
}
