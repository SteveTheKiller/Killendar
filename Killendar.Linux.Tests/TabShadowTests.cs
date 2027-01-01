using System.Reflection;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.VisualTree;
using Killendar.Controls;
using Killendar.Features;
using Killendar.Services;
using Killendar.Shell;
using Xunit;

namespace Killendar.Linux.Tests
{
    /// <summary>One shadow runs around the calendar card and the open view's tab, in every view. Month's follows its days below
    /// the weekday names, so there only the part above them is even. With the side panel open the title bar's tabs start left of the
    /// card, and the part of a tab out there has the shadow too.</summary>
    public sealed class TabShadowTests
    {
        [Theory]
        [InlineData(1200, false)]   // tabs in the title bar
        [InlineData(1200, true)]
        [InlineData(700, false)]    // tabs in a row of their own
        public Task TheOpenTabAndItsCardCastOneEvenShadow(int width, bool panel) => RealWindow.Run(async real =>
        {
            var before = ThemeManager.Current;
            var calendar = (Features.CalendarController)typeof(MainWindow).GetField("_calendar", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(real.Window)!;
            var faults = new List<string>();
            try
            {
                ThemeManager.Apply(Theme.Light);
                // Another test may have left the panel open, or closed.
                if (panel) ((ICalendarHost)real.Window).ShowDayAgenda(calendar.Anchor.Date, null);
                else ((ISecurityHost)real.Window).CloseSidebar();
                await Task.Delay(900);   // it slides, and the window grows with it
                real.Window.Width = width;
                foreach (string view in new[] { "Month", "Week", "Day", "Agenda", "Year" })
                {
                    calendar.SelectView(view);
                    await Task.Delay(700);   // the themes and the tabs cross over
                    real.Shoot($"shadow-{width}{(panel ? "-panel" : "")}-{view}");
                    using var with = Picture(real);
                    real.Window.Resources["PaneShadowOpacity"] = 0.0;
                    using var without = Picture(real);
                    real.Window.Resources.Remove("PaneShadowOpacity");
                    RealWindow.Settle();
                    int Dark(double x, double y) => without.At(x, y) - with.At(x, y);

                    var face = real.Named<Button>("Tab" + view).GetVisualDescendants().OfType<TabSurfaceBorder>().First();
                    var card = real.Named<Control>("ContentPane");
                    Rect tab = Place(face, real.Window), page = Place(card, real.Window);
                    double middle = tab.Top + tab.Height * 0.5;
                    // The tab is cut by hand, so its sides lean. These are where they stand halfway up. The last one reaches almost to
                    // the window's edge in a narrow window, whose outermost pixel is the window's own line.
                    // Over an open panel the tab leans, and its sides have a bend on the way up.
                    TabFace shape = ((IOpenTab)face).Face!;
                    Point[] cut = CutTab.Corners(shape)!;
                    double Halfway(params Point[] up)
                    {
                        Point[] at = [.. up.Select(p => face.TranslatePoint(p, real.Window)!.Value)];
                        int i = Enumerable.Range(0, at.Length - 1).First(n => at[n].Y >= middle && at[n + 1].Y <= middle && at[n].Y > at[n + 1].Y);
                        return at[i].X + (at[i + 1].X - at[i].X) * (at[i].Y - middle) / (at[i].Y - at[i + 1].Y);
                    }
                    double start = Halfway(cut[0], shape.StartBend ?? cut[0], cut[1]), end = Halfway(cut[3], shape.EndBend ?? cut[3], cut[2]);
                    // The sides lie between two pixels, so what is read 2.5 beside them is the share of both.
                    int Beside(double x)
                    {
                        double first = Math.Floor(x - 0.5), share = x - 0.5 - first;
                        return (int)Math.Round(Dark(first, middle) * (1 - share) + Dark(Math.Min(first + 1, real.Window.Bounds.Width - 1), middle) * share);
                    }
                    int left = Beside(start - 2.5), right = Beside(Math.Min(end + 2.5, real.Window.Bounds.Width - 1.5)), over = Dark(tab.Center.X, middle);
                    bool apart = Math.Abs(tab.Left - page.Left) > 12;   // else it runs straight down into the card's side
                    if (view == "Month" && panel && !(start < page.Left - 8)) faults.Add($"{view}: with the panel open its tab leans out over it. Halfway up it starts at {start:0}, the card at {page.Left:0}");
                    if (page.Left - tab.Left > 24)
                    {
                        int under = Dark((tab.Left + page.Left) / 2 - 6, tab.Bottom + 3);
                        if (under < 8) faults.Add($"{view}: {under} levels of shadow under the part of the tab that is left of the card");
                    }
                    if (apart && left < 8) faults.Add($"{view}: {left} levels of shadow left of the open tab");
                    if (right < 8) faults.Add($"{view}: {right} levels of shadow right of the open tab");
                    if (apart && Math.Abs(left - right) > 6) faults.Add($"{view}: {left} left of the open tab and {right} right of it");
                    if (over != 0) faults.Add($"{view}: {over} levels of shadow on the open tab");

                    // Down the card's outer side, from under its corner to where Month's days begin or the lower corner does.
                    double foot = view == "Month" ? Place(real.Named<Control>("ViewHost"), real.Window).Top + 14 : page.Bottom - 16;
                    var side = new List<int>();
                    for (double y = page.Top + 16; y < foot; y += 2) side.Add(Dark(page.Right + 1, y));
                    // The film grain is worth 5.
                    if (side.Min() < 8 || side.Max() - side.Min() > 6) faults.Add($"{view}: beside the card the shadow goes from {side.Min()} to {side.Max()}: {string.Join(" ", side.Take(30))}");
                }
                Assert.True(faults.Count == 0, string.Join("\n", faults));
            }
            finally
            {
                real.Window.Resources.Remove("PaneShadowOpacity");
                ((ISecurityHost)real.Window).CloseSidebar();
                await Task.Delay(900);
                real.Window.Width = 1200;
                ThemeManager.Apply(before);
                calendar.SelectView("Month");
                RealWindow.Settle();
            }
        });

        private static Rect Place(Control part, Visual window) =>
            new(part.TranslatePoint(new Point(0, 0), window)!.Value, part.TranslatePoint(new Point(part.Bounds.Width, part.Bounds.Height), window)!.Value);

        private static Greens Picture(RealWindow real)
        {
            for (int i = 0; i < 4; i++) RealWindow.Settle();
            using var frame = real.Window.CaptureRenderedFrame()!;
            int wide = frame.PixelSize.Width, high = frame.PixelSize.Height;
            var pixels = new byte[wide * high * 4];
            var pin = System.Runtime.InteropServices.GCHandle.Alloc(pixels, System.Runtime.InteropServices.GCHandleType.Pinned);
            try { frame.CopyPixels(new PixelRect(0, 0, wide, high), pin.AddrOfPinnedObject(), pixels.Length, wide * 4); }
            finally { pin.Free(); }
            return new Greens(pixels, wide);
        }

        private sealed record Greens(byte[] Pixels, int Wide) : IDisposable
        {
            internal int At(double x, double y) => Pixels[((int)y * Wide + (int)x) * 4 + 1];
            public void Dispose() { }
        }
    }
}
