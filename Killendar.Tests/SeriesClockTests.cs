using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Killendar.Models;
using Killendar.Services;
using Microsoft.Data.Sqlite;
using TimeZoneConverter;
using Xunit;

namespace Killendar.Tests
{
    /// <summary>
    /// A series repeats on the clock of the place where it was made. The file remembers which one
    /// that is, so a laptop that travels, or a calendar opened by a computer somewhere else, keeps
    /// every date, every skipped date and every changed one. Everything here is compared in UTC,
    /// so the tests say the same on a computer in any time zone.
    /// </summary>
    [Collection("Calendar settings")]
    public sealed class SeriesClockTests
    {
        private const string Tokyo = "Asia/Tokyo", Berlin = "Europe/Berlin";

        [Fact]
        public void ASeriesKeepsItsDaysAndItsSkippedAndChangedDates()
        {
            using var fixture = new AppointmentFixture();
            Weekly(fixture.Store);

            CarryFrom(fixture.Store, Tokyo);

            Assert.Equal(["01-05 00 Standup", "01-19 00 Moved", "01-26 00 Standup", "02-02 00 Standup"], Shown(fixture.Store));
        }

        [Fact]
        public void ANewTitleElsewhereLosesNoSkippedOrChangedDate()
        {
            using var fixture = new AppointmentFixture();
            Weekly(fixture.Store);
            CarryFrom(fixture.Store, Tokyo);

            var edited = fixture.Store.Events.Single(e => e.IsSeries).Clone();
            edited.Title = "Daily";
            fixture.Store.UpdateSeries(edited);

            Assert.Null(fixture.Store.LoadError);
            Assert.Equal(["01-05 00 Daily", "01-19 00 Moved", "01-26 00 Daily", "02-02 00 Daily"], Shown(fixture.Store));
            Reopen(fixture.Store);
            Assert.Equal(["01-05 00 Daily", "01-19 00 Moved", "01-26 00 Daily", "02-02 00 Daily"], Shown(fixture.Store));
        }

        [Fact]
        public void APlaceThatThisComputerDoesNotKnowIsNoReasonToShowNothing()
        {
            using var fixture = new AppointmentFixture();
            var start = new DateTime(2026, 1, 5, 9, 0, 0);
            var series = new CalendarEvent { Title = "Standup", Start = start, End = start.AddHours(1), Repeat = RepeatFreq.Weekly, RepeatDays = [DayOfWeek.Monday], RepeatCount = 5 };
            TimeZones.Apply(series, EventStore.ClockHere);
            fixture.Store.Add(series);
            fixture.Store.DeleteOccurrence(fixture.Store.GetOnDay(start.AddDays(7)).Single());
            var third = fixture.Store.GetOnDay(start.AddDays(14)).Single().Clone(); third.Title = "Moved";
            fixture.Store.SaveOccurrence(third);
            Assert.Null(fixture.Store.LoadError);
            var shown = Shown(fixture.Store); Assert.Equal(4, shown.Count);

            // The file comes from a computer with a newer list of time zones.
            string file = fixture.Store.FilePath;
            fixture.Store.Close();
            using (var db = new SqliteConnection("Data Source=" + file + ";Pooling=False"))
            {
                db.Open();
                using var write = db.CreateCommand();
                write.CommandText = "UPDATE events SET repeat_zone_id = 'Moon/Base' WHERE repeat_zone_id <> ''; UPDATE events SET occurrence_zone_id = 'Moon/Base' WHERE occurrence_zone_id <> ''";
                Assert.Equal(3, write.ExecuteNonQuery());
            }
            var kept = Rows(file);
            fixture.Store.Open(file);

            Assert.Equal(shown, Shown(fixture.Store));
            Assert.Equal(kept, Rows(file));
        }

