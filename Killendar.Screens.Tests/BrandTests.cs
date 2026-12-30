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
        }, WithoutAStroke);

        [Fact]
        public Task TheNameStandsLevelWithTheIconInAbout() => Phone.Run(phone =>
        {
            phone.App.Show(new AboutPage(phone.App));
            phone.Settle();
            phone.Picture("brand-about");
            Check(phone.App.Front!);
        }, WithoutAStroke);

        // 98SE has the name in the same place and no brush stroke behind it, so what is drawn there is the letters.
        private static void WithoutAStroke()
        {
            Phone.Calendar("Home", null);
            Settings.Set("Theme", "98SE");
        }

        [Theory]
        [InlineData("Dark", true)]
        [InlineData("Light", true)]
        [InlineData("TrashPolka", true)]
        [InlineData("98SE", false)]
        public Task TheNameStandsOnAWholeBrushStroke(string theme, bool isThere) => Phone.Run(phone =>
        {
            phone.App.Show(new AboutPage(phone.App));
            phone.Settle();
            var name = phone.App.Front!.GetVisualDescendants().OfType<TextBlock>().First(t => t.Inlines is { Count: 2 });
            var brand = (StackPanel)name.Parent!;
            var (bytes, size) = Drawn(brand);
            bool Any(double from, double to) => Enumerable.Range(0, size.Height).Any(y => Enumerable.Range((int)from, Math.Max(0, (int)to - (int)from)).Any(x => bytes[(y * size.Width + x) * 4 + 3] > 60));
            Assert.Equal(isThere, Any(name.Bounds.Right * Scale + 4, size.Width));   // it reaches past the last letter
            Assert.False(Any(size.Width - 2, size.Width), "the end of the stroke is cut off");
        }, () => { Phone.Calendar("Home", null); Settings.Set("Theme", theme); });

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
