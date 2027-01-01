using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.VisualTree;
using KillerFamily.Theming;
using Killendar.Services;
using Xunit;

namespace Killendar.Screens.Tests
{
    /// <summary>Week, Day, Agenda and Year, and the way between them.</summary>
    public sealed class ViewTests
    {
        // The week of December 13, 2026, which starts on that Sunday in English.
        private static void Busy()
        {
            Phone.Calendar("Family", null,
                Phone.At(13, 9, "Breakfast with Dave", place: "Mel's", category: "Orange"), Phone.At(14, 9, "Standup", 30, category: "Blue"), Phone.At(14, 9, "Plumber", 120, category: "Red"), Phone.At(14, 13, "Lunch", category: "Yellow"),
                Phone.At(17, 14, "Dentist", 30, category: "Red"), Phone.Days(15, 3, "Conference", "Blue"), Phone.Days(13, 1, "Mom's birthday", "Green"), Phone.At(18, 22, "Night train", 600, category: "Purple"),
                Phone.At(5, 10, "Inventory", month: 1, category: "Blue", year: 2027), Phone.At(2, 20, "Show at the Forum", 180, category: "Purple"));
        }

        private static void Go(Phone phone, string view)
        {
            phone.OpenPanel();
            phone.Tap(view);
            Assert.False(phone.App.IsPanelOpen);
        }

        private static Control Chip(Phone phone, string starts) => phone.App.GetVisualDescendants().OfType<Control>()
            .First(c => c.IsEffectivelyVisible && AutomationProperties.GetName(c)?.StartsWith(starts, StringComparison.Ordinal) == true);

        private static Rect Place(Phone phone, string starts)
        {
            var chip = Chip(phone, starts);
            return new(chip.TranslatePoint(default, phone.Window)!.Value, chip.Bounds.Size);
        }

        [Fact]
        public Task AWeekHasItsSevenDaysAndEachAppointmentInItsColumn() => Phone.Run(phone =>
        {
            Go(phone, "Week");
            Assert.True(phone.Shows("Dec 13 - Dec 19"), string.Join(" | ", phone.Texts()));
            phone.Picture("week-dark");
            Rect sunday = Place(phone, "Breakfast with Dave"), standup = Place(phone, "Standup"), plumber = Place(phone, "Plumber"), lunch = Place(phone, "Lunch"), dentist = Place(phone, "Dentist");
            Assert.True(sunday.Right <= standup.X && plumber.Right <= dentist.X);
            Assert.Equal(sunday.Y, standup.Y, 1.0);       // both at nine
            Assert.True(lunch.Y > standup.Y);
            Assert.True(plumber.Height > standup.Height * 2);
            Assert.True(standup.Right <= plumber.X || plumber.Right <= standup.X);   // side by side, not one on the other
            Assert.True(lunch.Width > standup.Width * 1.5);                         // nothing beside it
            Rect three = Place(phone, "Conference");
            Assert.True(three.Width > lunch.Width * 2.5 && three.Y < sunday.Y);     // one bar over three days, above the hours
        }, Busy);