        [Fact]
        public void APlaceThatThisComputerDoesNotKnowStaysInTheFileThatComesFromSomewhereElse()
        {
            using var fixture = new AppointmentFixture();
            Weekly(fixture.Store);
            CarryFrom(fixture.Store, Tokyo);
            string file = fixture.Store.FilePath;
            fixture.Store.Close();
            using (var db = new SqliteConnection("Data Source=" + file + ";Pooling=False"))
            {
                db.Open();
                using var write = db.CreateCommand();
                write.CommandText = "UPDATE events SET repeat_zone_id = 'Moon/Base' WHERE repeat_zone_id <> ''; UPDATE events SET occurrence_zone_id = 'Moon/Base' WHERE occurrence_zone_id <> ''; UPDATE meta SET value = '" + Tokyo + "' WHERE key = 'clock_zone'";
                write.ExecuteNonQuery();
            }
            fixture.Store.Open(file);

            Assert.Null(fixture.Store.LoadError);
            fixture.Store.Close();
            using var read = new SqliteConnection("Data Source=" + file + ";Pooling=False");
            read.Open();
            using var zones = read.CreateCommand();
            zones.CommandText = "SELECT DISTINCT repeat_zone_id FROM events WHERE repeat_zone_id <> ''";
            Assert.Equal("Moon/Base", zones.ExecuteScalar());
        }

        [Fact]
        public void ADayLeftOutInAPlaceThatThisComputerDoesNotKnowIsLeftOutHere()
        {
            using var fixture = new AppointmentFixture();
            Weekly(fixture.Store);
            CarryFrom(fixture.Store, Tokyo);
            string file = fixture.Store.FilePath;
            fixture.Store.Close();
            using (var db = new SqliteConnection("Data Source=" + file + ";Pooling=False"))
            {
                db.Open();
                using var write = db.CreateCommand();
                write.CommandText = "UPDATE events SET repeat_zone_id = 'Moon/Base' WHERE repeat_zone_id <> ''; UPDATE events SET occurrence_zone_id = 'Moon/Base' WHERE occurrence_zone_id <> ''";
                write.ExecuteNonQuery();
            }
            fixture.Store.Open(file);

            Assert.Null(fixture.Store.LoadError);
            Assert.Empty(fixture.Store.GetOnDay(new DateTime(2026, 1, 12)));
            Assert.Single(fixture.Store.GetOnDay(new DateTime(2026, 1, 26)));
        }

        [Fact]
        public void ALengthFromAnotherPlaceDoesNotStayWithASingleAppointment()
        {
            using var fixture = new AppointmentFixture();
            Weekly(fixture.Store);
            CarryFrom(fixture.Store, Tokyo);

            var once = fixture.Store.GetInRange(new DateTime(2026, 1, 1), new DateTime(2026, 1, 9)).Single().Clone(); once.Repeat = RepeatFreq.None;
            fixture.Store.UpdateSeries(once);
            var longer = fixture.Store.Events.Single(e => e.Title == "Standup").Clone(); longer.End = longer.Start.AddHours(3);
            fixture.Store.Update(longer);
            var again = longer.Clone(); again.Repeat = RepeatFreq.Weekly; again.RepeatDays = [DayOfWeek.Monday]; again.RepeatCount = 3;
            fixture.Store.Update(again);

            Assert.Null(fixture.Store.LoadError);
            var dates = fixture.Store.GetInRange(new DateTime(2026, 1, 1), new DateTime(2026, 3, 1)).Where(e => e.Title == "Standup").ToList();
            Assert.Equal(3, dates.Count);
            Assert.All(dates, e => Assert.Equal(TimeSpan.FromHours(3), e.End - e.Start));
        }

        [Fact]
        public void TheOtherPlacesClockChangeCounts()
        {
            using var fixture = new AppointmentFixture();
            var start = new DateTime(2026, 3, 16, 18, 0, 0);
            fixture.Store.Add(new CalendarEvent { Title = "Call", Start = start, End = start.AddHours(1), Repeat = RepeatFreq.Weekly, RepeatDays = [DayOfWeek.Monday] });

            CarryFrom(fixture.Store, Berlin);

            // Berlin's clocks go forward on March 29, so 18:00 there is an hour earlier from then on.
            Assert.Equal(["03-16 17 Call", "03-23 17 Call", "03-30 16 Call"], Shown(fixture.Store, new DateTime(2026, 3, 14), new DateTime(2026, 4, 5)));
        }

        [Fact]
        public void TheLastDayIsTheOneInThatPlace()
        {
            using var fixture = new AppointmentFixture();
            var start = new DateTime(2026, 1, 5, 9, 0, 0);
            fixture.Store.Add(new CalendarEvent { Title = "Dose", Start = start, End = start.AddHours(1), Repeat = RepeatFreq.Daily, RepeatUntil = new DateTime(2026, 1, 8) });

            CarryFrom(fixture.Store, Tokyo);

            Assert.Equal(["01-05 00 Dose", "01-06 00 Dose", "01-07 00 Dose", "01-08 00 Dose"], Shown(fixture.Store));
        }

