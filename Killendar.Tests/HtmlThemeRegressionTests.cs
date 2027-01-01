using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using Killendar.Models;
using Killendar.Services;
using Xunit;

namespace Killendar.Tests
{
    [Collection("Calendar settings")]
    public sealed class HtmlThemeRegressionTests
    {
        [Fact]
        public void BuildIncludesAllElevenThemesAndTheClassicThemeSelection()
        {
            string html = BuildCalendar();

            Assert.Contains("html.theme-se98{", html);
            Assert.Contains("['se98','98SE'", html);
            Assert.Contains("html.theme-trashpolka{", html);
            Assert.Equal(11, Regex.Matches(html, @"html\.theme-[a-z0-9]+\{").Count);
            foreach (Theme theme in Enum.GetValues(typeof(Theme)))
                Assert.Contains("['" + theme.ToString().ToLowerInvariant() + "','", html);
        }

        // Bruised has a palette for each of its colors, and three of them are the old themes as they were.
        [Theory]
        [InlineData("Red", "bruised", "--bg:#240c0d;--surface:#2c1012;--accent:#e8485a;--text:#fffde8;--muted:#f8c99e;--dim:#c99f83;--border:#401d1d;--out:#1d090a;")]
        [InlineData("Green", "bruised-green", "--bg:#002115;--surface:#002e1c;--accent:#3fbf6f;--text:#fffde8;--muted:#e0d49a;--dim:#a89f74;--border:#0f4a30;--out:#001a10;")]
        [InlineData("Blue", "bruised-blue", "--bg:#001a28;--surface:#00263a;--accent:#3aa0d8;--text:#fffde8;--muted:#e0d49a;--dim:#a89f74;--border:#183450;--out:#001420;")]
        public void AnOldThemesColorsAreBruisedsNow(string accent, string key, string colors)
        {
            Assert.Equal(key, HtmlExport.KeyOf("Bruised", accent));
            Assert.Contains("html.theme-" + key + "{" + colors + "}", BuildCalendar());
        }

        [Fact]
        public void EachColorOfBruisedHasAPaletteAndOldChoicesFindTheirs()
        {
            string html = BuildCalendar();
            foreach (string accent in Enum.GetNames(typeof(Accent)))
            {
                Assert.Contains("html.theme-" + HtmlExport.KeyOf("Bruised", accent) + "{", html);
                Assert.Contains(":'" + HtmlExport.KeyOf("Bruised", accent) + "'", html);
            }
            Assert.Contains("var OLD={blood:'bruised',greed:'bruised-green',cyanotic:'bruised-blue',malaise:'delirium-teal',ectoplasm:'delirium-purple'};", html);
        }

        // Each color of Delirium has a window and a calendar of its own. Red is the plain one, teal was Malaise and purple Ectoplasm.
        [Theory]
        [InlineData("Red", "delirium", "#641d25", "#2f2853", "#f29200", "#343344"), InlineData("Orange", "delirium-orange", "#6e3a0c", "#182c52", "#35d3c6", "#2b3546")]
        [InlineData("Yellow", "delirium-yellow", "#73510a", "#47234f", "#8ccdff", "#3b3241"), InlineData("Green", "delirium-green", "#0e4b31", "#522d16", "#ff8269", "#2c3a34")]
        [InlineData("Teal", "delirium-teal", "#563343", "#365b58", "#ffb199", "#232a2b"), InlineData("Blue", "delirium-blue", "#17326f", "#561430", "#ff93c4", "#382f45")]
        [InlineData("Purple", "delirium-purple", "#5e1764", "#004a4c", "#ead900", "#293c3f"), InlineData("Magenta", "delirium-magenta", "#6e144c", "#40430f", "#c6f135", "#373a2c")]
        public void EachColorOfDeliriumHasAPalette(string accent, string key, string from, string to, string color, string pane)
        {
            string html = BuildCalendar();
            Assert.Equal(key, HtmlExport.KeyOf("Delirium", accent));
            string block = Regex.Match(html, @"html\.theme-" + key + @"\{([^}]+)\}").Groups[1].Value;
            Assert.Contains("--bg:linear-gradient(90deg," + from + " 0%," + to + " 100%);", block);
            Assert.Contains("--accent:" + color + ";", block);
            Assert.Contains("--out:" + pane + ";", block);
            Assert.Contains(":'" + key + "'", html);
        }

        // A color of Sepulchre changes the page's fade and the accent. Teal is the theme as it was.
        [Theory]
        [InlineData("Red", "sepulchre-red", "#713a39", "#fea9a5"), InlineData("Orange", "sepulchre-orange", "#783900", "#ffac76")]
        [InlineData("Yellow", "sepulchre-yellow", "#5f4900", "#efd55f"), InlineData("Green", "sepulchre-green", "#355538", "#97cd9c")]
        [InlineData("Teal", "sepulchre", "#2c5458", "#8ccac8"), InlineData("Blue", "sepulchre-blue", "#334e71", "#9bc2f6")]
        [InlineData("Purple", "sepulchre-purple", "#53436e", "#cbb5f5"), InlineData("Magenta", "sepulchre-magenta", "#683c56", "#f3a9d3")]
        public void EachColorOfSepulchreHasAPalette(string accent, string key, string fade, string color)
        {
            string html = BuildCalendar();
            Assert.Equal(key, HtmlExport.KeyOf("Sepulchre", accent));
            Assert.Contains("html.theme-" + key + "{--bg:linear-gradient(90deg,#25282b 0%," + fade + " 100%);--surface:#454039;--accent:" + color
                + ";--text:#f4f4f0;--muted:#d7d7cf;--dim:#bdbfba;--border:#835a30;--out:#3a352f;}", html);
            Assert.Contains(":'" + key + "'", html);
        }