        // Beside another one, a block is about as wide as two letters.
        [Fact]
        public Task ANarrowTitleIsNeverBrokenInsideAWord() => Phone.Run(phone =>
        {
            Go(phone, "Week");
            var titles = phone.App.GetVisualDescendants().OfType<DayColumn>().SelectMany(c => c.GetVisualDescendants().OfType<TextBlock>()).ToList();
            Assert.Contains(titles, t => t.Text == "Plumber");
            foreach (var title in titles)
                foreach (var line in title.TextLayout.TextLines)
                {
                    int end = line.FirstTextSourceIndex + line.Length;
                    Assert.True(end >= title.Text!.Length || char.IsWhiteSpace(title.Text[end - 1]), title.Text + " is broken at " + end);
                }
            // Two hours are long enough to read it along the block.
            var plumber = titles.Single(t => t.Text == "Plumber");
            Assert.True(plumber.TextLayout.WidthIncludingTrailingWhitespace <= plumber.Bounds.Width, "Plumber is cut off");
            Assert.NotNull(plumber.RenderTransform);
            // Half an hour gives it no more room that way, and a word that nearly fits is made to fit.
            foreach (string upright in new[] { "Lunch", "Standup", "Breakfast with Dave", "Dentist" }) Assert.Null(titles.Single(t => t.Text!.Replace('\n', ' ') == upright).RenderTransform);
            var dentist = titles.Single(t => t.Text == "Dentist");
            Assert.True(dentist.TextLayout.WidthIncludingTrailingWhitespace <= dentist.Bounds.Width, "Dentist is cut off");
        }, () => Phone.Calendar("Family", null,
            Phone.At(13, 9, "Breakfast with Dave"), Phone.At(14, 9, "Standup", 30), Phone.At(14, 9, "Plumber", 120), Phone.At(14, 13, "Lunch"),
            Phone.At(15, 9, "The Orchestra", 120), Phone.At(16, 9, "Orchestra"), Phone.At(17, 14, "Dentist", 30)));

        [Fact]
        public Task WeeksGoForwardAndBackAndTodayComesBack() => Phone.Run(phone =>
        {
            Go(phone, "Week");
            phone.Tap("Next week");
            Assert.True(phone.Shows("Dec 20 - Dec 26"));
            phone.Tap("Previous week");
            phone.Tap("Previous week");
            Assert.True(phone.Shows("Dec 6 - Dec 12"));
            phone.Tap("Today");
            Assert.True(phone.Shows("Dec 13 - Dec 19"));
        }, Busy);

        [Fact]
        public Task TheWorkWeekLeavesTheWeekendOut() => Phone.Run(phone =>
        {
            phone.Tap(phone.Day(16));
            Go(phone, "Week");
            phone.Tap("5-day work week");
            Assert.True(phone.Shows("Dec 14 - Dec 18"));
            Assert.Equal("1", Settings.Get("WorkWeek"));
            phone.Picture("week-five");
            phone.Tap("5-day work week");
            Assert.True(phone.Shows("Dec 13 - Dec 19"));
        }, Busy);

        // A day is opened from the week by its name, and the view stays through a step and a restart of the app.
        [Fact]
        public Task ADayOpensFromTheWeek() => Phone.Run(phone =>
        {
            Go(phone, "Week");
            phone.Tap("Friday, December 18, 2026");
            Assert.True(phone.Shows("Fri, Dec 18"), string.Join(" | ", phone.Texts()));
            Assert.Equal("Day", Settings.Get("PhoneView"));
            Chip(phone, "Night train");
            phone.Tap("Next");
            Assert.True(phone.Shows("Sat, Dec 19"));
            Chip(phone, "Night train");   // until eight in the morning
            phone.Picture("day-second");
            phone.Tap("Next");
            Assert.True(phone.Shows("Sun, Dec 20"));
            Assert.Throws<InvalidOperationException>(() => Chip(phone, "Night train"));
        }, Busy);

        [Fact]
        public Task TheDayOpensInTheMorningAndStaysWhereItWasLeft() => Phone.Run(async phone =>
        {
            Go(phone, "Day");
            phone.Picture("day-dark");
            var nine = Place(phone, "Breakfast with Dave");
            Assert.InRange(nine.Y, 60, 400);
            await phone.Drag(new(200, 500), new(200, 400));
            double moved = Place(phone, "Breakfast with Dave").Y;
            Assert.True(moved < nine.Y - 50, $"{nine.Y} and then {moved}");
            phone.Tap("Next");
            phone.Tap("Previous");
            Assert.Equal(moved, Place(phone, "Breakfast with Dave").Y, 1.0);
        }, Busy);

