using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.VisualTree;
using Killendar.Services;
using Xunit;

namespace Killendar.Screens.Tests
{
    /// <summary>The app's name at the top of the side panel and the calendar's line under it, in every way a phone is held.</summary>
    public sealed class PanelHeadTests
    {
        private const double Short = 485, Long = 1079;

        /// <summary>One way to hold a phone. A camera at the side is where Android has it, from the left of the screen.</summary>
        public enum Held { UprightWithCamera, OnItsSide, OnItsOtherSide, Small }

        private static void Open(Phone phone, Held held)
        {
            double width = phone.Window.Width;
            (phone.Host.Edges, phone.Host.Hole, phone.Host.SideHole) = held switch
            {
                Held.UprightWithCamera => (new Thickness(0, 54, 0, 24), new Rect(width / 2 - 25, 0, 50, 54), (Rect?)null),
                Held.OnItsSide => (new Thickness(54, 0, 0, 24), null, new Rect(0, 217, 54, 50)),
                Held.OnItsOtherSide => (new Thickness(0, 0, 54, 24), null, new Rect(width - 54, 217, 54, 50)),
                _ => (new Thickness(0, 24, 0, 24), (Rect?)null, (Rect?)null),
            };
            phone.App.ApplyFullScreen();
            phone.Settle();
            phone.App.OpenPanel();
            phone.Settle();
        }

        private static void Prepare(string language)
        {
            Phone.Calendar("Killendar", null);
            Options.Set("FullScreen", true);
            Settings.Set("Locale", language);
        }

        private static Rect In(Phone phone, Control control) => new Rect(control.Bounds.Size).TransformToAABB(control.TransformToVisual(phone.Window)!.Value);
        private static Control Button(Phone phone, string name) => phone.App.Side.GetVisualDescendants().OfType<Tap>().Single(b => AutomationProperties.GetName(b) == phone.App.Kit.W[name]);
        private static Rect Name(Phone phone) => In(phone, Button(phone, "TT_About").GetVisualDescendants().OfType<AppName>().Single());

        /// <summary>The same place seen from where the text begins.</summary>
        private static double FromStart(Phone phone, Rect place) => phone.App.FlowDirection == Avalonia.Media.FlowDirection.RightToLeft ? phone.Window.Width - place.Right : place.Left;

        [Theory]
        [InlineData(Held.UprightWithCamera, Short, Long, "En")]
        [InlineData(Held.OnItsSide, Long, Short, "En")]
        [InlineData(Held.OnItsOtherSide, Long, Short, "En")]
        [InlineData(Held.OnItsSide, Long, Short, "Ar")]
        [InlineData(Held.OnItsOtherSide, Long, Short, "Ar")]
        [InlineData(Held.Small, 360, 640, "En")]
        [InlineData(Held.Small, 360, 640, "Ar")]
        public Task TheNameStandsAtTheEdgeInItsFullSize(Held held, double width, double height, string language) => Phone.Run(phone =>
        {
            Open(phone, held);
            phone.Picture($"head-{held}-{language}");
            var full = phone.App.Kit.Brand(20);
            full.Measure(Size.Infinity);
            var name = Name(phone);
            if (held == Held.UprightWithCamera) Assert.True(name.Right < phone.Host.Hole!.Value.Left && name.Width > full.DesiredSize.Width * 0.75, $"{name} of {full.DesiredSize}");
            else Assert.Equal(full.DesiredSize.Width, name.Width, 1.0);
            // At the edge, and clear of the round corner of the screen where nothing is above it.
            Assert.Equal(held == Held.Small ? 14 : 22, FromStart(phone, name), 0.6);

            // Nothing of the panel lies under the camera.
            if ((phone.Host.Hole ?? phone.Host.SideHole) is not { } camera) return;
            foreach (var part in phone.App.Side.GetVisualDescendants().OfType<Control>().Where(c => c is TextBlock or Avalonia.Controls.Shapes.Path or Image && c.IsEffectivelyVisible))
                Assert.False(In(phone, part).Intersects(camera), $"{part} {In(phone, part)} is under the camera");
        }, () => Prepare(language), width, height);

        // Three buttons at the side of the screen cover the whole strip, not only the middle of it.
        [Fact]
        public Task TheNameKeepsClearOfNavigationButtonsAtTheSide() => Phone.Run(phone =>
        {
            Open(phone, Held.OnItsSide);
            foreach (Rect? hole in new Rect?[] { null, new Rect(0, 10, 54, 50) })   // nor does it go under a camera near the corner
            {
                phone.Host.SideHole = hole;
                phone.App.ApplyFullScreen();
                phone.Settle();
                Assert.True(Name(phone).Left >= 54, $"{Name(phone)}");
            }
        }, () => Prepare("En"), Long, Short);

