using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Killendar.Services;
using Xunit;

namespace Killendar.Tests
{
    /// <summary>What ThemeManager has to supply for the shared styles to draw whole: these look at the laid out
    /// and drawn control, because a missing theme key gives no error.</summary>
    [Collection("Calendar settings")]
    public sealed class ThemeSync201Tests
    {
        /// <summary>A sideways scroll bar floats over the content. Only 98SE keeps a row for it.</summary>
        [Theory]
        [InlineData("Dark", true)]
        [InlineData("Light", true)]
        [InlineData("SE98", false)]
        public void ASidewaysScrollBarFloatsOverTheContent(string theme, bool floats)
            => ScratchUiProcess.Run(typeof(ThemeSyncFixture), "scroll|" + theme + "|" + floats);

        /// <summary>Two closed view tabs are parted by a line that is there at the foot and gone at the top.</summary>
        [Theory]
        [InlineData("Dark")]
        [InlineData("Light")]
        public void AClosedViewTabHasADividerThatFadesUpward(string theme)
            => ScratchUiProcess.Run(typeof(ThemeSyncFixture), "divider|" + theme + "|");
    }

    public sealed class ThemeSyncFixture
    {
        public void Run(string scenario)
        {
            var parts = scenario.Split('|');
            KitTestHost.Sta(() =>
            {
                System.IO.Packaging.PackUriHelper.Create(new Uri("file:///theme.html"));   // registers pack: before any theme code
                var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
                foreach (string resource in new[] { "Themes/Dark.xaml", "Controls/Controls.xaml", "Controls/AppStyles.xaml", "Strings/en-US.xaml" })
                    app.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("/Killendar;component/" + resource, UriKind.Relative) });
                AppTheme.Configure();
                ThemeManager.GetSetting = _ => null!;
                ThemeManager.SetSetting = (_, _) => { };
                ThemeManager.Apply((Theme)Enum.Parse(typeof(Theme), parts[1]));
                if (parts[0] == "scroll") Scroll(app, bool.Parse(parts[2]));
                else Divider(app);
            });
        }

        private static void Scroll(Application app, bool floats)
        {
            var viewer = new ScrollViewer
            {
                Style = (Style)app.FindResource("ShadowScrollViewer"),
                HorizontalScrollBarVisibility = ScrollBarVisibility.Visible,
                VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
                Content = new Border { Width = 900, Height = 50 },
            };
            LayOut(viewer, 300, 200);
            Assert.Equal(Visibility.Visible, viewer.ComputedHorizontalScrollBarVisibility);
            if (floats) Assert.Equal(200, viewer.ViewportHeight, 1);
            else Assert.True(viewer.ViewportHeight < 190, "98SE's scroll bar has no row of its own: " + viewer.ViewportHeight);
        }

        private static void Divider(Application app)
        {
            var tab = new Button { Style = (Style)app.FindResource("ViewTab"), Content = "Week" };
            LayOut(tab, 90, 32);
            var bitmap = new RenderTargetBitmap(90, 32, 96, 96, PixelFormats.Pbgra32);
            bitmap.Render(tab);
            var pixels = new byte[90 * 32 * 4];
            bitmap.CopyPixels(pixels, 90 * 4, 0);
            int foot = StrongestStep(pixels, 26), top = StrongestStep(pixels, 4);
            Assert.True(foot >= 12, "The closed tab draws no divider at its foot (step " + foot + ").");
            Assert.True(top < foot / 2, "The divider does not fade toward the top (top " + top + ", foot " + foot + ").");
        }

        // The biggest change between neighboring pixels over the tab's last columns, past its caption.
        private static int StrongestStep(byte[] pixels, int row)
        {
            int strongest = 0;
            for (int x = 80; x < 90; x++)
                for (int channel = 0; channel < 4; channel++)
                {
                    int at = (row * 90 + x) * 4 + channel;
                    strongest = Math.Max(strongest, Math.Abs(pixels[at] - pixels[at - 4]));
                }
            return strongest;
        }

        private static void LayOut(FrameworkElement element, double width, double height)
        {
            element.Width = width;
            element.Height = height;
            element.Measure(new Size(width, height));
            element.Arrange(new Rect(0, 0, width, height));
            element.UpdateLayout();
        }
    }
}
