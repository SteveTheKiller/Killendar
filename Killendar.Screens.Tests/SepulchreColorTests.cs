using Killendar.Services;
using Xunit;

namespace Killendar.Screens.Tests
{
    /// <summary>Sepulchre comes in eight colors. Whoever had it before stays on teal, and its color has a setting of its own.</summary>
    public sealed class SepulchreColorTests
    {
        [Fact]
        public Task ItOpensInTealAndKeepsAPickedColor() => Phone.Run(phone =>
        {
            void Is(string accent, string color)
            {
                phone.Settle();
                Assert.Equal(("Sepulchre", accent), (phone.App.Kit.P.Theme, phone.App.Kit.P.Accent));
                Assert.Equal(color, phone.App.Kit.P.Color("PrimaryBrush").ToString(), ignoreCase: true);
            }
            Is("Teal", "#FF8CCAC8");
            Assert.Equal("sepulchre", HtmlExport.ThemeKey());
            Assert.Null(Settings.Get("SepulchreAccent"));   // nothing is written before something is picked

            Dialogs.Theme(phone.App); phone.Settle(); phone.Tap(phone.App.Kit.W["Color_Yellow"]);
            Is("Yellow", "#FFEFD55F");
            Assert.Equal(("Sepulchre", "Yellow", "Red"), (Settings.Get("Theme"), Settings.Get("SepulchreAccent"), Settings.Get("DarkAccent")));
            Assert.Equal("sepulchre-yellow", HtmlExport.ThemeKey());
        }, () => { Settings.Set("Theme", "Sepulchre"); Settings.Set("DarkAccent", "Red"); });
    }
}