        [Theory]
        [InlineData(2, "01-04 17 Backup", "01-11 17 Backup")]    // Monday at 2:00 there is still Sunday west of it
        [InlineData(23, "01-05 14 Backup", "01-12 14 Backup")]
        public void TheWeekendIsTheOneInThatPlace(int hour, string first, string second)
        {
            using var fixture = new AppointmentFixture();
            var start = new DateTime(2026, 1, 5, hour, 0, 0);
            fixture.Store.Add(new CalendarEvent { Title = "Backup", Start = start, End = start.AddMinutes(30), Repeat = RepeatFreq.Weekly, RepeatDays = [DayOfWeek.Monday], RepeatCount = 2, RepeatShift = 1 });

            CarryFrom(fixture.Store, Tokyo);

            Assert.Equal([first, second], Shown(fixture.Store));
        }

        [Fact]
        public void ADateMovedOffTheWeekendThereMovesTheSameWay()
        {
            using var fixture = new AppointmentFixture();
            // Saturday at 2:00 there goes to Monday, and Sunday's goes there too, so it's one date.
            var start = new DateTime(2026, 1, 10, 2, 0, 0);
            fixture.Store.Add(new CalendarEvent { Title = "Backup", Start = start, End = start.AddMinutes(30), Repeat = RepeatFreq.Daily, RepeatCount = 2, RepeatShift = 1 });

            CarryFrom(fixture.Store, Tokyo);

            Assert.Equal(["01-11 17 Backup"], Shown(fixture.Store));
        }

        [Fact]
        public void AllDatesCanBeEditedFromAnExtraOne()
        {
            using var fixture = new AppointmentFixture();
            var start = new DateTime(2026, 1, 5, 9, 0, 0);
            fixture.Store.Add(new CalendarEvent { Title = "Call", Start = start, End = start.AddHours(1), Repeat = RepeatFreq.Weekly, RepeatDays = [DayOfWeek.Monday], RepeatCount = 2, ExtraDates = [new DateTime(2026, 1, 14)] });
            CarryFrom(fixture.Store, Tokyo);

            var extra = fixture.Store.GetInRange(new DateTime(2026, 1, 1), new DateTime(2026, 2, 1)).Single(e => e.Start.ToUniversalTime().Day == 14).Clone();
            (extra.Start, extra.End) = (extra.Start.AddHours(1), extra.End.AddHours(1));
            fixture.Store.UpdateSeries(extra);

            Assert.Null(fixture.Store.LoadError);
            Assert.Equal(["01-05 01 Call", "01-12 01 Call", "01-14 01 Call"], Shown(fixture.Store));
        }

        // ---- when each date ends ----

        /// <summary>Berlin's clocks go forward in the night to March 29.</summary>
        private static CalendarEvent NightShift => new() { Title = "Shift", Start = new DateTime(2026, 3, 21, 22, 0, 0), End = new DateTime(2026, 3, 22, 6, 0, 0), Repeat = RepeatFreq.Weekly, RepeatDays = [DayOfWeek.Saturday], RepeatCount = 3 };
        private static List<string> Ends(EventStore store) => [.. store.GetInRange(new DateTime(2026, 3, 10), new DateTime(2026, 4, 20)).OrderBy(e => e.Start.ToUniversalTime())
            .Select(e => e.Start.ToUniversalTime().ToString("MM-dd HH:mm", CultureInfo.InvariantCulture) + " to " + e.End.ToUniversalTime().ToString("MM-dd HH:mm", CultureInfo.InvariantCulture))];

        [Fact]
        public void ANightShiftEndsAtTheSameHourAfterAClockChange()
        {
            using var fixture = new AppointmentFixture();
            fixture.Store.Add(NightShift);

            CarryFrom(fixture.Store, Berlin);

            Assert.Equal(["03-21 21:00 to 03-22 05:00", "03-28 21:00 to 03-29 04:00", "04-04 20:00 to 04-05 04:00"], Ends(fixture.Store));
        }

