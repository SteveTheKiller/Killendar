using System.Windows.Controls;
using System.Windows.Input;

namespace Killendar.Views
{
    /// <summary>
    /// A Month day's event list. It still takes keyboard focus on a click, but it does not mark
    /// the click handled the way a plain ScrollViewer does, so the click carries on to the day
    /// cell and opens that day. The list fills everything below the date number, and with a plain
    /// ScrollViewer only the strip holding the number opened the day. A chip still stops its own
    /// click before it gets here.
    /// </summary>
    internal sealed class DayScrollViewer : ScrollViewer
    {
        // WPF's own step. The family's 120 (Controls/WheelScroll.cs) is more than a cell shows in all but
        // a very tall window, so a turn of the wheel would jump past appointments.
        private const double Notch = 48;

        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e) => Focus();

        // The preview, because the family's handler for every ScrollViewer comes before OnMouseWheel.
        protected override void OnPreviewMouseWheel(MouseWheelEventArgs e)
        {
            if (ScrollableHeight <= 0 || Keyboard.Modifiers != ModifierKeys.None) return;
            KillerFamily.Controls.WheelScroll.By(this, -Notch * e.Delta / Mouse.MouseWheelDeltaForOneLine);
            e.Handled = true;
        }
    }
}