        // Mourning's window has a color and its calendar is dark, so the page has two sets of words. Lavender is the plain one.
        [Theory]
        [InlineData("Purple", "mourning", "#69607c", "#ffffff", "#5f5c66")]
        [InlineData("Red", "mourning-red", "#d197a1", "#2a181b", "#5e5455"), InlineData("Orange", "mourning-orange", "#dba682", "#291a10", "#5d544f")]
        [InlineData("Yellow", "mourning-yellow", "#dbcd88", "#221e0d", "#58564e"), InlineData("Green", "mourning-green", "#9cb999", "#162214", "#525851")]
        [InlineData("Teal", "mourning-teal", "#99cec2", "#0c231f", "#4e5856"), InlineData("Blue", "mourning-blue", "#9ec5e1", "#10202b", "#50575d")]
        [InlineData("Magenta", "mourning-magenta", "#c89ec3", "#261925", "#5c545b")]
        public void EachColorOfMourningHasAPaletteForTheWindowAndOneForTheCalendar(string accent, string key, string window, string words, string pane)
        {
            string html = BuildCalendar();
            Assert.Equal(key, HtmlExport.KeyOf("Mourning", accent));
            Assert.Contains(":'" + key + "'", html);
            string outside = Regex.Match(html, @"html\.theme-" + key + @"\{([^}]+)\}").Groups[1].Value;
            Assert.Contains("--bg:" + window + ";", outside);
            Assert.Contains("--text:" + words + ";", outside);
            string calendar = Regex.Match(html, @"html\.theme-" + key + @" td:not\(\.out\)[^{]*\{([^}]+)\}").Groups[1].Value;
            Assert.Contains("--pane:" + pane + ";", calendar);
            Assert.Contains("--text:#ffffff;", calendar);
        }

        // The names are the buttons' tooltips and what a screen reader says.
        [Fact]
        public void ThemesAndAccentsHaveTheAppsNamesInItsLanguage()
        {
            var before = UiText.Lookup;
            UiText.Lookup = key => key == "Str_Theme_TrashPolka" ? "Polka d'ordures" : key == "Str_Color_Yellow" ? "Jaune" : null;
            try
            {
                string html = BuildCalendar();
                Assert.Contains("['trashpolka','Polka d\\'ordures','#121212']", html);
                Assert.Contains("['#EAD900','Jaune']", html);
                Assert.Contains("['bruised','Bruised',", html);
            }
            finally { UiText.Lookup = before; }
        }

        [Fact]
        public void BuildExposesAllEightAccentChoicesAndAccessibleSelectionButtons()
        {
            string html = BuildCalendar();

            Assert.Contains("['#EAD900','Yellow']", html);
            Assert.Contains("['#FF6CD1','Magenta']", html);
            Assert.Contains("aria-pressed", html);
            Assert.Contains("aria-label", html);
            Assert.Contains(".sw button:focus-visible", html);
        }

        [Theory]
        [InlineData("se98", "#c0c0c0", "#004f00", "#ffffff")]
        [InlineData("decay", "linear-gradient(90deg,#3b3f46 0%,#50564b 100%)", "#d1c8aa", "#403f3b")]
        [InlineData("mourning", "#69607c", "#ffddd2", "#69607c")]
        [InlineData("sepulchre", "linear-gradient(90deg,#25282b 0%,#2c5458 100%)", "#8ccac8", "#3a352f")]
        [InlineData("delirium", "linear-gradient(90deg,#641d25 0%,#2f2853 100%)", "#f29200", "#343344")]
        public void AddedPalettesUseTheApprovedThemeBrushValues(string theme, string background, string primary, string pane)
        {
            string html = BuildCalendar();
            var block = Regex.Match(html, @"html\.theme-" + theme + @"\{([^}]+)\}").Groups[1].Value;

            Assert.Contains("--bg:" + background + ";", block);
            Assert.Contains("--accent:" + primary + ";", block);
            Assert.Contains("--out:" + pane + ";", block);
        }

        [Fact]
        public void ExistingDarkPaletteKeepsItsEstablishedExportColors()
        {
            Assert.Contains("html.theme-dark{--bg:#1c1c1c;--surface:#333333;--accent:#DD504B;--text:#e0e0e0;--muted:#a0a0a0;--dim:#6a6a6a;--border:#2e2e2e;--out:#191919;}", BuildCalendar());
        }

        private static string BuildCalendar()
        {
            // Register WPF's pack URI scheme without creating an Application or theme resources.
            System.IO.Packaging.PackUriHelper.Create(new Uri("file:///calendar.html"));
            return HtmlExport.Build(new List<CalendarEvent>(), new DateTime(2026, 1, 1), new DateTime(2026, 2, 1));
        }
    }
}