        [Fact]
        public void SoDoesSomethingThatTakesDays()
        {
            using var fixture = new AppointmentFixture();
            var start = new DateTime(2026, 3, 20, 9, 0, 0);
            fixture.Store.Add(new CalendarEvent { Title = "Course", Start = start, End = start.AddDays(2).AddHours(1.5), Repeat = RepeatFreq.Weekly, RepeatDays = [DayOfWeek.Friday], RepeatCount = 3 });

            CarryFrom(fixture.Store, Berlin);

            Assert.Equal(["03-20 08:00 to 03-22 09:30", "03-27 08:00 to 03-29 08:30", "04-03 07:00 to 04-05 08:30"], Ends(fixture.Store));
        }

        [Fact]
        public void AnEditOfAllDatesThereKeepsTheHourTheyEndAt()
        {
            using var fixture = new AppointmentFixture();
            fixture.Store.Add(NightShift);
            CarryFrom(fixture.Store, Berlin);
            CalendarEvent Second() => fixture.Store.GetInRange(new DateTime(2026, 3, 10), new DateTime(2026, 4, 20)).OrderBy(e => e.Start).ElementAt(1).Clone();

            var edited = Second(); edited.Title = "Night";
            fixture.Store.UpdateSeries(edited);
            Assert.Equal(["03-21 21:00 to 03-22 05:00", "03-28 21:00 to 03-29 04:00", "04-04 20:00 to 04-05 04:00"], Ends(fixture.Store));

            // An hour longer. An editor that doesn't know about this says only the start and the end.
            edited = Second(); edited.End = edited.End.AddHours(1); (edited.DurationDays, edited.DurationTimeTicks) = (0, 0);
            fixture.Store.UpdateSeries(edited);
            Assert.Null(fixture.Store.LoadError);
            Assert.Equal(["03-21 21:00 to 03-22 06:00", "03-28 21:00 to 03-29 05:00", "04-04 20:00 to 04-05 05:00"], Ends(fixture.Store));
            Reopen(fixture.Store);
            Assert.Equal(["03-21 21:00 to 03-22 06:00", "03-28 21:00 to 03-29 05:00", "04-04 20:00 to 04-05 05:00"], Ends(fixture.Store));
        }

        [Fact]
        public void TheSecondHalfOfACutSeriesEndsAtTheSameHourToo()
        {
            using var fixture = new AppointmentFixture();
            fixture.Store.Add(NightShift);
            CarryFrom(fixture.Store, Berlin);

            var second = fixture.Store.GetInRange(new DateTime(2026, 3, 10), new DateTime(2026, 4, 20)).OrderBy(e => e.Start).ElementAt(1).Clone();
            second.Title = "Night";
            fixture.Store.UpdateFollowing(second);

            Assert.Null(fixture.Store.LoadError);
            Assert.Equal(["03-21 21:00 to 03-22 05:00", "03-28 21:00 to 03-29 04:00", "04-04 20:00 to 04-05 04:00"], Ends(fixture.Store));
        }

        [Fact]
        public void AnExtraDateAndOneMovedOffTheWeekendEndAtTheSameHourToo()
        {
            using var fixture = new AppointmentFixture();
            var start = new DateTime(2026, 3, 19, 22, 0, 0);
            fixture.Store.Add(new CalendarEvent { Title = "Extra", Start = start, End = start.AddHours(8), Repeat = RepeatFreq.Weekly, RepeatDays = [DayOfWeek.Thursday], RepeatCount = 1, ExtraDates = [new DateTime(2026, 3, 28)] });
            CarryFrom(fixture.Store, Berlin);
            Assert.Equal(["03-19 21:00 to 03-20 05:00", "03-28 21:00 to 03-29 04:00"], Ends(fixture.Store));

            using var other = new AppointmentFixture();
            var shift = NightShift; (shift.RepeatCount, shift.RepeatShift) = (2, -1);
            other.Store.Add(shift);
            CarryFrom(other.Store, Berlin);
            // Saturday goes to Friday, and that night has all its hours.
            Assert.Equal(["03-20 21:00 to 03-21 05:00", "03-27 21:00 to 03-28 05:00"], Ends(other.Store));
        }

        // ---- the last day ----

