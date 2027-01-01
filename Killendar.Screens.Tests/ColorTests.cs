using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.VisualTree;
using Killendar.Services;
using Xunit;

namespace Killendar.Screens.Tests
{
    /// <summary>The theme and language menus, the color picker and the page that changes the categories.</summary>
    public sealed class ColorTests
    {
        private static void Busy() => Phone.Calendar("Family", null, Phone.At(13, 15, "Show", category: "Blue"));

        private static void Open(Phone phone, string tool)
        {
            phone.App.OpenPanel();
            phone.Settle();
            phone.Tap(phone.App.Kit.W[tool]);
        }

        private static string ColorOf(Phone phone, string name) => phone.App.Store.ListCategories().Single(c => c.Name == name).Color;

        [Fact]
        public Task TheAccentsAreTallPillsThatFillTheMenu() => Phone.Run(phone =>
        {
            Open(phone, "TT_Theme");
            var k = phone.App.Kit;
            var pills = Palette.Accents.Select(a => phone.Find(a == k.P.Accent ? k.Chosen(k.W["Color_" + a]) : k.W["Color_" + a])).ToList();
            Assert.All(pills, p => Assert.True(p.Bounds.Width >= 36 && p.Bounds.Height >= 48 && p.Bounds.Height > p.Bounds.Width, p.Bounds.ToString()));
            phone.Tap("Purple");
            Assert.Equal("Purple", phone.App.Kit.P.Accent);
            Assert.Equal(phone.App.Kit.W["Kc_FlagActive"], AutomationProperties.GetItemStatus(phone.Find(phone.App.Kit.Chosen("Purple"))));
        }, Busy);

        [Fact]
        public Task EveryLanguageHasItsFlag() => Phone.Run(phone =>
        {
            Open(phone, "TT_Language");
            Assert.Equal(Words.Languages.Length, phone.App.Front!.GetVisualDescendants().OfType<Flag>().Count(f => f.HasPicture));
        }, Busy);

        [Theory]
        [InlineData("Dark", 1)]
        [InlineData("98SE", 0)]
        public Task AMenuThatGoesOnFadesOutWhereItDoes(string theme, double full) => Phone.Run(phone =>
        {
            Open(phone, "TT_Language");
            var scroll = phone.App.Front!.GetVisualDescendants().OfType<Scroller>().First();
            Assert.Equal((0, full), (scroll.FadeAbove, scroll.FadeBelow));
            scroll.ScrollToEnd();
            phone.Settle();
            Assert.Equal((full, 0), (scroll.FadeAbove, scroll.FadeBelow));
            phone.Picture("language-end-" + theme);
        }, () => { Busy(); Settings.Set("Theme", theme); });

        // The colors in an empty piece of the month's ground and in the side panel's.
        private static int ColorsIn(Phone phone, PixelRect part)
        {
            phone.Settle();
            using var frame = phone.Window.CaptureRenderedFrame()!;
            var pixels = new int[part.Width * part.Height];
            var held = System.Runtime.InteropServices.GCHandle.Alloc(pixels, System.Runtime.InteropServices.GCHandleType.Pinned);
            try { frame.CopyPixels(part, held.AddrOfPinnedObject(), pixels.Length * 4, part.Width * 4); }
            finally { held.Free(); }
            return pixels.Distinct().Count();
        }

        [Theory]
        [InlineData("Dark", true)]
        [InlineData("Delirium", true)]
        [InlineData("98SE", false)]
        public Task TheFilmGrainIsOnTheGroundsAndCanBeTurnedOff(string theme, bool has) => Phone.Run(phone =>
        {
            // Below the last appointment, where the app has nothing else.
            var empty = new PixelRect(60, 640, 1, 50);
            Assert.Equal(has, ColorsIn(phone, empty) > 10);
            phone.Picture("grain-month-" + theme);
            Open(phone, "TT_Theme");
            phone.Picture("grain-menu-" + theme);
            phone.Tap("Film Grain");
            Assert.Equal("0", Settings.Get("FilmGrain"));
            phone.Picture("grain-off-" + theme);
            phone.App.Back();
            phone.App.ClosePanel(atOnce: true);
            Assert.Equal(1, ColorsIn(phone, empty));
        }, () => { Busy(); Settings.Set("Theme", theme); });

        [Fact]
        public async Task TheFilmGrainStaysAsItWasLeftWhenTheAppStartsAgain()
        {
            // The grain itself doesn't know the setting: every start of the app has to hand it over, off and on.
            foreach (bool on in new[] { false, true })
                await Phone.Run(phone => Assert.Equal(on, ColorsIn(phone, new PixelRect(60, 640, 1, 50)) > 10),
                    () => { Busy(); Settings.Set("Theme", "Dark"); Settings.Set("FilmGrain", on ? "1" : "0"); });
        }

