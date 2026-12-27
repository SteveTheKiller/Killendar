using Killendar.Models;
using Killendar.Services;
using Xunit;

namespace Killendar.Screens.Tests
{
    /// <summary>What an edited appointment becomes in the file. The expected values are those of the
    /// Windows app's editor tests.</summary>
    public sealed class DraftTests
    {
        private static Task With(Action<EventStore> test) => Phone.Run(phone => test(phone.App.Store), () => Phone.Calendar("Family", null));

        private static DateTime D(int day, int hour = 0, int minute = 0, int month = 12) => new(2026, month, day, hour, minute, 0);

        private static CalendarEvent Daily(EventStore store, int count = 5)
        {
            store.Add(new CalendarEvent { Title = "Pills", Start = D(14, 8), End = D(14, 9), Repeat = RepeatFreq.Daily, RepeatCount = count });
            return store.Events[0];
        }

        private static CalendarEvent On(EventStore store, int day) => Assert.Single(store.GetOnDay(D(day)));

        private static string[] Shown(EventStore store) =>
            [.. store.GetInRange(D(1), D(31)).OrderBy(e => e.Start).Select(e => $"{e.Start:dd HH:mm} {e.Title}")];

        [Fact]
        public Task ANewOneLastsAnHourAndIsSavedAsEntered() => With(store =>
        {
            var draft = Draft.New(store, D(20, 9));
            Assert.False(draft.HasChanges);
            draft.Title = "  Dentist ";
            draft.Location = "Main Street";
            Assert.True(draft.HasChanges);
            Assert.Null(draft.Save());
            var saved = Assert.Single(store.Events);
            Assert.Equal(("Dentist", "Main Street", D(20, 9), D(20, 10)), (saved.Title, saved.Location, saved.Start, saved.End));
            Assert.Equal(RepeatFreq.None, saved.Repeat);
        });

        [Fact]
        public Task WhatCannotBeSavedSaysWhyAndSavesNothing() => With(store =>
        {
            var draft = Draft.New(store, D(20, 9));
            Assert.Equal("Err_NoTitle", draft.Save());
            draft.Title = "Dentist";
            draft.End = D(20, 8);
            Assert.Equal("Err_EndBeforeStart", draft.Save());
            draft.End = D(20, 10);
            draft.Repeat = RepeatFreq.Weekly;
            draft.Every = 0;
            Assert.Equal("Err_RepeatInterval", draft.Save());
            draft.Every = 1;
            draft.Ends = RepeatEnd.After;
            draft.Count = 0;
            Assert.Equal("Err_RepeatEnd", draft.Save());
            // It would end before it began, and no date of it would ever show.
            draft.Ends = RepeatEnd.On;
            draft.Until = D(19);
            Assert.Equal("Err_RepeatEnd", draft.Save());
            Assert.Empty(store.Events);
        });

        [Fact]
        public Task TheEndFollowsTheStart() => With(store =>
        {
            var draft = Draft.New(store, D(20, 9));
            draft.Start = D(20, 8);
            Assert.Equal(D(20, 9), draft.End);
            draft.Start = D(21, 23, 30);
            Assert.Equal(D(22, 0, 30), draft.End);
        });

        [Fact]
        public Task AllDayKeepsItsDaysHoweverOftenItIsSaved() => With(store =>
        {
            var draft = Draft.New(store, D(10, 9));
            draft.Title = "Conference";
            draft.AllDay = true;
            draft.End = D(12);
            Assert.Null(draft.Save());
            for (int i = 0; i < 3; i++)
            {
                var saved = Assert.Single(store.Events);
                Assert.Equal((D(10), D(13)), (saved.Start, saved.End));
                draft = Draft.Of(store, saved);
                Assert.Equal(D(12), draft.End);
                draft.Title = "Conference " + i;
                Assert.Null(draft.Save());
            }
            draft = Draft.Of(store, store.Events[0]);
            draft.End = D(9);
            Assert.Equal("Err_EndBeforeStart", draft.Save());
        });

        [Fact]
        public Task AllDayTurnedOffIsDuringTheDay() => With(store =>
        {
            store.Add(new CalendarEvent { Title = "Conference", AllDay = true, Start = D(10), End = D(11) });
            var draft = Draft.Of(store, store.Events[0]);
            draft.AllDay = false;
            Assert.Null(draft.Save());
            Assert.Equal((D(10, 9), D(10, 10)), (store.Events[0].Start, store.Events[0].End));
        });

        [Fact]
        public Task JustThisDateChangesOneDate() => With(store =>
        {
            Daily(store);
            var draft = Draft.Of(store, On(store, 16));
            Assert.True(draft.IsOneOfMany && draft.CanFollow);
            Assert.False(draft.HasPattern);
            draft.Title = "Refill";
            draft.Start = D(16, 11);
            Assert.Null(draft.Save());
            Assert.Equal(["14 08:00 Pills", "15 08:00 Pills", "16 11:00 Refill", "17 08:00 Pills", "18 08:00 Pills"], Shown(store));
        });

