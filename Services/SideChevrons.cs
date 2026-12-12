using System.Windows;

namespace Killendar.Services
{
    /// <summary>
    /// The icon font's side chevrons by where they point in the layout. A right-to-left window trades the places of
    /// the previous and next buttons, but the font's glyphs are pictures and stay as drawn, so each needs the other one.
    /// </summary>
    internal static class SideChevrons
    {
        private const string PointsLeft = "", PointsRight = "";

        /// <summary>Toward the layout's start: the left, or the right where the window reads from there.</summary>
        internal static string Back(FlowDirection flow) => flow == FlowDirection.RightToLeft ? PointsRight : PointsLeft;

        /// <summary>Toward the layout's end.</summary>
        internal static string Forward(FlowDirection flow) => flow == FlowDirection.RightToLeft ? PointsLeft : PointsRight;
    }
}
