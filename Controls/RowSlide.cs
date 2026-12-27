using System.Windows;
using System.Windows.Media.Animation;

namespace Killendar.Controls
{
    /// <summary>Shows or hides a group of rows by sliding it open or shut, with everything under it moving along.</summary>
    internal sealed class RowSlide(FrameworkElement rows)
    {
        private bool _shown;

        internal void Show(bool shown, bool slide)
        {
            if (shown == _shown && slide) return;   // on its way there, or there already
            _shown = shown;
            bool visible = rows.Visibility == Visibility.Visible;
            if (!slide || !Anim.Enabled || (!shown && !visible)) { Land(); return; }

            double from = visible ? rows.ActualHeight : 0, to = 0;
            if (shown)
            {
                rows.BeginAnimation(FrameworkElement.MaxHeightProperty, null);
                rows.MaxHeight = double.PositiveInfinity;
                rows.Visibility = Visibility.Visible;
                rows.UpdateLayout();
                to = rows.ActualHeight;
            }
            rows.ClipToBounds = true;
            var move = new DoubleAnimation(from, to, Anim.Length(Anim.SlideMs)) { EasingFunction = Anim.SlideEase };
            move.Completed += (_, _) => { if (_shown == shown) Land(); };
            rows.BeginAnimation(FrameworkElement.MaxHeightProperty, move);
        }

        private void Land()
        {
            rows.BeginAnimation(FrameworkElement.MaxHeightProperty, null);
            rows.MaxHeight = double.PositiveInfinity;
            rows.ClipToBounds = false;
            rows.Visibility = _shown ? Visibility.Visible : Visibility.Collapsed;
        }
    }
}
