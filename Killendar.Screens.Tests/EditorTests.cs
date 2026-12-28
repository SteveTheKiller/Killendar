using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.VisualTree;
using Killendar.Models;
using Killendar.Services;
using Xunit;

namespace Killendar.Screens.Tests
{
    /// <summary>Adding, changing and deleting appointments by finger.</summary>
    public sealed class EditorTests
    {
        private static void Empty() => Phone.Calendar("Family", null);

        private static void Daily() => Phone.Calendar("Family", null,
            new CalendarEvent { Title = "Pills", Start = new(2026, 12, 11, 8, 0, 0), End = new(2026, 12, 11, 8, 30, 0), Repeat = RepeatFreq.Daily, RepeatCount = 5 });

        private static void New(Phone phone)
        {
            phone.OpenPanel();
            phone.Tap("New appointment");
        }

        // A button that also says what is chosen now, such as "STARTS, 9:00 AM".
        private static void TapFirst(Phone phone, string starts) => phone.Tap(phone.App.GetVisualDescendants().OfType<Button>()
            .Last(b => b.IsEffectivelyVisible && AutomationProperties.GetName(b)?.StartsWith(starts, StringComparison.Ordinal) == true));

        private static string[] Saved(Phone phone) =>
            [.. phone.App.Store.GetInRange(new(2026, 12, 1), new(2027, 2, 1)).OrderBy(e => e.Start).Select(e => $"{e.Start:MM-dd HH:mm} {e.Title}")];

        [Fact]
        public Task ANewAppointmentIsOnTheChosenDay() => Phone.Run(phone =>
        {
            phone.Tap(phone.Day(16));
            New(phone);
            Assert.False(phone.App.IsPanelOpen);
            phone.Type("TITLE", "Dentist");
            phone.Type("LOCATION", "Main Street");
            phone.Picture("editor-new");
            phone.Tap("Save");
            Assert.Null(phone.App.Front);
            Assert.Equal(["12-16 09:00 Dentist"], Saved(phone));
            Assert.True(phone.Shows("Added Dentist") && phone.Shows("Main Street"));
        }, Empty);

        [Fact]
        public Task WithoutATitleItStaysAndSaysWhy() => Phone.Run(phone =>
        {
            New(phone);
            phone.Tap("Save");
            Assert.True(phone.Shows("Give it a title."));
            Assert.NotNull(phone.App.Front);
            Assert.Empty(Saved(phone));
        }, Empty);

        [Fact]
        public Task DateAndTimeAreTappedAndTheEndComesAlong() => Phone.Run(phone =>
        {
            New(phone);
            phone.Type("TITLE", "Dentist");
            TapFirst(phone, "STARTS, 2026-12-13");   // the Windows app's own order until another one is set
            phone.Picture("editor-date");
            phone.Tap("Next month");
            phone.Tap("Friday, January 15, 2027");
            TapFirst(phone, "STARTS, 9:00 AM");
            phone.Tap("2");
            phone.Tap("PM");
            phone.Tap(":45");
            phone.Tap("One minute later");
            phone.Picture("editor-time");
            phone.Tap("OK");
            phone.Tap("Save");
            var one = Assert.Single(phone.App.Store.Events);
            Assert.Equal((new DateTime(2027, 1, 15, 14, 46, 0), new DateTime(2027, 1, 15, 15, 46, 0)), (one.Start, one.End));
            Assert.True(phone.Shows("January 2027"));   // it is where the new one is
        }, Empty);

        [Fact]
        public Task AnAllDayOneHasDatesOnly() => Phone.Run(phone =>
        {
            New(phone);
            phone.Type("TITLE", "Conference");
            phone.Tap("All day");
            Assert.False(phone.Shows("9:00 AM"));
            TapFirst(phone, "ENDS, ");
            phone.Tap("Tuesday, December 15, 2026");
            phone.Tap("Save");
            var one = Assert.Single(phone.App.Store.Events);
            Assert.Equal((true, new DateTime(2026, 12, 13), new DateTime(2026, 12, 16)), (one.AllDay, one.Start, one.End));
        }, Empty);

        [Fact]
        public Task TappingAnAppointmentOpensItAndDeletingAsksFirst() => Phone.Run(phone =>
        {
            TapFirst(phone, "Lunch");
            Assert.True(phone.Shows("Edit appointment"));
            phone.Tap("Delete");
            Assert.True(phone.Shows("Delete \"Lunch\"?"));
            phone.Picture("editor-delete");
            phone.Tap("Cancel");
            Assert.Single(Saved(phone));
            phone.Tap("Delete");
            phone.Tap("Delete");
            Assert.Empty(Saved(phone));
            Assert.True(phone.Shows("Deleted Lunch") && phone.App.Front == null);
        }, () => Phone.Calendar("Family", null, Phone.At(13, 13, "Lunch")));

