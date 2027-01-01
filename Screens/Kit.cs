using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using KillerFamily.Theming;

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

        /// <summary>The app's name as its sign, without the icon: the words on their border, and in 98SE in letters.</summary>
        internal Control Wordmark(double size) => !IsClassic ? new AppName(P, "The Killendar", whole: false, size) : Letters(size);

        // One line of two runs, so both words stand on the same baseline. Two blocks centered on each other
        // drop the bigger word below the smaller one.
        private TextBlock Letters(double size)
        {
            var sign = new TextBlock
            {
                FlowDirection = FlowDirection.LeftToRight, VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.NoWrap, ClipToBounds = false,
                Inlines = new()
                {
                    new Avalonia.Controls.Documents.Run("The ") { FontFamily = Punktype, FontSize = size, Foreground = P.Flat("TextBrush") },
                    new Avalonia.Controls.Documents.Run("Killendar") { FontFamily = Lacquer, FontSize = size * 1.3, Foreground = P.Flat("AccentLogo") },
                },
            };
            AutomationProperties.SetName(sign, "The Killendar");
            return sign;
        }

        /// <summary>The icon and the name in one piece. 98SE has the name in letters beside the icon, the middle of the letters
        /// level with the middle of the icon. Both typefaces keep more room above their letters than below, so a centered line looks low.</summary>
        internal Control Brand(double icon, double size, double gap)
        {
            if (!IsClassic) return new AppName(P, "The Killendar", whole: true, size);
            var line = new FormattedText("The Killendar", System.Globalization.CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface(Punktype), size, Brushes.Black);   // without a brush there is no outline
            line.SetFontFamily(Lacquer, 4, 9);
            line.SetFontSize(size * 1.3, 4, 9);
            var mark = Letters(size);
            mark.Measure(Size.Infinity);
            var shown = mark.TextLayout.TextLines[0];
            double low = line.BuildGeometry(default)!.Bounds.Center.Y - line.Baseline + shown.Baseline - shown.Height / 2;
            low += icon * 1.75 / 128;   // kd-icon.png is drawn 1.75 of its 128 pixels above its own middle, because of its shadow
            mark.Margin = new(0, -low, 0, low);
            return new StackPanel { Orientation = Orientation.Horizontal, Spacing = gap, Children = { AppIcon(icon), mark } };
        }

        /// <summary>The name of the month and the like, on a brush stroke with room for all of it. 98SE has it in the sign's typeface.</summary>
        internal TextBlock PeriodName(string text, double size)
        {
            if (!P.IsCut) return new() { Text = text, FontFamily = Lacquer, FontSize = size, Foreground = P.Flat("PeriodLabelBrush"), VerticalAlignment = VerticalAlignment.Center };
            var (left, _, right) = MarkerStroke.HeadingReach(size);
            return new StrokedName { Text = text, FontSize = size, Ink = P["TabMarkerBrush"], Foreground = P["TabMarkerTextBrush"], Margin = new(left, 0, right, 0), VerticalAlignment = VerticalAlignment.Center };
        }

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
