using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Media;
using Avalonia.VisualTree;
using Killendar.Services;
using Xunit;

namespace Killendar.Screens.Tests
{
    /// <summary>The month and the chosen day's appointments under it.</summary>
    public sealed class MonthTests
    {
        internal static void Busy()
        {
            Phone.Calendar("Family", null,
                Phone.At(13, 9, "Breakfast with Dave", place: "Mel's", category: "Orange"), Phone.At(13, 18, "Band practice", 120, category: "Purple"), Phone.Days(13, 1, "Mom's birthday", "Green"),
                Phone.At(17, 14, "Dentist", 30, category: "Red"), Phone.Days(21, 4, "Cabin", "Green"), Phone.At(2, 20, "Show at the Forum", 180, category: "Purple"),
                Phone.At(5, 10, "Inventory", month: 1, category: "Blue"), Phone.At(22, 12, "Lunch", category: "Yellow"));
        }

        [Fact]
        public Task TheMonthOpensOnTodayWithItsAppointmentsInOrder() => Phone.Run(phone =>
        {
            Assert.True(phone.Shows("December 2026"));
            string[] titles = [.. phone.Texts().Where(t => t is "Breakfast with Dave" or "Band practice" or "Mom's birthday" or "Dentist")];
            Assert.Equal(["Mom's birthday", "Breakfast with Dave", "Band practice"], titles);
            Assert.True(phone.Shows("9:00 AM"));
            Assert.True(phone.Shows("Mel's"));
            phone.Picture("month-dark");
        }, Busy);

        [Fact]
        public Task ADayShowsItsOwnAppointmentsAndOneWithoutAnySaysSo() => Phone.Run(phone =>
        {
            phone.Tap(phone.Day(17));
            Assert.True(phone.Shows("Dentist"));
            Assert.False(phone.Shows("Band practice"));
            phone.Tap(phone.Day(22));   // the second day of four, and one of its own
            Assert.True(phone.Shows("Cabin"));
            Assert.True(phone.Shows("Lunch"));
            phone.Tap(phone.Day(18));
            Assert.True(phone.Shows("No appointments on this day"));
            phone.Tap("Today");
            Assert.True(phone.Shows("Band practice"));
        }, Busy);

        [Fact]
        public Task MonthsChangeByButtonAndByFinger() => Phone.Run(phone =>
        {
            phone.Tap("Next month");
            Assert.True(phone.Shows("January 2027"));
            phone.Tap("Previous month");
            phone.Tap("Previous month");
            Assert.True(phone.Shows("November 2026"));
            Assert.True(phone.Shows("No appointments on this day"));
            var middle = phone.Middle(phone.Day(18, 11));
            phone.Swipe(middle, middle - new Point(0, 120));
            Assert.True(phone.Shows("December 2026"));
            Assert.True(phone.Shows("Band practice"));   // back in this month, today is the chosen day again
            middle = phone.Middle(phone.Day(16));
            phone.Swipe(middle, middle + new Point(0, 120));
            Assert.True(phone.Shows("November 2026"));
        }, Busy);

        [Fact]
        public Task ADayOfTheNextMonthGoesThere() => Phone.Run(phone =>
        {
            phone.Tap(phone.App.GetVisualDescendants().OfType<Button>().Single(b => b.Tag is DateTime d && d == new DateTime(2027, 1, 2)));
            Assert.True(phone.Shows("January 2027"));
        }, Busy);

        [Fact]
        public Task AScreenReaderHearsTheDateAndWhatIsOnIt() => Phone.Run(phone =>
            Assert.Equal("Thursday, December 17, 2026, Dentist", AutomationProperties.GetName(phone.Day(17))), Busy);

        [Fact]
        public Task TheChosenDayHasTheThemesOwnSelection() => Phone.Run(phone =>
        {
            IBrush? Fill(int day) => phone.Day(day).GetVisualDescendants().OfType<Border>().First().Background;   // a gradient in most themes
            phone.Tap(phone.Day(17));
            Assert.Equal(phone.App.Kit.P["SelectionBg"], Fill(17));
            Assert.NotEqual(phone.App.Kit.P["SelectionBg"], Fill(13));
        }, Busy);

        // The grid follows the language's own first day of the week, and the names are in that language.
        [Theory]
        [InlineData("De", "Dezember 2026", "Sonntag, 13. Dezember 2026", "Mo", "german")]
        [InlineData("JaJP", "2026年12月", "2026年12月13日日曜日", "日", "japanese")]
        [InlineData("Ar", "ديسمبر 2026", "الأحد، 13 ديسمبر 2026", "السبت", "arabic")]
        [InlineData("FaIR", "دسامبر 2026", "یکشنبه 13 دسامبر 2026", "شنبه", "persian")]
        public Task DatesAreInTheLanguageOfTheApp(string language, string month, string day, string firstDay, string picture) => Phone.Run(phone =>
        {
            phone.Picture("month-" + picture);
            Assert.True(phone.Shows(month), string.Join(" | ", phone.Texts()));
            Assert.True(phone.Shows(day), string.Join(" | ", phone.Texts()));
            Assert.StartsWith(firstDay, phone.App.Calendar.WeekdayNames[0]);
        }, () => { Busy(); Settings.Set("Locale", language); });

