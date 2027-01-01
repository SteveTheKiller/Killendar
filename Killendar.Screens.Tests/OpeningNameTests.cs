using Avalonia;
using Avalonia.Controls;
using Avalonia.VisualTree;
using Killendar.Services;
using Xunit;

namespace Killendar.Screens.Tests
{
    /// <summary>The first screen and the one that asks for the password have the icon over the name in one piece, in portrait. Held
    /// sideways or with little height it is the one-line logo.</summary>
    public sealed class OpeningNameTests
    {
        // Where the first thing under the logo stood while the icon and the name were apart.
        [Theory]
        [InlineData("Dark", false, 360, 720)]
        [InlineData("Exposure", false, 360, 720)]
        [InlineData("98SE", false, 360, 720)]
        [InlineData("Dark", true, 360, 720)]
        [InlineData("98SE", true, 360, 720)]
        public Task InPortraitTheNameIsUnderTheIcon(string theme, bool locked, double width, double height) => Look(theme, locked, width, height, (phone, logo, at) =>
        {
            Assert.Equal(locked ? 397 : 350, Below(phone, locked), 1.0);
            Assert.Equal(284, logo.Bounds.Width, 1.0);
            Assert.InRange(logo.Bounds.Height, 180, 192);
            Assert.Equal(width / 2, at.Center.X, 1.0);
            Assert.True(at.Top >= 8, $"the logo starts at {at.Top}");
        });

        [Theory]
        [InlineData(false, 720, 360)]
        [InlineData(true, 720, 360)]
        [InlineData(false, 360, 520)]
        [InlineData(true, 360, 520)]
        public Task SidewaysAndOnAShortScreenItIsOneLine(bool locked, double width, double height) => Look("Dark", locked, width, height, (_, logo, _) =>
            Assert.True(logo.Bounds.Width > 4 * logo.Bounds.Height, $"the logo is {logo.Bounds.Size}"));

        private static double Below(Phone phone, bool locked)
        {
            var page = phone.App.Front!.GetVisualDescendants().OfType<ScrollViewer>().First();
            Visual first = locked ? page.GetVisualDescendants().OfType<TextBox>().First() : page.GetVisualDescendants().OfType<Tap>().First();
            return first.TranslatePoint(default, phone.App)!.Value.Y;
        }

        private static Task Look(string theme, bool locked, double width, double height, Action<Phone, Control, Rect> check) => Phone.Run(async phone =>
        {
            if (locked) await phone.Until(() => phone.App.Front is UnlockPage);
            else phone.App.Show(new WelcomePage(phone.App));
            phone.Settle();
            phone.Picture($"opening-{(locked ? "unlock" : "first")}-{theme}-{width}x{height}");
            var logo = Assert.Single(phone.App.Front!.GetVisualDescendants().OfType<AppName>(), n => n.IsEffectivelyVisible);
            Assert.DoesNotContain(phone.App.Front!.GetVisualDescendants().OfType<Image>(), i => i.IsEffectivelyVisible && i.Bounds.Width == 76);   // the icon apart
            check(phone, logo, new Rect(logo.TranslatePoint(default, phone.App)!.Value, logo.Bounds.Size));
        }, () => { Phone.Calendar("Home", locked ? "a long enough one" : null); Settings.Set("Theme", theme); }, width, height);
    }
}
