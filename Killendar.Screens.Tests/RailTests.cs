using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.VisualTree;
using Killendar.Services;
using Xunit;

namespace Killendar.Screens.Tests
{
    /// <summary>The icons of the side panel, measured by the lines somebody sees and not by the box around them.</summary>
    public sealed class RailTests
    {
        private static readonly string[] Rail = ["Killendars", "Encrypt this Killendar", "Import appointments", "Export appointments", "Categories", "Language", "Theme", "App Settings"];

        // The screen of a Pixel 8a, in the app's units.
        private const double Short = 485, Long = 1079;

        /// <summary>How tall a button's icon is.</summary>
        private static double Drawn(Phone phone, string name) => phone.Drawn(phone.Find(name)).Height;

        private static double[] Steps(Phone phone) => [.. Rail.Zip(Rail.Skip(1), (a, b) => Math.Round(phone.Middle(phone.Find(b)).Y - phone.Middle(phone.Find(a)).Y))];

        [Fact]
        public Task TheIconsBesideTheListFillTheRailAndStandApart() => Phone.Run(phone =>
        {
            phone.OpenPanel();
            Assert.All(Steps(phone), step => Assert.Equal(60, step));
            Assert.InRange(Drawn(phone, "App Settings"), 31, 34.1);
        }, () => Phone.Calendar("Killendar", null), Short, Long);

        /// <summary>The Killer icons fill their box alike, so all of them are as large as the gear. 98SE keeps its line icons.</summary>
        [Theory]
        [InlineData("Dark", true)]
        [InlineData("Light", true)]
        [InlineData("98SE", false)]
        public Task EveryIconInTheRailIsAsLargeAsTheGear(string theme, bool isKiller) => Phone.Run(phone =>
        {
            phone.OpenPanel();
            phone.Picture("rail-icons-" + theme);
            static double Longest(Rect seen) => Math.Max(seen.Width, seen.Height);
            double gear = Longest(phone.Drawn(phone.Find("App Settings")));
            foreach (string name in Rail.Append("Hide appointment panel"))
            {
                Assert.Equal(isKiller, phone.Find(name).GetVisualDescendants().OfType<KillerIcon>().Any());
                if (isKiller) Assert.InRange(Longest(phone.Drawn(phone.Find(name))) - gear, -2, 2);
            }
        }, () => { Phone.Calendar("Killendar", null); Settings.Set("Theme", theme); }, Short, Long);

        [Fact]
        public Task AFingerNeverLandsBetweenTwoOfThem() => Phone.Run(phone =>
        {
            phone.OpenPanel();
            foreach (string name in Rail)
            {
                var button = phone.Find(name);
                var middle = phone.Middle(button);
                foreach (double off in new double[] { -29, -24, 0, 24, 29 })
                    foreach (double side in new double[] { -22, 0, 22 })
                    {
                        var hit = phone.Window.InputHitTest(new Point(middle.X + side, middle.Y + off)) as Visual;
                        Assert.True(hit != null && hit.GetSelfAndVisualAncestors().Contains(button), $"{name} at {side}, {off}");
                    }
            }
        }, () => Phone.Calendar("Killendar", null), Short, Long);

        // The lowest screen that still has them apart, one just under it, and a phone on its side.
        [Theory]
        [InlineData(360, 622)]
        [InlineData(360, 619)]
        [InlineData(Long, Short)]
        public Task TheUppermostKeepsClearOfTheArrow(double width, double height) => Phone.Run(phone =>
        {
            phone.Host.Edges = new(0, 54, 0, 24);
            phone.App.ApplyFullScreen();
            phone.Settle();
            phone.OpenPanel();
            double arrow = phone.Middle(phone.Find("Hide appointment panel")).Y + 31 / 2d;
            double icon = phone.Middle(phone.Find(Rail[0])).Y - 33 / 2d;
            Assert.True(icon - arrow >= 27, $"{icon - arrow}");   // as much as between two of the icons
        }, () => { Phone.Calendar("Killendar", null); Options.Set("FullScreen", true); }, width, height);

        [Fact]
        public Task OnAPhoneOnItsSideTheyMoveTogether() => Phone.Run(phone =>
        {
            phone.OpenPanel();
            Assert.All(Steps(phone), step => Assert.Equal(46, step));
            (phone.Window.Width, phone.Window.Height) = (Short, Long);
            phone.Settle();
            Assert.All(Steps(phone), step => Assert.Equal(60, step));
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
            Assert.All(Steps(phone), step => Assert.Equal(60, step));
        }, () => Phone.Calendar("Killendar", null), 1280, 800);

        // 360 high without the bars at the top and bottom, as on a small phone on its side.
        [Theory]
        [InlineData("Dark", true)]
        [InlineData("98SE", false)]
        public Task ARailThatDoesNotFitScrollsOnItsOwnAndFadesWhereItGoesOn(string theme, bool fades) => Phone.Run(phone =>
        {
            phone.OpenPanel();
            var rail = phone.Find("Theme").FindAncestorOfType<Scroller>()!;
            var list = phone.Find("Month").FindAncestorOfType<Scroller>()!;
            Assert.True(rail.Extent.Height > rail.Viewport.Height);
            Assert.Equal(fades ? (false, true) : (false, false), Faded(rail));
            rail.ScrollToEnd();
            phone.Settle();
            Assert.Equal(fades ? (true, false) : (false, false), Faded(rail));
            Assert.Equal((0, 0), (rail.ShadowAbove, rail.ShadowBelow));
            Assert.Equal(0, list.Offset.Y);
        }, () => { Phone.Calendar("Killendar", null); Settings.Set("Theme", theme); }, 640, 312);

        [Fact]
        public Task ARailThatFitsHasNoFade() => Phone.Run(phone =>
        {
            phone.OpenPanel();
            Assert.Equal((false, false), Faded(phone.Find("Theme").FindAncestorOfType<Scroller>()!));
        }, () => Phone.Calendar("Killendar", null), Short, Long);

        /// <summary>Whether what scrolls is gone at the upper and at the lower edge.</summary>
        private static (bool, bool) Faded(Scroller rail) => rail.OpacityMask is Avalonia.Media.IGradientBrush mask
            ? (mask.GradientStops[0].Color.A < 128, mask.GradientStops[^1].Color.A < 128) : (false, false);

        [Theory]
        [InlineData("Dark", true)]
        [InlineData("TrashPolka", true)]
        [InlineData("98SE", false)]
        public Task EveryButtonInThePanelIsCutFromPaper(string theme, bool isCut) => Phone.Run(phone =>
        {
            phone.OpenPanel();
            foreach (string name in Rail.Concat(["Month", "Week", "New appointment", "Hide appointment panel"]))
                Assert.Equal(isCut, phone.Find(name).GetVisualDescendants().OfType<Cut>().Any());
            Assert.DoesNotContain(phone.App.Calendar.GetVisualDescendants(), one => one is Cut);
            // The row that is shown answers a finger too.
            var shown = (Tap)phone.Find("Month");
            var rest = shown.Background;
            shown.IsMarked = true;
            Assert.Equal(isCut, !ReferenceEquals(rest, shown.Background));
        }, () => { Phone.Calendar("Killendar", null); Settings.Set("Theme", theme); }, Short, Long);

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