        [Theory]
        [InlineData("Light", "Green")]
        [InlineData("Black", "Red")]
        [InlineData("98SE", "Blue")]
        [InlineData("TrashPolka", "Red")]
        [InlineData("Delirium", "Purple")]
        public Task EveryThemeDrawsTheMonth(string theme, string accent) => Phone.Run(async phone =>
        {
            if (theme == "TrashPolka") await Task.Delay(1500);   // its ink is drawn on another thread
            phone.Picture("month-" + theme);
            phone.OpenPanel();
            phone.Picture("panel-" + theme);
            Assert.True(phone.App.IsPanelOpen);
            Assert.Empty(phone.Host.Problems);
        }, () => { Busy(); Settings.Set("Theme", theme); Settings.Set(Palette.AccentSetting(theme), accent); });

        [Fact]
        public Task OnItsSideTheDayStandsBesideTheMonth() => Phone.Run(phone =>
        {
            phone.Picture("month-landscape");
            var day = phone.Day(13);
            var title = phone.App.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Text == "Mom's birthday");
            Assert.True(phone.Middle(title).X > phone.Middle(day).X + 200);
        }, Busy, width: 720, height: 360);

        [Fact]
        public Task OnATabletThePanelStandsBesideTheCalendar() => Phone.Run(phone =>
        {
            phone.Picture("month-tablet");
            Assert.True(phone.App.IsWide && phone.App.IsPanelOpen);
            phone.Find("App Settings");
        }, Busy, width: 1280, height: 800);

        [Fact]
        public Task ThePanelComesWithASwipeAndGoesWithBack() => Phone.Run(phone =>
        {
            Assert.False(phone.App.IsPanelOpen);
            phone.OpenPanel();
            Assert.True(phone.App.IsPanelOpen);
            phone.Picture("panel-dark");
            Assert.True(phone.App.Back());
            Assert.False(phone.App.IsPanelOpen);
            Assert.False(phone.App.Back());   // and then out of the app
        }, Busy);

        [Theory]
        [InlineData("New appointment")]
        [InlineData("Day")]
        [InlineData("Week")]
        public Task HoldingADayOffersWhatCanBeDoneWithIt(string choice) => Phone.Run(async phone =>
        {
            var at = phone.Middle(phone.Day(18));
            var finger = phone.Window.TouchBegin(at);
            await phone.Until(() => phone.Shows("New appointment"), 5);
            phone.Window.TouchEnd(finger, at);
            phone.Settle();
            phone.Picture("hold-a-day");
            Assert.Equal(new DateTime(2026, 12, 18), phone.App.Calendar.Chosen);
            phone.Tap(choice);
            if (choice == "New appointment") Assert.True(phone.Texts().Any(t => t.Contains("12-18", StringComparison.Ordinal)), string.Join(" | ", phone.Texts()));
            else Assert.Equal(choice, phone.App.Calendar.Kind.ToString());
            Assert.Equal(new DateTime(2026, 12, 18), phone.App.Calendar.Chosen);
        }, Busy);

        // Android keeps a swipe from the edge for itself, as Back.
        [Theory]
        [InlineData(360, 720)]
        [InlineData(720, 360)]
        [InlineData(1280, 800)]
        public Task ThePanelComesWithAButtonInEveryView(int width, int height) => Phone.Run(phone =>
        {
            foreach (var kind in Enum.GetValues<ViewKind>())
            {
                phone.App.Calendar.Show(kind);
                phone.App.ClosePanel();
                phone.Settle();
                phone.Picture($"button-{width}-{kind}");
                phone.Tap("Show appointment panel");
                Assert.True(phone.App.IsPanelOpen);
                phone.Tap("Hide appointment panel");
                Assert.False(phone.App.IsPanelOpen);
            }
        }, Busy, width, height);

        // Beside the open panel there is nothing for it to do.
        [Fact]
        public Task TheButtonIsAwayWhileThePanelStandsBesideTheCalendar() => Phone.Run(phone =>
        {
            Assert.True(phone.App.IsPanelOpen);
            Assert.Throws<InvalidOperationException>(() => phone.Find("Show appointment panel"));
        }, Busy, width: 1280, height: 800);

