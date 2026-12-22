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

        /// <summary>Chinese, Japanese and Korean characters fill their box, so titles and headings draw them at 90%
        /// and menus and buttons, which are small already, at full size.</summary>
        [Theory]
        [InlineData("ja-JP", "\u6708\u66DC")]
        [InlineData("zh-CN", "\u6708\u5386")]
        [InlineData("zh-TW", "\u6708\u66C6")]
        [InlineData("ko-KR", "\uC6D4\uC77C")]
        [InlineData("en-US", "\u6708\u66DC")]
        public void TitlesDrawCjkAtNinetyPercent(string language, string text)
            => ScratchUiProcess.Run(typeof(ThemeSyncFixture), "cjk|Dark|" + language + "|" + text);

        /// <summary>98SE names one face with no Chinese, Japanese or Korean in it, so the language's own face follows it.</summary>
        [Fact]
        public void NinetyEightFollowsItsFaceWithTheLanguagesOwn()
            => ScratchUiProcess.Run(typeof(ThemeSyncFixture), "se98|SE98|");

        /// <summary>English and Traditional Chinese share their fonts but not the gap above a toolbar caption.</summary>
        [Fact]
        public void ChangingToTraditionalChineseMovesTheToolbarCaptions()
            => ScratchUiProcess.Run(typeof(ThemeSyncFixture), "gap|Dark|");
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
                else if (parts[0] == "divider") Divider(app);
                else if (parts[0] == "cjk") Cjk(parts[2], parts[3]);
                else if (parts[0] == "se98") NinetyEight(app);
                else CaptionGap(app);
            });
        }

        private static void Cjk(string language, string text)
        {
            ThemeManager.SetUiLanguage(language);
            double plain = WidthOf(new FontFamily(UiFontStack.Fallbacks(language)), text);
            Assert.Equal(0.9, WidthOf(ThemeManager.KillerSansTitleStack, text) / plain, 2);
            Assert.Equal(0.9, WidthOf(ThemeManager.LacquerHeadingStack, text) / plain, 2);
            Assert.Equal(1.0, WidthOf(ThemeManager.KillerSansUiStack, text) / plain, 2);
            // The Latin text beside it keeps the app's own face and size.
            Assert.Equal(WidthOf(ThemeManager.KillerSansFont, "Killendar 2026"), WidthOf(ThemeManager.KillerSansTitleStack, "Killendar 2026"), 2);
        }

        private static double WidthOf(FontFamily family, string text) =>
            new FormattedText(text, System.Globalization.CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                new Typeface(family, FontStyles.Normal, FontWeights.Normal, FontStretches.Normal), 100, Brushes.Black, 1.0).WidthIncludingTrailingWhitespace;

        private static void NinetyEight(Application app)
        {
            ThemeManager.SetUiLanguage("ja-JP");
            foreach (string key in new[] { "ChromeFontFamily", "MenuFontFamily" })
            {
                string source = ((FontFamily)app.FindResource(key)).Source;
                Assert.StartsWith("Microsoft Sans Serif", source);
                Assert.Contains("Yu Gothic UI", source);
            }
        }

        private static void CaptionGap(Application app)
        {
            ThemeManager.SetUiLanguage("en-US");
            double english = ((Thickness)app.FindResource("ToolbarCaptionUnderMargin")).Top;
            ThemeManager.SetUiLanguage("zh-TW");
            Assert.Equal(english + 3, ((Thickness)app.FindResource("ToolbarCaptionUnderMargin")).Top);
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
