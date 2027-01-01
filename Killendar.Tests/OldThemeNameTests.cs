using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;
using Killendar.Services;
using Xunit;

namespace Killendar.Tests
{
    /// <summary>Blood, Greed and Cyanotic are three colors of Bruised, and Malaise and Ectoplasm two of Delirium. Whoever had one of
    /// them keeps its color, and that of the categories on it.</summary>
    [Collection("Calendar settings")]
    public sealed class OldThemeNameTests
    {
        [Theory]
        [InlineData("Blood|Bruised|Red|#4C2328|#DD504B|#F08A5A")]
        [InlineData("Greed|Bruised|Green|#00462D|#1EA54C|#7BE06A")]
        [InlineData("Cyanotic|Bruised|Blue|#003A5A|#50AEE8|#8FC4FF")]
        [InlineData("Malaise|Delirium|Teal|#232A2B|#DD504B|#DD504B")]
        [InlineData("Ectoplasm|Delirium|Purple|#293C3F|#DD504B|#DD504B")]
        public void AnOldNameOpensInItsColor(string scene) => ScratchUiProcess.Run(typeof(OldThemeNameFixture), scene);

        /// <summary>What the calendar draws in the accent or on an appointment reads in all eight colors of Delirium.</summary>
        [Fact]
        public void TheCalendarReadsInEveryColorOfDelirium() => ScratchUiProcess.Run(typeof(OldThemeNameFixture), "delirium");

        /// <summary>A category in the accent's own color stands out from its pane at least as well as the worst of the three always did.</summary>
        [Fact]
        public void NoCategoryDrownsInAnyColorOfBruised() => ScratchUiProcess.Run(typeof(OldThemeNameFixture), "all");
    }

    public sealed class OldThemeNameFixture
    {
        public void Run(string scene) => KitTestHost.Themed(_ => { if (scene == "all") All(); else if (scene == "delirium") Delirium(); else One(scene.Split('|')); });

        private static Color Shown(string hex)
        {
            CategoryDefinitions.Preview("It", hex);
            return CategoryManager.ColorOf("It");
        }

        private static Color Of(string brush) => ((SolidColorBrush)Application.Current.FindResource(brush)).Color;
        private static Color Pane() => Of("PaneBrush");
        private static Color Hex(string hex) => (Color)ColorConverter.ConvertFromString(hex);

        private static void One(string[] parts)
        {
            var (old, theme, accent, pane, category, shown) = (parts[0], (Theme)Enum.Parse(typeof(Theme), parts[1]), (Accent)Enum.Parse(typeof(Accent), parts[2]), Hex(parts[3]), parts[4], Hex(parts[5]));
            var saved = new Dictionary<string, string> { ["Theme"] = old };
            ThemeManager.GetSetting = key => saved.TryGetValue(key, out string? value) ? value : null;
            ThemeManager.SetSetting = (key, value) => saved[key] = value;
            void Is()
            {
                Assert.Equal((theme, accent), (ThemeManager.Current, ThemeManager.AccentChoiceFor(theme)));
                Assert.Equal(pane, Pane());
                Assert.Equal(shown, Shown(category));
                Assert.Equal(HtmlExport.KeyOf(parts[1], parts[2]), HtmlExport.ThemeKey());
            }
            ThemeManager.Initialize(); Is();
            ThemeManager.Initialize(); Is();
            Assert.Equal(old, saved["Theme"]);
            ThemeManager.Apply(Theme.Dark);
            Assert.Equal(Hex(category), Shown(category));
            ThemeManager.Apply(theme); Is();
            ThemeManager.Initialize(); Is();
        }

        private static void Delirium()
        {
            ThemeManager.Apply(Theme.Delirium);
            var accents = new HashSet<Color>();
            foreach (Accent accent in Enum.GetValues(typeof(Accent)))
            {
                ThemeManager.ApplyAccent(Theme.Delirium, accent);
                Assert.True(accents.Add(Of("KsCatAppt")), $"{accent} has the accent of another color.");
                void Reads(string words, string ground, double atLeast)
                {
                    double contrast = ColorContrast.Contrast(Of(words), Of(ground));
                    Assert.True(contrast >= atLeast, $"{words} on {ground} in {accent}: {contrast:0.00}");
                }
                foreach (string ground in new[] { "PaneBrush", "ContentPaneBrush" })
                {
                    Reads("PrimaryBrush", ground, 4.5);
                    Reads("KsCatAppt", ground, 4.5);
                }
                Reads("DayHeadTodayBrush", "DayHeadBrush", 3);
                Reads("TextBrush", "ChipBrush", 4.5);
                Reads("TextBrush", "DayHeadBrush", 4.5);
            }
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