        // The sizes of a Pixel 8a, as its owner may set them, with the camera in the middle of the status bar.
        [Theory]
        [InlineData(485, 218, 268, "EnUS", "Dark")]
        [InlineData(411, 185, 227, "De", "Light")]
        [InlineData(411, 185, 227, "Ar", "98SE")]
        [InlineData(411, 185, 227, "HuHU", "TrashPolka")]
        public Task InFullScreenTheTopLineGoesAroundTheCamera(int width, int left, int right, string language, string theme) => Phone.Run(phone =>
        {
            var hole = new Rect(left, 0, right - left, 54);
            (phone.Host.Edges, phone.Host.Hole) = (new(0, 54, 0, 0), hole);
            double Top(string name) => phone.Find(name).TranslatePoint(new(0, 0), phone.Window)!.Value.Y;
            void Clear(string picture)
            {
                phone.Picture($"hole-{width}-{language}-{picture}");
                // Touching its edge with the empty rim of a button is fine, what is drawn is not.
                var drawn = phone.App.GetVisualDescendants().OfType<Control>().Where(c => c is TextBlock { Text.Length: > 0 } or Avalonia.Controls.Shapes.Path && c.IsEffectivelyVisible);
                foreach (var one in drawn)
                {
                    var place = new Rect(one.Bounds.Size).TransformToAABB(one.TransformToVisual(phone.Window)!.Value);
                    if (phone.App.IsPanelOpen && !one.GetVisualAncestors().Contains(phone.App.Side)) continue;
                    // Nor is the air over a line of Arabic, 4 pixels under the camera with Linux's font.
                    Assert.False(place.Intersects(hole.Deflate(new Thickness(7, 0, 7, 5))), $"{picture}: {(one as TextBlock)?.Text ?? "icon"} {place}");
                }
            }
            string W(string key) => phone.App.Kit.W[key];
            phone.App.ApplyFullScreen();
            phone.Settle();
            Assert.True(Top(W("TT_PanelShow")) < 54);
            Clear("month");
            phone.App.Calendar.GoTo(new(2026, 9, 30));
            phone.Settle();
            Clear("another-month");
            phone.App.OpenPanel();
            phone.Settle();
            Assert.True(Top(W("TT_PanelHide")) < 54);
            Clear("panel");
            phone.App.ClosePanel();
            phone.App.Show(new SettingsPage(phone.App));
            phone.Settle();
            Assert.True(Top(W("Phone_Back")) < 54);
            phone.Picture($"hole-{width}-{language}-settings");
            phone.App.Back();
        }, () => { Busy(); Options.Set("FullScreen", true); Settings.Set("Locale", language); Settings.Set("Theme", theme); }, width, 900);

        // Nothing fits beside a wide notch, so there the space stays free.
        [Fact]
        public Task AWideNotchKeepsItsSpace() => Phone.Run(phone =>
        {
            (phone.Host.Edges, phone.Host.Hole) = (new(0, 40, 0, 0), new Rect(80, 0, 200, 40));
            phone.App.ApplyFullScreen();
            phone.Settle();
            Assert.True(phone.Find("Show appointment panel").TranslatePoint(new(0, 0), phone.Window)!.Value.Y >= 40);
        }, () => { Busy(); Options.Set("FullScreen", true); });

        [Fact]
        public Task ThemeAndLanguageChangeAtOnce() => Phone.Run(phone =>
        {
            phone.OpenPanel();
            phone.Tap("Theme");
            phone.Picture("themes");
            phone.Tap("Light");
            Assert.Equal("Light", phone.App.Kit.P.Theme);
            phone.App.Back();
            phone.Tap("Theme");
            phone.Picture("themes-light");
            phone.App.Back();
            phone.Tap("Language");
            phone.Picture("languages");
            phone.Tap("Deutsch (Deutschland)");
            Assert.True(phone.Shows("Dezember 2026"));
            Assert.Equal("De", Settings.Get("Locale"));
        }, Busy);

        [Fact]
        public Task TheCopyrightLineIsInAboutAndNotUnderTheCalendar() => Phone.Run(phone =>
        {
            Assert.False(phone.Shows(Copyright));
            phone.OpenPanel();
            phone.Tap("About Killendar");
            Assert.True(phone.Shows(Copyright));
        }, Busy);

        private const string Copyright = "© 2027 Steve the Killer";

        [Fact]
        public Task TheCopyrightLineIsAtTheBottomOfTheFirstScreen() => Phone.Run(phone => AtTheBottom(phone));

        [Fact]
        public Task AndOfTheOneThatAsksForThePassword() => Phone.Run(phone =>
        {
            AtTheBottom(phone);
            phone.App.PlaceKeyboard(true, new(0, 420, 360, 300));
            phone.Settle();
            Assert.False(phone.Shows(Copyright));
        }, () => Phone.Calendar("Family", "secret"));

        private static void AtTheBottom(Phone phone)
        {
            var line = phone.Find(Copyright);
            Assert.True(line.TranslatePoint(new(0, line.Bounds.Height), phone.Window)!.Value.Y >= 719);
        }

        [Fact]
        public Task SettingsHaveTheScreenAndTheLock() => Phone.Run(phone =>
        {
            phone.OpenPanel();
            phone.Tap("App Settings");
            phone.Picture("settings");
            foreach (string text in new[] { "Full screen", "Lock when the screen locks", "Lock after time in another app" }) Assert.True(phone.Shows(text), text);
        }, Busy);
    }
}