        [Fact]
        public Task BackAsksBeforeAnythingTypedIsLost() => Phone.Run(phone =>
        {
            TapFirst(phone, "Lunch");
            Assert.True(phone.App.Back());
            Assert.Null(phone.App.Front);       // nothing was changed, so nothing is asked

            TapFirst(phone, "Lunch");
            phone.Type("TITLE", "Long lunch");
            phone.App.Back();
            phone.Settle();
            Assert.True(phone.Shows("Save your changes to this appointment?"));
            phone.Picture("editor-unsaved");
            phone.Tap("Keep editing");
            phone.Tap("Back");
            phone.Tap("Discard");
            Assert.Null(phone.App.Front);
            Assert.Equal(["12-13 13:00 Lunch"], Saved(phone));

            TapFirst(phone, "Lunch");
            phone.Type("TITLE", "Long lunch");
            phone.Tap("Back");
            phone.Tap(phone.App.GetVisualDescendants().OfType<Button>().Last(b => AutomationProperties.GetName(b) == "Save"));
            Assert.Null(phone.App.Front);
            Assert.Equal(["12-13 13:00 Long lunch"], Saved(phone));
        }, () => Phone.Calendar("Family", null, Phone.At(13, 13, "Lunch")));

        [Fact]
        public Task TwiceAWeekForFourTimes() => Phone.Run(phone =>
        {
            phone.Tap(phone.Day(14));
            New(phone);
            phone.Type("TITLE", "Band practice");
            TapFirst(phone, "REPEATS");
            phone.Tap("Weekly");
            phone.Tap("Thursday");
            phone.Tap("After");
            phone.Type("How many times", "4");
            phone.Picture("editor-repeat");
            phone.Tap("Save");
            Assert.Equal(["12-14 09:00 Band practice", "12-17 09:00 Band practice", "12-21 09:00 Band practice", "12-24 09:00 Band practice"], Saved(phone));
        }, Empty);

        [Fact]
        public Task OneDateOfASeriesShowsThePatternOnlyForTheSeries() => Phone.Run(phone =>
        {
            TapFirst(phone, "Pills");
            Assert.True(phone.Shows("THIS IS A REPEATING APPOINTMENT"));
            Assert.False(phone.Shows("Daily"));
            phone.Picture("editor-one-of-many");
            phone.Tap("This and following");
            Assert.True(phone.Shows("Daily"));
            phone.Type("TITLE", "Vitamins");
            phone.Tap("Save");
            Assert.Equal(["12-11 08:00 Pills", "12-12 08:00 Pills", "12-13 08:00 Vitamins", "12-14 08:00 Vitamins", "12-15 08:00 Vitamins"], Saved(phone));
            TapFirst(phone, "Vitamins");
            phone.Tap("Delete");
            Assert.True(phone.Shows("Only this date is removed."));
            phone.Tap("Delete");
            Assert.Equal(["12-11 08:00 Pills", "12-12 08:00 Pills", "12-14 08:00 Vitamins", "12-15 08:00 Vitamins"], Saved(phone));
        }, Daily);

        [Theory]
        [InlineData("Light", "En", "Yellow", "category-light")]
        [InlineData("98SE", "De", "Blue", "category-98")]
        [InlineData("TrashPolka", "En", "Red", "category-polka")]
        [InlineData("Dark", "Ar", "Green", "category-arabic")]
        [InlineData("Black", "En", "Teal", "category-landscape", 720, 360)]
        public Task TheNameOfANewCategoryIsWrittenInItsColor(string theme, string language, string color, string picture, double width = 360, double height = 720) => Phone.Run(phone =>
        {
            var w = phone.App.Kit.W;
            phone.App.Calendar.New();
            phone.Settle();
            phone.Tap(w["Phone_NewCategory"]);
            string tile = w["Color_" + color];
            phone.Tap(color == Palette.Accents[0] ? phone.App.Kit.Chosen(tile) : tile);   // a new one starts with the first color
            phone.Picture(picture);
            var name = (TextBox)phone.Find(w["Phone_Name"]);
            var label = name.GetVisualAncestors().OfType<Border>().First(b => b.MinHeight == 50);
            Assert.Equal(new Palette("Dark", color).Color("PrimaryBrush"), Assert.IsType<SolidColorBrush>(label.Background).Color);
        }, () => { Empty(); Settings.Set("Theme", theme); Settings.Set("Locale", language); }, width, height);

