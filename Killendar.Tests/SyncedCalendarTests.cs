using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using KillerFamily.Sync;
using Killendar.Models;
using Killendar.Services;
using Xunit;

namespace Killendar.Tests
{
    /// <summary>
    /// What a person does on one computer shows up on the other, and what two people do at once is
    /// both there. <see cref="SyncedCalendars.Sync"/> checks each time that all calendars show the
    /// same, that every file holds what its app shows, and that nothing is left to report.
    /// </summary>
    [Collection("Calendar settings")]
    public sealed class SyncedCalendarTests(Xunit.Abstractions.ITestOutputHelper output)
    {
        private static readonly DateTime Monday = new(2026, 1, 5, 9, 0, 0);
        private static CalendarEvent Dentist => new() { Title = "Dentist", Start = Monday, End = Monday.AddHours(1), Location = "Main Street 5", Description = "Bring the\r\ncard", Attendees = ["Ann", "Bo"], ReminderMinutes = 15 };
        private static CalendarEvent Standup => new() { Title = "Standup", Start = Monday, End = Monday.AddMinutes(30), Repeat = RepeatFreq.Weekly, RepeatDays = [DayOfWeek.Monday], RepeatCount = 5 };

        // ---- one appointment ----

        [Fact]
        public void AnAppointmentArrivesWithEverything()
        {
            using var them = new SyncedCalendars();
            var (pc, laptop) = them.Two(s => { s.Add(Dentist); s.Add(new CalendarEvent { Title = "Trip", Start = Monday.Date, End = Monday.Date.AddDays(3), AllDay = true, Categories = "Work" }); });

            var there = laptop.Find("Dentist");
            Assert.Equal(pc.Find("Dentist").Id, there.Id);
            Assert.Equal(["Ann", "Bo"], there.Attendees);
            Assert.Equal("Bring the\ncard", there.Description.Replace("\r\n", "\n"));
            Assert.Equal(SyncedCalendars.Rows(pc.Store), SyncedCalendars.Rows(laptop.Store));
        }

        [Fact]
        public void ChangesAndDeletionsArrive()
        {
            using var them = new SyncedCalendars();
            var (pc, laptop) = them.Two(s => { s.Add(Dentist); s.Add(Standup); });

            var moved = laptop.Find("Dentist"); moved.Start = moved.Start.AddDays(1); moved.End = moved.End.AddDays(1); moved.ReminderMinutes = null; moved.Location = "";
            laptop.Store.Update(moved);
            pc.Store.DeleteSeries(pc.Find("Standup").Id);
            them.Sync();

            Assert.Equal(["Dentist"], laptop.Titles);
            var there = pc.Find("Dentist");
            Assert.Equal(Monday.AddDays(1), there.Start);
            Assert.Null(there.ReminderMinutes);
            Assert.Equal("", there.Location);
            Assert.Single(laptop.Store.ListDeleted());
        }

        /// <summary>Taking it would leave no count for anybody's next change, so nobody could sync that calendar again.</summary>
        [Theory]
        [InlineData(1L << 53)]
        [InlineData((1L << 53) - 1)]
        public void ACountThatCantBeRealIsRefusedAndSyncGoesOn(long count)
        {
            using var them = new SyncedCalendars(server: true);
            var (pc, laptop) = them.Two(s => s.Add(Dentist));
            var name = new ItemName("event", SyncId.Parse(laptop.Find("Dentist").Id.ToString("N")));
            laptop.In(() =>
            {
                var store = (ISyncStore)laptop.App; var had = store.Get(name)!;
                store.Put(new SyncEntry(had.State!.Write(laptop.Me.Keys.Id, count, [new PartChange("pin", PartType.Last, PartValue.Of([1]))]), null, SyncWay.Server)); return 0;
            });
            laptop.Sync();
            pc.Sync();
            Assert.Equal(["Laptop"], pc.Loop.Status!.Wrong);
            Assert.Equal(["Dentist"], pc.Titles);

            pc.Store.Add(Standup);
            pc.Sync();
            Assert.Equal((SyncStop.None, 0), (pc.Loop.Status!.Stopped, pc.Loop.Status.ToSend));
            Assert.True(pc.In(() => ((ISyncStore)pc.App).Count) < 1000);
        }

        /// <summary>What a calendar looks like that took such a count with 2.0.2. The appointments stay, and sync says that it can't go on.</summary>
        [Theory]
        [InlineData(1L << 53)]
        [InlineData((1L << 53) - 1)]
        public void ACalendarThatTookSuchACountKeepsItsAppointments(long count)
        {
            using var them = new SyncedCalendars(server: true);
            var (pc, _) = them.Two(s => s.Add(Dentist));
            pc.In(() => ((ISyncStore)pc.App).Count = count);

            pc.Store.Add(Standup);
            pc.Sync();
            Assert.Equal(SyncStop.UsedUp, pc.Loop.Status!.Stopped);
            pc.Restart();
            pc.Sync();
            Assert.Equal(SyncStop.UsedUp, pc.Loop.Status!.Stopped);
            Assert.Equal(["Dentist", "Standup"], pc.Titles);
        }

        [Fact]
        public void TwoChangesToDifferentThingsAreBothThere()
        {
            using var them = new SyncedCalendars();
            var (pc, laptop) = them.Two(s => s.Add(Dentist));

            var a = pc.Find("Dentist"); a.Title = "Doctor"; pc.Store.Update(a);
            var b = laptop.Find("Dentist"); b.Start = b.Start.AddHours(2); b.End = b.End.AddHours(2); laptop.Store.Update(b);
            them.Sync();

            var both = laptop.Find("Doctor");
            Assert.Equal(Monday.AddHours(2), both.Start);
            Assert.Single(pc.Store.Events);
        }

        [Fact]
        public void TwoNewTitlesAreBothKeptAndTheCopySaysWhose()
        {
            using var them = new SyncedCalendars();
            var (pc, laptop) = them.Two(s => s.Add(Dentist));

            var a = pc.Find("Dentist"); a.Title = "Doctor"; pc.Store.Update(a);
            var b = laptop.Find("Dentist"); b.Title = "Hairdresser"; laptop.Store.Update(b);
            them.Sync();

            Assert.Equal(2, pc.Store.Events.Count);
            string copy = pc.Titles.Single(t => t.EndsWith(")", StringComparison.Ordinal));
            Assert.Contains(copy, new[] { "Doctor (Steve-PC)", "Hairdresser (Laptop)" });

            // Now it has a name of its own.
            var mine = laptop.Find(copy); mine.Title = "Haircut"; laptop.Store.Update(mine);
            them.Sync();
            Assert.Contains("Haircut", pc.Titles);
            pc.Restart(); laptop.Restart();
            them.Sync();
            Assert.Contains("Haircut", pc.Titles);
        }

        [Fact]
        public void TheNameOfADeviceCanBeTakenOutOfACopysTitle()
        {
            using var them = new SyncedCalendars();
            var (pc, laptop) = them.Two(s => s.Add(Dentist));
            var a = pc.Find("Dentist"); a.Title = "Doctor"; pc.Store.Update(a);
            var b = laptop.Find("Dentist"); b.Title = "Hairdresser"; laptop.Store.Update(b);
            them.Sync();

            string copy = pc.Titles.Single(t => t.EndsWith(")", StringComparison.Ordinal)), typed = copy.Substring(0, copy.IndexOf(" (", StringComparison.Ordinal));
            var mine = laptop.Find(copy); mine.Title = typed; laptop.Store.Update(mine);
            them.Sync();

            foreach (var one in new[] { pc, laptop }) { Assert.Equal(2, one.Titles.Count()); Assert.Contains(typed, one.Titles); Assert.DoesNotContain(copy, one.Titles); }
        }

        [Fact]
        public void ACopyThatComesBackHasTheDevicesNameOnlyOnce()
        {
            using var them = new SyncedCalendars();
            var (pc, laptop) = them.Two(s => s.Add(Dentist));
            var a = pc.Find("Dentist"); a.Title = "Doctor"; pc.Store.Update(a);
            var b = laptop.Find("Dentist"); b.Title = "Hairdresser"; laptop.Store.Update(b);
            them.Sync();
            string copy = pc.Titles.Single(t => t.EndsWith(")", StringComparison.Ordinal));

            // Deleted and brought back here, and changed there in the meantime.
            pc.Store.Delete(pc.Find(copy).Id); pc.Sync();
            var theirs = laptop.Find(copy); theirs.Location = "Room 2"; laptop.Store.Update(theirs);
            Assert.True(pc.Store.RestoreDeleted(pc.Store.ListDeleted().First().Id)); pc.Sync();
            them.Sync();

            foreach (var one in new[] { pc, laptop }) Assert.Contains(copy, one.Titles);
            Assert.Equal(pc.All, laptop.All);
        }

        [Fact]
        public void DeletedHereAndChangedThereStays()
        {
            using var them = new SyncedCalendars();
            var (pc, laptop) = them.Two(s => s.Add(Dentist));

            pc.Store.Delete(pc.Find("Dentist").Id);
            var b = laptop.Find("Dentist"); b.Title = "Dentist, urgent"; laptop.Store.Update(b);
            them.Sync();

            Assert.Equal(["Dentist, urgent"], pc.Titles);
            Assert.Equal("Main Street 5", pc.Find("Dentist, urgent").Location);
        }

        [Fact]
        public void UndoTakesBackOnlyWhatWasDoneHere()
        {
            using var them = new SyncedCalendars();
            var (pc, laptop) = them.Two(s => { s.Add(Dentist); s.Add(new CalendarEvent { Title = "Lunch", Start = Monday.AddHours(3), End = Monday.AddHours(4) }); });

            var lunch = pc.Find("Lunch"); lunch.Title = "Late lunch"; pc.Store.Update(lunch);
            var mine = pc.Find("Dentist"); mine.Title = "Doctor"; pc.Store.Update(mine);
            them.Sync();
            var theirs = laptop.Find("Doctor"); theirs.Title = "Hairdresser"; laptop.Store.Update(theirs);
            them.Sync();

            pc.Store.Undo();
            them.Sync();

            Assert.Equal(["Hairdresser", "Lunch"], laptop.Titles);
            Assert.False(pc.Store.CanUndo && pc.Titles.Contains("Dentist"));
        }

