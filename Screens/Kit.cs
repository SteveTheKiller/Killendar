using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;

namespace Killendar.Screens
{
    /// <summary>What Killendar has of its own in the kit's Kit/Kit.cs: its sign, its icon, and what its words, colors and icons are called.</summary>
    internal sealed partial class Kit
    {
        internal const string ChosenWord = "Kc_FlagActive", ShowWord = "Phone_ShowPassword", HideWord = "Phone_HidePassword", FieldBrush = "InputFieldBrush", CloseIcon = "x", ThemeWord = "TT_Theme", AccentWord = "Color_";
        internal static string NameOf(string theme) => "Theme_" + theme;

        // Icons with a thicker line, and those that turn around where text runs from right to left.
        private static readonly HashSet<string> Dots = ["more"];
        private static readonly HashSet<string> Directions = ["left", "right", "back"];

        /// <summary>The app's name as its sign, in the two typefaces and the proportion of the Windows app.</summary>
        // One line of two runs, so both words stand on the same baseline. Two blocks centered on each other
        // drop the bigger word below the smaller one.
        internal TextBlock Wordmark(double size)
        {
            var mark = new TextBlock
            {
                FlowDirection = FlowDirection.LeftToRight,
                VerticalAlignment = VerticalAlignment.Center,
                TextWrapping = TextWrapping.NoWrap,
                ClipToBounds = false,   // a letter that hangs out of the line is not cut off
            };
            mark.Inlines = new Avalonia.Controls.Documents.InlineCollection
            {
                new Avalonia.Controls.Documents.Run("The ") { FontFamily = Punktype, FontSize = size, Foreground = P.Flat("TextBrush") },
                new Avalonia.Controls.Documents.Run("Killendar") { FontFamily = Lacquer, FontSize = size * 1.3, Foreground = P.Flat("AccentLogo") },
            };
            return mark;
        }

        /// <summary>The icon with the name beside it, the middle of its letters level with the middle of the icon.
        /// Both typefaces keep more room above their letters than below, so a centered line looks low.</summary>
        internal Control Brand(double icon, double size, double gap)
        {
            var line = new FormattedText("The Killendar", System.Globalization.CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface(Punktype), size, Brushes.Black);   // without a brush there is no outline
            line.SetFontFamily(Lacquer, 4, 9);
            line.SetFontSize(size * 1.3, 4, 9);
            var mark = Wordmark(size);
            mark.Measure(Size.Infinity);
            var shown = mark.TextLayout.TextLines[0];
            double low = line.BuildGeometry(default)!.Bounds.Center.Y - line.Baseline + shown.Baseline - shown.Height / 2;
            low += icon * 1.75 / 128;   // kd-icon.png is drawn 1.75 of its 128 pixels above its own middle, because of its shadow
            mark.Margin = new(0, -low, 0, low);
            return new StackPanel { Orientation = Orientation.Horizontal, Spacing = gap, Children = { AppIcon(icon), mark } };
        }

        /// <summary>The name of the month and the like, in the sign's own typeface.</summary>
        internal TextBlock Painted(string text, double size, string color) => new()
        {
            Text = text, FontFamily = Lacquer, FontSize = size, Foreground = P.Flat(color), VerticalAlignment = VerticalAlignment.Center,
        };

        private static Bitmap? _icon;

        internal static Image AppIcon(double size)
        {
            _icon ??= new Bitmap(AssetLoader.Open(new Uri("avares://Killendar.Screens/Assets/kd-icon.png")));
            var image = new Image { Source = _icon, Width = size, Height = size };
            RenderOptions.SetBitmapInterpolationMode(image, BitmapInterpolationMode.HighQuality);
            return image;
        }
    }
}