        [Theory]
        [InlineData("Pacific/Kiritimati", 8)]    // 9:00 in Tokyo is 14:00 there on the same day
        [InlineData("Pacific/Honolulu", 9)]      // and 14:00 there on the day before
        public void ALastDayThatAnOlderVersionSavedIsTheOneWhereItWasSaved(string zone, int last)
        {
            using var fixture = new AppointmentFixture();
            var start = new DateTime(2026, 1, 5, 9, 0, 0);
            fixture.Store.Add(new CalendarEvent { Title = "Dose", Start = start, End = start.AddHours(1), Repeat = RepeatFreq.Daily });
            CarryFrom(fixture.Store, Tokyo);

            string file = fixture.Store.FilePath;
            fixture.Store.Close();
            using (var db = new SqliteConnection("Data Source=" + file + ";Pooling=False"))
            {
                db.Open();
                using var cmd = db.CreateCommand();
                cmd.CommandText = "UPDATE events SET repeat_until = '2026-01-08', repeat_until_exact = ''; UPDATE meta SET value = $z WHERE key = 'clock_zone'";
                cmd.Parameters.AddWithValue("$z", zone);
                Assert.Equal(2, cmd.ExecuteNonQuery());
            }
            fixture.Store.Open(file);

            Assert.Equal(Enumerable.Range(5, last - 4).Select(d => "01-0" + d + " 00 Dose"), Shown(fixture.Store));
        }

        [Fact]
        public void ALastDayThatIsChosenHereIsAMomentForEverybody()
        {
            using var fixture = new AppointmentFixture();
            var start = new DateTime(2026, 1, 5, 9, 0, 0);
            fixture.Store.Add(new CalendarEvent { Title = "Dose", Start = start, End = start.AddHours(1), Repeat = RepeatFreq.Daily });
            CarryFrom(fixture.Store, Tokyo);

            var edited = fixture.Store.Events.Single().Clone(); edited.RepeatUntil = new DateTime(2026, 1, 8);
            fixture.Store.UpdateSeries(edited);

            Assert.Equal(new DateTime(2026, 1, 8, 23, 59, 59, DateTimeKind.Local).ToUniversalTime(), fixture.Store.Events.Single().RepeatUntilExact);
            Assert.All(fixture.Store.GetInRange(new DateTime(2026, 1, 1), new DateTime(2026, 2, 1)), e => Assert.True(e.Start < new DateTime(2026, 1, 9)));
        }

        [Fact]
        public void ADateThatAnOlderVersionSkippedStaysSkipped()
        {
            using var fixture = new AppointmentFixture();
            var start = new DateTime(2026, 1, 5, 9, 0, 0);
            fixture.Store.Add(new CalendarEvent { Title = "Dose", Start = start, End = start.AddHours(1), Repeat = RepeatFreq.Daily, RepeatCount = 3, SkipDates = [new DateTime(2026, 1, 6)] });

            CarryFrom(fixture.Store, Tokyo);

            Assert.Equal(["01-05 00 Dose", "01-07 00 Dose"], Shown(fixture.Store));
        }

        [Fact]
        public void AllDayDatesAndSingleAppointmentsStayAsTheyAre()
        {
            using var fixture = new AppointmentFixture();
            var day = new DateTime(2026, 1, 5);
            fixture.Store.Add(new CalendarEvent { Title = "Bins", Start = day, End = day.AddDays(1), AllDay = true, Repeat = RepeatFreq.Weekly, RepeatCount = 2 });
            fixture.Store.Add(new CalendarEvent { Title = "Dentist", Start = day.AddHours(9), End = day.AddHours(10) });

            CarryFrom(fixture.Store, Tokyo);

            Assert.Equal([day, day.AddDays(7)], fixture.Store.GetInRange(day.AddDays(-3), day.AddDays(20)).Where(e => e.AllDay).Select(e => e.Start).OrderBy(d => d));
            var dentist = fixture.Store.Events.Single(e => e.Title == "Dentist");
            Assert.Equal(RecurrenceTimeBasis.Local, dentist.RepeatTimeBasis);
            Assert.Equal(new DateTime(2026, 1, 5, 0, 0, 0), dentist.Start.ToUniversalTime());
        }

        [Fact]
        public void ACalendarThatIsOnlyReadShowsTheSame()
        {
            using var fixture = new AppointmentFixture();
            Weekly(fixture.Store);
            CarryFrom(fixture.Store, Tokyo, reopen: false);
            var reader = new EventStore();
            try
            {
                reader.OpenReadOnly(_file);
                Assert.Equal(["01-05 00 Standup", "01-19 00 Moved", "01-26 00 Standup", "02-02 00 Standup"], Shown(reader));
            }
            finally { reader.Close(); }
        }

        // ---- what the file holds besides the appointments ----