        [Fact]
        public Task ThisAndFollowingLeavesTheEarlierOnes() => With(store =>
        {
            Daily(store);
            var draft = Draft.Of(store, On(store, 16));
            draft.Reach = Reach.Following;
            draft.Start = D(16, 10);
            Assert.Null(draft.Save());
            Assert.Equal(["14 08:00 Pills", "15 08:00 Pills", "16 10:00 Pills", "17 10:00 Pills", "18 10:00 Pills"], Shown(store));
        });

        [Fact]
        public Task TheWholeSeriesMovesTogether() => With(store =>
        {
            Daily(store);
            var draft = Draft.Of(store, On(store, 16));
            draft.Reach = Reach.Series;
            draft.Start = D(16, 10);
            Assert.Null(draft.Save());
            Assert.Equal(["14 10:00 Pills", "15 10:00 Pills", "16 10:00 Pills", "17 10:00 Pills", "18 10:00 Pills"], Shown(store));
            Assert.Single(store.Events);
        });

        [Theory]
        [InlineData("ThisDate", 14, 15, 17, 18)]
        [InlineData("Following", 14, 15)]
        [InlineData("Series")]
        public Task DeletingReachesAsFarAsWasChosen(string reach, params int[] left) => With(store =>
        {
            Daily(store);
            var draft = Draft.Of(store, On(store, 16));
            draft.Reach = Enum.Parse<Reach>(reach);
            Assert.Null(draft.Delete());
            Assert.Equal(left, store.GetInRange(D(1), D(31)).Select(e => e.Start.Day).Order());
        });

        [Fact]
        public Task ARepeatSetBackToNeverIsOneAppointmentAgain() => With(store =>
        {
            Daily(store);
            var draft = Draft.Of(store, On(store, 14));
            draft.Reach = Reach.Series;
            draft.Repeat = RepeatFreq.None;
            Assert.Null(draft.Save());
            Assert.Equal(["14 08:00 Pills"], Shown(store));
        });

        [Fact]
        public Task WeeklyOnTwoDaysUntilADate() => With(store =>
        {
            var draft = Draft.New(store, D(14, 18));   // a Monday
            draft.Title = "Band practice";
            draft.Repeat = RepeatFreq.Weekly;
            Assert.True(draft.IsOn(DayOfWeek.Monday));
            draft.Toggle(DayOfWeek.Thursday);
            Assert.True(draft.IsOn(DayOfWeek.Monday) && draft.IsOn(DayOfWeek.Thursday));
            draft.Ends = RepeatEnd.On;
            draft.Until = D(24);
            Assert.Null(draft.Save());
            Assert.Equal(["14", "17", "21", "24"], Shown(store).Select(s => s[..2]));
        });

        [Fact]
        public Task AMonthlyWeekdayFollowsTheDateItStartsOn() => With(store =>
        {
            var draft = Draft.New(store, D(8, 9));     // the second Tuesday of December 2026
            draft.Title = "Board";
            draft.Repeat = RepeatFreq.Monthly;
            Assert.Equal([0, 2], draft.MonthWeeks());
            draft.MonthWeek = 2;
            draft.Start = D(15, 9);
            Assert.Equal(3, draft.MonthWeek);
            draft.Start = D(29, 9);                    // the fifth, so only the last one is left
            Assert.Equal([0, -1], draft.MonthWeeks());
            Assert.Equal(-1, draft.MonthWeek);
            Assert.Null(draft.Save());
            Assert.Equal(new DateTime(2027, 1, 26, 9, 0, 0), Assert.Single(store.GetInRange(new(2027, 1, 1), new(2027, 2, 1))).Start);
        });

        // Everything an appointment can carry is still there after another app's details were in it and
        // only the title was changed here.
        [Theory]
        [InlineData("ThisDate")]
        [InlineData("Series")]
        [InlineData("Following")]
        public Task ANewTitleTouchesNothingElse(string reach) => With(store =>
        {
            store.Add(new CalendarEvent
            {
                Title = "Review", Start = D(14, 9).AddSeconds(45), End = D(14, 10).AddSeconds(45), Location = "Room 2", Description = "Bring numbers",
                Attendees = ["Doe, Jane <jane@example.com>", "sam@example.com"], Categories = "Work, Unknown here", ReminderMinutes = 25, ExternalUid = "abc@example.com",
                KeptProperties = ["ORGANIZER:mailto:jane@example.com", "TRANSP:OPAQUE", "X-ALT-DESC:<b>Bring numbers</b>", "BEGIN:VALARM", "TRIGGER:-PT25M", "END:VALARM"],
                Repeat = RepeatFreq.Weekly, RepeatDays = [DayOfWeek.Monday], RepeatCount = 4, RepeatShift = 1, ExtraDates = [D(16)],
            });
            var before = store.Events[0].Clone();
            var draft = Draft.Of(store, On(store, 14));
            draft.Reach = Enum.Parse<Reach>(reach);
            draft.Title = "Quarterly review";
            Assert.Null(draft.Save());
            var now = On(store, 14);
            Assert.Equal("Quarterly review", now.Title);
            Assert.Equal((before.Start, before.End), (now.Start, now.End));
            Assert.Equal((before.Location, before.Description, before.Categories, before.ReminderMinutes), (now.Location, now.Description, now.Categories, now.ReminderMinutes));
            Assert.Equal(before.Attendees, now.Attendees);
            Assert.Equal(before.KeptProperties, now.KeptProperties);
            var series = Assert.Single(store.Events, e => e.IsSeries);
            Assert.Equal((4, 1, "abc@example.com"), (series.RepeatCount, series.RepeatShift, series.ExternalUid));
            Assert.Equal([D(16)], series.ExtraDates);
            Assert.Equal([14, 16, 21, 28], store.GetInRange(D(1), D(31)).Select(e => e.Start.Day).Order());
        });

