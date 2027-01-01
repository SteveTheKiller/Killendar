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

        /// <summary>The app's name as its sign, without the icon: the words on their border.</summary>
        internal Control Wordmark(double size) => new AppName(P, "The Killendar", whole: false, size);

        /// <summary>The icon and the name in one piece.</summary>
        internal Control Brand(double size) => new AppName(P, "The Killendar", whole: true, size);

        /// <summary>The name of the month and the like, on a brush stroke with room for all of it. 98SE has it in Lacquer.</summary>
        internal TextBlock PeriodName(string text, double size)
        {
            if (!P.IsCut) return new() { Text = text, FontFamily = Lacquer, FontSize = size, Foreground = P.Flat("PeriodLabelBrush"), VerticalAlignment = VerticalAlignment.Center };
            var name = new StrokedName(P, text, size);
            double over = P.HasPencil ? name.Reach.Edge : 0;   // a ring goes over and under the words, where the Viewbox around them would cut it off
            name.Margin = new(name.Reach.Left, over, name.Reach.Right, over);
            return name;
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