        [Fact]
        public void ASeriesFromRecentlyDeletedKeepsItsClockToo()
        {
            using var fixture = new AppointmentFixture();
            Weekly(fixture.Store);
            fixture.Store.DeleteSeries(fixture.Store.Events.Single(e => e.IsSeries).Id);

            CarryFrom(fixture.Store, Tokyo);
            Assert.True(fixture.Store.RestoreDeleted(Assert.Single(fixture.Store.ListDeleted()).Id));

            Assert.Equal(["01-05 00 Standup", "01-19 00 Moved", "01-26 00 Standup", "02-02 00 Standup"], Shown(fixture.Store));
            var before = fixture.Store.Events.Select(e => e.RepeatZoneId).ToList();
            Reopen(fixture.Store);
            Assert.Equal(["01-05 00 Standup", "01-19 00 Moved", "01-26 00 Standup", "02-02 00 Standup"], Shown(fixture.Store));
            Assert.All(before, z => Assert.True(EventStore.SameClock(Tokyo, z)));
        }

        [Fact]
        public void AChangedDateThatStillNamesNoClockIsFoundEverywhereToo()
        {
            using var fixture = new AppointmentFixture();
            Weekly(fixture.Store);
            CarryFrom(fixture.Store, Tokyo);

            // In Tokyo, the series says its clock already. The date came back from Recently deleted and doesn't.
            string file = fixture.Store.FilePath;
            fixture.Store.Close();
            using (var db = new SqliteConnection("Data Source=" + file + ";Pooling=False"))
            {
                db.Open();
                using var cmd = db.CreateCommand();
                cmd.CommandText = "UPDATE events SET occurrence_basis = 1, occurrence_zone_id = '' WHERE series_id <> ''; UPDATE meta SET value = '" + Tokyo + "' WHERE key = 'clock_zone'";
                cmd.ExecuteNonQuery();
            }
            fixture.Store.Open(file);

            Assert.Equal(["01-05 00 Standup", "01-19 00 Moved", "01-26 00 Standup", "02-02 00 Standup"], Shown(fixture.Store));
            fixture.Store.DeleteOccurrence(fixture.Store.Events.Single(e => e.Title == "Moved"));
            Assert.Null(fixture.Store.LoadError);
            Assert.Equal(["01-05 00 Standup", "01-26 00 Standup", "02-02 00 Standup"], Shown(fixture.Store));
        }

        [Fact]
        public void DaysInRecentlyDeletedAreTheSameDaysEverywhere()
        {
            using var fixture = new AppointmentFixture();
            var today = new DateTime(2026, 1, 5, 0, 0, 0, DateTimeKind.Local);   // the way DateTime.Today is one
            fixture.Store.Add(new CalendarEvent { Title = "Trip", AllDay = true, Start = today, End = today.AddDays(1), Repeat = RepeatFreq.Weekly, RepeatDays = [DayOfWeek.Monday],
                RepeatUntil = today.AddDays(14), ExtraDates = [today.AddDays(2)], SkipDates = [today.AddDays(7)] });
            fixture.Store.DeleteSeries(fixture.Store.Events.Single().Id);

            CarryFrom(fixture.Store, Tokyo);
            Assert.True(fixture.Store.RestoreDeleted(Assert.Single(fixture.Store.ListDeleted()).Id));

            Assert.Equal(["01-05", "01-07", "01-19"], fixture.Store.GetInRange(new DateTime(2025, 12, 1), new DateTime(2026, 3, 1)).OrderBy(e => e.Start).Select(e => e.Start.ToString("MM-dd", CultureInfo.InvariantCulture)));
        }

        [Fact]
        public void ATemplateStartsAtTheSameTimeOfDayEverywhere()
        {
            using var fixture = new AppointmentFixture();
            var start = new DateTime(2026, 1, 5, 9, 0, 0, DateTimeKind.Local);
            Assert.Null(fixture.Store.SaveTemplate(new CalendarEvent { Title = "Shift", Start = start, End = start.AddMinutes(90) }));

            CarryFrom(fixture.Store, Tokyo);

            var shift = Assert.Single(fixture.Store.ListTemplates());
            Assert.Equal((new TimeSpan(9, 0, 0), TimeSpan.FromMinutes(90)), (shift.Start.TimeOfDay, shift.End - shift.Start));
        }

