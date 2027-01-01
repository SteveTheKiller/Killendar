using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using KillerFamily.Controls;

namespace Killendar.Screens
{
    /// <summary>The app's icon and name on the first screens, in one piece. In portrait the icon is over the name, and sideways or
    /// with little height, as while the keyboard is open, it is the one-line logo.</summary>
    internal sealed class OpeningName : Panel
    {
        // The height it takes in portrait. The piece is taller and reaches up from there, so what is under it stands where it
        // stood while the icon and the name were apart.
        private const double Room = 76 + 53, Least = 600;
        private readonly double _room;
        private readonly AppName _tall, _line;

        /// <param name="page">The page it stands on, whose size says which of the two it is.</param>
        /// <param name="kit">The colors.</param>
        /// <param name="gap">The room between two things on that page.</param>
        internal OpeningName(Control page, Kit kit, double gap)
        {
            _room = Room + gap;
            _tall = new AppName(kit.P, "The Killendar", whole: true, 38.3, WordmarkArtOpening.Own);
            _line = new AppName(kit.P, "The Killendar", whole: true, 25);
            _tall.HorizontalAlignment = _line.HorizontalAlignment = HorizontalAlignment.Center;
            Children.AddRange([_tall, _line]);
            Turn(page.Bounds.Size);
            page.PropertyChanged += (_, e) => { if (e.Property == BoundsProperty && page.Bounds.Width > 0) Turn(page.Bounds.Size); };
        }

        private void Turn(Size page) => _line.IsVisible = !(_tall.IsVisible = page == default || page.Height >= Least && page.Height > page.Width);

        protected override Size MeasureOverride(Size room)
        {
            var shown = _tall.IsVisible ? _tall : _line;
            shown.Measure(room);
            return _tall.IsVisible ? new(shown.DesiredSize.Width, _room) : shown.DesiredSize;
        }

        protected override Size ArrangeOverride(Size size)
        {
            var shown = _tall.IsVisible ? _tall : _line;
            shown.Arrange(new(0, size.Height - shown.DesiredSize.Height, size.Width, shown.DesiredSize.Height));
            return size;
        }
    }
}
