using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;
using Killendar.Services;
using Xunit;

namespace Killendar.Tests
{
    /// <summary>Blood, Greed and Cyanotic are three colors of Bruised. Whoever had one of them keeps its color, and that of the
    /// categories on it.</summary>
    [Collection("Calendar settings")]
    public sealed class OldThemeNameTests
    {
        [Theory]
        [InlineData("Blood|Red|#4C2328|#DD504B|#F08A5A")]
        [InlineData("Greed|Green|#00462D|#1EA54C|#7BE06A")]
        [InlineData("Cyanotic|Blue|#003A5A|#50AEE8|#8FC4FF")]
        public void AnOldNameOpensInItsColor(string scene) => ScratchUiProcess.Run(typeof(OldThemeNameFixture), scene);

        /// <summary>A category in the accent's own color stands out from its pane at least as well as the worst of the three always did.</summary>
        [Fact]
        public void NoCategoryDrownsInAnyColorOfBruised() => ScratchUiProcess.Run(typeof(OldThemeNameFixture), "all");
    }

    public sealed class OldThemeNameFixture
    {
        public void Run(string scene) => KitTestHost.Themed(_ => { if (scene == "all") All(); else One(scene.Split('|')); });

        private static Color Shown(string hex)
        {
            CategoryDefinitions.Preview("It", hex);
            return CategoryManager.ColorOf("It");
        }

        private static Color Pane() => ((SolidColorBrush)Application.Current.FindResource("PaneBrush")).Color;
        private static Color Hex(string hex) => (Color)ColorConverter.ConvertFromString(hex);

        private static void One(string[] parts)
        {
            var (old, accent, pane, category, shown) = (parts[0], (Accent)Enum.Parse(typeof(Accent), parts[1]), Hex(parts[2]), parts[3], Hex(parts[4]));
            var saved = new Dictionary<string, string> { ["Theme"] = old };
            ThemeManager.GetSetting = key => saved.TryGetValue(key, out string? value) ? value : null;
            ThemeManager.SetSetting = (key, value) => saved[key] = value;
            void Is()
            {
                Assert.Equal((Theme.Bruised, accent), (ThemeManager.Current, ThemeManager.AccentChoiceFor(Theme.Bruised)));
                Assert.Equal(pane, Pane());
                Assert.Equal(shown, Shown(category));
                Assert.Equal(HtmlExport.KeyOf("Bruised", parts[1]), HtmlExport.ThemeKey());
            }
            ThemeManager.Initialize(); Is();
            ThemeManager.Initialize(); Is();
            Assert.Equal(old, saved["Theme"]);
            ThemeManager.Apply(Theme.Dark);
            Assert.Equal(Hex(category), Shown(category));
            ThemeManager.Apply(Theme.Bruised); Is();
            ThemeManager.Initialize(); Is();
        }

        private static void All()
        {
            string[] seeded = ["#DD504B", "#E8962C", "#E8D44B", "#1EA54C", "#50AEE8", "#B982E3"];
            ThemeManager.Apply(Theme.Bruised);
            foreach (Accent accent in Enum.GetValues(typeof(Accent)))
            {
                ThemeManager.ApplyAccent(Theme.Bruised, accent);
                var shown = new HashSet<Color>();
                foreach (string hex in seeded)
                {
                    var color = Shown(hex);
                    Assert.True(shown.Add(color), $"Two categories look the same on {accent}.");
                    double contrast = ColorContrast.Contrast(color, Pane());
                    Assert.True(contrast >= 2.7, $"{hex} on {accent}: {contrast:0.00}");
                }
                string? own = accent switch { Accent.Red => seeded[0], Accent.Orange => seeded[1], Accent.Yellow => seeded[2], Accent.Green => seeded[3], Accent.Blue => seeded[4], Accent.Purple => seeded[5], _ => null };
                if (own != null) Assert.True(ColorContrast.Contrast(Shown(own), Pane()) >= 5, $"{own} on its own pane");
            }
        }
    }
}