        [Fact]
        public void HereNothingChanges()
        {
            using var fixture = new AppointmentFixture();
            Weekly(fixture.Store);
            var before = Rows(fixture.Store.FilePath);

            Reopen(fixture.Store);

            Assert.Equal(before, Rows(fixture.Store.FilePath));
            Assert.All(fixture.Store.Events, e => Assert.Equal(RecurrenceTimeBasis.Local, e.RepeatTimeBasis));
        }

        [Fact]
        public void AComputerThatArrivesSomewhereElseReadsItsCalendarAgain()
        {
            using var fixture = new AppointmentFixture();
            Weekly(fixture.Store);
            int changes = 0;
            fixture.Store.Changed += () => changes++;
            Assert.False(fixture.Store.FollowClock());
            Assert.Equal(0, changes);

            // It was open all the way, and what's in memory was read there.
            string file = fixture.Store.FilePath;
            CarryFrom(fixture.Store, Tokyo, reopen: false);
            fixture.Store.OpenAsIfIn(file, Tokyo);
            Assert.True(fixture.Store.FollowClock());

            Assert.Null(fixture.Store.LoadError);
            Assert.Equal(1, changes);
            Assert.Equal(["01-05 00 Standup", "01-19 00 Moved", "01-26 00 Standup", "02-02 00 Standup"], Shown(fixture.Store));
            Assert.False(fixture.Store.FollowClock());
            Reopen(fixture.Store);
            Assert.Equal(["01-05 00 Standup", "01-19 00 Moved", "01-26 00 Standup", "02-02 00 Standup"], Shown(fixture.Store));
        }

        [Fact]
        public void ThisAndFollowingWorksOnAnotherPlacesClock()
        {
            using var fixture = new AppointmentFixture();
            Weekly(fixture.Store);
            CarryFrom(fixture.Store, Tokyo);

            var third = fixture.Store.GetInRange(new DateTime(2026, 1, 1), new DateTime(2026, 3, 1)).Single(e => e.Start.ToUniversalTime() == new DateTime(2026, 1, 26)).Clone();
            Assert.True(fixture.Store.CanSplit(third));
            third.Title = "Later";
            third.Start = third.Start.AddHours(1); third.End = third.End.AddHours(1);
            fixture.Store.UpdateFollowing(third);

            Assert.Null(fixture.Store.LoadError);
            Assert.Equal(["01-05 00 Standup", "01-19 00 Moved", "01-26 01 Later", "02-02 01 Later"], Shown(fixture.Store));
            fixture.Store.Undo();
            Assert.Equal(["01-05 00 Standup", "01-19 00 Moved", "01-26 00 Standup", "02-02 00 Standup"], Shown(fixture.Store));
        }

        [Fact]
        public void DeletingThisAndFollowingThereLeavesTheEarlierDates()
        {
            using var fixture = new AppointmentFixture();
            Weekly(fixture.Store);
            CarryFrom(fixture.Store, Tokyo);

            fixture.Store.DeleteFollowing(fixture.Store.GetInRange(new DateTime(2026, 1, 1), new DateTime(2026, 3, 1)).Single(e => e.Start.ToUniversalTime() == new DateTime(2026, 1, 26)));

            Assert.Null(fixture.Store.LoadError);
            Assert.Equal(["01-05 00 Standup", "01-19 00 Moved"], Shown(fixture.Store));
        }

        // ---- a calendar from somewhere else ----

        /// <summary>Mondays at 9:00 from January 5, five times. The 12th is deleted, and the 19th has a title of its own.</summary>
        private static void Weekly(EventStore store)
        {
            var start = new DateTime(2026, 1, 5, 9, 0, 0);
            store.Add(new CalendarEvent { Title = "Standup", Start = start, End = start.AddHours(1), Repeat = RepeatFreq.Weekly, RepeatDays = [DayOfWeek.Monday], RepeatCount = 5 });
            store.DeleteOccurrence(store.GetOnDay(new DateTime(2026, 1, 12)).Single());
            var changed = store.GetOnDay(new DateTime(2026, 1, 19)).Single().Clone();
            changed.Title = "Moved";
            store.SaveOccurrence(changed);
            Assert.Null(store.LoadError);
        }

        private string _file = "";

