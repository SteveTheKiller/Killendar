using System.Reflection;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Media;
using Avalonia.VisualTree;
using Killendar.Controls;
using Killendar.Services;
using Killendar.Shell;
using Killendar.Views;
using Xunit;
using Cursors = KillerFamily.Compat.Cursors;

namespace Killendar.Linux.Tests
{
    /// <summary>What the app does on Windows in files that the Linux app doesn't have, or that WPF does by itself.</summary>
    public sealed class ParityTests
    {
        /// <summary>In 98SE a faint line stands between two rows of months. It's drawn, so only the picture shows it. Every other theme has
        /// the months on cards instead (CutPiecesTests).</summary>
        [Fact]
        public Task TheYearHasALineBetweenTheRowsOfMonths() => RealWindow.Run(async real =>
        {
            var before = ThemeManager.Current;
            object calendar = typeof(MainWindow).GetField("_calendar", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(real.Window)!;
            void Show(string view) => calendar.GetType().GetMethod("SelectView", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)!.Invoke(calendar, [view]);
            try
            {
                Show("Year");
                foreach (var theme in new[] { Theme.SE98 })
                {
                    ThemeManager.Apply(theme);
                    await RealWindow.Until(() => Months() is { IsEffectivelyVisible: true, Bounds.Height: > 0 }, "the year");
                    await Task.Delay(700);   // the themes cross over
                    real.Shoot("year-" + theme);
                    var months = Months()!;
                    var rows = (int)months.GetType().GetProperty("Rows")!.GetValue(months)!;
                    Assert.True(rows > 1);
                    RealWindow.Settle();
                    using var picture = real.Window.CaptureRenderedFrame()!;
                    for (int row = 0; row < rows - 1; row++)
                    {
                        double top = YearView.RuleTop(row, months.Bounds.Height / rows, months.GetVisualChildren().OfType<Control>().First().DesiredSize.Height);
                        var at = Avalonia.VisualExtensions.TranslatePoint(months, new Point(0, top + 0.5), real.Window)!.Value;
                        int wide = (int)months.Bounds.Width;
                        double line = Stands(picture, at, wide / 4, wide / 2), end = Stands(picture, at, 0, wide / 50);
                        Assert.True(line > 10, $"{theme}, row {row}: the line stands out by {line}.");
                        Assert.True(end < line / 3, $"{theme}, row {row}: its end stands out by {end}, and its middle by {line}.");
                    }
                }
            }
            finally { Show("Month"); ThemeManager.Apply(before); }

            Control? Months() => real.Window.GetVisualDescendants().OfType<Control>().FirstOrDefault(c => c.GetType().Name == "MonthGrid");
        });

        /// <summary>
        /// Over the calendar, Space waits for a drag, and a tap is passed on to the focused day. Here, whatever is passed on goes
        /// through the window once more, so it could be caught again and again until the app crashed.
        /// </summary>
        [Fact]
        public Task SpaceOverTheCalendarOpensTheFocusedDayOnce() => RealWindow.Run(async real =>
        {
            object calendar = typeof(MainWindow).GetField("_calendar", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(real.Window)!;
            calendar.GetType().GetMethod("SelectView", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)!.Invoke(calendar, ["Month"]);
            MonthView? month = null; Control? day = null;
            await RealWindow.Until(() => (month = real.Window.GetVisualDescendants().OfType<MonthView>().FirstOrDefault(m => m.IsEffectivelyVisible)) != null
                && (day = month.GetVisualDescendants().OfType<CalendarKeyboard.DayBorder>().Skip(16).FirstOrDefault()) is { Bounds.Height: > 20 }, "the month");
            int opened = 0; month!.DaySelected += _ => opened++;
            real.Window.MouseMove(Avalonia.VisualExtensions.TranslatePoint(day!, new Point(20, day!.Bounds.Height - 6), real.Window)!.Value);
            Assert.True(day.Focus()); RealWindow.Settle();
            real.Window.KeyPress(Avalonia.Input.Key.Space, Avalonia.Input.RawInputModifiers.None, Avalonia.Input.PhysicalKey.Space, " ");
            Assert.Equal(0, opened);   // a drag could still follow
            real.Window.KeyRelease(Avalonia.Input.Key.Space, Avalonia.Input.RawInputModifiers.None, Avalonia.Input.PhysicalKey.Space, " ");
            RealWindow.Settle();
            Assert.Equal(1, opened);
        });

        // How far a row of pixels stands out from the one two above it, on average, because the film grain is on both.
        private static double Stands(Avalonia.Media.Imaging.Bitmap picture, Point from, int skip, int count)
        {
            return Math.Abs(Mean(0) - Mean(-2));
            double Mean(int below)
            {
                byte[] row = new byte[count * 4];
                var pin = System.Runtime.InteropServices.GCHandle.Alloc(row, System.Runtime.InteropServices.GCHandleType.Pinned);
                try { picture.CopyPixels(new PixelRect((int)from.X + skip, (int)from.Y + below, count, 1), pin.AddrOfPinnedObject(), row.Length, row.Length); }
                finally { pin.Free(); }
                return row.Where((_, i) => i % 4 != 3).Average(b => b);
            }
        }

        /// <summary>As a window gets narrower the view tabs shrink together and fill the bar, and then move to a row of their own. They are
        /// never pressed down to their names beside empty room.</summary>
        [Theory]
        [InlineData(Theme.Dark, "EnUS", 1.0)]
        [InlineData(Theme.Dark, "De", 1.25)]
        [InlineData(Theme.SE98, "EnUS", 1.0)]
        public Task TheViewTabsShrinkTogetherAndThenMoveToTheirRow(Theme theme, string locale, double size) => RealWindow.Run(async real =>
        {
            const BindingFlags inside = BindingFlags.Instance | BindingFlags.NonPublic;
            var before = (ThemeManager.Current, LocaleManager.Current); double scale = (double)typeof(MainWindow).GetField("_appScale", inside)!.GetValue(real.Window)!;
            void Size(double to) => typeof(MainWindow).GetMethod("ApplyAppScale", inside)!.Invoke(real.Window, [to, false]);
            void Speak(Locale to) { LocaleManager.Apply(to); typeof(MainWindow).GetMethod("RelocalizeDynamicUi", inside)!.Invoke(real.Window, null); }
            var tabs = new[] { "Month", "Week", "Day", "Agenda", "Year" }.Select(v => real.Named<Button>("Tab" + v)).ToArray();
            var host = real.Named<Grid>("TitleToolbarHost"); var band = real.Named<Control>("ViewTabBand");
            try
            {
                ThemeManager.Apply(theme); Speak(Enum.Parse<Locale>(locale)); Size(size);
                var seen = new List<string>();
                for (double wide = 1500; wide >= 660; wide -= 40)
                {
                    real.Window.Width = wide * size;
                    for (int i = 0; i < 5; i++) { await Task.Delay(20); RealWindow.Settle(); }
                    bool onBar = ReferenceEquals(host, band.Parent);
                    double[] widths = [.. tabs.Select(t => t.Bounds.Width)]; string all = $"{wide}: {string.Join(", ", widths)} in {host.Bounds.Width}";
                    string now = !onBar ? "row" : widths[0] >= 199 ? "long" : "medium";
                    if (seen.LastOrDefault() != now) seen.Add(now);
                    if (!onBar) { Assert.Same(real.Named<Grid>("ViewTabRow"), band.Parent); continue; }
                    Assert.True(widths.Max() - widths.Min() < 0.6, $"{all}: not all one width");
                    double free = (host.Bounds.Width - widths.Sum()) * size;
                    Assert.True(widths[0] >= 199 || free < 8 + 6 * size, $"{all} leaves {free} unused");
                }
                Assert.Equal(["long", "medium", "row"], seen);
            }
            finally { Size(scale); real.Window.Width = 1200; Speak(before.Item2); ThemeManager.Apply(before.Item1); for (int i = 0; i < 10; i++) { await Task.Delay(30); RealWindow.Settle(); } }
        });

        /// <summary>The view tabs share the title bar's room, all one width, as KillerScan's do. None of it is kept empty: the app's icon
        /// and name are there to drag the window by.</summary>
        [Theory]
        [InlineData(Theme.Dark, "EnUS", 1.0)]
        [InlineData(Theme.Dark, "EnUS", 1.25)]
        [InlineData(Theme.SE98, "EnUS", 1.0)]
        [InlineData(Theme.SE98, "HuHU", 1.25)]
        [InlineData(Theme.Bruised, "De", 1.0)]
        [InlineData(Theme.Bruised, "Ar", 1.25)]
        public Task TheViewTabsShareTheTitleBar(Theme theme, string locale, double size) => RealWindow.Run(async real =>
        {
            var language = Enum.Parse<Locale>(locale);
            const BindingFlags inside = BindingFlags.Instance | BindingFlags.NonPublic;
            var before = (ThemeManager.Current, LocaleManager.Current); double scale = (double)typeof(MainWindow).GetField("_appScale", inside)!.GetValue(real.Window)!;
            void Size(double to) => typeof(MainWindow).GetMethod("ApplyAppScale", inside)!.Invoke(real.Window, [to, false]);
            void Speak(Locale to) { LocaleManager.Apply(to); typeof(MainWindow).GetMethod("RelocalizeDynamicUi", inside)!.Invoke(real.Window, null); }
            async Task Rest() { for (int i = 0; i < 10; i++) { await Task.Delay(30); RealWindow.Settle(); } }
            var tabs = new[] { "Month", "Week", "Day", "Agenda", "Year" }.Select(v => real.Named<Button>("Tab" + v)).ToArray();
            var host = real.Named<Grid>("TitleToolbarHost"); var band = real.Named<Control>("ViewTabBand");
            var calendar = (Killendar.Features.CalendarController)typeof(MainWindow).GetField("_calendar", inside)!.GetValue(real.Window)!;
            try
            {
                ThemeManager.Apply(theme); Speak(language); Size(size);
                double was = 0;
                foreach (double wide in new[] { 1120, 1300, 1900, 1300, 1120 })
                {
                    real.Window.Width = wide * size; await Rest();
                    real.Shoot($"tabs-{theme}-{language}-{size * 100:0}-{wide}");
                    Assert.Same(host, band.Parent);
                    double[] widths = [.. tabs.Select(t => t.Bounds.Width)]; string all = $"{wide}: {string.Join(", ", widths)} in {host.Bounds.Width}";
                    Assert.True(widths.Max() - widths.Min() < 0.6, all);
                    // Both widths are in the bar's own units, which carry the app size.
                    double free = (host.Bounds.Width - widths.Sum()) * size;
                    Assert.True(free > 7, $"{all} leaves {free} after the title");
                    // All the room there is, until each is as wide as it gets in a row of its own.
                    Assert.True(widths[0] >= 199 || free < 8 + 6 * size, $"{all} leaves {free} unused");
                    foreach (var tab in tabs)
                    {
                        var label = (TextBlock)((Grid)tab.Content!).Children[1]; Assert.True(label.IsVisible);
                        Assert.True(label.Bounds.Width + 0.6 >= label.DesiredSize.Width - label.Margin.Left - label.Margin.Right && label.TextLayout.WidthIncludingTrailingWhitespace <= label.Bounds.Width + 0.6, $"{all}: \"{label.Text}\" is cut off");
                    }
                    // Month is laid out like the others, and its arrow stands as far from the right side as the icon from the left,
                    // or outside 98SE 3 further in, clear of the frayed end of the open tab's stroke.
                    // An icon isn't mirrored in Arabic, so there its own left is the tab's right.
                    double From(Visual of, double at, Button tab)
                    {
                        double X(double x) => Avalonia.VisualExtensions.TranslatePoint(of, new Point(x, 0), tab)!.Value.X;
                        return X(0) <= X(of.Bounds.Width) ? X(at) : X(of.Bounds.Width - at);
                    }
                    (double Icon, double Middle) Lies(int i)
                    {
                        calendar.SelectView(i == 0 ? "Month" : "Week"); RealWindow.Settle(); RealWindow.Settle();
                        var parts = ((Grid)tabs[i].Content!).Children; return (From(parts[0], 0, tabs[i]), From(parts[1], parts[1].Bounds.Width / 2, tabs[i]));
                    }
                    var week = Lies(1); var month = Lies(0); var name = ((Grid)tabs[0].Content!).Children[1];
                    var mark = (Control)real.Named<Button>("MonthModeBtn").Content!;
                    double end = tabs[0].Bounds.Width - From(mark, mark.Bounds.Width, tabs[0]), gap = From(mark, 0, tabs[0]) - From(name, name.Bounds.Width, tabs[0]);
                    string lies = $"{all}: icon {month.Icon} and {week.Icon}, name {month.Middle} and {week.Middle}, arrow {end} from the side, {gap} after the name";
                    Assert.True(Math.Abs(month.Icon - week.Icon) < 0.6 && Math.Abs(end - month.Icon - (theme == Theme.SE98 ? 0 : 3)) < 1.6 && gap > 2, lies);
                    // Month's name leaves the middle only to clear the arrow.
                    Assert.True(Math.Abs(month.Middle - week.Middle) < 0.6 || gap < 5.1, lies);
                    if (wide == 1300) { if (was > 0) Assert.Equal(was, widths[0], 0.6); was = widths[0]; }
                }
            }
            finally { Size(scale); real.Window.Width = 1200; Speak(before.Item2); ThemeManager.Apply(before.Item1); await Rest(); }
        });

        /// <summary>In every theme the title bar grows with the app as one piece: its height, the icon, the wordmark, the buttons
        /// and the tabs in it, as much as the page under it. A theme picked at a larger size has its own bar at that size at once.</summary>
        [Fact]
        public Task TheTitleBarGrowsAsOnePiece() => RealWindow.Run(async real =>
        {
            const BindingFlags inside = BindingFlags.Instance | BindingFlags.NonPublic;
            var before = ThemeManager.Current; double scale = (double)typeof(MainWindow).GetField("_appScale", inside)!.GetValue(real.Window)!;
            async Task Size(double to) { typeof(MainWindow).GetMethod("ApplyAppScale", inside)!.Invoke(real.Window, [to, false]); await Rest(); }
            async Task Pick(Theme to) { ThemeManager.Apply(to); await Rest(); }
            async Task Rest() { for (int i = 0; i < 10; i++) { await Task.Delay(30); RealWindow.Settle(); } }
            // How large a part is in the window's own pixels.
            Size Drawn(string name)
            {
                var of = real.Named<Control>(name);
                if (of is AppMark whole) of = whole.Children[0];   // the icon and the name in one piece
                Point At(double x, double y) => Avalonia.VisualExtensions.TranslatePoint(of, new Point(x, y), real.Window)!.Value;
                return new Size(Math.Abs(At(of.Bounds.Width, 0).X - At(0, 0).X), At(0, of.Bounds.Height).Y - At(0, 0).Y);
            }
            double Bar() => real.Named<Grid>("RootGrid").RowDefinitions[0].ActualHeight;
            string[] parts = ["MinimizeBtn", "MaximizeBtn", "CloseBtn", "KillendarsButton", "LockButton", "TabMonth"];
            void Grown(double size, Dictionary<string, Size> from, double bar)
            {
                Assert.InRange(Bar(), bar * size - 0.6, bar * size + 1);
                foreach (var (name, was) in from)
                {
                    // The tabs and the buttons fit the bar, which is a whole number of pixels tall, and 98SE's buttons and its icon are too, with whole pixels around them.
                    bool whole = bar == 27 && (name.EndsWith("Btn") || name.EndsWith("Button") || name == "PlainTitleIcon");
                    Assert.Equal(was.Height * size, Drawn(name).Height, name == "LogoMark" ? 1.4 : whole ? 0.8 : bar == 27 && name != "TabMonth" ? 0.1 : 0.6);
                    // The tabs share the room, and a name's letters don't grow to the exact pixel.
                    if (name != "TabMonth") Assert.Equal(was.Width * size, Drawn(name).Width, name is "KillendarsButton" or "LogoMark" ? 2 : whole ? 0.8 : 0.1);
                }
            }
            try
            {
                real.Window.Width = 1700;
                await Pick(Theme.Light); await Size(1);
                var light = parts.Append("LogoMark").ToDictionary(name => name, Drawn);
                Grown(1, light, 34);
                await Pick(Theme.SE98);
                var at100 = parts.Append("PlainTitleIcon").ToDictionary(name => name, Drawn); double page = Drawn("NewEventBtn").Height;
                Assert.Equal(new Size(25, 23), at100["CloseBtn"]);
                Grown(1, at100, 27);
                foreach (double size in new[] { 0.8, 1.1, 1.25, 1.3, 1.5 })
                {
                    await Size(size);
                    real.Shoot($"98-bar-{size * 100:0}");
                    Assert.Same(real.Named<Grid>("TitleToolbarHost"), real.Named<Control>("ViewTabBand").Parent);
                    Grown(size, at100, 27);
                    Assert.Equal(page * size, Drawn("NewEventBtn").Height, 1.0);
                }
                await Size(1.25);
                await Pick(Theme.Light);
                Assert.Equal(42, Bar(), 0.1);
                foreach (double size in new[] { 1.25, 0.8, 1.5, 1.25 })
                {
                    await Size(size);
                    real.Shoot($"light-bar-{size * 100:0}");
                    Grown(size, light, 34);
                }
                double large = Drawn("TabMonth").Height;
                await Pick(Theme.SE98);
                Grown(1.25, at100, 27);
                await Pick(Theme.Light);
                Assert.Equal(42, Bar(), 0.1); Assert.Equal(large, Drawn("TabMonth").Height, 0.1);
                await Size(1);
                Assert.Equal(34, Bar(), 0.1); Assert.True(large > Drawn("TabMonth").Height + 6);
                foreach (var (name, was) in light) if (name != "TabMonth") Assert.Equal(was, Drawn(name));
            }
            finally { await Size(scale); real.Window.Width = 1200; await Pick(before); }
        });

        /// <summary>98SE's window buttons have only Windows 98's five colors at every display scale, so no line of an edge or
        /// a mark lies between two pixels, and the underscore is as thick as it should be.</summary>
        [Theory]
        [InlineData(1.0, 2)]
        [InlineData(1.25, 2)]
        [InlineData(1.5, 2)]
        [InlineData(1.75, 2)]
        [InlineData(2.0, 4)]
        public Task The98SEButtonsLieOnWholePixels(double display, int thick) => RealWindow.Run(async real =>
        {
            var before = ThemeManager.Current;
            try
            {
                ThemeManager.Apply(Theme.SE98); real.Window.SetRenderScaling(display);
                for (int i = 0; i < 10; i++) { await Task.Delay(30); RealWindow.Settle(); }
                using var picture = real.Window.CaptureRenderedFrame()!;
                var row = new byte[picture.PixelSize.Width * 4];
                foreach (string name in new[] { "MinimizeBtn", "MaximizeBtn", "CloseBtn" })
                {
                    var button = real.Named<Control>(name);
                    Point At(double x, double y) => Avalonia.VisualExtensions.TranslatePoint(button, new Point(x, y), real.Window)!.Value * display;
                    int left = (int)Math.Round(At(0, 0).X), right = (int)Math.Round(At(button.Bounds.Width, 0).X), middle = (left + right) / 2, black = 0;
                    var colors = new HashSet<int>();
                    for (int y = (int)Math.Round(At(0, 0).Y), foot = (int)Math.Round(At(0, button.Bounds.Height).Y), line = display < 2 ? 1 : 2; y < foot; y++)
                    {
                        var pin = System.Runtime.InteropServices.GCHandle.Alloc(row, System.Runtime.InteropServices.GCHandleType.Pinned);
                        try { picture.CopyPixels(new PixelRect(0, y, picture.PixelSize.Width, 1), pin.AddrOfPinnedObject(), row.Length, row.Length); }
                        finally { pin.Free(); }
                        for (int x = left; x < right; x++) colors.Add(row[x * 4] << 16 | row[x * 4 + 1] << 8 | row[x * 4 + 2]);
                        if (y < foot - line && row[middle * 4] == 0) black++;
                    }
                    int[] five = [0xFFFFFF, 0xDFDFDF, 0xC0C0C0, 0x808080, 0x000000];
                    Assert.True(colors.SetEquals(five), $"{name} at {display}: {string.Join(", ", colors.Select(c => c.ToString("X6")))}");
                    if (name == "MinimizeBtn") Assert.Equal(thick, black);
                }
            }
            finally { real.Window.SetRenderScaling(1); ThemeManager.Apply(before); RealWindow.Settle(); }
        });

        /// <summary>The footer grows and shrinks with the app too, as the title bar does: its height, every text in it and the grip, which
        /// stays in its corner.</summary>
        [Fact]
        public Task TheFooterGrowsWithTheApp() => RealWindow.Run(async real =>
        {
            const BindingFlags inside = BindingFlags.Instance | BindingFlags.NonPublic;
            var before = ThemeManager.Current; double scale = (double)typeof(MainWindow).GetField("_appScale", inside)!.GetValue(real.Window)!;
            async Task Size(double to) { typeof(MainWindow).GetMethod("ApplyAppScale", inside)!.Invoke(real.Window, [to, false]); for (int i = 0; i < 10; i++) { await Task.Delay(30); RealWindow.Settle(); } }
            Rect On(Control part) => new(Avalonia.VisualExtensions.TranslatePoint(part, default, real.Window)!.Value,
                Avalonia.VisualExtensions.TranslatePoint(part, new Point(part.Bounds.Width, part.Bounds.Height), real.Window)!.Value);
            var root = real.Named<Grid>("RootGrid");
            try
            {
                real.Window.Width = 1700;
                foreach (var theme in new[] { Theme.SE98, Theme.Dark, Theme.Light })
                {
                    ThemeManager.Apply(theme); await Size(1);
                    var corner = real.Named<KillerFamily.Controls.FooterCorner>("FooterCell");
                    Control grip = real.Named<Canvas>(theme == Theme.SE98 ? "ResizeGripLines" : "ResizeGripDots");
                    Control[] texts = [real.Named<TextBlock>("StatusText"), corner.VersionText, corner.Copyright];
                    double End() => On(root).Bottom;
                    var first = texts.Select(On).ToArray(); var held = On(grip); double end = End();
                    Assert.Equal(24, root.RowDefinitions[2].ActualHeight);
                    foreach (double size in new[] { 0.8, 1.25, 1.5, 1 })
                    {
                        await Size(size);
                        real.Shoot($"footer-{theme}-{size * 100:0}");
                        Assert.Equal(24 * size, root.RowDefinitions[2].ActualHeight, 0.5);
                        for (int i = 0; i < texts.Length; i++) Assert.Equal(first[i].Height * size, On(texts[i]).Height, 1.1);
                        Assert.Equal(held.Width * size, On(grip).Width, 0.1);
                        Assert.Equal((end - held.Bottom) * size, End() - On(grip).Bottom, 0.6);
                        Assert.Equal((On(root).Right - held.Right) * size, On(root).Right - On(grip).Right, 0.6);
                        // The copyright stays 8 clear of the grip's dots.
                        Assert.InRange(On(grip).Left - On(texts[2]).Right, 6 * size, 10 * size);
                    }
                    Assert.Equal(first, texts.Select(On));
                }
            }
            finally { await Size(scale); real.Window.Width = 1200; ThemeManager.Apply(before); RealWindow.Settle(); }
        });

        /// <summary>98SE has the view tabs in the title bar and the toolbar on the card too, at every app size.</summary>
        [Fact]
        public Task The98SETabsRideInTheTitleBar() => RealWindow.Run(async real =>
        {
            const BindingFlags inside = BindingFlags.Instance | BindingFlags.NonPublic;
            var before = ThemeManager.Current; double scale = (double)typeof(MainWindow).GetField("_appScale", inside)!.GetValue(real.Window)!;
            void Size(double to) { typeof(MainWindow).GetMethod("ApplyAppScale", inside)!.Invoke(real.Window, [to, false]); for (int i = 0; i < 4; i++) RealWindow.Settle(); }
            var calendar = (Killendar.Features.CalendarController)typeof(MainWindow).GetField("_calendar", inside)!.GetValue(real.Window)!;
            try
            {
                ThemeManager.Apply(Theme.SE98);
                foreach (double size in new[] { 1, 1.25, 1.5 })
                {
                    Size(size); real.Window.Width = 1200 * size; for (int i = 0; i < 4; i++) RealWindow.Settle();
                    var band = real.Named<Control>("ViewTabBand"); var card = real.Named<Control>("ContentPane");
                    Assert.Same(real.Named<Grid>("TitleToolbarHost"), band.Parent);
                    Assert.Same(real.Named<Grid>("CardGrid"), real.Named<Grid>("ToolbarGrid").Parent);
                    double Y(Control of, double at) => Avalonia.VisualExtensions.TranslatePoint(of, new Point(0, at), real.Window)!.Value.Y;
                    double? cardTop = null;
                    foreach (string view in new[] { "Month", "Week", "Agenda", "Year" })
                    {
                        calendar.SelectView(view); for (int i = 0; i < 3; i++) RealWindow.Settle();
                        real.Shoot($"98se-tabs-{size * 100:0}-{view}");
                        cardTop ??= Y(card, 0); Assert.Equal(cardTop.Value, Y(card, 0), 1);
                        foreach (string other in new[] { "Month", "Week", "Day", "Agenda", "Year" })
                        {
                            var tab = real.Named<Button>("Tab" + other); var label = (TextBlock)((Grid)tab.Content!).Children[1];
                            var clip = tab.GetVisualDescendants().OfType<Avalonia.Controls.Presenters.ContentPresenter>().First();
                            Assert.True(label.Bounds.Height <= clip.Bounds.Height + 0.6, $"{size}, {view} open: \"{other}\" is {label.Bounds.Height} tall in a tab with room for {clip.Bounds.Height}");
                            // The open tab covers the toolbar's two raised rows, a pixel each at these sizes.
                            if (other == view) Assert.InRange(Y(tab, tab.Bounds.Height) - cardTop.Value, 1.9, 3);
                            var month = (TextBlock)((Grid)real.Named<Button>("TabMonth").Content!).Children[1];
                            Assert.InRange(Y(label, 0) - Y(month, 0), -0.6, 0.6);
                        }
                    }
                }
                // Too narrow for them in the bar: a row of their own, and the open one still joins the page. Dark as it always was.
                Size(1); real.Window.Width = 700;
                foreach (var (theme, reach) in new[] { (Theme.SE98, 2), (Theme.Dark, 2) })
                {
                    ThemeManager.Apply(theme); calendar.SelectView("Agenda"); await Task.Delay(700); RealWindow.Settle();
                    real.Shoot($"tabs-row-{theme}");
                    Assert.Same(real.Named<Grid>("ViewTabRow"), real.Named<Control>("ViewTabBand").Parent);
                    double Y(string name, bool foot) { var of = real.Named<Control>(name); return Avalonia.VisualExtensions.TranslatePoint(of, new Point(0, foot ? of.Bounds.Height : 0), real.Window)!.Value.Y; }
                    Assert.InRange(Y("TabAgenda", true) - Y("ContentPane", false), reach - 1, reach + 1);
                }
                real.Window.Width = 1200; await Task.Delay(100); for (int i = 0; i < 4; i++) RealWindow.Settle();
                real.Shoot("tabs-bar-Dark");
            }
            finally { Size(scale); real.Window.Width = 1200; ThemeManager.Apply(before); calendar.SelectView("Month"); RealWindow.Settle(); }
        });

        /// <summary>A dialog has the theme's own face, also one that names none. In 98SE that's a different one.</summary>
        [Fact]
        public Task EveryWindowHasTheThemesFont() => RealWindow.Run(async real =>
        {
            var before = ThemeManager.Current;
            var plain = new Window { Content = new TextBlock { Text = "Killendar" } };
            var own = new Window { FontFamily = new FontFamily("Liberation Mono") };
            try
            {
                ThemeManager.Apply(Theme.SE98);
                plain.Show(); own.Show();
                RealWindow.Settle();
                Assert.Equal(real.Window.FontFamily, plain.FontFamily);
                Assert.NotEqual(FontFamily.Default, plain.FontFamily);
                Assert.Equal("Liberation Mono", own.FontFamily.Name);
                var classic = plain.FontFamily;
                ThemeManager.Apply(Theme.Black);
                RealWindow.Settle();
                Assert.NotEqual(classic, plain.FontFamily);
                Assert.Equal(real.Window.FontFamily, plain.FontFamily);
            }
            finally { plain.Close(); own.Close(); ThemeManager.Apply(before); await Task.CompletedTask; }
        });

        /// <summary>In a right-to-left language the grip is in the left corner, and the pointer over it shows that diagonal.</summary>
        [Fact]
        public Task TheGripsPointerFollowsItsCorner() => RealWindow.Run(real =>
        {
            var before = LocaleManager.Current;
            Control[] grips = [real.Named<Canvas>("ResizeGripDots"), real.Named<Canvas>("ResizeGripLines")];
            try
            {
                LocaleManager.Apply(Locale.FaIR);
                RealWindow.Settle();
                Assert.All(grips, grip => Assert.Same(Cursors.SizeNESW, grip.Cursor));
                LocaleManager.Apply(Locale.EnUS);
                RealWindow.Settle();
                Assert.All(grips, grip => Assert.Same(Cursors.SizeNWSE, grip.Cursor));
            }
            finally { LocaleManager.Apply(before); }
        });

        /// <summary>Work week and work hours stay on or off, and say so: filled with the accent when on, gray when off, and a screen reader hears which.</summary>
        [Theory]
        [InlineData("Str_TT_WorkWeek")]
        [InlineData("Str_TT_WorkHours")]
        public Task TheWorkButtonsShowWhetherTheyAreOn(string name) => RealWindow.Run(async real =>
        {
            const BindingFlags inside = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
            object calendar = typeof(MainWindow).GetField("_calendar", inside)!.GetValue(real.Window)!;
            void Show(string view) => calendar.GetType().GetMethod("SelectView", inside)!.Invoke(calendar, [view]);
            Avalonia.Controls.Primitives.ToggleButton? Shown() => real.Window.GetVisualDescendants().OfType<Avalonia.Controls.Primitives.ToggleButton>()
                .FirstOrDefault(b => b.IsEffectivelyVisible && Avalonia.Automation.AutomationProperties.GetName(b) == LocaleManager.Loc(name));
            void Click()
            {
                var at = Shown()!.TranslatePoint(new Point(6, 6), real.Window)!.Value;
                real.Window.MouseMove(at);
                real.Window.MouseDown(at, Avalonia.Input.MouseButton.Left);
                real.Window.MouseUp(at, Avalonia.Input.MouseButton.Left);
                RealWindow.Settle();
            }
            try
            {
                Show("Week");
                await RealWindow.Until(() => Shown() != null, "the button to be there");
                Assert.False(Shown()!.IsChecked);
                Click();
                Assert.True(Shown()!.IsChecked);
                Click();
                Assert.False(Shown()!.IsChecked);
            }
            finally { Show("Month"); RealWindow.Settle(); }
        });

        /// <summary>The app's icon is a picture, so a language that reads from right to left doesn't turn it around.</summary>
        [Fact]
        public Task TheIconIsNotMirrored() => RealWindow.Run(_ =>
        {
            byte[] Drawn(FlowDirection reads)
            {
                var window = new Avalonia.Controls.Window { Width = 64, Height = 64, FlowDirection = reads, Content = new AppIcon { Source = AppIcon.Main, Width = 64, Height = 64 } };
                try
                {
                    window.Show();
                    RealWindow.Settle();
                    var picture = new MemoryStream();
                    window.CaptureRenderedFrame()!.Save(picture, Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default);
                    return picture.ToArray();
                }
                finally { window.Close(); }
            }
            Assert.Equal(Drawn(FlowDirection.LeftToRight), Drawn(FlowDirection.RightToLeft));
        });

        /// <summary>The text around a link makes room for it once, and has to again when the link's words change with the language.</summary>
        [Fact]
        public Task ALinkIsAsWideAsItsWordsInANewLanguage() => RealWindow.Run(async real =>
        {
            var before = LocaleManager.Current;
            void Do(string what, params object?[] with) => typeof(MainWindow).GetMethod(what, BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(real.Window, with);
            var about = real.Named<Control>("AboutOverlay");
            var copy = about.GetVisualDescendants().OfType<KillerFamily.Compat.Hyperlink>();
            async Task<Dictionary<string, double>> Widths(string shot)
            {
                Do("ShowAboutOverlay");
                await RealWindow.Until(() => about.IsVisible && copy.Any(), "About to open");
                RealWindow.Settle();
                real.Shoot(shot);
                return copy.Where(link => link.Inlines!.Text is { Length: > 0 }).DistinctBy(link => link.Inlines!.Text).ToDictionary(link => link.Inlines!.Text!, link => link.Bounds.Width);
            }
            try
            {
                LocaleManager.Apply(Locale.EnUS);
                await Widths("about-english");
                LocaleManager.Apply(Locale.De);   // with About open
                var switched = await Widths("about-german");
                foreach (var link in copy.ToArray())
                    for (Visual? around = link; around != null && around != about; around = around.GetVisualParent()) (around as Avalonia.Layout.Layoutable)?.InvalidateMeasure();
                foreach (var (words, wide) in await Widths("about-german-again"))
                    Assert.True(Math.Abs(wide - switched[words]) < 0.6, $"\"{words}\" has {switched[words]} and needs {wide}");
            }
            finally
            {
                LocaleManager.Apply(before);
                Do("AboutClose_Click", real.Window, new Avalonia.Interactivity.RoutedEventArgs());
                await RealWindow.Until(() => !about.IsVisible, "About to close");
            }
        });

        /// <summary>Windows lists a connected network drive among the others. Linux has it wherever somebody mounted it.</summary>
        [Fact]
        public void ANetworkDriveIsListedWhereverItIsMounted() =>
            Assert.Equal(["/", "/home/me/music", "/srv/team files"], FileDialog.MountedPlaces(
                ["/dev/sda2 / ext4 rw 0 0", "//nas/music /home/me/music cifs rw 0 0", "nas:/team /srv/team\\040files nfs4 rw 0 0", "/dev/sda3 /home ext4 rw 0 0", "systemd-1 /srv/later autofs rw 0 0"],
                new Dictionary<string, string>(), device => device, "Local Disk").Select(place => place.Path));

        /// <summary>GNOME and others keep a share that was opened in their file manager as a folder with its address for a name.</summary>
        [Theory]
        [InlineData("smb-share:server=nas.local,share=music,user=me", "music (\u200Enas.local\u200E)")]
        [InlineData("smb-share:domain=home,server=nas,share=team%20files", "team files (\u200Enas\u200E)")]
        [InlineData("sftp:host=pi,user=me", "pi")]
        [InlineData("dav:host=cloud.example.com,ssl=true,prefix=%2Ffiles", "cloud.example.com")]
        [InlineData("nothing like that", null)]
        public void AShareOpenedInTheFileManagerGoesByItsName(string folder, string? name) => Assert.Equal(name, FileDialog.ShareName(folder));

        /// <summary>Killendar's file window has plain icons for pictures too.</summary>
        [Fact]
        public Task PicturesHaveTheirIconInTheFileWindow() => RealWindow.Run(_ => Assert.False(PickerEntry.ShowThumbnails));

        /// <summary>The theme menu's switch, on unless somebody turned it off. A picture that is missing from the app would show as the desktop's icon.</summary>
        [Fact]
        public Task TheFileWindowHasTheKillerIconsUntilTheyAreTurnedOff() => RealWindow.Run(async real =>
        {
            var before = ThemeManager.Current;
            (string Path, bool IsFolder)[] shown = [("/tmp/Work.kcal", false), ("/tmp/trip.ics", false), ("/tmp/some folder", true)];
            string folder = Directory.CreateTempSubdirectory("killendar-icons").FullName;
            Directory.CreateDirectory(Path.Combine(folder, "Trips"));
            foreach (string name in new[] { "Work.kcal", "trip.ics", "contacts.csv", "photo.png", "song.mp3", "notes.txt", "book.pdf", "page.html", "other.no-such-type" })
                File.WriteAllText(Path.Combine(folder, name), "");
            var menu =(ContextMenu)typeof(MainWindow).GetField("ThemeMenu", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)!.GetValue(real.Window)!;
            try
            {
                foreach (var theme in new[] { Theme.Black, Theme.SE98 })
                {
                    ThemeManager.Apply(theme);
                    foreach (var (path, isFolder) in shown)
                        foreach (int size in new[] { 16, 32 })
                        {
                            var icon = KillerIcons.For(path, isFolder, size);
                            Assert.NotNull(icon);
                            Assert.Same(icon, size == 16 ? ShellIcons.Small(path, isFolder) : ShellIcons.Large(path, isFolder));
                        }
                }
                Assert.Null(KillerIcons.For("/tmp/a.no-such-type", false, 16));
                Assert.NotNull(ShellIcons.Small("/tmp/a.no-such-type", false));

                foreach (var theme in new[] { Theme.Black, Theme.SE98 })
                {
                    ThemeManager.Apply(theme);
                    await Task.Delay(700);   // the themes cross over
                    typeof(MainWindow).GetMethod("ThemeButton_Click", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(real.Window, [real.Window, null]);
                    await RealWindow.Until(() => menu.IsOpen && menu.Bounds.Width > 0 && menu.Opacity == 1, "the theme menu");
                    real.Shoot("theme-menu-" + theme);
                    menu.Close();

                    var dialog = new FileDialog(FileDialogMode.Open) { InitialDirectory = folder };
                    try
                    {
                        dialog.Prepare();
                        dialog.Show();
                        for (int i = 0; i < 12; i++) { RealWindow.Settle(); await Task.Delay(50); }
                        RealWindow.Shoot(dialog, "file-window-" + theme);
                    }
                    finally { dialog.Close(); }
                }

                KillerIcons.Set(false);
                Assert.All(shown, one => Assert.Null(KillerIcons.For(one.Path, one.IsFolder, 16)));
                Assert.All(shown, one => Assert.NotNull(ShellIcons.Small(one.Path, one.IsFolder)));
            }
            finally { menu.Close(); KillerIcons.Set(true); ThemeManager.Apply(before); real.Window.Activate(); RealWindow.Settle(); Directory.Delete(folder, true); }
        });

        /// <summary>One notch moves a view 120 pixels, as on Windows. A day of the month shows less than that, so there it's 48.</summary>
        [Fact]
        public Task TheWheelMovesAsFarAsOnWindows() => RealWindow.Run(_ =>
        {
            var view = new ScrollViewer { Content = new Border { Height = 1000, Background = Brushes.Black } };
            var day = new DayScrollViewer { Content = new Border { Height = 1000, Background = Brushes.Black } };
            var window = new Window { Width = 200, Height = 200, Content = new Grid { ColumnDefinitions = new("*,*"), Children = { view, day } } };
            Grid.SetColumn(day, 1);
            window.Show();
            try
            {
                RealWindow.Settle();
                window.MouseWheel(new Point(50, 100), new Vector(0, -1));
                RealWindow.Settle();
                Assert.Equal(120, view.Offset.Y);
                window.MouseWheel(new Point(150, 100), new Vector(0, -1));
                RealWindow.Settle();
                Assert.Equal(48, day.Offset.Y);
                window.MouseWheel(new Point(150, 100), new Vector(0, 1));
                RealWindow.Settle();
                Assert.Equal(0, day.Offset.Y);
            }
            finally { window.Close(); }
        });

        /// <summary>The click that picks closes the list, and the box has to hear of it, or the next click does nothing.</summary>
        [Fact]
        public Task ADropDownOpensOnTheFirstClickAfterAPick() => RealWindow.Run(async _ =>
        {
            var box = new ComboBox { Width = 120, Height = 24, SelectedIndex = 0, VerticalAlignment = Avalonia.Layout.VerticalAlignment.Top };
            foreach (string item in new[] { "One", "Two" }) box.Items.Add(new ComboBoxItem { Content = item });
            var window = new Window { Width = 300, Height = 300, Content = box };
            window.Show();
            try
            {
                foreach (int pick in new[] { 1, 1, 0 })
                {
                    Click(window, box);
                    await RealWindow.Until(() => List().IsOpen && ((Control)box.Items[pick]!).Bounds.Height > 0, "the list to open for pick " + pick);
                    Click(TopLevel.GetTopLevel((Control)box.Items[pick]!)!, (Control)box.Items[pick]!);
                    await RealWindow.Until(() => !List().IsOpen && box.SelectedIndex == pick, "the list to close");
                }
            }
            finally { window.Close(); }

            Avalonia.Controls.Primitives.Popup List() => box.GetVisualDescendants().OfType<Avalonia.Controls.Primitives.Popup>().Single();
        });

        /// <summary>Sync waits while a mouse button is down, for up to 30 seconds. It counts as down only until it comes up, wherever that was.</summary>
        [Fact]
        public Task AMouseButtonIsUpAgainAfterAClick() => RealWindow.Run(_ =>
        {
            var button = new Button { Content = "OK" };
            var window = new Window { Width = 200, Height = 100, Content = button };
            window.Show();
            try
            {
                foreach (var (which, now) in new (Avalonia.Input.MouseButton, Func<System.Windows.Input.MouseButtonState>)[]
                    { (Avalonia.Input.MouseButton.Left, () => System.Windows.Input.Mouse.LeftButton), (Avalonia.Input.MouseButton.Right, () => System.Windows.Input.Mouse.RightButton) })
                {
                    window.MouseDown(new Point(100, 50), which);
                    Assert.Equal(System.Windows.Input.MouseButtonState.Pressed, now());
                    window.MouseUp(new Point(100, 50), which);
                    Assert.Equal(System.Windows.Input.MouseButtonState.Released, now());
                }
            }
            finally { window.Close(); }
        });

        private static void Click(TopLevel window, Control target)
        {
            RealWindow.Settle();
            var at = Avalonia.VisualExtensions.TranslatePoint(target, new Point(target.Bounds.Width / 2, target.Bounds.Height / 2), window)!.Value;
            window.MouseMove(at);
            window.MouseDown(at, Avalonia.Input.MouseButton.Left);
            window.MouseUp(at, Avalonia.Input.MouseButton.Left);
            RealWindow.Settle();
        }

        /// <summary>A group of radio buttons in a dialog is one Tab stop, on the option that's picked, and the arrow keys go from one to the next.</summary>
        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public Task ARadioGroupIsOneTabStop(bool persian) => RealWindow.Run(_ =>
        {
            var before = LocaleManager.Current;
            if (persian) LocaleManager.Apply(Locale.FaIR);
            var dialog = new SearchDialog();
            dialog.Show();
            try
            {
                RealWindow.Settle();
                var row = dialog.GetVisualDescendants().OfType<Panel>().First(p => p.Name == "SpanRow");
                var options = row.Children.OfType<RadioButton>().ToArray();
                options[1].IsChecked = true;
                var query = dialog.GetVisualDescendants().OfType<TextBox>().First(t => t.Name == "QueryBox");
                query.Focus();
                Press(Avalonia.Input.Key.Tab);
                Assert.Same(options[1], Focused());
                Press(persian ? Avalonia.Input.Key.Left : Avalonia.Input.Key.Right);
                Assert.Same(options[2], Focused());
                Press(Avalonia.Input.Key.Down);
                Assert.Same(options[0], Focused());
                Press(persian ? Avalonia.Input.Key.Right : Avalonia.Input.Key.Left);
                Assert.Same(options[2], Focused());
                Press(Avalonia.Input.Key.Up);
                Assert.Same(options[1], Focused());
                Press(Avalonia.Input.Key.Up);
                Assert.True(options[1].IsChecked);   // as on Windows, going there picks nothing yet
                Press(Avalonia.Input.Key.Tab);
                Assert.DoesNotContain(Focused(), options);
                Press(Avalonia.Input.Key.Tab, Avalonia.Input.RawInputModifiers.Shift);
                Assert.Same(options[1], Focused());
            }
            finally { dialog.Close(); LocaleManager.Apply(before); RealWindow.Settle(); }

            object? Focused() => dialog.FocusManager!.GetFocusedElement();
            void Press(Avalonia.Input.Key key, Avalonia.Input.RawInputModifiers with = Avalonia.Input.RawInputModifiers.None)
            {
                dialog.KeyPress(key, with, Avalonia.Input.PhysicalKey.None, null);
                dialog.KeyRelease(key, with, Avalonia.Input.PhysicalKey.None, null);
                RealWindow.Settle();
            }
        });

        /// <summary>A card's long header line scrolls to its end once by itself, but not with animations off.</summary>
        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public Task ALongHeaderLineKeepsStillWithoutAnimations(bool off) => RealWindow.Run(async _ =>
        {
            var line = new TextBlock { Text = "A header line that is a good deal longer than the card it stands in" };
            var clip = new Border { Width = 100, ClipToBounds = true, Child = new Canvas { Height = 20, Children = { line } } };
            TabTitleScroll.SetHoverSource(clip, clip);
            TabTitleScroll.PlayWhenShown(clip);
            var window = new Window { Width = 300, Height = 100, Content = clip };
            Anim.Enabled = !off;
            window.Show();
            try
            {
                double furthest = 0;
                for (var clock = System.Diagnostics.Stopwatch.StartNew(); clock.Elapsed < TimeSpan.FromSeconds(2.5);)
                {
                    RealWindow.Settle();
                    furthest = Math.Min(furthest, (line.RenderTransform as TranslateTransform)?.X ?? 0);
                    await Task.Delay(20);
                }
                Assert.True(off ? furthest == 0 : furthest < -10, $"It went to {furthest}.");
            }
            finally { window.Close(); Anim.Enabled = true; }
        });

        /// <summary>Windows keeps some names for itself, such as "aux". Linux doesn't, so a new folder can have them.</summary>
        [Theory]
        [InlineData("aux", FolderNameProblem.None)]
        [InlineData("con.d", FolderNameProblem.None)]
        [InlineData("a/b", FolderNameProblem.InvalidCharacters)]
        [InlineData("..", FolderNameProblem.TrailingDotOrSpace)]
        [InlineData("  ", FolderNameProblem.Empty)]
        public void ANewFolderCanHaveANameThatWindowsKeeps(string name, FolderNameProblem problem) => Assert.Equal(problem, FolderNameRule.Check(name, _ => false));

        /// <summary>The formats come from the region somebody picked, whatever language the desktop has. .NET alone would take the language's.</summary>
        [Theory]
        [InlineData(null, "de_DE.UTF-8", "en_US.UTF-8", "de-DE")]
        [InlineData("", "", "en_GB.UTF-8", "en-GB")]
        [InlineData("fr_FR.UTF-8", "de_DE.UTF-8", "en_US.UTF-8", "fr-FR")]
        [InlineData(null, "sr_RS.UTF-8@latin", "en_US.UTF-8", "sr-Latn-RS")]
        [InlineData(null, "de_AT@euro", null, "de-AT")]
        [InlineData(null, "C.UTF-8", "en_US.UTF-8", null)]
        [InlineData(null, "no such place", "en_US.UTF-8", null)]
        [InlineData(null, null, null, null)]
        public void TheRegionsFormatsCount(string? all, string? time, string? language, string? named) =>
            Assert.Equal(named, KillerFamily.Localization.RegionFormats.From(name => name switch { "LC_ALL" => all, "LC_TIME" => time, "LANG" => language, _ => null })?.Name);

        /// <summary>The old AppImage opens again when the new one couldn't be put in its place, and says so, once.</summary>
        [Theory]
        [InlineData("9.8.7", "v9.8.7")]
        [InlineData("", null)]
        public Task AnUpdateThatDidntGoThroughIsTold(string note, string? named) => RealWindow.Run(real =>
        {
            var before = LinuxUpdate.AppImage;
            string folder = Directory.CreateTempSubdirectory("killendar-swap").FullName, image = Path.Combine(folder, "Killendar-x86_64.AppImage");
            File.WriteAllText(LinuxUpdateRules.FailedSwapNote(image), note);
            string? said = null;
            int asked = 0;
            ConfirmDialog? answered = null;   // still there on the next tick while it fades out
            var timer = new Avalonia.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(20) };
            timer.Tick += (_, _) =>
            {
                if (real.Window.OwnedWindows.OfType<ConfirmDialog>().FirstOrDefault(d => d.IsVisible && d != answered) is not { } dialog) return;
                answered = dialog;
                asked++;
                said = string.Join("\n", dialog.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible).Select(t => t.Text));
                RealWindow.Shoot(dialog, "update-failed-" + (named ?? "unnamed"));
                dialog.Close();
            };
            timer.Start();
            try
            {
                LinuxUpdate.AppImage = () => image;
                real.Window.AfterStartup!();
                Assert.Equal(1, asked);
                Assert.Contains("v" + AppInfo.Version, said);
                if (named != null) Assert.Contains(named, said);
                Assert.True(LinuxUpdate.FailedSwapTold);   // so Update goes to the release page and not round the same swap
                real.Window.AfterStartup!();
                Assert.Equal(1, asked);
            }
            finally { timer.Stop(); LinuxUpdate.AppImage = before; LinuxUpdate.FailedSwapTold = false; Directory.Delete(folder, true); }
        });

        /// <summary>The Killer icons are drawn for 20 pixels, and blur at any size below it. 98SE's symbols are 18 in its title bar. The name
        /// keeps its 6 px from them, after a change of theme too.</summary>
        [Theory]
        [InlineData(Theme.Dark, 20)]
        [InlineData(Theme.SE98, 18)]
        public Task TheViewTabsIconsHaveTheSizeTheyAreDrawnFor(Theme theme, int size) => RealWindow.Run(async real =>
        {
            var before = ThemeManager.Current;
            try
            {
                ThemeManager.Apply(theme);
                for (int i = 0; i < 4; i++) { RealWindow.Settle(); await Task.Delay(20); }
                foreach (string view in new[] { "Month", "Week", "Day", "Agenda", "Year" })
                {
                    var parts = ((Grid)real.Named<Button>("Tab" + view).Content!).Children;
                    var icon = (KillerFamily.Controls.CutIcon)parts[0];
                    Assert.Equal((view, size, size == 20), (view, (int)Math.Round(icon.Bounds.Width), icon.Drawn != null));
                    Assert.Equal((view, size + 6d), (view, ((Control)parts[1]).Margin.Left));
                }
                real.Shoot("view-tab-icons-" + theme);
            }
            finally { ThemeManager.Apply(before); }
        });

        /// <summary>A line stands between two closed view tabs, and none beside the open one, whose own edges are the line.</summary>
        [Fact]
        public Task NoLineStandsBesideTheOpenTab() => RealWindow.Run(async real =>
        {
            var before = ThemeManager.Current;
            string[] views = ["Month", "Week", "Day", "Agenda", "Year"];
            var calendar = (Killendar.Features.CalendarController)typeof(MainWindow).GetField("_calendar", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(real.Window)!;
            TabSurfaceBorder Face(string view) => real.Named<Button>("Tab" + view).GetVisualDescendants().OfType<TabSurfaceBorder>().First();
            bool Line(string view) => Face(view) is { BorderThickness.Right: > 0, BorderBrush: { } brush } && brush is not Avalonia.Media.ISolidColorBrush { Color.A: 0 };
            async Task Look(Theme theme, string open)
            {
                for (int i = 0; i < 4; i++) { RealWindow.Settle(); await Task.Delay(20); }
                int at = Array.IndexOf(views, open);
                // 98SE's tabs have frames, not lines, and the one beside the open tab is like the others.
                string far = views[at == 4 ? 0 : 4];
                for (int i = 0; i < views.Length; i++)
                    if (i != at) Assert.True(theme == Theme.SE98 ? Equals(Face(views[i]).BorderBrush, Face(far).BorderBrush) : Line(views[i]) == (i != at - 1), $"{theme}, {open} open: {views[i]}");
            }
            try
            {
                foreach (var theme in new[] { Theme.Dark, Theme.SE98, Theme.Light })
                {
                    calendar.SelectView("Day");
                    ThemeManager.Apply(theme);
                    await Look(theme, "Day");   // the tab that was open through the change
                    foreach (string open in views) { calendar.SelectView(open); await Look(theme, open); }
                }
            }
            finally { ThemeManager.Apply(before); calendar.SelectView("Month"); RealWindow.Settle(); }
        });

        /// <summary>In 98SE the toolbar under the title bar is gray, and so is the open tab over it: one surface, with no line
        /// or step of color from the tab's face down into the toolbar. Beside the tab, the toolbar has its raised edge, a white
        /// row and a light gray one under it.</summary>
        [Theory]
        [InlineData(1.0, 1200)]
        [InlineData(1.25, 1200)]
        [InlineData(1.0, 640)]   // the tabs in their own row, over the toolbar there too
        [InlineData(1.25, 640)]
        public Task The98SETabAndToolbarAreOneGraySurface(double size, int width) => RealWindow.Run(async real =>
        {
            const BindingFlags inside = BindingFlags.Instance | BindingFlags.NonPublic;
            var before = ThemeManager.Current; double scale = (double)typeof(MainWindow).GetField("_appScale", inside)!.GetValue(real.Window)!;
            void Size(double to) => typeof(MainWindow).GetMethod("ApplyAppScale", inside)!.Invoke(real.Window, [to, false]);
            var calendar = (Killendar.Features.CalendarController)typeof(MainWindow).GetField("_calendar", inside)!.GetValue(real.Window)!;
            Point At(Visual of, double x, double y) => Avalonia.VisualExtensions.TranslatePoint(of, new Point(x, y), real.Window)!.Value;
            try
            {
                ThemeManager.Apply(Theme.SE98); Size(size); real.Window.Width = width * size;
                foreach (string view in new[] { "Month", "Day", "Agenda", "Year" })
                {
                    calendar.SelectView(view);
                    for (int i = 0; i < 20; i++) { RealWindow.Settle(); await Task.Delay(25); }
                    real.Shoot($"98-gray-{width}-{size * 100:0}-{view}");
                    Assert.Same(real.Named<Grid>(width == 640 ? "ViewTabRow" : "TitleToolbarHost"), real.Named<Control>("ViewTabBand").Parent);
                    var face = real.Named<Button>("Tab" + view).GetVisualDescendants().OfType<TabSurfaceBorder>().First();
                    var bar = real.Named<Grid>("ToolbarGrid"); var page = real.Named<Control>("ViewHost");
                    // Two columns inside the tab, clear of its edges, its icon and its name, and down to just over the page.
                    int top = (int)At(face, 0, 4).Y, foot = (int)At(page, 0, 0).Y - 2;
                    Assert.True(foot > At(bar, 0, 0).Y + 20);
                    using var picture = real.Window.CaptureRenderedFrame()!;
                    var row = new byte[picture.PixelSize.Width * 4];
                    int toolbar = (int)At(bar, 0, 2).Y, edges = 0;
                    byte[]? above = null;
                    var card = real.Named<Control>("ContentPane");
                    for (int y = top; y <= foot; y++)
                    {
                        var pin = System.Runtime.InteropServices.GCHandle.Alloc(row, System.Runtime.InteropServices.GCHandleType.Pinned);
                        try { picture.CopyPixels(new PixelRect(0, y, picture.PixelSize.Width, 1), pin.AddrOfPinnedObject(), row.Length, row.Length); }
                        finally { pin.Free(); }
                        // Below the tab, the toolbar's buttons may stand in the way, so only its first rows are looked at.
                        if (y > toolbar) break;
                        // The raised edge, on each side of the tab that has room for it.
                        if (y >= (int)At(card, 0, 0).Y && above != null)
                        {
                            var beside = new List<int>();
                            if (At(face, -8, 0).X > At(card, 0, 0).X) beside.Add((int)At(face, -8, 0).X * 4);
                            if (At(face, face.Bounds.Width + 8, 0).X < At(card, card.Bounds.Width, 0).X) beside.Add((int)At(face, face.Bounds.Width + 8, 0).X * 4);
                            Assert.NotEmpty(beside);
                            // At 125% the row starts on a fraction of a pixel in the narrow window, so its white is a little gray.
                            int white = size == 1 ? 0xFF : 0xE8;
                            if (beside.All(at => above[at] >= white && above[at + 1] >= white && above[at + 2] >= white && row[at] > 0xC0 && row[at] < above[at]))
                            {
                                edges++;
                                // The tab's black edge ends where the white row begins. The window's frame beside the last tab goes on.
                                int end = (int)Math.Min(At(face, face.Bounds.Width + 5, 0).X, At(card, card.Bounds.Width, 0).X + 1);
                                for (int x = (int)At(face, face.Bounds.Width - 4, 0).X; size == 1 && x < end; x++)
                                    Assert.True(above[x * 4] >= 0x80 && row[x * 4] >= 0x80, $"{view}: the open tab's black edge runs on through the raised one");
                            }
                        }
                        above = (byte[])row.Clone();
                        foreach (double x in new[] { 6, face.Bounds.Width - 8 })
                        {
                            int at = (int)At(face, x, 0).X * 4;
                            Assert.True(row[at] == 0xC0 && row[at + 1] == 0xC0 && row[at + 2] == 0xC0, $"{view}, row {y - top} of {toolbar - top}: {row[at + 2]:X2}{row[at + 1]:X2}{row[at]:X2}");
                        }
                    }
                    Assert.True(edges == 1, $"{view}: {edges} raised edges beside the open tab");
                }
            }
            finally { Size(scale); real.Window.Width = 1200; ThemeManager.Apply(before); calendar.SelectView("Month"); RealWindow.Settle(); }
        });

        /// <summary>98SE's title bar buttons fill the bar, with 2 pixels of blue over and under them and beside the last one, as in
        /// KillerPDF. In the other themes nothing of that applies.</summary>
        [Theory]
        [InlineData(1.0, 2, 1200)]
        [InlineData(1.25, 3, 1200)]
        [InlineData(1.5, 3, 1200)]
        [InlineData(1.0, 2, 640)]
        public Task The98SEButtonsFillTheBar(double size, int blue, int width) => RealWindow.Run(async real =>
        {
            const BindingFlags inside = BindingFlags.Instance | BindingFlags.NonPublic;
            var before = ThemeManager.Current; double scale = (double)typeof(MainWindow).GetField("_appScale", inside)!.GetValue(real.Window)!;
            void Size(double to) => typeof(MainWindow).GetMethod("ApplyAppScale", inside)!.Invoke(real.Window, [to, false]);
            var lockButton = real.Named<Button>("LockButton");
            try
            {
                ThemeManager.Apply(Theme.Dark); RealWindow.Settle();
                double dark = lockButton.Bounds.Height;
                ThemeManager.Apply(Theme.SE98); Size(size); real.Window.Width = width * size;
                for (int i = 0; i < 20; i++) { RealWindow.Settle(); await Task.Delay(25); }
                real.Shoot($"98-buttons-{width}-{size * 100:0}");
                using var picture = real.Window.CaptureRenderedFrame()!;
                int wide = picture.PixelSize.Width, tall = (int)(60 * size);
                var all = new byte[wide * tall * 4];
                var pin = System.Runtime.InteropServices.GCHandle.Alloc(all, System.Runtime.InteropServices.GCHandleType.Pinned);
                try { picture.CopyPixels(new PixelRect(0, 0, wide, tall), pin.AddrOfPinnedObject(), all.Length, wide * 4); }
                finally { pin.Free(); }
                bool Blue(int x, int y) => Math.Abs(all[(y * wide + x) * 4] - all[(y * wide + x) * 4 + 2]) > 60;
                foreach (string name in new[] { "KillendarsButton", "LockButton", "MinimizeBtn", "CloseBtn" })
                {
                    var button = real.Named<Button>(name);
                    Point corner = Avalonia.VisualExtensions.TranslatePoint(button, default, real.Window)!.Value, far = Avalonia.VisualExtensions.TranslatePoint(button, new Point(button.Bounds.Width, button.Bounds.Height), real.Window)!.Value;
                    int x = (int)((corner.X + far.X) / 2), top = (int)Math.Round(corner.Y), foot = (int)Math.Round(far.Y);
                    Assert.Equal((blue, blue), (Enumerable.Range(1, 12).TakeWhile(i => Blue(x, top - i)).Count(), Enumerable.Range(0, 12).TakeWhile(i => Blue(x, foot + i)).Count()));
                    if (name == "CloseBtn") Assert.InRange(Enumerable.Range(0, 12).TakeWhile(i => Blue((int)Math.Round(far.X) + i, (top + foot) / 2)).Count(), 2, blue);
                }
                Size(1); ThemeManager.Apply(Theme.Dark); for (int i = 0; i < 4; i++) RealWindow.Settle();
                Assert.Equal(dark, lockButton.Bounds.Height);
            }
            finally { Size(scale); real.Window.Width = 1200; ThemeManager.Apply(before); RealWindow.Settle(); }
        });

        /// <summary>Windows 98's tabs have both top corners cut on the diagonal: the white top row starts two lines in from the white
        /// left edge, and the row under it one. A line is a whole number of pixels at every app size, so none is blurred.</summary>
        [Theory]
        [InlineData(1.0, 1)]
        [InlineData(1.25, 1)]
        [InlineData(1.5, 2)]
        public Task The98SETabsHaveCutTopCorners(double size, int line) => RealWindow.Run(async real =>
        {
            const BindingFlags inside = BindingFlags.Instance | BindingFlags.NonPublic;
            var before = ThemeManager.Current; double scale = (double)typeof(MainWindow).GetField("_appScale", inside)!.GetValue(real.Window)!;
            void Size(double to) => typeof(MainWindow).GetMethod("ApplyAppScale", inside)!.Invoke(real.Window, [to, false]);
            var calendar = (Killendar.Features.CalendarController)typeof(MainWindow).GetField("_calendar", inside)!.GetValue(real.Window)!;
            try
            {
                ThemeManager.Apply(Theme.SE98); Size(size); real.Window.Width = 1200 * size; calendar.SelectView("Week");
                for (int i = 0; i < 20; i++) { RealWindow.Settle(); await Task.Delay(25); }
                real.Shoot($"98-corners-{size * 100:0}");
                using var picture = real.Window.CaptureRenderedFrame()!;
                int wide = picture.PixelSize.Width, tall = (int)(60 * size);
                var all = new byte[wide * tall * 4];
                var pin = System.Runtime.InteropServices.GCHandle.Alloc(all, System.Runtime.InteropServices.GCHandleType.Pinned);
                try { picture.CopyPixels(new PixelRect(0, 0, wide, tall), pin.AddrOfPinnedObject(), all.Length, wide * 4); }
                finally { pin.Free(); }
                bool White(int x, int y) => all[(y * wide + x) * 4] == 0xFF && all[(y * wide + x) * 4 + 1] == 0xFF && all[(y * wide + x) * 4 + 2] == 0xFF;
                foreach (string view in new[] { "Month", "Week", "Agenda" })   // closed, open, closed and away from the open one
                {
                    var face = real.Named<Button>("Tab" + view).GetVisualDescendants().OfType<TabSurfaceBorder>().First();
                    Point corner = Avalonia.VisualExtensions.TranslatePoint(face, default, real.Window)!.Value, far = Avalonia.VisualExtensions.TranslatePoint(face, new Point(face.Bounds.Width, face.Bounds.Height), real.Window)!.Value;
                    int from = (int)corner.X - 8, middle = (int)((corner.X + far.X) / 2), half = (int)((corner.Y + far.Y) / 2);
                    int top = Enumerable.Range((int)corner.Y - 1, 16).FirstOrDefault(y => White(middle, y), -1);
                    int left = Enumerable.Range(from, 20).FirstOrDefault(x => White(x, half), -1);
                    Assert.True(top > 0 && left > 0, $"{view}: no white edge, top {top}, left {left}");
                    for (int row = 0; row < 3; row++)
                    {
                        // From the tab's own edge on: the closed tab beside the open one has its top row at the open one's third line.
                        int first = Enumerable.Range(left, 40).FirstOrDefault(x => White(x, top + row * line), -1);
                        Assert.True(first == left + (2 - row) * line, $"{view}, line {row} from the top starts at {first}, the left edge at {left}");
                    }
                    Assert.Equal(line, Enumerable.Range(left, 8).TakeWhile(x => White(x, half)).Count());
                }
                // The toolbar's raised edge under a closed tab has lines of the same size, or the open tab meets it with a notch.
                var closed = real.Named<Button>("TabAgenda");
                int under = (int)Avalonia.VisualExtensions.TranslatePoint(closed, new Point(closed.Bounds.Width / 4, 0), real.Window)!.Value.X;
                int card = (int)Math.Round(Avalonia.VisualExtensions.TranslatePoint(real.Named<Control>("ContentPane"), default, real.Window)!.Value.Y);
                int edge = Enumerable.Range(card - 2, 6).First(y => White(under, y));
                Assert.Equal(line, Enumerable.Range(edge, 6).TakeWhile(y => White(under, y)).Count());
            }
            finally { Size(scale); real.Window.Width = 1200; ThemeManager.Apply(before); calendar.SelectView("Month"); RealWindow.Settle(); }
        });

        /// <summary>In 98SE the open view tab stands in front of the next one, so its dark right edge runs its whole height.
        /// Behind it, only a fleck of the edge stuck out at the top.</summary>
        [Theory]
        [InlineData("Month", 640)]
        [InlineData("Day", 640)]
        [InlineData("Month", 1200)]
        [InlineData("Day", 1200)]
        public Task TheOpen98TabHasItsWholeRightEdge(string view, int width) => RealWindow.Run(async real =>
        {
            var before = ThemeManager.Current;
            double was = real.Window.Width;
            object calendar = typeof(MainWindow).GetField("_calendar", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(real.Window)!;
            void Show(string name) => calendar.GetType().GetMethod("SelectView", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)!.Invoke(calendar, [name]);
            try
            {
                ThemeManager.Apply(Theme.SE98);
                real.Window.Width = width;
                Show(view);
                for (int i = 0; i < 30; i++) { RealWindow.Settle(); await Task.Delay(25); }
                real.Shoot($"98-tab-{view}-{width}");
                var tab = real.Named<Button>("Tab" + view);
                var face = tab.GetVisualDescendants().OfType<TabSurfaceBorder>().First();
                var corner = Avalonia.VisualExtensions.TranslatePoint(face, new Point(face.Bounds.Width, 0), real.Window)!.Value;
                using var picture = real.Window.CaptureRenderedFrame()!;
                int left = (int)corner.X - 4, top = (int)corner.Y, tall = (int)face.Bounds.Height - 6;
                var row = new byte[picture.PixelSize.Width * 4];
                var dark = new int[10];
                for (int y = top; y < top + tall; y++)
                {
                    var pin = System.Runtime.InteropServices.GCHandle.Alloc(row, System.Runtime.InteropServices.GCHandleType.Pinned);
                    try { picture.CopyPixels(new PixelRect(0, y, picture.PixelSize.Width, 1), pin.AddrOfPinnedObject(), row.Length, row.Length); }
                    finally { pin.Free(); }
                    for (int x = 0; x < dark.Length; x++) if (row[(left + x) * 4] + row[(left + x) * 4 + 1] + row[(left + x) * 4 + 2] < 60) dark[x]++;
                }
                Assert.True(dark.Max() >= tall - 4, $"The edge is dark in {string.Join(",", dark)} of {tall} rows.");
            }
            finally { real.Window.Width = was; Show("Month"); ThemeManager.Apply(before); RealWindow.Settle(); }
        });

        /// <summary>A deleted Killendar or category can't be brought back, so Enter on the question deletes nothing.</summary>
        [Theory]
        [InlineData("Killendar")]
        [InlineData("category")]
        public Task EnterDoesntDeleteWhatCantBeBroughtBack(string what) => RealWindow.Run(real =>
        {
            const BindingFlags I = BindingFlags.Instance | BindingFlags.NonPublic;
            var store = (EventStore)typeof(MainWindow).GetField("_store", I)!.GetValue(real.Window)!;
            string file = EventStore.CreateKillendar("Enter test");
            store.AddCategory("Enter test", "#112233");
            var killendars = new KillendarsDialog();
            var categories = new CategoriesDialog(store);
            Avalonia.Controls.Window owner = what == "category" ? categories : killendars;
            int asked = 0;
            ConfirmDialog? answered = null;   // still there on the next tick while it fades out
            var timer = new Avalonia.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(20) };
            timer.Tick += (_, _) =>
            {
                if (owner.OwnedWindows.OfType<ConfirmDialog>().FirstOrDefault(d => d.IsVisible && d != answered) is not { } question) return;
                answered = question;
                asked++;
                RealWindow.Shoot(question, "delete-" + what);
                question.KeyPressQwerty(Avalonia.Input.PhysicalKey.Enter, Avalonia.Input.RawInputModifiers.None);
                if (question.IsVisible) question.Close();
            };
            try
            {
                owner.Show();
                RealWindow.Settle();
                timer.Start();
                if (owner == categories) typeof(CategoriesDialog).GetMethod("DeleteCategory", I)!.Invoke(categories, ["Enter test"]);
                else
                {
                    var list = killendars.GetVisualDescendants().OfType<ListBox>().First();
                    list.SelectedItem = list.Items.OfType<ListBoxItem>().Single(i => (string?)i.Tag == file);
                    typeof(KillendarsDialog).GetMethod("Delete_Click", I)!.Invoke(killendars, [killendars, new Avalonia.Interactivity.RoutedEventArgs()]);
                }
                Assert.Equal(1, asked);
                Assert.Contains(file, EventStore.ListKillendars());
                Assert.Contains("Enter test", store.ListCategories().Select(c => c.Name));
            }
            finally
            {
                timer.Stop();
                owner.Close();
                store.DeleteCategory("Enter test");
                if (EventStore.ListKillendars().Contains(file)) EventStore.DeleteKillendar(file);
            }
        });

        /// <summary>A package upgrade puts a new file where this program came from. Linux then says "(deleted)" behind the path of the running one.</summary>
        [Theory]
        [InlineData("/opt/Killendar/Killendar", true, false)]
        [InlineData("/opt/Killendar/Killendar (deleted)", true, true)]
        [InlineData("/opt/Killendar/Killendar (deleted)", false, false)]   // it was removed, and there's nothing to open again
        [InlineData(null, true, false)]
        public void AnUpgradeUnderARunningCopyIsNoticed(string? link, bool isThere, bool isReplaced) =>
            Assert.Equal(isReplaced, LinuxUpdateRules.IsReplaced(link, path => isThere && path == "/opt/Killendar/Killendar"));
    }
}