        [Fact]
        public void ALongTextTravelsToo()
        {
            using var them = new SyncedCalendars();
            string story = string.Concat(Enumerable.Range(0, 20000).Select(i => "line " + i + "\n"));
            var (pc, laptop) = them.Two(s => { var e = Dentist; e.Description = story; s.Add(e); });

            Assert.Equal(story, laptop.Find("Dentist").Description);

            var shorter = laptop.Find("Dentist"); shorter.Description = "never mind"; laptop.Store.Update(shorter);
            them.Sync();
            Assert.Equal("never mind", pc.Find("Dentist").Description);

            // Nothing needs the long one anymore, so it doesn't stay in the files.
            foreach (var one in new[] { pc, laptop }) Assert.Null(one.In(() => one.App.OpenFile(new SyncFile(SyncCrypto.Sha256(System.Text.Encoding.UTF8.GetBytes(story))))));
        }

        [Fact]
        public void AHugeInvitationStopsNothing()
        {
            using var them = new SyncedCalendars();
            string Much(string line, int bytes) => string.Join("\n", Enumerable.Range(0, bytes / 40).Select(i => (line + " " + i).PadRight(39, 'x')));
            // Each of these is less than the core takes in one part. Together they're more than it takes in one item.
            var (pc, laptop) = them.Two(s => s.Add(new CalendarEvent { Title = "All hands", Start = Monday, End = Monday.AddHours(1), Description = Much("agenda", 250_000), Location = Much("room", 250_000),
                Attendees = [.. Much("guest", 250_000).Split('\n')], KeptProperties = [.. Much("X-LINE:", 250_000).Split('\n')] }));

            Assert.Equal(SyncedCalendars.Rows(pc.Store), SyncedCalendars.Rows(laptop.Store));
            Assert.Equal(6250, laptop.Find("All hands").Attendees.Count);
        }

        [Fact]
        public void LineBreaksFromAnotherSystemAreNoDifference()
        {
            using var them = new SyncedCalendars();
            CalendarEvent With(string description) { var e = Dentist; e.Id = Guid.ParseExact("4af9361d6cf54b65b309e03cfd1bab1a", "N"); e.Created = new DateTime(2025, 12, 1, 0, 0, 0, DateTimeKind.Utc); e.Description = description; return e; }
            var pc = them.Add(s => s.Add(With("Bring the\r\ncard"))); them.Sync();
            var laptop = them.Add(s => s.Add(With("Bring the\ncard")));
            them.Sync();

            Assert.Equal("Dentist", Assert.Single(pc.Titles));
            Assert.Equal("Dentist", Assert.Single(laptop.Titles));
        }

        [Fact]
        public void WhatIsBeingTypedStaysInFrontOfThePerson()
        {
            using var them = new SyncedCalendars();
            var (pc, laptop) = them.Two(s => s.Add(Dentist));
            var open = laptop.Find("Dentist");
            laptop.App.IsBeingEdited = id => id == open.Id;

            var a = pc.Find("Dentist"); a.Title = "Doctor"; pc.Store.Update(a);
            pc.Sync(); laptop.Sync();
            Assert.Equal(["Dentist"], laptop.Titles);

            // Both keep their title, because this one was typed without the other in sight.
            open.Title = "Hairdresser"; laptop.Store.Update(open);
            laptop.App.IsBeingEdited = null;
            them.Sync();
            Assert.Equal(2, pc.Store.Events.Count);
            Assert.Equal(1, pc.Titles.Count(t => t.StartsWith("Doctor", StringComparison.Ordinal)));
            Assert.Equal(1, pc.Titles.Count(t => t.StartsWith("Hairdresser", StringComparison.Ordinal)));
        }

        // ---- a series ----

        [Fact]
        public void ASeriesArrivesWithItsSkippedAndChangedDates()
        {
            using var them = new SyncedCalendars();
            var (pc, laptop) = them.Two(s => s.Add(Standup));

            pc.Store.DeleteOccurrence(pc.Store.GetOnDay(new DateTime(2026, 1, 12)).Single());
            Change(laptop, new DateTime(2026, 1, 19), e => e.Title = "Moved");
            Change(laptop, new DateTime(2026, 1, 26), e => { e.Title = "Late"; e.Start = e.Start.AddDays(1); e.End = e.End.AddDays(1); });
            them.Sync();

            Assert.Equal(["01-05 09:00", "02-02 09:00"], pc.Days("Standup"));
            Assert.Equal(["01-19 09:00"], pc.Days("Moved"));
            Assert.Equal(["01-27 09:00"], pc.Days("Late"));
        }

        [Fact]
        public void TwoSkippedDatesAreBothGone()
        {
            using var them = new SyncedCalendars();
            var (pc, laptop) = them.Two(s => s.Add(Standup));

            pc.Store.DeleteOccurrence(pc.Store.GetOnDay(new DateTime(2026, 1, 12)).Single());
            laptop.Store.DeleteOccurrence(laptop.Store.GetOnDay(new DateTime(2026, 1, 19)).Single());
            them.Sync();

            Assert.Equal(["01-05 09:00", "01-26 09:00", "02-02 09:00"], pc.Days("Standup"));
            Assert.Single(pc.Store.Events);
        }

        [Fact]
        public void TheSameDateChangedOnBothIsOneAppointment()
        {
            using var them = new SyncedCalendars();
            var (pc, laptop) = them.Two(s => s.Add(Standup));

            Change(pc, new DateTime(2026, 1, 19), e => e.Location = "Room 2");
            Change(laptop, new DateTime(2026, 1, 19), e => e.ReminderMinutes = 5);
            them.Sync();

            Assert.Equal(["01-05 09:00", "01-12 09:00", "01-19 09:00", "01-26 09:00", "02-02 09:00"], pc.Days("Standup"));
            Assert.Equal(2, pc.Store.Events.Count);
            var both = pc.Store.Events.Single(e => e.IsOverride);
            Assert.Equal("Room 2", both.Location);
            Assert.Equal(5, both.ReminderMinutes);
        }

        [Fact]
        public void TwoNewTitlesOfOneDateAreBothKeptAndOnlyOneIsTheSeriesDate()
        {
            using var them = new SyncedCalendars();
            var (pc, laptop) = them.Two(s => s.Add(Standup));

            Change(pc, new DateTime(2026, 1, 19), e => e.Title = "Doctor");
            Change(laptop, new DateTime(2026, 1, 19), e => e.Title = "Hairdresser");
            them.Sync();

            foreach (var one in new[] { pc, laptop })
            {
                Assert.Equal(3, one.Store.Events.Count);
                Assert.Single(one.Store.Events, e => e.IsOverride);
                Assert.False(one.Store.Events.Single(e => e.Title.EndsWith(")", StringComparison.Ordinal)).IsOverride);
                Assert.Equal(["01-05 09:00", "01-12 09:00", "01-26 09:00", "02-02 09:00"], one.Days("Standup"));
            }
        }

        [Fact]
        public void ASeriesThatMovesTakesItsChangedDatesAlong()
        {
            using var them = new SyncedCalendars();
            var (pc, laptop) = them.Two(s => s.Add(Standup));
            Change(pc, new DateTime(2026, 1, 19), e => e.Title = "Moved");
            them.Sync();

            var series = pc.Store.Events.Single(e => e.IsSeries).Clone();
            series.Start = series.Start.AddDays(1).AddHours(1); series.End = series.End.AddDays(1).AddHours(1); series.RepeatDays = [DayOfWeek.Tuesday];
            pc.Store.UpdateSeries(series);
            string said = pc.All;
            them.Sync();

            Assert.Equal(said, laptop.All);
            Assert.Equal(["01-06 10:00", "01-13 10:00", "01-27 10:00", "02-03 10:00"], laptop.Days("Standup"));
        }

        [Fact]
        public void ThisAndFollowingCutsItEverywhere()
        {
            using var them = new SyncedCalendars();
            var (pc, laptop) = them.Two(s => s.Add(Standup));
            Change(pc, new DateTime(2026, 1, 12), e => e.Title = "Before");
            Change(pc, new DateTime(2026, 2, 2), e => e.Title = "After");
            them.Sync();

            var third = laptop.Store.GetOnDay(new DateTime(2026, 1, 19)).Single().Clone();
            third.Title = "Later"; third.Start = third.Start.AddHours(1); third.End = third.End.AddHours(1);
            laptop.Store.UpdateFollowing(third);
            string said = laptop.All;
            them.Sync();

            Assert.Equal(said, pc.All);
            Assert.Equal(["01-05 09:00"], pc.Days("Standup"));
            Assert.Equal(["01-19 10:00", "01-26 10:00"], pc.Days("Later"));

            laptop.Store.Undo();
            them.Sync();
            Assert.Equal(["01-05 09:00", "01-19 09:00", "01-26 09:00"], pc.Days("Standup"));
        }

        [Fact]
        public void ACutSeriesTravelsAsOneStep()
        {
            using var them = new SyncedCalendars();
            var (pc, _) = them.Two(s => s.Add(Standup));

            var third = pc.Store.GetOnDay(new DateTime(2026, 1, 19)).Single().Clone();
            third.Title = "Later";
            pc.Store.UpdateFollowing(third);

            var steps = pc.In(() => pc.App.Changes());
            Assert.Equal(2, Assert.Single(steps).Count);
            them.Sync();
            var states = pc.States("event");
            Assert.Equal(2, states.Count);
            Assert.All(states, s => Assert.Contains(s.Together, t => t.Items.Count == 2));

            pc.Store.Undo();
            Assert.Equal(2, Assert.Single(pc.In(() => pc.App.Changes())).Count);
        }

