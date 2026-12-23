using System.Text.RegularExpressions;
using Avalonia;
using Avalonia.Controls;
using Avalonia.VisualTree;
using Killendar.Services;
using Xunit;

namespace Killendar.Screens.Tests
{
    /// <summary>The theme card is as wide as its names and accents need, with no empty middle.</summary>
    public sealed class ThemeCardTests
    {
        // The width of a Pixel 8a with its text a step smaller, and of the test phone.
        [Theory]
        [InlineData("Dark", "EnUS", 485, 1078), InlineData("Dark", "EnUS", 360, 720), InlineData("98SE", "EnUS", 485, 1078)]
        [InlineData("Blood", "EnUS", 485, 1078), InlineData("TrashPolka", "EnUS", 485, 1078)]
        [InlineData("Light", "HeIL", 485, 1078), InlineData("Dark", "De", 360, 720), InlineData("Dark", "EnUS", 720, 360)]
        public Task TheCardIsAsWideAsItsContents(string theme, string language, double width, double height) => Phone.Run(phone =>
        {
            Dialogs.Theme(phone.App);
            phone.Settle();
            phone.Picture($"theme-card-{theme}-{language}-{width}");
            var w = phone.App.Kit.W;
            var card = (Control)phone.App.GetVisualDescendants().OfType<Dialog>().Single().Children[1];
            var place = new Rect(card.Bounds.Size).TransformToAABB(card.TransformToVisual(phone.Window)!.Value);
            Assert.Equal(width / 2, place.Center.X, 1.0);

            var names = Palette.Themes.Select(t => w["Theme_" + t]).ToHashSet();
            var texts = card.GetVisualDescendants().OfType<TextBlock>().Where(t => t.Text != null && names.Contains(t.Text)).ToList();
            Assert.Equal(names.Count, texts.Count);
            Assert.All(texts, t => Assert.Single(t.TextLayout.TextLines));

            // Either the names or the switch's line fill the card; neither leaves a gap over.
            double free = texts.Max(t => t.Bounds.Width) - texts.Max(t => t.TextLayout.Width);
            string grain = w["Theme_FilmGrain"];
            var words = card.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Text == grain);
            double beside = words.Bounds.Width - words.TextLayout.Width;
            // A little room after the names, inside the row, so that they do not stand against the accents.
            Assert.All(texts, t => Assert.Equal(28, t.FindAncestorOfType<Tap>()!.Padding.Right));
            Assert.True(Math.Min(free, beside) < 2, $"the card is {place.Width} wide, with {free} empty beside the names and {beside} beside the switch");
        }, () => { Settings.Set("Theme", theme); Settings.Set("Locale", language); }, width, height);

        /// <summary>The desktop's own list is Controls/ThemePicker.cs, which the phone app doesn't have.</summary>
        [Fact]
        public void ThePhoneAndTheExportedPageListThemesAndAccentsAsTheDesktopDoes()
        {
            string picker = File.ReadAllText(Path.Combine(PlayTests.Repo(), "Controls", "ThemePicker.cs"));
            var themes = Regex.Matches(Regex.Match(picker, @"Theme\[\] Themes =\s*\[(.*?)\];", RegexOptions.Singleline).Groups[1].Value, @"Theme\.(\w+)")
                .Select(m => m.Groups[1].Value.ToLowerInvariant()).ToList();
            var accents = Regex.Matches(picker, @"\(Accent\.(\w+), ").Select(m => m.Groups[1].Value).Take(8).ToList();
            Assert.Equal((14, 8), (themes.Count, accents.Distinct().Count()));

            Assert.Equal(themes, Palette.Themes.Select(t => t == "98SE" ? "se98" : t.ToLowerInvariant()));
            Assert.Equal(accents, Palette.Accents);

            var words = UiText.Lookup;
            UiText.Lookup = _ => null;   // the English names, whatever language the app was last in
            string page;
            try { page = HtmlExport.Build([], new DateTime(2026, 12, 1), new DateTime(2027, 1, 1)); }
            finally { UiText.Lookup = words; }
            string Row(string name) => Regex.Match(page, $@"var {name}=\[(.*?)\];").Groups[1].Value;
            Assert.Equal(themes, Regex.Matches(Row("THEMES"), @"\['(\w+)'").Select(m => m.Groups[1].Value));
            Assert.Equal(accents, Regex.Matches(Row("ACCENTS"), @"'(\w+)'\]").Select(m => m.Groups[1].Value));
        }
    }
}
