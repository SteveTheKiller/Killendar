using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Killendar.Services;

namespace Killendar.Screens
{
    /// <summary>What is coming, as a list of the days that have something.</summary>
    internal sealed class AgendaView : CalendarView
    {
        // The setting and the lengths are the Windows app's.
        internal static readonly int[] Lengths = [7, 14, 30, 60, 90, 180, 365];
        internal static int Days => Lengths.Contains(Options.Number("AgendaDays", 60)) ? Options.Number("AgendaDays", 60) : 60;

        private readonly StackPanel _list = new() { Spacing = 6, Margin = new(12, 4, 12, 12), MaxWidth = 720 };
        private readonly ScrollViewer _scroll;

        internal AgendaView(CalendarPane pane) : base(pane) => Child = _scroll = Dialogs.Scroll(_list);

        internal override string Period => Range(Pane.Chosen, Clamp(Pane.Chosen, Days - 1));
        internal override (string Back, string On) Steps => (W["TT_PrevRange"], W["TT_NextRange"]);

        // One month on, or less when less is shown, so that no day is jumped over.
        internal override DateTime Step(int direction)
        {
            var day = Pane.Chosen;
            if (direction < 0 ? day < DateTime.MinValue.AddMonths(1) : day > DateTime.MaxValue.AddMonths(-1)) return Clamp(day, direction * 31);
            var month = day.AddMonths(direction);
            return Math.Abs((month - day).TotalDays) <= Days ? month : Clamp(day, direction * Days);
        }

        internal override void Fill()
        {
            _list.Children.Clear();
            _scroll.Offset = default;
            DateTime from = Pane.Chosen, to = Clamp(from, Days);
            // One that began before is on the first day.
            var days = Read(from, to).GroupBy(e => e.Start.Date < from ? from : e.Start.Date).OrderBy(d => d.Key).ToArray();
            foreach (var day in days)
            {
                _list.Children.Add(Heading(day.Key));
                foreach (var one in CalendarPane.Sorted(day)) _list.Children.Add(Pane.Row(one, day.Key));
            }
            if (days.Length > 0) return;
            var none = K.Text(W["Cal_AgendaEmpty"], 15, "DimTextBrush");
            (none.Margin, none.HorizontalAlignment) = (new(0, 24), HorizontalAlignment.Center);
            _list.Children.Add(none);
        }

        internal override void Arrived() => KeepPlace(_scroll);

        private Tap Heading(DateTime day)
        {
            bool today = day == Pane.Today;
            var culture = CultureInfo.CurrentCulture;
            var name = K.Text(today ? W["Cal_Today"] : culture.DateTimeFormat.GetDayName(day.DayOfWeek), 13, today ? "PrimaryBrush" : "MutedTextBrush");
            if (today) name.FontWeight = FontWeight.Bold;
            var words = new StackPanel
            {
                Orientation = Orientation.Horizontal, Spacing = 8,
                Children = { name, K.Text(day.ToString(culture.DateTimeFormat.MonthDayPattern, culture), 15) },
            };
            if (Holidays.NameOf(day) is { } holiday) words.Children.Add(K.Text(holiday, 13, "PrimaryBrush"));
            string heard = day.ToString("D", culture);
            var row = K.Button(words, heard, () => Pane.Show(ViewKind.Day, day), 40);
            (row.HorizontalAlignment, row.HorizontalContentAlignment) = (HorizontalAlignment.Stretch, HorizontalAlignment.Left);
            row.CornerRadius = default;
            row.BorderBrush = K.P.Flat("CardBorderBrush");
            row.BorderThickness = new(0, 0, 0, 1);
            AutomationProperties.SetHeadingLevel(row, 2);
            return row;
        }
    }
}