        [Fact]
        public void OnceTheCutIsSentTheHalvesAreTwoThings()
        {
            using var them = new SyncedCalendars();
            var (pc, _) = them.Two(s => s.Add(Standup));
            var third = pc.Store.GetOnDay(new DateTime(2026, 1, 19)).Single().Clone(); third.Title = "Later";
            pc.Store.UpdateFollowing(third);
            them.Sync();

            foreach (string title in new[] { "Standup", "Later" }) { var half = pc.Find(title); half.Location = "Room 2"; pc.Store.UpdateSeries(half); }

            // Or one that somebody has open would hold back the other one.
            Assert.Equal(2, pc.In(() => pc.App.Changes()).Count);
            them.Sync();
        }

        [Fact]
        public void MovingASeriesWithManyChangedDatesIsNoMassDeletion()
        {
            using var them = new SyncedCalendars();
            var (pc, laptop) = them.Two(s => { var e = Standup; e.RepeatCount = 24; s.Add(e); s.Add(Dentist); });
            for (int week = 0; week < 24; week++) Change(pc, Monday.Date.AddDays(7 * week), e => e.Location = "Room " + week, "Standup");
            them.Sync();

            var series = pc.Store.Events.Single(e => e.IsSeries).Clone(); series.Start = series.Start.AddDays(1); series.End = series.End.AddDays(1); series.RepeatDays = [DayOfWeek.Tuesday];
            pc.Store.UpdateSeries(series);
            them.Sync();

            Assert.Equal("01-06 09:00", laptop.Days("Standup")[0]);
            Assert.Equal(24, laptop.Store.Events.Count(e => e.IsOverride));
        }

        [Fact]
        public void ASeriesWaitsWhileSomebodyTypesIntoOneOfItsDates()
        {
            using var them = new SyncedCalendars();
            var (pc, laptop) = them.Two(s => s.Add(Standup));
            var series = laptop.Find("Standup").Id;   // a date without a row of its own has the series' number
            laptop.App.IsBeingEdited = id => id == series;

            Change(pc, new DateTime(2026, 1, 19), e => e.Title = "Moved");
            pc.Sync(); laptop.Sync();
            Assert.DoesNotContain("Moved", laptop.Titles);

            laptop.App.IsBeingEdited = null;
            them.Sync();
            Assert.Contains("Moved", laptop.Titles);
        }

        [Fact]
        public void WhatCouldNotBeSavedIsNotShown()
        {
            using var them = new SyncedCalendars();
            var (pc, laptop) = them.Two(s => s.Add(Dentist));
            var dentist = Assert.Single(pc.States("event")).Name;

            Assert.Throws<System.IO.IOException>(() => pc.Say(ItemChange.Write(dentist, new PartChange("title", PartType.Keep, PartValue.Of(System.Text.Encoding.UTF8.GetBytes("Doctor")))), failing: true));
            Assert.Equal(["Dentist"], pc.Titles);
            them.Sync();
            Assert.Equal(["Dentist"], laptop.Titles);
        }

        [Fact]
        public void AComputerThatIsSomewhereElseNowReadsItsCalendarAgainFirst()
        {
            using var them = new SyncedCalendars();
            var (pc, laptop) = them.Two(s => s.Add(Standup));

            pc.Restart(from: "Asia/Tokyo");
            them.Sync();

            foreach (var one in new[] { pc, laptop }) Assert.Equal(["Standup"], one.Titles);
        }

        [Fact]
        public void AChangedDateStaysWhenItsSeriesIsDeletedThere()
        {
            using var them = new SyncedCalendars();
            var (pc, laptop) = them.Two(s => s.Add(Standup));

            pc.Store.DeleteSeries(pc.Store.Events.Single().Id);
            Change(laptop, new DateTime(2026, 1, 19), e => e.Title = "Moved");
            them.Sync();
            pc.Restart();
            them.Sync();

            Assert.Contains("Moved", pc.Titles);
        }

        [Theory]
        [InlineData(true, false), InlineData(false, false), InlineData(true, true), InlineData(false, true)]
        public void ASeriesThatComesBackTakesItsChangedDateBack(bool undo, bool restart)
        {
            using var them = new SyncedCalendars();
            var (pc, laptop) = them.Two(s => s.Add(Standup));
            Change(laptop, new DateTime(2026, 1, 19), e => e.Title = "Moved");
            pc.Store.DeleteSeries(pc.Store.Events.Single().Id);
            them.Sync();
            Assert.False(pc.Find("Moved").IsOverride);

            if (undo) Assert.True(pc.Store.Undo()); else Assert.True(pc.Store.RestoreDeleted(pc.Store.ListDeleted().Single().Id));
            if (restart) pc.Restart();
            them.Sync();

            foreach (var one in new[] { pc, laptop })
            {
                Assert.True(one.Find("Moved").IsOverride);
                Assert.Equal(["01-05 09:00", "01-12 09:00", "01-26 09:00", "02-02 09:00"], one.Days("Standup"));
            }
        }

        [Fact]
        public void AChangedDateStandsAloneWhileItsSeriesDoesNotHaveIt()
        {
            using var them = new SyncedCalendars();
            var (pc, laptop) = them.Two(s => s.Add(Standup));
            Change(laptop, new DateTime(2026, 1, 26), e => { e.Title = "Moved"; e.Description = "Long text"; });
            Shorten(pc, 2);
            them.Sync();
            foreach (var one in new[] { pc, laptop }) Assert.False(one.Find("Moved").IsOverride);

            // So nothing that somebody does to the series takes it away.
            var later = laptop.Store.Events.Single(e => e.IsSeries).Clone(); later.Start = later.Start.AddHours(1); later.End = later.End.AddHours(1);
            laptop.Store.UpdateSeries(later);
            them.Sync();
            foreach (var one in new[] { pc, laptop })
            {
                Assert.Equal("Long text", one.Find("Moved").Description);
                Assert.Equal(["01-05 10:00", "01-12 10:00"], one.Days("Standup"));
            }

            // And it's the series' date again once the series has it.
            Shorten(pc, 5);
            them.Sync();
            foreach (var one in new[] { pc, laptop })
            {
                Assert.True(one.Find("Moved").IsOverride);
                Assert.Equal(["01-05 10:00", "01-12 10:00", "01-19 10:00", "02-02 10:00"], one.Days("Standup"));
            }
        }
        private static void Shorten(SyncedCalendars.Pc pc, int count)
        {
            var series = pc.Store.Events.Single(e => e.IsSeries).Clone(); series.RepeatCount = count;
            pc.Store.UpdateSeries(series);
            Assert.Null(pc.Store.LoadError);
        }

        [Fact]
        public void AShorterSeriesThatComesBackLetsGoOfAChangedDate()
        {
            using var them = new SyncedCalendars();
            var (pc, laptop) = them.Two(s => { var e = Standup; e.RepeatCount = 2; s.Add(e); });
            Shorten(pc, 5);
            them.Sync();
            Change(laptop, new DateTime(2026, 1, 26), e => e.Title = "Moved");
            them.Sync();

            Assert.True(pc.Store.Undo());
            them.Sync();

            foreach (var one in new[] { pc, laptop }) Assert.False(one.Find("Moved").IsOverride);
        }

        [Fact]
        public void ADateThatSomebodyChangedHereFindsItsSeriesAgain()
        {
            using var them = new SyncedCalendars();
            var (pc, laptop) = them.Two(s => { var e = Standup; e.RepeatCount = 2; s.Add(e); });
            Shorten(pc, 5);
            them.Sync();
            Change(pc, new DateTime(2026, 1, 26), e => e.Title = "Moved");
            them.Sync();
            // Undo can't take back what somebody else has touched since, so the next step back is the shorter series.
            Change(laptop, new DateTime(2026, 1, 26), e => e.Location = "Room 2");
            them.Sync();

            Assert.True(pc.Store.Undo());
            them.Sync();
            foreach (var one in new[] { pc, laptop }) Assert.False(one.Find("Moved").IsOverride);

            Assert.True(pc.Store.Redo());
            them.Sync();
            foreach (var one in new[] { pc, laptop }) Assert.True(one.Find("Moved") is { IsOverride: true, Location: "Room 2" });
        }

        [Fact]
        public void UndoNeverSkipsAStep()
        {
            using var them = new SyncedCalendars();
            var (pc, laptop) = them.Two(s => { s.Add(Dentist); s.Add(Standup); });
            var dentist = pc.Find("Dentist"); dentist.Title = "Doctor"; pc.Store.Update(dentist);
            Shorten(pc, 4);
            Change(pc, new DateTime(2026, 1, 19), e => e.Title = "Moved");
            // This changes the series and the date that was changed before.
            var series = pc.Store.Events.Single(e => e.IsSeries).Clone(); series.Start = series.Start.AddHours(1); series.End = series.End.AddHours(1);
            pc.Store.UpdateSeries(series);
            them.Sync();

            Change(laptop, new DateTime(2026, 1, 19), e => e.Location = "Room 2");
            them.Sync();

            // The hour can't be taken back anymore, so the shorter series can't be either. Only the other appointment can,
            // first its title and then that it was added.
            Assert.True(pc.Store.Undo());
            Assert.Contains("Dentist", pc.Titles);
            Assert.True(pc.Store.Undo());
            Assert.DoesNotContain("Dentist", pc.Titles);
            Assert.False(pc.Store.CanUndo);
            Assert.Equal(["01-05 10:00", "01-12 10:00", "01-26 10:00"], pc.Days("Standup"));
        }

