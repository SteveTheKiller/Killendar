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

        [Theory]
        [InlineData("Dark")]
        [InlineData("Light")]
        [InlineData("TrashPolka")]
        [InlineData("Exposure")]
        [InlineData("98SE")]
        public Task TheIconAndTheNameAreOnePiece(string theme) => Phone.Run(async phone =>
        {
            await phone.Until(() => phone.Shows("December 2026"));
            phone.OpenPanel();
            phone.Picture("brand-panel-" + theme);
            CheckPiece(phone.Find(phone.App.Kit.W["TT_About"]), phone.App.Kit.P);
            phone.App.Show(new AboutPage(phone.App));
            phone.Settle();
            phone.Picture("brand-about-" + theme);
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
            // 98SE with its blue accent: the light end of the caption, because the accent is too dark for the black letters.
            var ink = palette.Theme == "98SE" ? Avalonia.Media.Color.Parse("#1084D0") : palette.Color(palette.HasInk ? "MarkerBrush" : palette.Theme is "TrashPolka" or "Exposure" ? "HeadingMarkerBrush" : "AccentLogo");
            bool rgb = bitmap.Format == Avalonia.Platform.PixelFormat.Rgba8888;
            var stroke = drawn.Where(i => (bytes[i * 4 + (rgb ? 0 : 2)], bytes[i * 4 + 1], bytes[i * 4 + (rgb ? 2 : 0)]) == (ink.R, ink.G, ink.B)).ToList();
            Assert.True(stroke.Count > size.Width * size.Height / 20, $"the stroke has {stroke.Count} points of {size}");
            // The stroke's middle is the middle of the box, which the icon has as well.
            Assert.Equal(size.Height / 2.0, (stroke.Min(i => i / size.Width) + stroke.Max(i => i / size.Width)) / 2.0, size.Height * .12);
        }

    }
}