        /// <summary>The file as a computer in <paramref name="zone"/> would have written it: the same
        /// times of day, but on that place's clock.</summary>
        private void CarryFrom(EventStore store, string zone, bool reopen = true)
        {
            _file = store.FilePath;
            store.Close();
            var there = TZConvert.GetTimeZoneInfo(zone);
            string Moved(string utc) => utc.Length == 0 ? "" : TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(
                DateTime.Parse(utc, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal).ToLocalTime(), DateTimeKind.Unspecified), there)
                .ToString("yyyy-MM-ddTHH:mm:ss.fffffffK", CultureInfo.InvariantCulture);
            using (var db = new SqliteConnection("Data Source=" + _file + ";Pooling=False"))
            {
                db.Open();
                var rows = new List<string[]>();
                using (var read = db.CreateCommand())
                {
                    read.CommandText = "SELECT id, start_utc, end_utc, occurrence_start FROM events WHERE all_day = 0";
                    using var r = read.ExecuteReader();
                    while (r.Read()) rows.Add([r.GetString(0), r.GetString(1), r.GetString(2), r.GetString(3)]);
                }
                foreach (var row in rows)
                {
                    using var write = db.CreateCommand();
                    write.CommandText = "UPDATE events SET start_utc = $s, end_utc = $e, occurrence_start = $o WHERE id = $id";
                    write.Parameters.AddWithValue("$id", row[0]);
                    write.Parameters.AddWithValue("$s", Moved(row[1]));
                    write.Parameters.AddWithValue("$e", Moved(row[2]));
                    write.Parameters.AddWithValue("$o", Moved(row[3]));
                    write.ExecuteNonQuery();
                }
                // What's saved as text has that place's offset instead of this one's.
                foreach (string column in new[] { "deleted.rows", "templates.json" })
                {
                    string table = column.Split('.')[0], name = column.Split('.')[1]; var texts = new List<(long Row, string Text)>();
                    using (var read = db.CreateCommand())
                    {
                        read.CommandText = "SELECT rowid, " + name + " FROM " + table;
                        using var r = read.ExecuteReader();
                        while (r.Read()) texts.Add((r.GetInt64(0), r.GetString(1)));
                    }
                    foreach (var (row, text) in texts)
                    {
                        using var write = db.CreateCommand();
                        write.CommandText = "UPDATE " + table + " SET " + name + " = $t WHERE rowid = $r";
                        write.Parameters.AddWithValue("$t", System.Text.RegularExpressions.Regex.Replace(text, "(\"\\d{4}-\\d\\d-\\d\\dT[\\d:.]+)[+-]\\d\\d:\\d\\d\"",
                            m => m.Groups[1].Value + (there.BaseUtcOffset < TimeSpan.Zero ? "-" : "+") + there.BaseUtcOffset.ToString("hh\\:mm", CultureInfo.InvariantCulture) + "\""));
                        write.Parameters.AddWithValue("$r", row);
                        write.ExecuteNonQuery();
                    }
                }
                using var meta = db.CreateCommand();
                meta.CommandText = "INSERT INTO meta(key, value) VALUES('clock_zone', $z) ON CONFLICT(key) DO UPDATE SET value = $z";
                meta.Parameters.AddWithValue("$z", zone);
                meta.ExecuteNonQuery();
            }
            if (reopen) store.Open(_file);
        }

        private static void Reopen(EventStore store)
        {
            string file = store.FilePath;
            store.Close();
            store.Open(file);
        }

        /// <summary>Month and day, hour and title in UTC.</summary>
        private static List<string> Shown(EventStore store, DateTime? from = null, DateTime? to = null) =>
            [.. store.GetInRange(from ?? new DateTime(2026, 1, 1), to ?? new DateTime(2026, 2, 20)).OrderBy(e => e.Start.ToUniversalTime())
                .Select(e => e.Start.ToUniversalTime().ToString("MM-dd HH", CultureInfo.InvariantCulture) + " " + e.Title)];

        private static List<string> Rows(string file)
        {
            var rows = new List<string>();
            using var db = new SqliteConnection("Data Source=" + file + ";Mode=ReadOnly;Pooling=False");
            db.Open();
            using var read = db.CreateCommand();
            read.CommandText = "SELECT * FROM events ORDER BY id";
            using var r = read.ExecuteReader();
            while (r.Read()) rows.Add(string.Join("|", Enumerable.Range(0, r.FieldCount).Select(i => Convert.ToString(r.GetValue(i), CultureInfo.InvariantCulture))));
            return rows;
        }
    }
}