        [Fact]
        public void WhatSomebodyTypedStaysWhenTheSeriesHasThatDateAgain()
        {
            using var them = new SyncedCalendars();
            var (pc, laptop) = them.Two(s => s.Add(Standup));
            Change(laptop, new DateTime(2026, 1, 26), e => e.Title = "Moved");
            Shorten(pc, 2);
            them.Sync();
            Assert.False(pc.Find("Moved").IsOverride);

            var moved = pc.Find("Moved"); moved.Description = "Typed"; pc.Store.Update(moved);
            Shorten(pc, 5);
            them.Sync();

            foreach (var one in new[] { pc, laptop }) Assert.True(one.Find("Moved") is { IsOverride: true, Description: "Typed" });
        }

        [Fact]
        public void ASeriesThatMovesTravelsWithItsDatesAsOneStep()
        {
            using var them = new SyncedCalendars();
            var (pc, _) = them.Two(s => s.Add(Standup));
            Change(pc, new DateTime(2026, 1, 19), e => e.Title = "Moved");
            them.Sync();

            var series = pc.Store.Events.Single(e => e.IsSeries).Clone(); series.Start = series.Start.AddDays(1); series.End = series.End.AddDays(1); series.RepeatDays = [DayOfWeek.Tuesday];
            pc.Store.UpdateSeries(series);

            // The series, the changed date on its new day, and the end of the one on its old day.
            Assert.Equal(3, Assert.Single(pc.In(() => pc.App.Changes())).Count);
        }

        [Fact]
        public void AChangedDateThatIsTakenOutIsNoEntryInRecentlyDeleted()
        {
            using var them = new SyncedCalendars();
            var (pc, laptop) = them.Two(s => s.Add(Standup));
            Change(pc, new DateTime(2026, 1, 19), e => e.Title = "Moved");
            them.Sync();

            pc.Store.DeleteOccurrence(pc.Store.GetOnDay(new DateTime(2026, 1, 19)).Single());
            them.Sync();

            Assert.Equal(["01-05 09:00", "01-12 09:00", "01-26 09:00", "02-02 09:00"], laptop.Days("Standup"));
            Assert.Empty(laptop.Store.ListDeleted());
        }

        [Fact]
        public void AChangedDateFromRecentlyDeletedWhoseSeriesIsAnotherOneNowStandsAlone()
        {
            using var them = new SyncedCalendars();
            var (pc, laptop) = them.Two(s => s.Add(Standup));
            Change(pc, new DateTime(2026, 1, 19), e => e.Title = "Moved");
            them.Sync();

            // One deletes the series while the other makes a single appointment of it, which stays.
            laptop.Store.DeleteSeries(laptop.Store.Events.Single(e => e.IsSeries).Id);
            var once = pc.Store.GetOnDay(Monday).Single().Clone(); once.Title = "Once"; once.Repeat = RepeatFreq.None;
            pc.Store.UpdateSeries(once);
            them.Sync();
            Assert.Equal(["Once"], laptop.Titles);

            // The deletion had two rows, and one of them is back already.
            Assert.True(laptop.Store.RestoreDeleted(laptop.Store.ListDeleted().First().Id));
            var moved = laptop.Find("Moved"); Assert.False(moved.IsOverride);
            moved.Location = "Room 2"; laptop.Store.Update(moved);
            Assert.Null(laptop.Store.LoadError);
            them.Sync();
            Assert.Equal("Room 2", pc.Find("Moved").Location);
        }

        [Fact]
        public void AChangedDateWhoseSeriesNoLongerRepeatsStandsAlone()
        {
            using var them = new SyncedCalendars();
            var (pc, laptop) = them.Two(s => s.Add(Standup));
            Change(pc, new DateTime(2026, 1, 19), e => e.Title = "Moved");
            them.Sync();

            // Killendar 2.0.1 can leave such a row behind.
            laptop.Sql("UPDATE events SET repeat_freq = 0 WHERE title = 'Standup'");
            them.Sync();

            foreach (var one in new[] { pc, laptop }) Assert.False(one.Find("Moved").IsOverride);
            Assert.Equal(["Moved", "Standup"], laptop.Titles);
        }

        [Fact]
        public void ASkippedTimeThatTheSeriesDoesNotHaveSkipsNothing()
        {
            using var them = new SyncedCalendars();
            var (pc, laptop) = them.Two(s => { var e = Standup; e.SkipOccurrences = [Monday.AddDays(7).AddHours(1), Monday.AddDays(14)]; s.Add(e); });

            Assert.Equal(["01-05 09:00", "01-12 09:00", "01-26 09:00", "02-02 09:00"], laptop.Days("Standup"));
            Assert.Equal(SyncedCalendars.Rows(pc.Store), SyncedCalendars.Rows(laptop.Store));
        }

        [Fact]
        public void EverythingThatASeriesCanSayArrives()
        {
            using var them = new SyncedCalendars();
            CalendarEvent Series(string title, RepeatFreq every, Action<CalendarEvent> more) { var e = new CalendarEvent { Title = title, Start = Monday, End = Monday.AddHours(1), Repeat = every }; more(e); return e; }
            var (pc, laptop) = them.Two(s =>
            {
                s.Add(Series("Second week", RepeatFreq.Weekly, e => { e.RepeatInterval = 2; e.RepeatDays = [DayOfWeek.Sunday, DayOfWeek.Monday]; e.RepeatWeekStart = DayOfWeek.Monday; e.RepeatCount = 9; }));
                s.Add(Series("First Monday", RepeatFreq.Monthly, e => { e.RepeatMonthWeek = 1; e.ExtraDates = [new DateTime(2026, 2, 11)]; }));
                s.Add(Series("Never on a weekend", RepeatFreq.Monthly, e => { e.RepeatShift = -1; e.RepeatUntil = new DateTime(2026, 12, 31); }));
                s.ImportEvents(IcsService.ParseText("BEGIN:VCALENDAR\r\nBEGIN:VEVENT\r\nUID:invitation\r\nSUMMARY:Night train\r\nURL:https://example.com/train\r\nORGANIZER:mailto:ann@example.com\r\n" +
                    "DTSTART;TZID=Europe/Berlin:20260327T220000\r\nDURATION:P1DT2H\r\nRRULE:FREQ=WEEKLY;UNTIL=20260501T120000Z\r\nEND:VEVENT\r\nEND:VCALENDAR\r\n").Events);
                Assert.Null(s.LoadError);
            });

            var train = pc.Find("Night train");
            Assert.True(train is { DurationDays: 1, DurationTimeTicks: > 0, RepeatUntilExact: not null, ExternalUid: "invitation" } && train.KeptProperties.Count > 0);
            Assert.Equal(DayOfWeek.Monday, pc.Find("Second week").RepeatWeekStart);
            Assert.Equal(1, pc.Find("First Monday").RepeatMonthWeek);
            Assert.Equal(-1, pc.Find("Never on a weekend").RepeatShift);
            Assert.Equal(SyncedCalendars.Rows(pc.Store), SyncedCalendars.Rows(laptop.Store));
        }

        [Fact]
        public void AnImportedDateThatItsSeriesNeverHadStaysWithIt()
        {
            using var them = new SyncedCalendars();
            var series = Standup; var other = new DateTime(2026, 1, 21, 9, 0, 0);
            var (pc, laptop) = them.Two(s => s.ImportEvents([series, new CalendarEvent { Title = "Other", Start = other, End = other.AddHours(1), SeriesId = series.Id, OccurrenceStart = other }]));
            foreach (var one in new[] { pc, laptop }) Assert.True(one.Find("Other").IsOverride);

            Change(laptop, other, e => e.Location = "Room 2", "Other");
            them.Sync();
            foreach (var one in new[] { pc, laptop }) Assert.True(one.Find("Other") is { IsOverride: true, Location: "Room 2" });
        }

        // ---- reminders ----

        [Fact]
        public void ADismissedReminderIsDismissedEverywhere()
        {
            using var them = new SyncedCalendars();
            var soon = DateTime.Today.AddDays(1).AddHours(10);
            var (pc, laptop) = them.Two(s => { var e = Standup; e.Start = soon; e.End = soon.AddHours(1); e.RepeatDays = [soon.DayOfWeek]; e.ReminderMinutes = 15; s.Add(e); });

            var due = Assert.Single(pc.Store.DueReminders(soon.AddMinutes(-10)));
            pc.Store.DismissReminder(due);
            them.Sync();
            Assert.Empty(laptop.Store.DueReminders(soon.AddMinutes(-10)));

            // The next date rings again, and what's snoozed on one is snoozed on the other.
            due = Assert.Single(laptop.Store.DueReminders(soon.AddDays(7).AddMinutes(-10)));
            laptop.Store.SnoozeReminder(due, soon.AddDays(7).AddMinutes(-5));
            them.Sync();
            Assert.Empty(pc.Store.DueReminders(soon.AddDays(7).AddMinutes(-8)));
            Assert.Single(pc.Store.DueReminders(soon.AddDays(7).AddMinutes(-4)));
        }

        [Fact]
        public void ARemindersStateNeverGoesBackAndLeavesWithItsAppointment()
        {
            using var them = new SyncedCalendars();
            var soon = DateTime.Today.AddDays(1).AddHours(10);
            var (pc, laptop) = them.Two(s => { var e = Standup; e.Start = soon; e.End = soon.AddHours(1); e.RepeatDays = [soon.DayOfWeek]; e.ReminderMinutes = 15; s.Add(e); });
            foreach (int week in new[] { 0, 1 })
            {
                pc.Store.DismissReminder(Assert.Single(pc.Store.DueReminders(soon.AddDays(7 * week).AddMinutes(-10))));
                them.Sync();
            }
            var reminder = Assert.Single(laptop.States("reminder")); string said = laptop.TextOf(reminder.Name, "rung");

            // The laptop's file only knows the first week now, as an older program or an older copy would.
            laptop.Sql("DELETE FROM reminder_state WHERE occurrence = (SELECT MAX(occurrence) FROM reminder_state)");
            laptop.Sync();
            Assert.Equal(said, laptop.TextOf(reminder.Name, "rung"));
            them.Sync();
            foreach (var one in new[] { pc, laptop }) Assert.Equal(said, one.TextOf(reminder.Name, "rung"));

            pc.Store.Delete(pc.Store.Events.Single().Id);
            them.Sync();
            foreach (var one in new[] { pc, laptop }) Assert.Empty(one.States("reminder"));
        }