        [Fact]
        public Task ACategoryGetsAnyColorByItsNumber() => Phone.Run(phone =>
        {
            Open(phone, "Cat_Title");
            phone.Tap("Blue");
            phone.Tap("Pick a color");
            phone.Type("Hex color", "#12ab9F");
            phone.Tap("OK");
            phone.Tap("Save");
            Assert.Equal("#12AB9F", ColorOf(phone, "Blue"));
        }, Busy);

        [Fact]
        public Task AFingerOnTheSquareAndTheStripPicksAColor() => Phone.Run(phone =>
        {
            Open(phone, "Cat_Title");
            phone.Tap("Blue");
            phone.Tap("Pick a color");
            Control Area(string name) => phone.App.GetVisualDescendants().OfType<Border>().Single(b => AutomationProperties.GetName(b) == name);
            var strip = Area("Hue").TranslatePoint(default, phone.Window)!.Value;
            var square = Area("Saturation and brightness");
            var corner = square.TranslatePoint(default, phone.Window)!.Value;
            // A third of the way down is green, and the corner at the end of the top is the full color.
            phone.Swipe(strip + new Point(10, 4), strip + new Point(10, Area("Hue").Bounds.Height / 3));
            phone.Swipe(corner + new Point(20, 60), corner + new Point(square.Bounds.Width + 30, -30));
            phone.Tap("OK");
            phone.Tap("Save");
            var color = Avalonia.Media.Color.Parse(ColorOf(phone, "Blue"));
            Assert.True(color is { R: < 12, G: 255, B: < 12 }, color.ToString());
        }, Busy);

        [Fact]
        public Task AColorIsKeptForTheNextTime() => Phone.Run(phone =>
        {
            Open(phone, "Cat_Title");
            phone.Tap("Blue");
            phone.Tap("Pick a color");
            phone.Type("Hex color", "123456");
            phone.Tap("Replace");
            phone.Tap("#9A9A9A");
            phone.App.Back();
            phone.Tap("Pick a color");
            phone.Tap("#123456");
            phone.Tap("OK");
            phone.Tap("Save");
            Assert.Equal("#123456", ColorOf(phone, "Blue"));
            Assert.Contains("#123456", Settings.Get("UserSwatches"));
        }, Busy);

        [Fact]
        public Task ARenamedCategoryStaysOnItsAppointments() => Phone.Run(phone =>
        {
            Open(phone, "Cat_Title");
            phone.Tap("Blue");
            phone.Type("Name", "Red");
            phone.Tap("Save");
            Assert.True(phone.Shows("There is already a category with that name."));
            phone.Type("Name", "Band");
            phone.Tap("Save");
            Assert.Equal("Band", Assert.Single(phone.App.Store.Events).Categories);
            Assert.True(phone.Shows("Band"));
        }, Busy);

        [Fact]
        public Task ADeletedCategoryLeavesTheAppointment() => Phone.Run(phone =>
        {
            Open(phone, "Cat_Title");
            phone.Tap("Blue");
            phone.Tap("Delete");
            Assert.True(phone.Shows("Delete Blue?"));
            phone.Tap("Delete");
            Assert.Equal("", Assert.Single(phone.App.Store.Events).Categories);
            Assert.DoesNotContain(phone.App.Store.ListCategories(), c => c.Name == "Blue");
        }, Busy);

        [Theory]
        [InlineData("Dark", "En", 360, 720, "dark")]
        [InlineData("Light", "De", 360, 720, "german")]
        [InlineData("98SE", "Ar", 360, 720, "arabic")]
        [InlineData("TrashPolka", "En", 360, 720, "polka")]
        [InlineData("Black", "En", 720, 360, "landscape")]
        public Task TheyLookRightEverywhere(string theme, string language, double width, double height, string name) => Phone.Run(phone =>
        {
            var w = phone.App.Kit.W;
            Open(phone, "TT_Theme");
            phone.Picture("theme-" + name);
            phone.App.Back();
            phone.Tap(w["TT_Language"]);
            phone.Picture("language-" + name);
            phone.App.Back();
            phone.Tap(w["Cat_Title"]);
            phone.Picture("categories-" + name);
            phone.Tap("Blue");
            phone.Picture("category-edit-" + name);
            phone.Tap(w["Dlg_PickColor"]);
            phone.Picture("picker-" + name);
        }, () => { Busy(); Settings.Set("Theme", theme); Settings.Set("Locale", language); }, width, height);
    }
}
