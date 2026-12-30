using Avalonia;
using Avalonia.Controls;
using Avalonia.VisualTree;
using Killendar.Services;
using Xunit;

namespace Killendar.Screens.Tests
{
    /// <summary>The icons of the side panel, measured by the lines somebody sees and not by the box around them.</summary>
    public sealed class RailTests
    {
        private static readonly string[] Rail = ["Import appointments", "Export appointments", "Categories", "Language", "Theme", "App Settings"];

        // The screen of a Pixel 8a, in the app's units.
        private const double Short = 485, Long = 1079;

        /// <summary>How tall the lines of a button's icon are.</summary>
        private static double Drawn(Phone phone, string name)
        {
            var line = phone.Find(name).GetVisualDescendants().OfType<Avalonia.Controls.Shapes.Path>().Single();
            var box = line.Data!.Bounds.Inflate(line.StrokeThickness / 2);
            return box.TransformToAABB(line.TransformToVisual(phone.Window)!.Value).Height;
        }

        private static double[] Steps(Phone phone) => [.. Rail.Zip(Rail.Skip(1), (a, b) => Math.Round(phone.Middle(phone.Find(b)).Y - phone.Middle(phone.Find(a)).Y))];

        [Fact]
        public Task TheIconsBesideTheListFillTheRailAndStandApart() => Phone.Run(phone =>
        {
            phone.OpenPanel();
            Assert.All(Steps(phone), step => Assert.Equal(56, step));
            Assert.InRange(Drawn(phone, "App Settings"), 31, 34);
            // The finger has the whole width of the rail, and no gap between two buttons.
            Assert.All(Rail, name => Assert.True(phone.Find(name).Bounds is { Width: >= 46, Height: 56 }));
        }, () => Phone.Calendar("Killendar", null), Short, Long);

        [Fact]
        public Task OnAPhoneOnItsSideTheyMoveTogether() => Phone.Run(phone =>
        {
            phone.OpenPanel();
            Assert.All(Steps(phone), step => Assert.Equal(46, step));
            (phone.Window.Width, phone.Window.Height) = (Short, Long);
            phone.Settle();
            Assert.All(Steps(phone), step => Assert.Equal(56, step));
        }, () => Phone.Calendar("Killendar", null), Long, Short);

        [Fact]
        public Task OnAScreenThatIsTooLowForAllOfThemTheyMoveTogether() => Phone.Run(phone =>
        {
            phone.OpenPanel();
            Assert.All(Steps(phone), step => Assert.Equal(46, step));
        }, () => Phone.Calendar("Killendar", null), 320, 380);

        [Fact]
        public Task ATabletOnItsSideHasRoomForThem() => Phone.Run(phone =>
        {
            phone.App.OpenPanel();
            phone.Settle();
            Assert.All(Steps(phone), step => Assert.Equal(56, step));
        }, () => Phone.Calendar("Killendar", null), 1280, 800);

        [Theory]
        [InlineData(Short, Long)]
        [InlineData(Long, Short)]
        [InlineData(360, 720)]
        public Task TheLineAtTheTopLooksAsLargeAsTheRail(double width, double height) => Phone.Run(phone =>
        {
            phone.OpenPanel();
            double rail = Drawn(phone, "App Settings");
            foreach (string name in new[] { "Hide appointment panel", phone.App.Kit.W["Pw_SetHead"], phone.App.Kit.W["TT_Killendars"] })
                Assert.InRange(Drawn(phone, name) / rail, 0.8, 1.05);
        }, () => Phone.Calendar("Killendar", null), width, height);
    }
}