        [Fact]
        public void AnOlderReminderThatArrivesChangesNothingHere()
        {
            using var them = new SyncedCalendars();
            var soon = DateTime.Today.AddDays(1).AddHours(10); var next = soon.AddDays(7);
            var (pc, laptop) = them.Two(s => { var e = Standup; e.Start = soon; e.End = soon.AddHours(1); e.RepeatDays = [soon.DayOfWeek]; e.ReminderMinutes = 15; s.Add(e); });

            pc.Store.DismissReminder(Assert.Single(pc.Store.DueReminders(next.AddMinutes(-10))));
            laptop.Store.Add(Dentist);   // so the laptop's step counts higher than the PC's
            laptop.Store.SnoozeReminder(Assert.Single(laptop.Store.DueReminders(soon.AddMinutes(-10))), next.AddHours(1));
            laptop.Sync();
            them.Sync();

            Assert.Empty(pc.Store.UpcomingReminderTimes(next, TimeSpan.FromHours(2)));
            foreach (var one in new[] { pc, laptop }) Assert.Empty(one.Store.DueReminders(next.AddMinutes(-10)));
        }

        [Fact]
        public void AnAppointmentThatArrivesAfterItsRemindersStateHasIt()
        {
            using var them = new SyncedCalendars();
            var soon = DateTime.Today.AddDays(1).AddHours(10);
            var pc = them.Add(s => { var e = Dentist; e.Start = soon; e.End = soon.AddHours(1); e.Description = new string('x', 70000); s.Add(e); });
            pc.Store.DismissReminder(Assert.Single(pc.Store.DueReminders(soon.AddMinutes(-10))));
            var laptop = them.Add();

            laptop.Loop.BigFiles = false;   // so the appointment has to wait for its long text
            for (int i = 0; i < 3; i++) { pc.Sync(); laptop.Sync(); }
            Assert.Empty(laptop.Titles);
            Assert.Single(laptop.States("reminder"));

            laptop.Loop.BigFiles = true;
            them.Sync();
            Assert.Equal(["Dentist"], laptop.Titles);
            Assert.Empty(laptop.Store.DueReminders(soon.AddMinutes(-10)));
        }

        [Fact]
        public void ADismissedReminderNeverBringsBackADeletedAppointment()
        {
            using var them = new SyncedCalendars();
            var soon = DateTime.Today.AddDays(1).AddHours(10);
            var (pc, laptop) = them.Two(s => { var e = Dentist; e.Start = soon; e.End = soon.AddHours(1); s.Add(e); });

            pc.Store.Delete(pc.Find("Dentist").Id);
            laptop.Store.DismissReminder(Assert.Single(laptop.Store.DueReminders(soon.AddMinutes(-10))));
            them.Sync();

            Assert.Empty(laptop.Store.Events);
        }

        // ---- categories ----

        private static CalendarEvent In(string categories, string title = "Dentist") { var e = Dentist; e.Title = title; e.Categories = categories; return e; }
        private static void Define(EventStore store) { Assert.True(store.AddCategory("Work", "#FF111111")); Assert.True(store.AddCategory("Family", "#FF222222")); }
        private static string ColorOf(SyncedCalendars.Pc pc, string name) => pc.Store.ListCategories().Single(c => c.Name == name).Color;

        [Fact]
        public void ARenamedCategoryIsOneChange()
        {
            using var them = new SyncedCalendars();
            var (pc, laptop) = them.Two(s => { Define(s); for (int i = 0; i < 5; i++) s.Add(In("Work, Family", "Meeting " + i)); });

            pc.Store.RenameCategory("Work", "Office");
            var steps = pc.In(() => pc.App.Changes());
            Assert.Equal("category", Assert.Single(Assert.Single(steps)).Name.Kind);
            them.Sync();

            Assert.All(laptop.Store.Events, e => Assert.Equal("Office, Family", e.Categories));
            Assert.DoesNotContain(laptop.Store.ListCategories(), c => c.Name == "Work");
        }

        [Fact]
        public void ACategoryThatBothHadBeforeSyncCanBeRenamedToo()
        {
            using var them = new SyncedCalendars();
            // Without the colors a calendar starts with, nothing comes to the laptop that it doesn't have.
            var pc = them.Add(s => { foreach (var (name, _) in s.ListCategories()) s.DeleteCategory(name); Define(s); s.Add(In("Work")); });
            var laptop = them.Add(s => { Define(s); s.Add(In("Work", "Hairdresser")); });
            them.Sync();

            laptop.Store.RenameCategory("Work", "Office");
            pc.Store.Add(In("Work", "Meeting"));
            them.Sync();

            foreach (var one in new[] { pc, laptop }) Assert.All(one.Store.Events, e => Assert.Equal("Office", e.Categories));
        }

        [Fact]
        public void ARenamedCategoryNeverBringsBackADeletedAppointment()
        {
            using var them = new SyncedCalendars();
            var (pc, laptop) = them.Two(s => s.Add(In("Work")));

            laptop.Store.Delete(laptop.Find("Dentist").Id);
            pc.Store.RenameCategory("Work", "Office");
            them.Sync();

            Assert.Empty(pc.Store.Events);
        }

        [Fact]
        public void TwoNamesCanChangePlaces()
        {
            using var them = new SyncedCalendars();
            var (pc, laptop) = them.Two(s => { Define(s); s.Add(In("Work", "Desk")); s.Add(In("Family", "Dinner")); });
            string work = ColorOf(pc, "Work"), family = ColorOf(pc, "Family");

            pc.Store.RenameCategory("Work", "x"); pc.Store.RenameCategory("Family", "Work"); pc.Store.RenameCategory("x", "Family");
            Change(laptop, Monday.Date, e => e.Location = "Room 2", "Desk");
            them.Sync();

            Assert.Equal("Family", laptop.Find("Desk").Categories);
            Assert.Equal("Work", laptop.Find("Dinner").Categories);
            Assert.Equal(work, ColorOf(laptop, "Family"));
            Assert.Equal(family, ColorOf(laptop, "Work"));
            Assert.Equal("Room 2", pc.Find("Desk").Location);
        }

        [Fact]
        public void TheSameNewCategoryOnBothIsOne()
        {
            using var them = new SyncedCalendars();
            var (pc, laptop) = them.Two();

            pc.Store.AddCategory("Band", "#FF112233"); pc.Store.Add(In("Band", "Practice"));
            laptop.Store.AddCategory("Band", "#FF445566"); laptop.Store.Add(In("Band", "Gig"));
            them.Sync();

            Assert.Single(pc.Store.ListCategories(), c => c.Name == "Band");
            Assert.Equal("Band", pc.Find("Gig").Categories);
            Assert.Equal("Band", pc.Find("Practice").Categories);
        }

        [Fact]
        public void TwoRenamedToOneNameAreOneAndComeApartAgain()
        {
            using var them = new SyncedCalendars();
            var (pc, laptop) = them.Two(s => { Define(s); s.Add(In("Work", "Desk")); s.Add(In("Family", "Dinner")); });

            pc.Store.RenameCategory("Work", "Mine");
            laptop.Store.RenameCategory("Family", "Mine");
            them.Sync();
            Assert.Single(pc.Store.ListCategories(), c => c.Name == "Mine");
            Assert.All(pc.Store.Events, e => Assert.Equal("Mine", e.Categories));

            // Whoever deletes it now means both.
            pc.Store.DeleteCategory("Mine");
            them.Sync();
            Assert.DoesNotContain(laptop.Store.ListCategories(), c => c.Name is "Mine" or "Work" or "Family");
            Assert.All(laptop.Store.Events, e => Assert.Equal("", e.Categories));
        }

        [Fact]
        public void TwoRenamedToOneNameStayOneWhenItIsRenamed()
        {
            using var them = new SyncedCalendars();
            var (pc, laptop) = them.Two(s => { Define(s); s.Add(In("Work", "Desk")); s.Add(In("Family", "Dinner")); });
            pc.Store.RenameCategory("Work", "Mine");
            laptop.Store.RenameCategory("Family", "Mine");
            them.Sync();

            pc.Store.RenameCategory("Mine", "Ours");
            them.Sync();

            foreach (var one in new[] { pc, laptop })
            {
                Assert.DoesNotContain(one.Store.ListCategories(), c => c.Name == "Mine");
                Assert.All(one.Store.Events, e => Assert.Equal("Ours", e.Categories));
            }
        }

        [Fact]
        public void TwoThatPointAtEachOtherAreOne()
        {
            using var them = new SyncedCalendars();
            var (pc, laptop) = them.Two(s => { Define(s); s.Add(In("Work", "Desk")); s.Add(In("Family", "Dinner")); });
            var two = pc.States("category").Where(c => pc.TextOf(c.Name, "name") is "Work" or "Family").Select(c => c.Name).ToList();

            // Two devices, each with an older app that chose the other way around.
            for (int i = 0; i < 2; i++) pc.Say(ItemChange.Write(two[i], new PartChange("into", PartType.Last, PartValue.Of(System.Text.Encoding.UTF8.GetBytes(two[1 - i].Id.ToString())))));
            them.Sync();

            foreach (var one in new[] { pc, laptop })
            {
                string left = Assert.Single(one.Store.ListCategories(), c => c.Name is "Work" or "Family").Name;
                Assert.All(one.Store.Events, e => Assert.Equal(left, e.Categories));
            }
        }

