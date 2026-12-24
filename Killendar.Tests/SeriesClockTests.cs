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
