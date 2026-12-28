using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace KillerFamily.Windowing
{
    /// <summary>
    /// The one way a title bar grows with the app size: the icon, the name, everything that rides in the bar and the window's
    /// buttons, as one piece, in every theme. At 100% nothing is touched. 98SE's buttons keep their Windows 98 size there, also
    /// in a bar that tabs make taller, and grow from it with the rest. They never fill the bar.
    /// </summary>
    /// <remarks>
    /// Call Grow when the app size, the theme or the display's scale changes, once the window is loaded, and when what is in
    /// the bar changes its height:
    ///   double bar = TitleBarSize.Grow(TitleBarParts, tall, _appScale, classic);
    /// Then give the bar's row that height, and take it for WindowChrome's CaptionHeight, which counts from the window's own
    /// frame. The parts are laid out in the bar's own units: divide a width on the screen by TitleTabs.BarScale to compare the two.
    /// A bar whose parts sit in several grids passes the others too. Nothing that Grow scales may have a LayoutTransform of
    /// its own or stand inside something the app scales.
    /// </remarks>
    public static class TitleBarSize
    {
        private static readonly string[] ButtonSizes = { "CaptionButtonWidth", "CaptionButtonHeight" };

        /// <param name="parts">The grid with everything that is in the bar.</param>
        /// <param name="tall">The bar's height at 100%: the theme's TitleBarHeight, or in 98SE the height its tabs need (TitleTabs.ClassicBar).</param>
        /// <param name="others">More grids with parts of the bar, where one can't hold them all.</param>
        /// <returns>The bar's height in the window, a whole number of pixels off 100%.</returns>
        public static double Grow(Grid parts, double tall, double appSize, bool classic, params Grid[] others)
        {
            double scale = TitleTabs.BarScale(appSize, classic), display = VisualTreeHelper.GetDpi(parts).DpiScaleY;
            // 98SE's tabs are a whole number of units tall, so its bar never loses part of one.
            double pixels = tall * scale * display, height = scale == 1 ? tall : (classic ? Math.Ceiling(pixels - 0.01) : Math.Round(pixels)) / display;
            Fit(parts, scale, display, classic);
            foreach (var other in others) Fit(other, scale, display, classic);
            return height;
        }

        private static void Fit(Grid parts, double scale, double display, bool classic)
        {
            if ((parts.LayoutTransform is ScaleTransform now ? now.ScaleX : 1) != scale)
            {
                parts.LayoutTransform = scale == 1 ? Transform.Identity : new ScaleTransform(scale, scale);
                // Rounding counts in the bar's own units, which aren't pixels off 100%, and letters are smooth there, as in the page.
                if (scale == 1)
                {
                    parts.ClearValue(FrameworkElement.UseLayoutRoundingProperty);
                    parts.ClearValue(TextOptions.TextFormattingModeProperty);
                }
                else
                {
                    parts.UseLayoutRounding = false;
                    TextOptions.SetTextFormattingMode(parts, TextFormattingMode.Ideal);
                }
#if !(NET48 || WINDOWS)
                // Avalonia measures nothing again when rounding goes or comes back. A name laid out at another app size kept its
                // fraction of a pixel at 100%, and moved everything beside it off the pixels.
                foreach (var part in Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(parts)) (part as Avalonia.Layout.Layoutable)?.InvalidateMeasure();
#endif
            }
            // Off 100% 98SE's buttons are whole pixels, or one of 17.6 is wider than the next. The size to start from is the theme's,
            // or the app's own where it sets one above the bar. It is set on the bar, so the cards' close buttons keep theirs.
            var above = VisualTreeHelper.GetParent(parts) as FrameworkElement;
            foreach (string key in ButtonSizes)
            {
                if (!classic || scale == 1 || !(above?.TryFindResource(key) is double size)) parts.Resources.Remove(key);
                else
                {
                    double pixels = Math.Round(size * scale * display) / (scale * display);
                    if (!(parts.Resources[key] is double was && was == pixels)) parts.Resources[key] = pixels;
                }
            }
        }
    }
}