        [Theory]
        [InlineData("Work", "Family")]
        [InlineData("Family", "Work")]
        public void TwoNamesThatOnlyMeetOnTheWayStayTwo(string first, string second)
        {
            using var them = new SyncedCalendars();
            var (pc, laptop) = them.Two(s => { Define(s); s.Add(In("Work", "Work")); s.Add(In("Family", "Family")); });
            string one = ColorOf(pc, first), other = ColorOf(pc, second);
            laptop.Slow = true;   // so for a moment, both have the same name there

            pc.Store.RenameCategory(first, "Old"); pc.Store.RenameCategory(second, first);
            them.Sync();

            foreach (var here in new[] { pc, laptop })
            {
                Assert.Equal("Old", here.Find(first).Categories);
                Assert.Equal(first, here.Find(second).Categories);
                Assert.Equal(one, ColorOf(here, "Old"));
                Assert.Equal(other, ColorOf(here, first));
            }
            Assert.DoesNotContain(pc.States("category"), c => c.Shown("into") is { IsNone: false });
        }

        [Fact]
        public void WhatOnlyTheOthersFilledInStaysThere()
        {
            using var them = new SyncedCalendars();
            // Both opened the same invitation before sync, and one of them has added to it since.
            var first = In("Family"); first.Location = "Room 2"; first.Description = "Bring the card"; first.ReminderMinutes = 30;
            var second = first.Clone(); second.Location = ""; second.Description = ""; second.Categories = ""; second.ReminderMinutes = null;
            var pc = them.Add(s => { Define(s); s.Add(first); });
            pc.Sync();

            var laptop = them.Add(s => s.Add(second));
            them.Sync();

            foreach (var here in new[] { pc, laptop })
            {
                var e = here.Find("Dentist");
                Assert.Equal(("Room 2", "Bring the card", "Family", (int?)30), (e.Location, e.Description, e.Categories, e.ReminderMinutes));
            }
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void ACategoryWithoutAColorGetsTheOneThatTheOthersGaveIt(bool renamed)
        {
            using var them = new SyncedCalendars();
            var pc = them.Add(s => { s.AddCategory(renamed ? "Group" : "Band", "#FF112233"); s.Add(In(renamed ? "Group" : "Band", "Gig")); });
            pc.Sync();
            if (renamed) { pc.Store.RenameCategory("Group", "Band"); pc.Sync(); }

            var laptop = them.Add(s => s.Add(In("Band", "Practice")));
            them.Sync();

            foreach (var here in new[] { pc, laptop })
            {
                Assert.Equal("#FF112233", ColorOf(here, "Band"));
                Assert.All(here.Store.Events, e => Assert.Equal("Band", e.Categories));
            }
        }

        [Fact]
        public void ADeletedCategoryIsGoneAndANewOneOfThatNameIsAnotherOne()
        {
            using var them = new SyncedCalendars();
            var (pc, laptop) = them.Two(s => { Define(s); s.Add(In("Work, Family")); });

            pc.Store.DeleteCategory("Work");
            them.Sync();
            Assert.Equal("Family", laptop.Find("Dentist").Categories);

            laptop.Store.AddCategory("Work", "#FF112233");
            them.Sync();
            Assert.Equal("#FF112233", ColorOf(pc, "Work"));
            Assert.Equal("Family", pc.Find("Dentist").Categories);
        }

        [Fact]
        public void TheOrderOfCategoriesArrives()
        {
            using var them = new SyncedCalendars();
            var (pc, laptop) = them.Two(s => s.Add(In("Work, Family")));

            var e = pc.Find("Dentist"); e.Categories = "Family, Health, Work"; pc.Store.Update(e);
            them.Sync();
            Assert.Equal("Family, Health, Work", laptop.Find("Dentist").Categories);

            e = laptop.Find("Dentist"); e.Categories = "Unheard of"; laptop.Store.Update(e);
            them.Sync();
            Assert.Equal("Unheard of", pc.Find("Dentist").Categories);
            Assert.DoesNotContain(pc.Store.ListCategories(), c => c.Name == "Unheard of");
        }

        [Fact]
        public void ANewComputerDoesntBringBackTheColorsThatItStartsWith()
        {
            using var them = new SyncedCalendars();
            var pc = them.Add(s => { foreach (var (name, _) in s.ListCategories()) s.DeleteCategory(name); s.AddCategory("Band", "#FF112233"); s.Add(In("Band")); });
            them.Sync();

            var laptop = them.Add(s => { Assert.True(s.SetCategoryColor("Green", "#FF445566")); s.Add(In("Blue", "Flight")); });
            them.Sync();

            Assert.Equal(["Band", "Blue", "Green"],pc.Store.ListCategories().Select(c => c.Name).OrderBy(n => n, StringComparer.Ordinal));
            Assert.Equal(["Dentist", "Flight"], laptop.Titles);
        }

        // ---- templates ----

        [Fact]
        public void TemplatesTravel()
        {
            using var them = new SyncedCalendars();
            var (pc, laptop) = them.Two(s => Assert.Null(s.SaveTemplate(In("Work", "Shift"))));

            var there = Assert.Single(laptop.Store.ListTemplates());
            Assert.Equal((Monday.TimeOfDay, TimeSpan.FromHours(1), "Work", (int?)15), (there.Start.TimeOfDay, there.End - there.Start, there.Categories, there.ReminderMinutes));

            // Two that say something else are both kept.
            var a = In("Work", "Shift"); a.Location = "Room 1"; pc.Store.SaveTemplate(a);
            var b = In("Work", "Shift"); b.Location = "Room 2"; laptop.Store.SaveTemplate(b);
            them.Sync();
            Assert.Equal(2, pc.Store.ListTemplates().Count);

            foreach (var t in pc.Store.ListTemplates()) pc.Store.DeleteTemplate(t.Title);
            them.Sync();
            Assert.Empty(laptop.Store.ListTemplates());
        }

        [Fact]
        public void ACopyOfATemplateNeverTakesTheNameOfAnotherOne()
        {
            using var them = new SyncedCalendars();
            CalendarEvent Shift(string title, string room) { var e = In("Work", title); e.Location = room; return e; }
            var (pc, laptop) = them.Two(s => { foreach (string name in new[] { "Shift", "Shift (Steve-PC)", "Shift (Laptop)" }) Assert.Null(s.SaveTemplate(Shift(name, "Room 0"))); });

            pc.Store.SaveTemplate(Shift("Shift", "Room 1")); laptop.Store.SaveTemplate(Shift("Shift", "Room 2"));
            them.Sync();

            foreach (var one in new[] { pc, laptop })
                Assert.Equal(["Room 0", "Room 0", "Room 1", "Room 2"], one.Store.ListTemplates().Select(t => t.Location).OrderBy(l => l, StringComparer.Ordinal));
        }

        // ---- joining, older versions, imports ----

        [Fact]
        public void TwoCopiesOfOneCalendarJoinWithoutDoubles()
        {
            using var them = new SyncedCalendars();
            void Same(EventStore s)
            {
                foreach (var (title, id) in new[] { ("Dentist", "4af9361d6cf54b65b309e03cfd1bab1a"), ("Standup", "62198f3a38764f5baa3d00f8376e6764") })
                {
                    var e = title == "Dentist" ? In("Work") : Standup; e.Id = Guid.ParseExact(id, "N"); e.Created = new DateTime(2025, 12, 1, 0, 0, 0, DateTimeKind.Utc);
                    s.Add(e);
                }
                var one = s.GetOnDay(new DateTime(2026, 1, 19)).Single().Clone(); one.Title = "Moved"; s.SaveOccurrence(one);
            }
            var pc = them.Add(Same); them.Sync();
            var laptop = them.Add(s => { Same(s); var e = s.Events.Single(e => e.Title == "Dentist").Clone(); e.Location = "Side Street 1"; s.Update(e); });
            them.Sync();

            // What says the same is the same. Two places are both kept.
            Assert.Equal(1, pc.Titles.Count(t => t == "Moved"));
            Assert.Equal(1, pc.Titles.Count(t => t == "Standup"));
            Assert.Equal(["Main Street 5", "Side Street 1"], laptop.Store.Events.Where(e => e.Title.StartsWith("Dentist", StringComparison.Ordinal)).Select(e => e.Location).OrderBy(l => l, StringComparer.Ordinal));
        }

        [Fact]
        public void AnOlderCopyThatJoinsTakesNothingAway()
        {
            using var them = new SyncedCalendars();
            // The copy of the file was made before the PC added a place, a note, a reminder and a day without the standup.
            byte[] copy = [];
            var pc = them.Add(s =>
            {
                var plain = Dentist; plain.Location = plain.Description = ""; plain.ReminderMinutes = null;
                s.Add(plain); s.Add(Standup);
                using (var file = new FileStream(s.FilePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite)) using (var all = new MemoryStream()) { file.CopyTo(all); copy = all.ToArray(); }
                var e = s.Events.Single(e => e.Title == "Dentist").Clone(); e.Location = "Main Street 5"; e.Description = "Bring the card"; e.ReminderMinutes = 30; s.Update(e);
                s.DeleteOccurrence(s.GetOnDay(new DateTime(2026, 1, 19)).Single(e => e.Title == "Standup"));
            });
            them.Sync();
            var laptop = them.Add(asks: true, copy: copy);
            them.Sync();

            foreach (var one in new[] { pc, laptop })
            {
                var dentist = Assert.Single(one.Store.Events, e => e.Title == "Dentist");
                Assert.Equal(("Main Street 5", "Bring the card", 30), (dentist.Location, dentist.Description, dentist.ReminderMinutes));
                Assert.DoesNotContain(one.Store.GetOnDay(new DateTime(2026, 1, 19)), e => e.Title == "Standup");
            }
        }

        [Fact]
        public void WhatANewerVersionAddedIsStillThereAfterAnotherComputerJoined()
        {
            using var them = new SyncedCalendars();
            void Same(EventStore s) { var e = Dentist; e.Id = Guid.ParseExact("4af9361d6cf54b65b309e03cfd1bab1a", "N"); e.Created = new DateTime(2025, 12, 1, 0, 0, 0, DateTimeKind.Utc); s.Add(e); }
            var pc = them.Add(Same); them.Sync();
            var dentist = Assert.Single(pc.States("event")).Name;
            pc.Say(dentist, "time", t => t + "\nnew=1");
            them.Sync();

            var laptop = them.Add(Same);
            them.Sync();

            foreach (var one in new[] { pc, laptop })
            {
                Assert.Equal("Dentist", Assert.Single(one.Titles));
                Assert.EndsWith("\nnew=1", one.TextOf(dentist, "time"), StringComparison.Ordinal);
            }
        }

        [Theory]
        [InlineData("zone:Moon/Base", "2026-01-05T09:00:00.0000000"), InlineData("own:Moon/Base", ""), InlineData("zone:Europe/Berlin", "")]
        public void AClockThatThisComputerDoesNotKnowIsItsOwnHere(string clock, string anchor)
        {
            using var them = new SyncedCalendars();
            var (pc, laptop) = them.Two(s => s.Add(Standup));
            var standup = Assert.Single(pc.States("event")).Name; string said = "";

            pc.Say(standup, "time", t => said = string.Join("\n", t.Split('\n').Select(l => l.StartsWith("clock=", StringComparison.Ordinal) ? "clock=" + clock + (anchor.Length > 0 ? "\nanchor=" + anchor : "") : l)));
            them.Sync();
            pc.Restart(); laptop.Restart();
            them.Sync();

            foreach (var one in new[] { pc, laptop })
            {
                Assert.Equal(["01-05 09:00", "01-12 09:00", "01-19 09:00", "01-26 09:00", "02-02 09:00"], one.Days("Standup"));
                Assert.Equal(said, one.TextOf(standup, "time"));
            }
        }

        [Fact]
        public void WhatAComputerCantReadIsNotDeletedByIt()
        {
            using var them = new SyncedCalendars();
            var (pc, laptop) = them.Two(s => s.Add(Dentist));

            pc.Say(ItemChange.Write(new ItemName("event", SyncId.Parse("0123456789abcdef0123456789abcdef")), new PartChange("title", PartType.Keep, PartValue.Of(System.Text.Encoding.UTF8.GetBytes("Someday")))));
            them.Sync();
            pc.Restart(); laptop.Restart();
            them.Sync();

            foreach (var one in new[] { pc, laptop }) Assert.Equal("Dentist", Assert.Single(one.Titles));
            Assert.Equal(2, pc.States("event").Count);
        }

        [Fact]
        public void AnAppointmentWaitsForItsLongText()
        {
            using var them = new SyncedCalendars();
            var (pc, laptop) = them.Two(s => s.Add(Dentist));
            string story = string.Concat(Enumerable.Range(0, 20000).Select(i => "line " + i + "\n"));
            var longer = pc.Find("Dentist"); longer.Description = story; longer.Location = "Room 2"; pc.Store.Update(longer);

            laptop.Loop.BigFiles = false;
            for (int i = 0; i < 3; i++) { pc.Sync(); laptop.Sync(); }
            Assert.Equal("Main Street 5", laptop.Find("Dentist").Location);
            Assert.Equal("Bring the\ncard", laptop.Find("Dentist").Description.Replace("\r\n", "\n"));

            laptop.Loop.BigFiles = true;
            them.Sync();
            Assert.True(laptop.Find("Dentist") is { Location: "Room 2" } there && there.Description == story);
        }

        [Fact]
        public void WhatAnOlderVersionChangesIsFound()
        {
            using var them = new SyncedCalendars();
            var (pc, laptop) = them.Two(s => { s.Add(In("Work")); s.Add(Standup); });

            // It knows nothing of sync, and it writes while this one has the file open.
            pc.Sql("UPDATE events SET title = 'Doctor' WHERE title = 'Dentist'; UPDATE events SET categories = 'Office' WHERE categories = 'Work'; UPDATE categories SET name = 'Office' WHERE name = 'Work'; DELETE FROM events WHERE title = 'Standup'");
            them.Sync();

            Assert.Equal(["Doctor"], laptop.Titles);
            Assert.Equal("Office", laptop.Find("Doctor").Categories);
            Assert.Equal(["Doctor"], pc.Titles);
        }

        [Fact]
        public void NothingOfItIsReadableInTheFolder()
        {
            using var them = new SyncedCalendars();
            var (pc, _) = them.Two(s => s.Add(In("Work")));
            string id = pc.Find("Dentist").Id.ToString("N");
            Assert.NotEmpty(them.Files);
            Assert.All(them.Files, f => Assert.DoesNotContain(id, f));
            Assert.All(them.Contents, b => { string text = System.Text.Encoding.UTF8.GetString(b); foreach (string word in new[] { "Dentist", "Main Street", "Work", "Steve-PC", "2026-01", id }) Assert.DoesNotContain(word, text); });
        }

        [Fact]
        public void APassWithNothingNewLeavesTheFileAlone()
        {
            using var them = new SyncedCalendars();
            var (pc, laptop) = them.Two(s => { s.Add(In("Work")); s.Add(Standup); Assert.Null(s.SaveTemplate(In("Work", "Shift"))); });
            them.Sync();

            byte[] before = ReadShared(laptop.File);
            laptop.Sync(); laptop.In(() => laptop.App.NotReported());
            Assert.Equal(before, ReadShared(laptop.File));
        }
        /// <summary>A cloud folder uploads a file again for every byte that changes.</summary>
        private static byte[] ReadShared(string file)
        {
            using var f = new System.IO.FileStream(file, System.IO.FileMode.Open, System.IO.FileAccess.Read, System.IO.FileShare.ReadWrite | System.IO.FileShare.Delete);
            var all = new System.IO.MemoryStream(); f.CopyTo(all); return all.ToArray();
        }

        [Fact]
        public async System.Threading.Tasks.Task SyncWaitsForAnImport()
        {
            using var them = new SyncedCalendars();
            var (pc, laptop) = them.Two(s => s.Add(Dentist));

            // It's written by another thread, and shown by the window's own after that.
            var plan = pc.Store.PlanImport([In("Work", "Imported")]);
            pc.Store.WriteImport(plan, default);
            var pass = System.Threading.Tasks.Task.Run(() => pc.App.Together(() => { }, default));
            await System.Threading.Tasks.Task.Delay(300);
            Assert.False(pass.IsCompleted);
            pc.Store.PublishImport(plan);
            Assert.True(await pass);

            them.Sync();
            Assert.Equal(["Dentist", "Imported"], laptop.Titles);
        }

        [Theory]
        [InlineData(SyncChoice.WhatsInSync)]
        [InlineData(SyncChoice.ThisBackup)]
        public void ABackupThatWasPutBackAsksWhichOneCounts(SyncChoice choice)
        {
            using var them = new SyncedCalendars();
            var (pc, laptop) = them.Two(s => { Define(s); s.Add(In("Work")); s.Add(Standup); });
            byte[] backup = ReadShared(pc.File);

            pc.Store.Update(Renamed(pc, "Dentist", "Doctor"));
            Change(laptop, new DateTime(2026, 1, 19), e => e.Title = "Moved");
            pc.Store.RenameCategory("Work", "Office");
            laptop.Store.Add(In("Family", "Lunch"));
            them.Sync();

            pc.Store.Close();
            System.IO.File.WriteAllBytes(pc.File, backup);
            pc.Restart();
            pc.Sync();
            var asked = pc.Loop.Status!.Question!;
            Assert.Equal(SyncAsks.Backup, asked.Asks);
            Assert.Equal(["Dentist", "Standup"], pc.Titles);   // nothing changes before the answer

            Assert.True(SyncedCalendars.Now(pc.Loop.Go(choice, default)));
            them.Sync();
            Assert.Equal(choice == SyncChoice.ThisBackup ? ["Dentist", "Standup"] : ["Doctor", "Lunch", "Moved", "Standup"], laptop.Titles);
            Assert.Equal(choice == SyncChoice.ThisBackup ? "Work" : "Office", laptop.Store.Events.Single(e => e.Title is "Dentist" or "Doctor").Categories);
        }

        /// <summary>A PC's disk was copied, and both change the same appointment without a connection. However much else each of them has
        /// changed, neither loses its text without a word: one of them stops, or somebody is asked.</summary>
        [Fact]
        public void OnACopiedPcNoTextIsLostWithoutAWord()
        {
            for (int here = 0; here < 5; here++)
                for (int there = 0; there < 4; there++)
                {
                    using var them = new SyncedCalendars(server: true);
                    var (_, laptop) = them.Two(s => s.Add(Standup));
                    var copy = them.CopyOf(laptop);
                    laptop.Sync(); copy.Sync();

                    laptop.Store.Update(Renamed(laptop, "Standup", "From the laptop"));
                    laptop.Sync(); laptop.Restart(); laptop.Sync();
                    them.Unreachable = true;
                    for (int i = 0; i < there; i++) copy.Store.Add(In("", "There " + i));
                    copy.Sync();   // so the text gets a count of its own, above the laptop's
                    copy.Store.Update(Renamed(copy, "Standup", "From the copy"));
                    copy.Sync();
                    for (int i = 0; i < here; i++) laptop.Store.Add(In("", "Here " + i));
                    laptop.Sync();
                    them.Unreachable = false;

                    foreach (var pc in new[] { copy, laptop, copy, laptop })
                    {
                        pc.Sync();
                        Assert.True(laptop.Titles.Contains("From the laptop") && copy.Titles.Contains("From the copy"),
                            $"{here} more on the laptop, {there} on the copy: {string.Join(", ", laptop.Titles)} and {string.Join(", ", copy.Titles)}");
                    }
                    Assert.Contains(new[] { laptop, copy }, pc => pc.Loop.Status!.Stopped == SyncStop.Twin || pc.Loop.Status.Question != null);
                }
        }

        [Fact]
        public void ABigCalendarIsQuickOnceItIsInSync()
        {
            using var them = new SyncedCalendars();
            int many = int.TryParse(Environment.GetEnvironmentVariable("KILLENDAR_SYNC_MANY"), out int n) ? n : 300;
            var time = System.Diagnostics.Stopwatch.StartNew(); var said = new List<string>();
            SyncedCalendars.Pc? pc = null, laptop = null;
            void Took(string what)
            {
                var held = new[] { pc, laptop }.Where(p => p != null).SelectMany(p => p!.Held).OrderByDescending(h => h).ToList(); pc?.Held.Clear(); laptop?.Held.Clear();
                said.Add(what + " " + time.ElapsedMilliseconds + " ms" + (held.Count == 0 ? "" : ", " + held.Count + " steps, the longest " + string.Join(" ", held.Take(4).Select(h => Math.Round(h.TotalMilliseconds)))));
                time.Restart();
            }
            pc = them.Add(s => { s.ImportEvents(Enumerable.Range(0, many).Select(i => { var e = In(i % 3 == 0 ? "Red" : "Blue, Work", "a" + i); e.Start = Monday.AddHours(i); e.End = Monday.AddHours(i + 1); return e; }).ToList()); });
            Took("import"); pc.Sync(); Took("first sync"); pc.Sync(); Took("nothing to do");
            pc.Store.Update(Renamed(pc, "a5", "b")); Took("edit"); pc.Sync(); Took("one change");
            pc.Store.RenameCategory("Blue", "Green2"); Took("rename"); pc.Sync(); Took("renamed category");
            pc.In(() => pc.App.NotReported()); Took("count");
            laptop = them.Add(); Took("begin"); laptop.Sync(); Took("the other one gets everything"); laptop.Sync(); Took("nothing to do there");
            pc.Restart(); Took("restart"); pc.Sync(); Took("first pass after it");
            them.Sync();
            Assert.Equal(many, laptop.Store.Events.Count);
            output.WriteLine(string.Join("\n", said));
        }
        private static CalendarEvent Renamed(SyncedCalendars.Pc pc, string title, string to) { var e = pc.Find(title); e.Title = to; return e; }

        // ---- time zones ----

        [Fact]
        public void ASeriesFromAnotherPlaceKeepsItsClock()
        {
            using var them = new SyncedCalendars();
            var (pc, laptop) = them.Two(s =>
            {
                s.Add(Standup);
                s.DeleteOccurrence(s.GetOnDay(new DateTime(2026, 1, 12)).Single());
                var one = s.GetOnDay(new DateTime(2026, 1, 19)).Single().Clone(); one.Title = "Moved"; s.SaveOccurrence(one);
            });
            var series = pc.States("event").Single(s => s.Shown("of") == null);
            InTokyo(pc);
            them.Sync();

            foreach (var pc2 in new[] { pc, laptop })
                Assert.Equal(["01-05 00 Standup", "01-19 00 Moved", "01-26 00 Standup", "02-02 00 Standup"], pc2.Store.GetInRange(new DateTime(2026, 1, 1), new DateTime(2026, 3, 1))
                    .Select(e => e.Start.ToUniversalTime().ToString("MM-dd HH", System.Globalization.CultureInfo.InvariantCulture) + " " + e.Title).OrderBy(t => t, StringComparer.Ordinal));

            // Another title here doesn't touch the clock.
            var master = laptop.Store.Events.Single(e => e.IsSeries).Clone(); master.Title = "Daily"; laptop.Store.UpdateSeries(master);
            laptop.Store.DeleteOccurrence(laptop.Store.GetInRange(new DateTime(2026, 1, 24), new DateTime(2026, 1, 28)).Single());
            them.Sync();
            Assert.Equal(3, pc.Store.GetInRange(new DateTime(2026, 1, 1), new DateTime(2026, 3, 1)).Count);
            Assert.Contains("own:Asia/Tokyo", pc.TextOf(series.Name, "time"));
        }

        [Fact]
        public void AComputerThatTravelsChangesNothing()
        {
            using var them = new SyncedCalendars();
            var (pc, laptop) = them.Two(s =>
            {
                s.Add(Standup);
                s.DeleteOccurrence(s.GetOnDay(new DateTime(2026, 1, 12)).Single());
                var one = s.GetOnDay(new DateTime(2026, 1, 19)).Single().Clone(); one.Title = "Moved"; s.SaveOccurrence(one);
            });
            InTokyo(pc);
            them.Sync();
            string before = pc.All; var states = pc.States("event").Select(s => SyncBytes.ToHex(s.ToBytes())).OrderBy(s => s, StringComparer.Ordinal).ToArray();

            // The laptop's file as it was in Tokyo, where these were on its own clock. Then the laptop came here.
            laptop.Sql("UPDATE events SET repeat_time_basis = 0, repeat_zone_id = '', repeat_anchor = '', occurrence_zone_id = '', occurrence_basis = CASE WHEN series_id = '' THEN 0 ELSE $p1 END; UPDATE meta SET value = $p0 WHERE key = 'clock_zone'",
                "Asia/Tokyo", ((int)OccurrenceTimeBasis.Floating).ToString(System.Globalization.CultureInfo.InvariantCulture));
            laptop.Restart();
            them.Sync();

            Assert.Equal(before, laptop.All);
            Assert.Equal(states, laptop.States("event").Select(s => SyncBytes.ToHex(s.ToBytes())).OrderBy(s => s, StringComparer.Ordinal));
        }

        [Fact]
        public void AChangedDateOfASeriesFromAnotherPlaceIsOnItsClock()
        {
            using var them = new SyncedCalendars();
            var (pc, laptop) = them.Two(s => s.ImportEvents(IcsService.ParseText("BEGIN:VCALENDAR\r\nBEGIN:VEVENT\r\nUID:train\r\nSUMMARY:Train\r\nDTSTART;TZID=Asia/Tokyo:20260105T120000\r\nDURATION:PT1H\r\nRRULE:FREQ=WEEKLY;COUNT=3\r\nEND:VEVENT\r\nEND:VCALENDAR\r\n").Events));
            var second = pc.Store.GetInRange(new DateTime(2026, 1, 10), new DateTime(2026, 1, 15)).Single().Clone(); second.Location = "Platform 2";
            pc.Store.SaveOccurrence(second);
            them.Sync();

            var here = pc.Store.Events.Single(e => e.IsOverride); var there = laptop.Store.Events.Single(e => e.IsOverride);
            Assert.Equal(RecurrenceTimeBasis.SourceZone, here.RepeatTimeBasis);
            Assert.Equal((here.RepeatTimeBasis, here.RepeatZoneId, here.RepeatAnchor, here.OccurrenceStart, here.OccurrenceAnchor, here.OccurrenceBasis, here.OccurrenceZoneId),
                (there.RepeatTimeBasis, there.RepeatZoneId, there.RepeatAnchor, there.OccurrenceStart, there.OccurrenceAnchor, there.OccurrenceBasis, there.OccurrenceZoneId));
        }

        [Fact]
        public void ADayThatWasLeftOutOnThisCalendarIsTheRightOneOnTheSeriesClock()
        {
            using var them = new SyncedCalendars();
            // Mondays at 9:00 on Kiritimati, which is Sunday nearly everywhere else. The day that's left out is the one on this computer's calendar.
            var start = new DateTime(2026, 1, 4, 19, 0, 0, DateTimeKind.Utc).ToLocalTime();
            var (pc, laptop) = them.Two(s => s.Add(new CalendarEvent { Title = "Far", Start = start, End = start.AddHours(1), Repeat = RepeatFreq.Weekly, RepeatDays = [DayOfWeek.Monday], RepeatCount = 3,
                RepeatTimeBasis = RecurrenceTimeBasis.SourceZone, RepeatZoneId = "Pacific/Kiritimati", RepeatAnchor = new DateTime(2026, 1, 5, 9, 0, 0), SkipDates = [start.AddDays(7).Date] }));

            foreach (var one in new[] { pc, laptop })
            {
                Assert.Equal([start, start.AddDays(14)], one.Store.GetInRange(new DateTime(2026, 1, 1), new DateTime(2026, 3, 1)).Select(e => e.Start).OrderBy(d => d));
                // It's a moment now, because the next computer may have another day then.
                Assert.Empty(one.Find("Far").SkipDates);
                Assert.Equal(new DateTime(2026, 1, 12, 9, 0, 0), Assert.Single(one.Find("Far").SkipOccurrences));
            }
            Assert.Equal("1", pc.TextOf(Assert.Single(pc.States("event")).Name, "skip:2026-01-12"));
        }

        // ---- helpers ----

        /// <summary>As if the series and its changed date had been made in Tokyo, Mondays at 9:00 there, whatever clock this test runs on.</summary>
        private static void InTokyo(SyncedCalendars.Pc pc)
        {
            foreach (var state in pc.States("event").OrderBy(s => s.Shown("of") == null ? 0 : 1))
            {
                string day = state.Shown("of") == null ? "2026-01-05" : "2026-01-19";
                pc.Say(state.Name, "time", t => string.Join("\n", t.Split('\n').Select(l => l.StartsWith("clock=", StringComparison.Ordinal) ? "clock=own:Asia/Tokyo"
                    : l.StartsWith("start=", StringComparison.Ordinal) ? "start=" + day + "T00:00:00.0000000Z" : l.StartsWith("end=", StringComparison.Ordinal) ? "end=" + day + "T00:30:00.0000000Z" : l)));
            }
        }

        private static void Change(SyncedCalendars.Pc pc, DateTime day, Action<CalendarEvent> how, string? title = null)
        {
            var one = pc.Store.GetOnDay(day).Single(e => title == null || e.Title == title).Clone();
            if (!one.IsOccurrence && !one.IsOverride) { how(one); pc.Store.Update(one); return; }
            how(one);
            pc.Store.SaveOccurrence(one);
            Assert.Null(pc.Store.LoadError);
        }
    }
}
