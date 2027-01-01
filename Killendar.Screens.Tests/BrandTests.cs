using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media.Imaging;
using Avalonia.VisualTree;
using Killendar.Services;
using Xunit;

namespace Killendar.Screens.Tests
{
    /// <summary>The app's icon and name side by side, measured by what is drawn instead of the room it takes.</summary>
    public sealed class BrandTests
    {
        private const double Scale = 4;

        [Fact]
        public Task TheNameStandsLevelWithTheIconInThePanel() => Phone.Run(async phone =>
        {
            await phone.Until(() => phone.Shows("December 2026"));
            phone.OpenPanel();
            phone.Picture("brand-panel");
            Check(phone.Find(phone.App.Kit.W["TT_About"]));
        }, InLetters);

        [Fact]
        public Task TheNameStandsLevelWithTheIconInAbout() => Phone.Run(phone =>
        {
            phone.App.Show(new AboutPage(phone.App));
            phone.Settle();
            phone.Picture("brand-about");
            Check(phone.App.Front!);
        }, InLetters);

        // Only 98SE has the name in letters beside the icon.
        private static void InLetters()
        {
            Phone.Calendar("Home", null);
            Settings.Set("Theme", "98SE");
        }

        [Theory]
        [InlineData("Dark")]
        [InlineData("Light")]
        [InlineData("TrashPolka")]
        public Task TheIconAndTheNameAreOnePiece(string theme) => Phone.Run(async phone =>
        {
            await phone.Until(() => phone.Shows("December 2026"));
            phone.OpenPanel();
            CheckPiece(phone.Find(phone.App.Kit.W["TT_About"]), phone.App.Kit.P);
            phone.App.Show(new AboutPage(phone.App));
            phone.Settle();
            CheckPiece(phone.App.Front!, phone.App.Kit.P);
        }, () => { Phone.Calendar("Home", null); Settings.Set("Theme", theme); });

        /// <summary>The icon and the name in one piece: the border is there at both ends, the stroke has the theme's color, and nothing of it is cut off.</summary>
        private static void CheckPiece(Visual within, Palette palette)
        {
            var mark = within.GetVisualDescendants().OfType<AppName>().Single();
            Assert.DoesNotContain(within.GetVisualDescendants().OfType<TextBlock>(), t => t.Inlines is { Count: 2 });
            var size = new PixelSize((int)Math.Ceiling(mark.Bounds.Width * Scale), (int)Math.Ceiling(mark.Bounds.Height * Scale));
            using var bitmap = new RenderTargetBitmap(size, new Vector(96 * Scale, 96 * Scale));
            bitmap.Render(mark);
            var bytes = new byte[size.Width * size.Height * 4];
            var pin = GCHandle.Alloc(bytes, GCHandleType.Pinned);
            try { bitmap.CopyPixels(new PixelRect(size), pin.AddrOfPinnedObject(), bytes.Length, size.Width * 4); }
            finally { pin.Free(); }
            var drawn = Enumerable.Range(0, size.Width * size.Height).Where(i => bytes[i * 4 + 3] == 255).ToList();
            Assert.InRange(drawn.Min(i => i % size.Width), 0, 4);
            Assert.InRange(drawn.Max(i => i % size.Width), size.Width - 6, size.Width - 1);
            var ink = palette.Color(palette.HasInk ? "MarkerBrush" : palette.Theme == "TrashPolka" ? "HeadingMarkerBrush" : "AccentLogo");
            bool rgb = bitmap.Format == Avalonia.Platform.PixelFormat.Rgba8888;
            var stroke = drawn.Where(i => (bytes[i * 4 + (rgb ? 0 : 2)], bytes[i * 4 + 1], bytes[i * 4 + (rgb ? 2 : 0)]) == (ink.R, ink.G, ink.B)).ToList();
            Assert.True(stroke.Count > size.Width * size.Height / 20, $"the stroke has {stroke.Count} points of {size}");
            // The stroke's middle is the middle of the box, which the icon has as well.
            Assert.Equal(size.Height / 2.0, (stroke.Min(i => i / size.Width) + stroke.Max(i => i / size.Width)) / 2.0, size.Height * .12);
        }

        private static (byte[] Bytes, PixelSize Size) Drawn(StackPanel brand)
        {
            var size = new PixelSize((int)(brand.Bounds.Width * Scale), (int)(brand.Bounds.Height * Scale));
            using var bitmap = new RenderTargetBitmap(size, new Vector(96 * Scale, 96 * Scale));
            bitmap.Render(brand);
            var bytes = new byte[size.Width * size.Height * 4];
            var pin = GCHandle.Alloc(bytes, GCHandleType.Pinned);
            try { bitmap.CopyPixels(new PixelRect(size), pin.AddrOfPinnedObject(), bytes.Length, size.Width * 4); }
            finally { pin.Free(); }
            return (bytes, size);
        }

        // Drawn alone on nothing, so every pixel that is not clear is the icon or a letter.
        private static void Check(Visual within)
        {
            var name = within.GetVisualDescendants().OfType<TextBlock>().First(t => t.Inlines is { Count: 2 });
            var brand = (StackPanel)name.Parent!;
            var icon = brand.Children.OfType<Image>().Single();
            var (bytes, size) = Drawn(brand);

            int edge = (int)((icon.Bounds.Right + name.Bounds.Left) / 2 * Scale);
            var (iconTop, iconBottom) = Rows(0, edge, 160);   // its shadow is fainter than that
            var (nameTop, nameBottom) = Rows(edge, size.Width, 60);
            string measured = $"icon {iconTop:0.##} to {iconBottom:0.##}, name {nameTop:0.##} to {nameBottom:0.##}";
            Assert.True(Math.Abs((iconTop + iconBottom) - (nameTop + nameBottom)) / 2 <= 0.75, "the middles differ: " + measured);
            Assert.True(iconBottom - iconTop >= (nameBottom - nameTop) * 1.4, "the icon is too small beside the name: " + measured);
            // From the top of the K to the end of its drip, 22.5 units at a name of 20.
            Assert.True(nameBottom - nameTop >= name.Inlines![0].FontSize * 1.1,"the name is cut off: " + measured);

            (double Top, double Bottom) Rows(int from, int to, int least)
            {
                var drawn = Enumerable.Range(0, size.Height).Where(y => Enumerable.Range(from, to - from).Any(x => bytes[(y * size.Width + x) * 4 + 3] > least)).ToList();
                return (drawn[0] / Scale, (drawn[^1] + 1) / Scale);
            }
        }
    }
}
