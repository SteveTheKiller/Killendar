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
    /// the main window's own markup in a bar of the theme's height, without a window. KILLENDAR_TITLEICON_SHOTS names
    /// a folder for the pictures.</summary>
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
            => ScratchUiProcess.Run(typeof(TitleIconFixture), theme + "|" + icon + "|4|" + KitTestHost.Root());

        /// <summary>98SE's 19px icon is centered in its 22px caption, with the odd pixel above it.</summary>
        [Fact]
        public void TheNinetyEightIconIsCentered()
            => ScratchUiProcess.Run(typeof(TitleIconFixture), "SE98|PlainTitleIcon|2|" + KitTestHost.Root());
    }

    public sealed class TitleIconFixture
    {
        private static readonly XNamespace X = "http://schemas.microsoft.com/winfx/2006/xaml";

        public void Run(string scenario)
        {
            var parts = scenario.Split('|');
            KitTestHost.Sta(() =>
            {
                System.IO.Packaging.PackUriHelper.Create(new Uri("file:///title.html"));   // registers pack: before any theme code
                var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
                foreach (string resource in new[] { "Themes/Dark.xaml", "Controls/Controls.xaml", "Controls/AppStyles.xaml", "Strings/en-US.xaml" })
                    app.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("/Killendar;component/" + resource, UriKind.Relative) });
                AppTheme.Configure();
                ThemeManager.GetSetting = _ => null!;
                ThemeManager.SetSetting = (_, _) => { };
                ThemeManager.Apply((Theme)Enum.Parse(typeof(Theme), parts[0]));

                var logo = Logo(parts[3], parts[1]);
                var icon = logo.Children.OfType<AppIcon>().Single();
                icon.Source = BitmapDecoder.Create(new Uri("pack://application:,,,/Killendar;component/Resources/kd-icon.ico"),
                    BitmapCreateOptions.None, BitmapCacheOption.OnLoad).Frames[0];
                double height = (double)app.FindResource("TitleBarHeight");
                // Taller than the bar, because the icon hangs past it into the toolbar.
                var bar = new Grid { Height = height, VerticalAlignment = VerticalAlignment.Top, Background = (Brush)app.FindResource("TitleBarBrush") };
                bar.Children.Add(logo);
                var host = new Grid { UseLayoutRounding = true, Width = 200, Height = 40, Children = { bar } };
                host.Measure(new Size(200, 40));
                host.Arrange(new Rect(0, 0, 200, 40));
                host.UpdateLayout();

                var box = icon.TransformToAncestor(host).TransformBounds(new Rect(icon.RenderSize));
                string measured = $"{parts[0]} {parts[1]}: bar {height}, icon {box.Top} to {box.Bottom}, left {box.Left}";
                if (Environment.GetEnvironmentVariable("KILLENDAR_TITLEICON_SHOTS") is { Length: > 0 } shots)
                {
                    Directory.CreateDirectory(shots);
                    Save(host, Path.Combine(shots, parts[0] + "-" + parts[1] + ".png"));
                    File.WriteAllText(Path.Combine(shots, parts[0] + "-" + parts[1] + ".txt"), measured);
                }
                Assert.True(box.Top == double.Parse(parts[2]), measured + ", want the top at " + parts[2]);
            });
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

        private static void Save(FrameworkElement host, string path)
        {
            var bitmap = new RenderTargetBitmap(200, 40, 96, 96, PixelFormats.Pbgra32);
            bitmap.Render(host);
            var png = new PngBitmapEncoder();
            png.Frames.Add(BitmapFrame.Create(bitmap));
            using var file = File.Create(path);
            png.Save(file);
        }
    }
}