        // A box of the same size is not always the same size to the eye.
        [Theory]
        [InlineData(Held.UprightWithCamera, Short, Long)]
        [InlineData(Held.OnItsSide, Long, Short)]
        [InlineData(Held.Small, 360, 640)]
        public Task EveryIconLooksAsLargeAsTheGear(Held held, double width, double height) => Phone.Run(phone =>
        {
            Open(phone, held);
            double gear = Longest(Button(phone, "Settings_Title"));
            Assert.InRange(gear, 32, 35.1);   // drawn 34 high, and its edges go to whole pixels
            foreach (string name in new[] { "TT_PanelHide", "Pw_SetHead", "TT_Killendars" })
                Assert.True(Math.Abs(Longest(Button(phone, name)) - gear) < 2.1, $"{name} is {Longest(Button(phone, name))} and the gear {gear}");

            double Longest(Control button) { var seen = phone.Drawn(button); return Math.Max(seen.Width, seen.Height); }
        }, () => Prepare("En"), width, height);

        // The panel has a line at its inner edge. At a phone's scaling its width isn't a whole number of pixels, and none of the line
        // may stay at the screen's edge once the panel is closed.
        [Theory]
        [InlineData("Dark", "En", 2.225)]
        [InlineData("Dark", "Ar", 2.625)]
        [InlineData("Light", "En", 2.625)]
        [InlineData("Light", "Ar", 2.225)]
        [InlineData("Black", "En", 2.225)]
        [InlineData("Black", "Ar", 2.625)]
        public Task AClosedPanelLeavesNoLineAtTheEdge(string theme, string language, double scaling) => Phone.Run(phone =>
        {
            phone.Window.SetRenderScaling(scaling);
            phone.Settle();
            int InTheLinesColor() => Where().Length;
            string AtTheEdges() => string.Join(' ', Where().Where(at => at.X < 8 || at.X >= 1072));
            PixelPoint[] Where()
            {
                phone.App.Side.BorderBrush = Avalonia.Media.Brushes.Magenta;   // nothing else on the screen has it
                phone.Settle();
                using var frame = phone.Window.CaptureRenderedFrame()!;
                var all = new PixelRect(frame.PixelSize);
                Assert.Equal(1080, all.Width, 3d);
                var pixels = new uint[all.Width * all.Height];
                var held = System.Runtime.InteropServices.GCHandle.Alloc(pixels, System.Runtime.InteropServices.GCHandleType.Pinned);
                try { frame.CopyPixels(all, held.AddrOfPinnedObject(), pixels.Length * 4, all.Width * 4); }
                finally { held.Free(); }
                return [.. pixels.Select((p, i) => (p, i)).Where(x => Math.Min((x.p >> 16) & 255, x.p & 255) > ((x.p >> 8) & 255) + 60)
                    .Select(x => new PixelPoint(x.i % all.Width, x.i / all.Width))];
            }
            Assert.Equal("", AtTheEdges());
            phone.App.OpenPanel();
            Assert.True(InTheLinesColor() > 1000);
            phone.App.ClosePanel();
            Assert.Equal("", AtTheEdges());
            Assert.True(InTheLinesColor() < 10, string.Join(' ', Where().Take(20)));
            phone.Picture($"panel-closed-{theme}-{language}-{scaling}");
        }, () => { Prepare(language); Settings.Set("Theme", theme); }, 1080 / scaling, 2400 / scaling);

        // The lock and the books are icons of the rail like the others, so the line at the top is the name's alone.
        [Theory]
        [InlineData(Held.UprightWithCamera, 411, 914)]
        [InlineData(Held.OnItsSide, Long, Short)]
        [InlineData(Held.Small, 360, 640)]
        public Task TheLockAndTheBooksAreInTheRail(Held held, double width, double height) => Phone.Run(phone =>
        {
            Open(phone, held);
            var gear = Button(phone, "Settings_Title");
            var rail = gear.GetVisualParent<StackPanel>()!.Children;
            Assert.Same(gear, rail[^1]);
            foreach (string name in new[] { "Pw_SetHead", "TT_Killendars" })
            {
                Assert.Contains(Button(phone, name), rail);
                Assert.Equal(In(phone, gear).Size, In(phone, Button(phone, name)).Size);
                Assert.Equal(In(phone, gear).Center.X, In(phone, Button(phone, name)).Center.X, 0.01);
            }
            Assert.Equal(In(phone, Button(phone, "TT_PanelHide")).Center.X, In(phone, gear).Center.X, 0.6);
        }, () => Prepare("En"), width, height);
    }
}
