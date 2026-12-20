using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Xml.Linq;
using Killendar.Controls;
using Killendar.Services;
using Xunit;

namespace Killendar.Tests
{
    /// <summary>The icon's place in the title bar and in the What's new header, which copies it. Lays out and draws
    /// the main window's own markup in a bar of the theme's height, without a window.</summary>
    [Collection("Calendar settings")]
    public sealed class TitleIconTests
    {
        /// <summary>KillerPDF's place: the 27px icon starts 4px under the top of the 29px bar.</summary>
        [Theory]
        [InlineData("Dark", "WordmarkTitleIcon")]
        [InlineData("Light", "WordmarkTitleIcon")]
        [InlineData("Dark", "WhatsNewTitleIcon")]
        [InlineData("Light", "WhatsNewTitleIcon")]
        public void TheIconStartsFourPixelsDown(string theme, string icon)
            => ScratchUiProcess.Run(typeof(TitleIconFixture), "icon|" + theme + "|" + icon + "|4|" + KitTestHost.Root());

        /// <summary>98SE's 19px icon is centered in its 22px caption, with the odd pixel above it.</summary>
        [Fact]
        public void TheNinetyEightIconIsCentered()
            => ScratchUiProcess.Run(typeof(TitleIconFixture), "icon|SE98|PlainTitleIcon|2|" + KitTestHost.Root());

        /// <summary>The name's first drawn row at 100, 125, 150, 175 and 200% is the one 2.0.0 shipped. The icon's margin
        /// sets the row's height, so changing it can shift the name by a pixel.</summary>
        [Theory]
        [InlineData("Dark", "WordmarkTitleIcon", "6 9 10 13 14")]
        [InlineData("Dark", "WhatsNewTitleIcon", "6 9 10 13 14")]
        [InlineData("SE98", "PlainTitleIcon", "7 8 10 12 13")]
        public void TheNameStaysWhereItShipped(string theme, string icon, string rows)
            => ScratchUiProcess.Run(typeof(TitleIconFixture), "name|" + theme + "|" + icon + "|" + rows + "|" + KitTestHost.Root());
    }

    public sealed class TitleIconFixture
    {
        private static readonly XNamespace X = "http://schemas.microsoft.com/winfx/2006/xaml";

        public void Run(string scenario)
        {
            var parts = scenario.Split('|');
            string theme = parts[1], name = parts[2], root = parts[4];
            KitTestHost.Sta(() =>
            {
                System.IO.Packaging.PackUriHelper.Create(new Uri("file:///title.html"));   // registers pack: before any theme code
                var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
                foreach (string resource in new[] { "Themes/Dark.xaml", "Controls/Controls.xaml", "Controls/AppStyles.xaml", "Strings/en-US.xaml" })
                    app.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("/Killendar;component/" + resource, UriKind.Relative) });
                AppTheme.Configure();
                ThemeManager.GetSetting = _ => null!;
                ThemeManager.SetSetting = (_, _) => { };
                ThemeManager.Apply((Theme)Enum.Parse(typeof(Theme), theme));

                if (parts[0] == "icon")
                {
                    var drawn = Draw(app, root, name, 1);
                    Assert.True(drawn.IconTop == double.Parse(parts[3]), theme + " " + name + ": " + drawn + ", want the icon at " + parts[3]);
                    return;
                }
                var all = new[] { 1, 1.25, 1.5, 1.75, 2 }.Select(scale => Draw(app, root, name, scale)).ToList();
                Assert.True(string.Join(" ", all.Select(d => d.First)) == parts[3],
                    theme + " " + name + ", want the name's first rows at " + parts[3] + ": " + string.Join("; ", all));
            });
        }

        /// <summary>What was drawn, in device pixels.</summary>
        private sealed class Drawn
        {
            public double IconTop, IconBottom;
            public int First = -1, Last = -1;   // the name's rows
            public override string ToString() => $"icon {IconTop} to {IconBottom}, name {First} to {Last}";
        }

        private static Drawn Draw(Application app, string root, string name, double scale)
        {
            const double wide = 200, tall = 40;   // taller than the bar, because the icon hangs past it into the toolbar
            var logo = Logo(root, name);
            var icon = logo.Children.OfType<AppIcon>().Single();
            icon.Source = BitmapDecoder.Create(new Uri("pack://application:,,,/Killendar;component/Resources/kd-icon.ico"),
                BitmapCreateOptions.None, BitmapCacheOption.OnLoad).Frames[0];
            var bar = new Grid { Height = (double)app.FindResource("TitleBarHeight"), VerticalAlignment = VerticalAlignment.Top };
            bar.Children.Add(logo);
            var host = new Grid { UseLayoutRounding = true, Width = wide, Height = tall, Children = { bar } };
            TextOptions.SetTextFormattingMode(host, TextFormattingMode.Display);   // as the window does
            VisualTreeHelper.SetRootDpi(host, new DpiScale(scale, scale));
            host.Measure(new Size(wide, tall));
            host.Arrange(new Rect(0, 0, wide, tall));
            host.UpdateLayout();

            var box = icon.TransformToAncestor(host).TransformBounds(new Rect(icon.RenderSize));
            // AppIcon draws on whole device pixels.
            var drawn = new Drawn
            {
                IconTop = Math.Round(box.Top * scale, MidpointRounding.AwayFromZero),
                IconBottom = Math.Round(box.Top * scale, MidpointRounding.AwayFromZero) + Math.Round(box.Height * scale, MidpointRounding.AwayFromZero),
            };
            int width = (int)(wide * scale), height = (int)(tall * scale), left = (int)Math.Ceiling(box.Right * scale);
            var bitmap = new RenderTargetBitmap(width, height, 96 * scale, 96 * scale, PixelFormats.Pbgra32);
            bitmap.Render(host);
            int stride = (width - left) * 4;
            var pixels = new byte[stride * height];
            bitmap.CopyPixels(new Int32Rect(left, 0, width - left, height), pixels, stride, 0);
            for (int y = 0; y < height; y++)
            {
                bool ink = false;
                for (int at = y * stride + 3; at < (y + 1) * stride; at += 4) ink |= pixels[at] > 200;   // past the soft shadow
                if (!ink) continue;
                if (drawn.First < 0) drawn.First = y;
                drawn.Last = y;
            }
            return drawn;
        }

        /// <summary>The row around the named icon, from the main window's markup, without its event handlers.</summary>
        private static StackPanel Logo(string root, string icon)
        {
            var xaml = XDocument.Load(Path.Combine(root, "Shell", "MainWindow.xaml"));
            var row = new XElement(xaml.Descendants().Single(e => (string?)e.Attribute(X + "Name") == icon).Parent!);
            foreach (var attribute in row.DescendantsAndSelf().Attributes().ToList())
                if (attribute.Name == X + "Name" || attribute.Name.LocalName is "PreviewMouseWheel" or "MouseLeftButtonDown" ||
                    attribute.Name.NamespaceName.StartsWith("clr-namespace:", StringComparison.Ordinal))
                    attribute.Remove();
            // Named here, or the copied element makes the icon's namespace the default and DynamicResource is lost.
            row.SetAttributeValue(XNamespace.Xmlns + "icons", "clr-namespace:Killendar.Controls");
            return (StackPanel)XamlReader.Parse(row.ToString().Replace("clr-namespace:Killendar.Controls", "clr-namespace:Killendar.Controls;assembly=Killendar"));
        }
    }
}
