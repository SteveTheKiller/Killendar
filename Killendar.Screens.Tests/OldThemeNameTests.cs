using Killendar.Services;
using Xunit;

namespace Killendar.Screens.Tests
{
    /// <summary>Blood, Greed and Cyanotic are three colors of Bruised, and Malaise and Ectoplasm two of Delirium. Whoever had one of
    /// them keeps its color.</summary>
    public sealed class OldThemeNameTests
    {
        [Theory]
        [InlineData("Blood", "Bruised", null, "Red", "#FF4C2328")]
        [InlineData("Greed", "Bruised", null, "Green", "#FF00462D")]
        [InlineData("Cyanotic", "Bruised", null, "Blue", "#FF003A5A")]
        [InlineData("Greed", "Bruised", "Purple", "Green", "#FF00462D")]   // the old name counts for more than a color of the theme's own
        [InlineData("Malaise", "Delirium", null, "Teal", "#FF232A2B")]
        [InlineData("Ectoplasm", "Delirium", "Blue", "Purple", "#FF293C3F")]
        public Task AnOldNameOpensInItsColor(string old, string now, string? own, string color, string pane) => Phone.Run(phone =>
        {
            void Is(string theme, string accent)
            {
                phone.Settle();
                Assert.Equal((theme, accent), (phone.App.Kit.P.Theme, phone.App.Kit.P.Accent));
            }
            Is(now, color);
            Assert.Equal(pane, phone.App.Kit.P.Color("PaneBrush").ToString(), ignoreCase: true);
            Assert.Equal((old, own), (Settings.Get("Theme"), Settings.Get(now + "Accent")));   // nothing is written before something is picked
            phone.App.Restyle();
            Is(now, color);

            // Another theme and back, by what the theme card does.
            string Name(string theme) => phone.App.Kit.W["Theme_" + theme];
            Dialogs.Theme(phone.App); phone.Settle(); phone.Tap(Name("Decay"));
            Is("Decay", "Green");
            Assert.Equal(("Decay", color), (Settings.Get("Theme"), Settings.Get(now + "Accent")));
            Dialogs.Theme(phone.App); phone.Settle(); phone.Tap(Name(now));
            Is(now, color);
            Assert.Equal(now, Settings.Get("Theme"));
        }, () => { Settings.Set("Theme", old); if (own != null) Settings.Set(now + "Accent", own); });

        [Theory]
        [InlineData("Blood", "Bruised"), InlineData("Ectoplasm", "Delirium")]
        public Task AnotherColorPickedInAnOldThemeStays(string old, string now) => Phone.Run(phone =>
        {
            Dialogs.Theme(phone.App); phone.Settle(); phone.Tap(phone.App.Kit.W["Color_Teal"]); phone.Settle();
            Assert.Equal((now, "Teal"), (phone.App.Kit.P.Theme, phone.App.Kit.P.Accent));
            Assert.Equal((now, "Teal"), (Settings.Get("Theme"), Settings.Get(now + "Accent")));
        }, () => Settings.Set("Theme", old));

        /// <summary>What the month draws in the accent or on an appointment reads in all eight colors of Delirium.</summary>
        [Theory]
        [InlineData("Red"), InlineData("Orange"), InlineData("Yellow"), InlineData("Green"), InlineData("Teal"), InlineData("Blue"), InlineData("Purple"), InlineData("Magenta")]
        public Task TheCalendarReadsInEveryColorOfDelirium(string color) => Phone.Run(phone =>
        {
            var p = phone.App.Kit.P.Pane;
            Assert.Equal(("Delirium", color), (p.Theme, p.Accent));
            void Reads(string words, string ground, double atLeast) =>
                Assert.True(Palette.Contrast(p.Color(words), p.Color(ground)) >= atLeast, $"{words} on {ground}: {Palette.Contrast(p.Color(words), p.Color(ground)):0.00}");
            Reads("PrimaryBrush", "PaneBrush", 4.5);
            Reads("DayHeadTodayBrush", "DayHeadBrush", 3);
            Reads("TextBrush", "ChipBrush", 4.5);
            Reads("OutsideMonthTextBrush", "CalendarOutsideMonthBrush", 3);
            phone.Picture($"delirium-{color}");
        }, () => { MonthTests.Busy(); Settings.Set("Theme", "Delirium"); if (color != "Red") Settings.Set("DeliriumAccent", color); });

        /// <summary>The exported page opens in the color the app has.</summary>
        [Theory]
        [InlineData("Blood", "bruised"), InlineData("Greed", "bruised-green"), InlineData("98SE", "se98"), InlineData("Dark", "dark")]
        [InlineData("Malaise", "delirium-teal"), InlineData("Ectoplasm", "delirium-purple"), InlineData("Delirium", "delirium")]
        public Task TheExportedPageHasTheAppsColor(string saved, string key) =>
            Phone.Run(_ => Assert.Equal(key, HtmlExport.ThemeKey()), () => Settings.Set("Theme", saved));
    }
}