        [Fact]
        public Task ACategoryMadeHereIsChosenAtOnce() => Phone.Run(phone =>
        {
            New(phone);
            phone.Type("TITLE", "Show");
            phone.Tap("New category");
            phone.Tap("Add");
            Assert.True(phone.Shows("Give the category a name."));
            phone.Type("Name", "Gigs");
            Assert.False(phone.Shows("Give the category a name."));
            phone.Tap("Purple");
            phone.Picture("editor-category");
            phone.Tap("Add");
            phone.Tap("Save");
            Assert.Equal("Gigs", Assert.Single(phone.App.Store.Events).Categories);
            Assert.Contains(phone.App.Store.ListCategories(), c => c.Name == "Gigs");
        }, Empty);

        [Fact]
        public Task AReminderIsChosenFromTheList() => Phone.Run(phone =>
        {
            New(phone);
            phone.Type("TITLE", "Show");
            TapFirst(phone, "REMINDER");
            phone.Tap("30 minutes before");
            phone.Tap("Show as free");
            phone.Tap("Save");
            var one = Assert.Single(phone.App.Store.Events);
            Assert.Equal(30, one.ReminderMinutes);
            Assert.True(MeetingInfo.IsFree(one));
        }, Empty);

        [Fact]
        public Task ItSaysWhatItOverlaps() => Phone.Run(phone =>
        {
            New(phone);
            phone.Type("TITLE", "Dentist");
            phone.Tap("Save");
            Assert.True(phone.Shows("Added Dentist") && phone.Shows("It overlaps Breakfast."));
        }, () => Phone.Calendar("Family", null, Phone.At(13, 9, "Breakfast")));

        [Fact]
        public Task AFreeHourOfTheDayStartsANewOne() => Phone.Run(phone =>
        {
            phone.App.Calendar.Show(ViewKind.Day);
            phone.Settle();
            Rect lunch = Place(phone, "Lunch");
            phone.Tap(new Point(lunch.X + 40, lunch.Y - TimeGrid.HourHeight * 1.2));   // in the second half of the hour from 11
            phone.Type("TITLE", "Call");
            phone.Tap("Save");
            Assert.Equal(["12-13 11:30 Call", "12-13 13:00 Lunch"], Saved(phone));
        }, () => Phone.Calendar("Family", null, Phone.At(13, 13, "Lunch")));

        private static Rect Place(Phone phone, string starts)
        {
            var chip = phone.App.GetVisualDescendants().OfType<Control>().First(c => c.IsEffectivelyVisible && AutomationProperties.GetName(c)?.StartsWith(starts, StringComparison.Ordinal) == true);
            return new(chip.TranslatePoint(default, phone.Window)!.Value, chip.Bounds.Size);
        }

        // The lock must not wait for an answer, and what was typed must not be gone either.
        [Fact]
        public Task WhatWasTypedIsStillThereAfterTheLock() => Phone.Run(async phone =>
        {
            async Task Unlock()
            {
                phone.Type("Password", "correct horse");
                phone.Tap("Unlock");
                await phone.Until(() => phone.Shows("December 2026") || phone.App.Front is EditorPage);
            }
            await Unlock();
            New(phone);
            phone.Type("TITLE", "Secret meeting");
            phone.App.ScreenLocked();
            phone.Settle();
            Assert.False(phone.Shows("Secret meeting"));
            Assert.DoesNotContain(phone.App.GetVisualDescendants().OfType<TextBox>(), b => b.Text == "Secret meeting");
            await Unlock();
            phone.Tap("Save");
            Assert.Equal(["12-13 09:00 Secret meeting"], Saved(phone));
        }, () => Phone.Calendar("Private", "correct horse"));

        // The screen goes off while the key is still being made from the password: the calendar must
        // not open behind the lock when the key is done.
        [Fact]
        public Task ALockWhileUnlockingWins() => Phone.Run(async phone =>
        {
            phone.Type("Password", "correct horse");
            phone.Tap("Unlock");
            phone.App.ScreenLocked();
            await phone.Until(() => !phone.App.IsWorking && phone.App.Front is UnlockPage && !phone.Shows("Working"));
            await Task.Delay(1500);
            phone.Settle();
            Assert.IsType<UnlockPage>(phone.App.Front);
            Assert.False(phone.App.Store.IsOpen);
        }, () => Phone.Calendar("Private", "correct horse"));

