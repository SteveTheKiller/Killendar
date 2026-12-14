using Avalonia.Controls;
using Avalonia.VisualTree;
using Killendar.Services;
using Xunit;

namespace Killendar.Screens.Tests
{
    /// <summary>How dates, times and the week are shown. The settings are the Windows app's.</summary>
    public sealed class SettingsTests
    {
        private static void Busy() => Phone.Calendar("Family", null, Phone.At(13, 15, "Family reunion"));

        private static void Open(Phone phone)
        {
            phone.App.OpenPanel();
            phone.Settle();
            phone.Tap("App Settings");
        }

        private static void Back(Phone phone)
        {
            phone.Tap("Back");
            phone.App.ClosePanel(atOnce: true);
            phone.Settle();
        }

        [Fact]
        public Task TheClockIsThePhonesUntilOneIsChosen() => Phone.Run(phone =>
        {
            phone.Find("Family reunion, 3:00 PM - 4:00 PM");
            Open(phone);
            phone.Tap("Time format");
            phone.Tap("24-hour");
            Back(phone);
            phone.Find("Family reunion, 15:00 - 16:00");
            Assert.Equal("TwentyFourHour", Settings.Get("TimeStyle"));
        }, Busy);

        // The switch for it in Android's settings is not part of the phone's language.
        [Fact]
        public Task APhoneSetToTwentyFourHoursIsFollowed() => Phone.Run(phone =>
        {
            phone.Host.Clock = true;
            phone.App.FollowPhone();
            phone.Settle();
            phone.Find("Family reunion, 15:00 - 16:00");
        }, Busy);

        [Fact]
        public Task ADateIsWrittenInTheChosenOrder() => Phone.Run(phone =>
        {
            Open(phone);
            phone.Tap("Date format");
            Assert.True(phone.Shows("Follow the phone"));
            phone.Tap("UK / EU (29/07/2026)");
            Back(phone);
            phone.Tap("Family reunion, 3:00 PM - 4:00 PM");
            Assert.True(phone.Shows("Sun, 13/12/2026"), string.Join(" | ", phone.Texts()));
        }, Busy);

        [Fact]
        public Task TheWeekStartsOnTheChosenDay() => Phone.Run(phone =>
        {
            string First() => phone.Texts().First(t => t is "Sun" or "Mon");
            Assert.Equal("Sun", First());
            Open(phone);
            phone.Tap("Week starts on");
            phone.Tap("Monday");
            Back(phone);
            Assert.Equal("Mon", First());
        }, Busy);

        [Fact]
        public Task WorkDaysAreTickedAndOneAlwaysStays() => Phone.Run(phone =>
        {
            Open(phone);
            phone.Tap("Saturday");
            Assert.Equal("1,2,3,4,5,6", Settings.Get("WorkDays"));
            foreach (string day in new[] { "Monday", "Tuesday", "Wednesday", "Thursday", "Friday", "Saturday" }) phone.Tap(day);
            Assert.Equal("6", Settings.Get("WorkDays"));
            Assert.True(WorkSchedule.IsWorkday(DayOfWeek.Saturday));
        }, Busy);

        [Fact]
        public Task WorkEndsAfterItStarts() => Phone.Run(phone =>
        {
            Open(phone);
            phone.Tap("Work ends");
            Assert.False(phone.Texts().Contains("8:00 AM"));
            phone.Tap("End of day");
            phone.Tap("Work starts");
            phone.Tap("10:00 AM");
            Assert.Equal("10-24", Settings.Get("WorkHours"));
            Assert.Equal((10, 24), (WorkSchedule.StartHour, WorkSchedule.EndHour));
        }, Busy);

        [Fact]
        public Task TheAgendasLengthAndTheReminderForNewOnesAreKept() => Phone.Run(phone =>
        {
            Open(phone);
            phone.Tap("Agenda shows");
            phone.Tap("14 days");
            phone.Tap("New appointments remind");
            phone.Tap("30 minutes before");
            Assert.Equal(("14", "30"), (Settings.Get("AgendaDays"), Settings.Get(Reminders.DefaultSetting)));
            phone.Tap("New appointments remind");
            phone.Tap("No reminder");
            Assert.Null(Reminders.ParseDefault(Settings.Get(Reminders.DefaultSetting)));
        }, Busy);

        [Fact]
        public Task AChoiceLeavesThePageWhereItWas() => Phone.Run(phone =>
        {
            Open(phone);
            phone.Find("New appointments remind").BringIntoView();
            phone.Settle();
            double Where() => phone.App.Front!.GetVisualDescendants().OfType<ScrollViewer>().First().Offset.Y;
            double before = Where();
            Assert.True(before > 0);
            phone.Tap("New appointments remind");
            phone.Tap("5 minutes before");
            Assert.Equal(before, Where());
        }, Busy, height: 480);

        [Theory]
        [InlineData("Dark", "En", 360, 1100, "settings-dark")]
        [InlineData("Light", "De", 360, 1100, "settings-german")]
        [InlineData("TrashPolka", "En", 360, 1100, "settings-polka")]
        [InlineData("98SE", "Ar", 360, 1100, "settings-arabic")]
        [InlineData("Black", "En", 720, 360, "settings-landscape")]
        public Task ItLooksRightEverywhere(string theme, string language, double width, double height, string name) => Phone.Run(phone =>
        {
            phone.App.Show(new SettingsPage(phone.App));
            phone.Picture(name);
        }, () => { Busy(); Settings.Set("Theme", theme); Settings.Set("Locale", language); }, width, height);

        // The phone's own texts, with notifications off, in languages with long words and other scripts.
        [Theory]
        [InlineData("Light", "De")]
        [InlineData("Dark", "HuHU")]
        [InlineData("Light", "RuRU")]
        [InlineData("98SE", "UrPK")]
        [InlineData("Dark", "Bn")]
        [InlineData("Light", "JaJP")]
        public Task ItSpeaksEveryLanguage(string theme, string language) => Phone.Run(phone =>
        {
            phone.Host.Allowed = false;
            phone.App.Show(new SettingsPage(phone.App));
            phone.Picture("settings-words-" + language);
            Assert.NotNull(phone.Find(phone.App.Kit.W["Phone_NotifyOff"]));
        }, () => { Busy(); Settings.Set("Theme", theme); Settings.Set("Locale", language); }, 360, 1300);
    }
}