        [Fact]
        public Task TheAgendaListsWhatIsComing() => Phone.Run(phone =>
        {
            Go(phone, "Agenda");
            phone.Picture("agenda");
            Assert.True(phone.Shows("Dec 13 - Feb 10"), string.Join(" | ", phone.Texts()));
            Assert.False(phone.Shows("Show at the Forum"));
            Assert.True(phone.Shows("Inventory"));
            string[] all = [.. phone.Texts()];
            Assert.True(Array.IndexOf(all, "Plumber") < Array.IndexOf(all, "Dentist"));
            Assert.True(phone.Shows("TODAY"));
            Assert.False(phone.Shows("Wednesday, December 16"));   // nothing starts there
            phone.Tap("Thursday, December 17, 2026");
            Assert.True(phone.Shows("Thu, Dec 17"));
        }, Busy);

        [Fact]
        public Task AnEmptyAgendaSaysSo() => Phone.Run(phone =>
        {
            Go(phone, "Agenda");
            Assert.True(phone.Shows("Nothing scheduled in this window."));
        }, () => Phone.Calendar("Family", null));

        [Fact]
        public Task TheYearShowsWhereItIsBusyAndOpensAMonth() => Phone.Run(phone =>
        {
            Go(phone, "Year");
            phone.Picture("year");
            Assert.True(phone.Shows("2026"));
            var months = phone.App.GetVisualDescendants().OfType<YearMonth>().ToArray();
            Assert.Equal(12, months.Length);
            Assert.Equal([0, 1, 0, 2, 3, 1, 1, 2], new[] { 1, 2, 12, 13, 14, 15, 16, 17 }.Select(months[11].LevelOf));
            Assert.Equal(1, months[11].LevelOf(19));   // the night train arrives
            Assert.All(months, m => Assert.True(phone.Middle(m).Y < 700));   // all of it on one screen
            phone.Tap("January 2026");
            Assert.True(phone.Shows("January 2026"));
            Assert.Equal("Month", Settings.Get("PhoneView"));
        }, Busy);

        // The period's name over every view, and the month's in the card where a day is chosen, are in the interface font on a brush
        // stroke that has room for all of it. Exposure has a ring of pencil around it instead, and 98SE has neither.
        [Theory]
        [InlineData("Exposure", "EnUS")]
        [InlineData("Dark", "EnUS")]
        [InlineData("Light", "EnUS")]
        [InlineData("TrashPolka", "EnUS")]
        [InlineData("Malaise", "Ar")]
        [InlineData("98SE", "EnUS")]
        public Task ThePeriodsNameStandsOnAStroke(string theme, string language) => Phone.Run(phone =>
        {
            void Check(Visual within, double size, string what)
            {
                var name = within.GetVisualDescendants().OfType<TextBlock>().First(t => t.FontSize == size);
                Assert.True(name.FontFamily.ToString().Contains("Lacquer") == (theme == "98SE"), $"{what} is in {name.FontFamily}");
                Assert.Equal(theme != "98SE", name is StrokedName);
                if (name is not StrokedName stroked) return;
                var (left, _, right) = stroked.Reach;
                Assert.Equal(theme == "Exposure" ? MarkerStroke.RingReach(size) : MarkerStroke.HeadingReach(size), stroked.Reach);
                // Inside a ring the words keep the color of text.
                if (theme == "Exposure")
                {
                    Assert.Equal(phone.App.Kit.P.Color("TextBrush"), ((Avalonia.Media.ISolidColorBrush)name.Foreground!).Color);
                    var around = name.GetVisualAncestors().OfType<Viewbox>().First();
                    double ring = Seen(name, new Rect(0, -stroked.Reach.Edge, 1, name.Bounds.Height + 2 * stroked.Reach.Edge)).Height;
                    Assert.True(Seen(around, new Rect(around.Bounds.Size)).Height >= ring - 0.5, $"{what}: the ring is {ring} high and cut off at {around.Bounds.Height}");
                }
                Rect Seen(Visual v, Rect r) => r.TransformToAABB(v.TransformToVisual(phone.Window)!.Value);
                var stroke = Seen(name, new Rect(-left, 0, name.Bounds.Width + left + right, name.Bounds.Height)).Deflate(0.5);
                Assert.True(new Rect(phone.Window.Bounds.Size).Contains(stroke), $"{what}: the stroke {stroke} is cut off");
                foreach (var button in within.GetVisualDescendants().OfType<Tap>().Where(b => !b.IsVisualAncestorOf(name) && Math.Abs(phone.Middle(b).Y - stroke.Center.Y) < 12))
                    Assert.False(stroke.Intersects(Seen(button, new Rect(button.Bounds.Size))), $"{what}: the stroke {stroke} runs under {AutomationProperties.GetName(button)}");
            }
            foreach (var view in Enum.GetValues<ViewKind>())
            {
                phone.App.Calendar.Show(view);
                phone.Settle();
                phone.Picture($"heading-{theme}-{view}");
                Check(phone.App.Calendar, 25, view.ToString());
            }
            Pickers.Date(phone.App, "When", phone.App.Calendar.Today, _ => { });
            phone.Settle();
            phone.Picture($"heading-{theme}-Picker");
            Check(phone.App.GetVisualDescendants().OfType<Dialog>().Single(), 22, "The card");
        }, () => { Busy(); Settings.Set("Theme", theme); Settings.Set("Locale", language); });