        [Fact]
        public Task ALengthInCalendarDaysSurvivesAndMovesWithTheStart() => With(store =>
        {
            Assert.Contains(TimeZoneInfo.Local.Id, new[] { "Pacific Standard Time", "America/Los_Angeles" });
            store.ImportEvents(IcsService.ParseText("BEGIN:VCALENDAR\r\nBEGIN:VEVENT\r\nUID:editor-nominal-duration\r\nDTSTART;TZID=Europe/London:20261024T090000\r\n" +
                "DURATION:P1DT2H\r\nRRULE:FREQ=DAILY;COUNT=2\r\nSUMMARY:Nominal duration\r\nEND:VEVENT\r\nEND:VCALENDAR\r\n").Events);
            var draft = Draft.Of(store, store.Events[0]);
            draft.Start = draft.Start.AddDays(1);
            Assert.Equal(D(26, 3, month: 10), draft.End);
            Assert.Null(draft.Save());
            var saved = Assert.Single(store.Events);
            Assert.Equal((1, TimeSpan.FromHours(2).Ticks), (saved.DurationDays, saved.DurationTimeTicks));
            Assert.Equal(new DateTime(2026, 10, 25, 8, 0, 0), saved.Start.ToUniversalTime());
            Assert.Equal(new DateTime(2026, 10, 26, 10, 0, 0), saved.End.ToUniversalTime());

            draft = Draft.Of(store, saved);
            draft.End = draft.End.AddMinutes(30);      // an end of one's own is an end, not a length
            Assert.Null(draft.Save());
            Assert.Equal((0, 0L), (store.Events[0].DurationDays, store.Events[0].DurationTimeTicks));
        });

        // Only minutes can be chosen, so the seconds another app gave it come back with the time they belong to.
        [Fact]
        public Task ATimeChangedAndChangedBackIsTheOneItWas() => With(store =>
        {
            store.Add(new CalendarEvent { Title = "Call", Start = D(14, 9).AddSeconds(45), End = D(14, 10).AddSeconds(45) });
            var draft = Draft.Of(store, store.Events[0]);
            draft.Start = D(14, 11);
            Assert.Equal((D(14, 11), D(14, 12)), (draft.Start, draft.End));
            draft.Start = D(14, 9);
            Assert.False(draft.HasChanges);
            Assert.Null(draft.Save());
            Assert.Equal((D(14, 9).AddSeconds(45), D(14, 10).AddSeconds(45)), (store.Events[0].Start, store.Events[0].End));
        });

        [Fact]
        public Task AnotherReminderReplacesTheAlarmsThatCameWithIt() => With(store =>
        {
            store.Add(new CalendarEvent
            {
                Title = "Call", Start = D(14, 9), End = D(14, 10), ReminderMinutes = 25,
                KeptProperties = ["X-KEEP:1", "BEGIN:VALARM", "TRIGGER:-PT25M", "END:VALARM"],
            });
            var draft = Draft.Of(store, store.Events[0]);
            draft.Reminder = 10;
            Assert.Null(draft.Save());
            Assert.Equal(["X-KEEP:1"], store.Events[0].KeptProperties);
            Assert.Equal(10, store.Events[0].ReminderMinutes);
        });

        [Fact]
        public Task AFailedSaveKeepsTheDraft() => With(store =>
        {
            store.Add(new CalendarEvent { Title = "Call", Start = D(14, 9), End = D(14, 10) });
            string path = store.FilePath;
            store.Close();
            store.OpenReadOnly(path);
            var draft = Draft.Of(store, store.Events[0]);
            draft.Title = "Long call";
            Assert.NotNull(draft.Save());
            Assert.True(draft.HasChanges);
            Assert.Equal(("Long call", "Call"), (draft.Title, store.Events[0].Title));
        });

        [Fact]
        public Task TheFirstCategoryChosenIsTheOneThatColors() => With(store =>
        {
            var draft = Draft.New(store, D(14, 9));
            draft.Toggle("Work");
            draft.Toggle("Family");
            Assert.Equal("Work, Family", draft.Categories);
            draft.Toggle("work");
            Assert.Equal("Family", draft.Categories);
        });
    }
}
