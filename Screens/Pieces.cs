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

    /// <summary>The current month's name, on the brush stroke the Windows app's headings have (Controls/Marker.cs). The stroke
    /// takes no room of its own, so nothing moves for it.</summary>
    internal sealed class StrokedName : TextBlock
    {
        internal IBrush? Ink { get; init; }

        internal StrokedName() => ClipToBounds = false;

        protected override void RenderTextLayout(DrawingContext context, Point origin)
        {
            if (Ink != null && Text is { Length: > 0 } text)
            {
                var (left, edge, right) = MarkerStroke.HeadingReach(FontSize);
                var line = TextLayout.TextLines[0];
                double high = Math.Min(line.Height, FontSize * 1.3);
                var from = new Point(origin.X + line.Start - left, origin.Y + (line.Height - high) / 2 - edge);
                var pieces = new StreamGeometry();
                using (var pen = pieces.Open())
                {
                    pen.SetFillRule(FillRule.NonZero);
                    foreach (double[] p in MarkerStroke.Behind(line.Width + left + right, high + 2 * edge, text))
                    {
                        pen.BeginFigure(from + new Point(p[0], p[1]), true);
                        for (int i = 2; i < p.Length; i += 2) pen.LineTo(from + new Point(p[i], p[i + 1]));
                        pen.EndFigure(true);
                    }
                }
                context.DrawGeometry(Ink, null, pieces);
            }
            base.RenderTextLayout(context, origin);
        }
    }
}
