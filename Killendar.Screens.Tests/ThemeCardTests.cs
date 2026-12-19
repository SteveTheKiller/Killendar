using Avalonia;
using Avalonia.Controls;
using Avalonia.VisualTree;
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
    }
}
