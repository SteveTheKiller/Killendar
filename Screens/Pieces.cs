using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using KillerFamily.Theming;
using Killendar.Models;
using Killendar.Views;

namespace Killendar.Screens
{
    /// <summary>Cuts an appointment out of paper, in the shape it has in the Windows app (Views/AppointmentCut.cs). 98SE has none.</summary>
    internal static class Piece
    {
        /// <summary>Cuts it whenever it has a new size. The parameters are those of AppointmentCut.Corners.</summary>
        internal static void CutOut(Tap chip, CalendarEvent one, bool level, bool wentBefore, bool goesOn)
        {
            int key = AppointmentCut.Key(one);
            chip.SizeChanged += (_, e) => chip.Clip = new PolylineGeometry(Corners(key, e.NewSize, level, wentBefore, goesOn), true);
        }

        internal static Point[] Corners(int key, Size size, bool level, bool wentBefore, bool goesOn)
        {
            double[] c = AppointmentCut.Corners(key, size.Width, size.Height, level, wentBefore, goesOn);
            return [new(c[0], c[1]), new(c[2], c[3]), new(c[4], c[5]), new(c[6], c[7])];
        }

        /// <summary>A day's name over its column in the month, on a loose piece of paper with a gap all round. It can't be tapped, so it
        /// has the film grain. The weekday says how it is cut.</summary>
        internal static Panel OfDay(Palette look, DayOfWeek day, Control name)
        {
            var piece = new Panel { Margin = new(1.5, 2, 1.5, 3), Background = look["DayHeadBrush"], Children = { new Grain(look), name } };
            piece.SizeChanged += (_, e) =>
            {
                var c = Cut.Corners((int)day, e.NewSize.Width, e.NewSize.Height);
                // Cut's piece reaches past its box. This one lies inside it, so the gaps stay open.
                double left = Math.Min(c[0].X, c[3].X), right = Math.Max(c[1].X, c[2].X) - e.NewSize.Width, top = Math.Min(c[0].Y, c[1].Y), foot = Math.Max(c[2].Y, c[3].Y) - e.NewSize.Height;
                for (int i = 0; i < 4; i++) c[i] -= new Point(i is 0 or 3 ? left : right, i < 2 ? top : foot);
                piece.Clip = new PolylineGeometry(c, true);
            };
            return piece;
        }

        /// <summary>The accent at the start of an appointment without a category, along its slanted side.</summary>
        internal sealed class Edge(IBrush accent, double wide, CalendarEvent one, bool level, bool wentBefore, bool goesOn) : Control
        {
            public override void Render(DrawingContext drawing)
            {
                var c = Corners(AppointmentCut.Key(one), Bounds.Size, level, wentBefore, goesOn);
                // Its ends go past the piece, which trims them.
                drawing.DrawGeometry(accent, null, new PolylineGeometry([new(c[0].X, 0), new(c[0].X + wide, 0), new(c[3].X + wide, Bounds.Height), new(c[3].X, Bounds.Height)], true));
            }
        }
    }

    /// <summary>The current month's name and the period's, on the brush stroke the Windows app's headings have (Controls/Marker.cs).
    /// The stroke takes no room of its own, so nothing moves for it. Exposure has a ring of pencil around the name instead.</summary>
    internal sealed class StrokedName : TextBlock
    {
        private readonly IBrush _ink;
        private readonly bool _ring;

        internal StrokedName(Palette palette, string text, double size)
        {
            (_ink, _ring) = (palette["TabMarkerBrush"], palette.HasPencil);
            (Text, FontSize, Foreground, ClipToBounds) = (text, size, palette["TabMarkerTextBrush"], false);
            VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center;
        }

        /// <summary>How far the stroke or the ring goes past the name.</summary>
        internal (double Left, double Edge, double Right) Reach => _ring ? MarkerStroke.RingReach(FontSize) : MarkerStroke.HeadingReach(FontSize);

        protected override void RenderTextLayout(DrawingContext context, Point origin)
        {
            if (Text is { Length: > 0 } text)
            {
                var (left, edge, right) = Reach;
                var line = TextLayout.TextLines[0];
                double high = Math.Min(line.Height, FontSize * 1.3);
                var from = new Point(origin.X + line.Start - left, origin.Y + (line.Height - high) / 2 - edge);
                var pieces = new StreamGeometry();
                using (var pen = pieces.Open())
                {
                    pen.SetFillRule(FillRule.NonZero);
                    double wide = line.Width + left + right;
                    high += 2 * edge;
                    foreach (double[] p in _ring ? MarkerStroke.Ring(wide, high, text) : MarkerStroke.Behind(wide, high, text))
                    {
                        pen.BeginFigure(from + new Point(p[0], p[1]), true);
                        for (int i = 2; i < p.Length; i += 2) pen.LineTo(from + new Point(p[i], p[i + 1]));
                        pen.EndFigure(true);
                    }
                }
                context.DrawGeometry(_ink, null, pieces);
            }
            base.RenderTextLayout(context, origin);
        }
    }
}