        // Only the month we are in has the stroke, and it moves when the next one begins.
        [Fact]
        public Task TheStrokeIsOnTheCurrentMonth() => Phone.Run(phone =>
        {
            string[] Stroked() => [.. phone.App.GetVisualDescendants().OfType<StrokedName>().Where(n => n.FontSize < 20).Select(n => n.Text!)];   // the year at the top has one as well
            string[] Current() => [.. phone.App.GetVisualDescendants().OfType<Tap>().Select(AutomationProperties.GetName).Where(n => n?.Contains("current month") == true)!];
            phone.App.Calendar.Show(ViewKind.Year);
            phone.Settle();
            Assert.Equal(["December"], Stroked());
            Assert.Equal(["December 2026, current month"], Current());
            phone.App.Calendar.Turn(1);
            phone.Settle();
            Assert.Empty(Stroked());
            Assert.Empty(Current());
            phone.App.Calendar.GoTo(phone.App.Calendar.Today);
            phone.Now = new(2027, 1, 1, 12, 0, 0, TimeSpan.Zero);
            phone.App.Calendar.NewDay();
            phone.Settle();
            Assert.Equal(["January"], Stroked());
            Assert.Equal(["January 2027, current month"], Current());
        }, Busy);

        // Side by side with a gap, and exactly on the time.
        [Fact]
        public void AnAppointmentIsCutInsideItsBoxAndKeepsItsShape()
        {
            foreach (var (wide, high) in new[] { (43.0, 20.0), (150, 16), (150, 5), (320, 48), (800, 24), (140, 500), (8, 16) })
                for (int i = 0; i < 200; i++)
                {
                    int key = Guid.NewGuid().GetHashCode();
                    double[] Cut(bool level = false, bool before = false, bool after = false) => Killendar.Views.AppointmentCut.Corners(key, wide, high, level, before, after);
                    double[] piece = Cut(), timed = Cut(level: true), middle = Cut(before: true, after: true);
                    Assert.Equal(piece, Cut());
                    for (int c = 0; c < 8; c += 2)
                    {
                        Assert.InRange(piece[c], 0, wide);
                        Assert.InRange(piece[c + 1], 0, high);
                        double lean = c is 0 or 6 ? piece[c] : wide - piece[c];
                        Assert.InRange(lean, 0, Killendar.Views.AppointmentCut.MostLean);
                    }
                    Assert.NotEqual(piece[0], piece[6]);
                    Assert.NotEqual(piece[2], piece[4]);
                    Assert.Equal([0, 0, high, high], new[] { timed[1], timed[3], timed[5], timed[7] });
                    Assert.Equal([0, wide, wide, 0], new[] { middle[0], middle[2], middle[4], middle[6] });
                }
        }

        [Fact]
        public Task TheViewIsTheSameNextTime()=> Phone.Run(phone =>
        {
            Assert.Equal(12, phone.App.GetVisualDescendants().OfType<YearMonth>().Count());
        }, () => { Busy(); Settings.Set("PhoneView", "Year"); });

