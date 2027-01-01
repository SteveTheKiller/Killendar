using Killendar.Services;
using Xunit;

namespace Killendar.Screens.Tests
{
    /// <summary>Blood, Greed and Cyanotic are three colors of Bruised. Whoever had one of them keeps its color.</summary>
    public sealed class OldThemeNameTests
    {
        [Theory]
        [InlineData("Blood", null, "Red", "#FF4C2328")]
        [InlineData("Greed", null, "Green", "#FF00462D")]
        [InlineData("Cyanotic", null, "Blue", "#FF003A5A")]
        [InlineData("Greed", "Purple", "Green", "#FF00462D")]   // the old name counts for more than a color of Bruised's own
        public Task AnOldNameOpensInItsColor(string old, string? own, string color, string pane) => Phone.Run(phone =>
        {
            void Is(string theme, string accent)
            {
                phone.Settle();
                Assert.Equal((theme, accent), (phone.App.Kit.P.Theme, phone.App.Kit.P.Accent));
            }
            Is("Bruised", color);
            Assert.Equal(pane, phone.App.Kit.P.Color("PaneBrush").ToString(), ignoreCase: true);
            Assert.Equal((old, own), (Settings.Get("Theme"), Settings.Get("BruisedAccent")));   // nothing is written before something is picked
            phone.App.Restyle();
            Is("Bruised", color);

            // Another theme and back, by what the theme card does.
            string Name(string theme) => phone.App.Kit.W["Theme_" + theme];
            Dialogs.Theme(phone.App); phone.Settle(); phone.Tap(Name("Decay"));
            Is("Decay", "Green");
            Assert.Equal(("Decay", color), (Settings.Get("Theme"), Settings.Get("BruisedAccent")));
            Dialogs.Theme(phone.App); phone.Settle(); phone.Tap(Name("Bruised"));
            Is("Bruised", color);
            Assert.Equal("Bruised", Settings.Get("Theme"));
        }, () => { Settings.Set("Theme", old); if (own != null) Settings.Set("BruisedAccent", own); });

        [Fact]
        public Task AnotherColorPickedInAnOldThemeStays() => Phone.Run(phone =>
        {
            Dialogs.Theme(phone.App); phone.Settle(); phone.Tap(phone.App.Kit.W["Color_Teal"]); phone.Settle();
            Assert.Equal(("Bruised", "Teal"), (phone.App.Kit.P.Theme, phone.App.Kit.P.Accent));
            Assert.Equal(("Bruised", "Teal"), (Settings.Get("Theme"), Settings.Get("BruisedAccent")));
        }, () => Settings.Set("Theme", "Blood"));

        /// <summary>The exported page opens in the color the app has.</summary>
        [Theory]
        [InlineData("Blood", "bruised"), InlineData("Greed", "bruised-green"), InlineData("98SE", "se98"), InlineData("Dark", "dark")]
        public Task TheExportedPageHasTheAppsColor(string saved, string key) =>
            Phone.Run(_ => Assert.Equal(key, HtmlExport.ThemeKey()), () => Settings.Set("Theme", saved));
    }
}