        // Behind the lock, the list of Killendars opens one and does nothing else: no deleting,
        // renaming or handing on a calendar whose password nobody has given.
        [Fact]
        public Task BehindTheLockTheListOfKillendarsOnlyOpens() => Phone.Run(phone =>
        {
            phone.Tap("Use another Killendar");
            phone.Settle();
            phone.Tap("Private.kcal, Actions");
            phone.Settle();
            Assert.True(phone.Shows("Open"));
            foreach (string action in new[] { "Delete", "Rename", "Share", "Save a copy" })
                Assert.False(phone.Shows(action), action);
        }, () => Phone.Calendar("Private", "correct horse"));

        [Fact]
        public Task AFieldBehindTheKeyboardComesIntoSight() => Phone.Run(phone =>
        {
            New(phone);
            var last = (TextBox)phone.Find("ATTENDEES");
            last.BringIntoView();
            phone.Settle();
            last.Focus();
            phone.App.PlaceKeyboard(true, new Rect(0, 420, 360, 300));
            phone.Settle();
            var field = (Control)last.Parent!.Parent!;
            double bottom = field.TranslatePoint(new(0, field.Bounds.Height), phone.Window)!.Value.Y, top = field.TranslatePoint(default, phone.Window)!.Value.Y;
            Assert.True(bottom <= 420 && top >= 56, $"{top} to {bottom}");
            phone.Picture("editor-keyboard");
        }, Empty);

        [Fact]
        public Task AnotherCalendarsAppointmentIsNotChangedHere() => Phone.Run(phone =>
        {
            phone.App.Calendar.Open(new CalendarEvent { Title = "Match", SourceCalendar = "Club", Start = new(2026, 12, 13, 9, 0, 0), End = new(2026, 12, 13, 10, 0, 0) });
            phone.Settle();
            Assert.Null(phone.App.Front);
            Assert.True(phone.Shows("This is in Club. Open that Killendar to change it."));
        }, Empty);

        [Theory]
        [InlineData("Light", "EnUS", 360, 720)]
        [InlineData("TrashPolka", "EnUS", 360, 720)]
        [InlineData("98SE", "De", 360, 720)]
        [InlineData("Dark", "Ar", 360, 720)]
        [InlineData("Dark", "EnUS", 720, 360)]
        [InlineData("Dark", "EnUS", 1000, 720)]
        public Task EverythingFits(string theme, string language, double width, double height) => Phone.Run(phone =>
        {
            Settings.Set("Theme", theme);
            Settings.Set("Locale", language);
            phone.App.Restyle();
            string name = $"editor-{theme}-{language}-{width}";
            var w = phone.App.Kit.W;
            void Look(string what)
            {
                phone.Picture(name + "-" + what);
                foreach (var text in phone.App.Front!.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible && t.Text?.Length > 0))
                {
                    double left = text.TranslatePoint(default, phone.Window)!.Value.X, right = text.TranslatePoint(new(text.Bounds.Width, 0), phone.Window)!.Value.X;
                    Assert.True(Math.Min(left, right) >= -0.5 && Math.Max(left, right) <= width + 0.5, $"{what}: {text.Text} is at {left} to {right}");
                }
            }
            phone.App.Calendar.Open(phone.App.Store.GetOnDay(new(2026, 12, 13)).Single());
            phone.Settle();
            Look("top");
            phone.Tap(w["Btn_WholeSeries"]);
            Look("series");
            var start = ((EditorPage)phone.App.Front!).Draft.Start;
            TapFirst(phone, w["Fld_Starts"] + ", " + DateFormatManager.Format(start));
            Look("date");
            phone.App.Back();
            phone.Settle();
            TapFirst(phone, w["Fld_Starts"] + ", " + DateFormatManager.Time(start));
            Look("time");
            var ok = phone.Find(w["Btn_OK"]);
            Assert.True(ok.TranslatePoint(new(0, ok.Bounds.Height), phone.Window)!.Value.Y <= height, "OK is out of sight");
            phone.App.Back();
            phone.Settle();
            foreach (var scroll in phone.App.Front!.GetVisualDescendants().OfType<ScrollViewer>()) scroll.ScrollToEnd();
            Look("end");
        }, () => Phone.Calendar("Family", null, new CalendarEvent
        {
            Title = "Band practice", Start = new(2026, 12, 6, 18, 0, 0), End = new(2026, 12, 6, 20, 0, 0), Location = "Rehearsal room 3", Categories = "Work, Family", ReminderMinutes = 30,
            Repeat = RepeatFreq.Weekly, RepeatDays = [DayOfWeek.Sunday, DayOfWeek.Wednesday], ExtraDates = [new(2026, 12, 25)], Attendees = ["sam@example.com"], Description = "Bring the small amp.",
        }), width, height);
    }
}