        [Fact]
        public Task TheWindowsAppsKeysWorkOnATablet() => Phone.Run(phone =>
        {
            foreach (var (key, view) in new[] { (Key.W, "Week"), (Key.D, "Day"), (Key.A, "Agenda"), (Key.Y, "Year"), (Key.M, "Month") })
            {
                phone.Window.KeyPress(key, RawInputModifiers.None, PhysicalKey.None, null);
                phone.Settle();
                Assert.Equal(view, Settings.Get("PhoneView"));
                phone.Picture("tablet-" + view);
            }
        }, Busy, width: 1280, height: 800);

        [Theory]
        [InlineData("Light", "Orange", "EnUS")]
        [InlineData("TrashPolka", "Red", "EnUS")]
        [InlineData("98SE", "Blue", "De")]
        [InlineData("Dark", "Teal", "Ar")]
        public Task EveryViewIsDrawnInEveryLook(string theme, string accent, string language) => Phone.Run(async phone =>
        {
            if (theme == "TrashPolka") await Task.Delay(1500);
            foreach (string view in Enum.GetNames<ViewKind>())
            {
                phone.App.Calendar.Show(Enum.Parse<ViewKind>(view));
                phone.Picture($"{view}-{theme}-{language}");
            }
            Assert.Empty(phone.Host.Problems);
        }, () => { Busy(); Settings.Set("Theme", theme); Settings.Set(Palette.AccentSetting(theme), accent); Settings.Set("Locale", language); });

        // Work hours 9 to 5 trim the hours. The night train, 22:00 on the 18th to 08:00 on the
        // 19th, stretches its week to the whole day instead of being cut off; the week before
        // has nothing outside work hours and stays trimmed.
        [Fact]
        public Task WorkHoursTrimTheDayAndStretchAroundTheWeek() => Phone.Run(phone =>
        {
            double HoursShown()
            {
                phone.Settle();
                var hours = phone.Window.GetVisualDescendants().OfType<ScrollViewer>().First(s => s.Content is Border { ClipToBounds: true });
                return hours.Extent.Height / TimeGrid.HourHeight;
            }
            phone.App.Calendar.Show(ViewKind.Day, new DateTime(2026, 12, 14));
            Assert.Equal(8, HoursShown(), 1);
            phone.Picture("workhours-day");
            phone.App.Calendar.Show(ViewKind.Week, new DateTime(2026, 12, 14));
            Assert.Equal(24, HoursShown(), 1);
            phone.Picture("workhours-week-stretched");
            phone.App.Calendar.Show(ViewKind.Week, new DateTime(2026, 12, 7));
            Assert.Equal(8, HoursShown(), 1);
            phone.Picture("workhours-week");
            Assert.Empty(phone.Host.Problems);
        }, () => { Busy(); Settings.Set("WorkHoursOnly", "1"); });

        [Fact]
        public Task OnItsSideTheWeekStillFits() => Phone.Run(phone =>
        {
            phone.App.Calendar.Show(ViewKind.Week);
            phone.Picture("week-landscape");
            phone.App.Calendar.Show(ViewKind.Year);
            phone.Picture("year-landscape");
            Assert.Empty(phone.Host.Problems);
        }, Busy, width: 720, height: 360);

        // The end of the calendar .NET has is no place to fall off.
        [Fact]
        public Task TheLastDaysThereAreDoNoHarm() => Phone.Run(phone =>
        {
            foreach (var day in new[] { DateTime.MinValue.Date, DateTime.MaxValue.Date })
                foreach (var view in Enum.GetValues<ViewKind>())
                {
                    phone.App.Calendar.Show(view, day);
                    phone.Settle();
                    phone.App.Calendar.Turn(day == DateTime.MinValue ? -1 : 1);
                    phone.Settle();
                }
            Assert.Empty(phone.Host.Problems);
        }, Busy);
    }
}
