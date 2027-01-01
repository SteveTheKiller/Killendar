using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using KillerFamily.Sync;
using Killendar.Models;
using Killendar.Services;
using Xunit;

namespace Killendar.Tests
{
    /// <summary>
    /// A phone whose calendar is locked, and a computer where somebody goes on. The phone hears when something is and reminds of
    /// that, without knowing what it is. SyncedCalendarRandomTests does the same with whatever comes to mind.
    /// </summary>
    [Collection("Calendar settings")]
    public sealed class LockedCalendarTests : IDisposable
    {
        private static readonly DateTime Monday = new(2026, 1, 12, 9, 0, 0), Now = new(2026, 1, 12, 8, 0, 0);
        private readonly SyncedCalendars _them = new(server: true);
        public void Dispose() => _them.Dispose();

        private static CalendarEvent At(string title, DateTime start, int? reminder = 15) => new() { Title = title, Start = start, End = start.AddHours(1), ReminderMinutes = reminder };
        private static CalendarEvent Weekly(string title, DateTime start, int? reminder = 15) => new() { Title = title, Start = start, End = start.AddHours(1), ReminderMinutes = reminder, Repeat = RepeatFreq.Weekly, RepeatDays = [start.DayOfWeek] };

        private static List<string> Said(IEnumerable<(DueReminder Reminder, bool Snoozed)> planned) => [.. planned.Take(8).Select(p => p.Reminder.Fire.ToString("MM-dd HH:mm") + (p.Snoozed ? " again" : ""))];
        private static List<string> Locked(SyncTimes page, params EventStore.GivenAnswer[] answers) => Said(EventStore.PlannedWhileLocked(page, answers, Now, TimeSpan.FromDays(60)));
        private static List<string> Open(SyncedCalendars.Pc pc) => Said(pc.Store.PlannedReminders(Now, TimeSpan.FromDays(60)));

        private static void Change(SyncedCalendars.Pc pc, string title, Action<CalendarEvent> how) { var one = pc.Find(title); how(one); pc.Store.Update(one); }
        private static CalendarEvent On(SyncedCalendars.Pc pc, DateTime day) => pc.Store.GetInRange(day, day.AddDays(1)).Single(e => e.IsOccurrence || e.IsSeries).Clone();

        [Fact]
        public void ItHearsThatSomethingWasMovedMadeAndDeleted()
        {
            var (pc, phone) = _them.Two(s => { s.Add(At("Dentist", Monday)); s.Add(At("Lunch", Monday.AddHours(3))); s.Add(At("without one", Monday.AddHours(4), null)); });
            phone.Lock(Now);
            Assert.Equal(["01-12 08:45", "01-12 11:45"], Locked(phone.Look()));

            Change(pc, "Dentist", e => { e.Start = e.Start.AddDays(1); e.End = e.End.AddDays(1); }); pc.Store.Delete(pc.Find("Lunch").Id); pc.Store.Add(At("Dinner", Monday.AddHours(10))); pc.Store.Add(At("still without", Monday.AddHours(11), null));
            pc.Sync();
            var page = phone.Look();
            Assert.Equal(["01-12 18:45", "01-13 08:45"], Locked(page));
            Assert.Equal(3, page.News.Count);
            phone.Planned(page, Now); Assert.Empty(phone.Look().News); Assert.Equal(["01-12 18:45", "01-13 08:45"], Said(phone.Reminders.OrderBy(p => p.Reminder.Fire)));
            phone.Restart(); phone.Sync(); Assert.Equal(["01-12 18:45", "01-13 08:45"], Open(phone));
        }

        /// <summary>
        /// Somebody unlocks it on a train. The calendar still says what it said before, and what the locked phone has heard goes on
        /// counting, beside whatever is done now.
        /// </summary>
        [Fact]
        public void UnlockedWithoutAConnectionItStillKnowsWhatItHasHeard()
        {
            var (pc, phone) = _them.Two(s => { s.Add(At("Dentist", Monday)); s.Add(At("Lunch", Monday.AddHours(3))); s.Add(At("Dinner", Monday.AddHours(10))); });
            phone.Lock(Now); Change(pc, "Dentist", e => { e.Start = e.Start.AddDays(1); e.End = e.End.AddDays(1); }); pc.Store.Delete(pc.Find("Dinner").Id); pc.Sync(); phone.Planned(phone.Look(), Now);

            _them.Unreachable = true; phone.Restart(); phone.Sync(); Assert.Equal(["01-12 08:45", "01-12 11:45", "01-12 18:45"], Open(phone));
            string[] all = ["01-12 11:45", "01-13 08:45"]; phone.Plan(Now); Assert.Equal(all, Said(phone.Reminders.OrderBy(p => p.Reminder.Fire)));
            Change(phone, "Lunch", e => { e.Start = e.Start.AddHours(1); e.End = e.End.AddHours(1); }); all[0] = "01-12 12:45"; phone.Lock(Now); Assert.Equal(all, Said(phone.Reminders.OrderBy(p => p.Reminder.Fire)));
            _them.Unreachable = false; phone.Planned(phone.Look(), Now); Assert.Equal(all, Said(phone.Reminders.OrderBy(p => p.Reminder.Fire)));
            phone.Restart(); phone.Sync(); Assert.Equal(all, Open(phone));
        }

        [Fact]
        public void ASkippedDateOfASeriesNeverRings()
        {
            var (pc, phone) = _them.Two(s => { var e = Weekly("Standup", Monday.AddDays(-7 * 101)); e.SkipDates = [.. Enumerable.Range(0, 104).Where(i => i != 101).Select(i => Monday.AddDays(7 * (i - 101)).Date)]; s.Add(e); });
            phone.Lock(Now); Assert.Equal(["01-12 08:45", "02-02 08:45", "02-09 08:45"], Locked(phone.Look()).Take(3));
            pc.Store.DeleteOccurrence(On(pc, Monday.AddDays(21).Date)); pc.Sync();
            var page = phone.Look(); Assert.Equal(["01-12 08:45", "02-09 08:45", "02-16 08:45"], Locked(page).Take(3));
            Assert.Single(page.News);
        }

        /// <summary>The date is an item of its own, and which series it belongs to is part of when it is.</summary>
        [Fact]
        public void AMovedDateOfASeriesRingsOnce()
        {
            var (pc, phone) = _them.Two(s => s.Add(Weekly("Standup", Monday))); phone.Lock(Now);
            var date = On(pc, Monday.AddDays(7).Date); date.Start = date.Start.AddHours(5); date.End = date.End.AddHours(5); pc.Store.SaveOccurrence(date); pc.Sync();
            var page = phone.Look(); Assert.Equal(["01-12 08:45", "01-19 13:45", "01-26 08:45"], Locked(page).Take(3)); phone.Planned(page, Now); Assert.Equal(["01-12 08:45", "01-19 13:45", "01-26 08:45"], Said(phone.Reminders.OrderBy(p => p.Reminder.Fire)).Take(3));
            // And then the whole series goes to another hour.
            var series = On(pc, Monday.Date); series.Start = series.Start.AddHours(1); series.End = series.End.AddHours(1); pc.Store.UpdateSeries(series); pc.Sync();
            page = phone.Look(); phone.Restart(); phone.Sync(); Assert.Equal(Open(phone), Locked(page)); Assert.Equal("01-12 09:45", Open(phone)[0]);
        }

        /// <summary>Nothing says anymore which series a deleted item belonged to, and the series itself didn't change.</summary>
        [Fact]
        public void ADateThatIsLikeTheOthersAgainRingsLikeThem()
        {
            var (pc, phone) = _them.Two(s => { s.Add(Weekly("Standup", Monday)); s.Add(At("Dentist", Monday.AddDays(1))); });
            var date = On(pc, Monday.AddDays(7).Date); date.Start = date.Start.AddHours(5); date.End = date.End.AddHours(5); pc.Store.SaveOccurrence(date); pc.Sync(); phone.Sync();
            phone.Lock(Now); Assert.Equal(["01-12 08:45", "01-13 08:45", "01-19 13:45", "01-26 08:45"], Said(phone.Reminders).Take(4));
            Assert.True(pc.Store.Undo()); pc.Sync(); phone.Planned(phone.Look(), Now);
            Assert.Equal(["01-12 08:45", "01-13 08:45", "01-19 08:45", "01-26 08:45"], Said(phone.Reminders.OrderBy(p => p.Reminder.Fire)).Take(4));
            phone.Restart(); phone.Sync(); Assert.Equal(Open(phone), Said(phone.Reminders.OrderBy(p => p.Reminder.Fire)));
        }

        [Fact]
        public void ADateWithoutAReminderStaysQuiet()
        {
            var (pc, phone) = _them.Two(s => s.Add(Weekly("Standup", Monday))); var date = On(pc, Monday.AddDays(7).Date); date.ReminderMinutes = null; pc.Store.SaveOccurrence(date); pc.Sync(); phone.Sync();
            phone.Lock(Now); Assert.Equal(["01-12 08:45", "01-26 08:45"], Locked(phone.Look()).Take(2));
            pc.Store.DeleteOccurrence(On(pc, Monday.AddDays(14).Date)); pc.Sync(); Assert.Equal(["01-12 08:45", "02-02 08:45"], Locked(phone.Look()).Take(2));
            // And one that this phone has never heard of.
            date = On(pc, Monday.AddDays(21).Date); date.ReminderMinutes = null; pc.Store.SaveOccurrence(date); pc.Sync(); Assert.Equal(["01-12 08:45", "02-09 08:45"], Locked(phone.Look()).Take(2));
        }

        /// <summary>One that nobody has answered rings for another day, one that was snoozed rings again, and one that was answered never does, whatever arrives about it.</summary>
        [Fact]
        public void WhatIsOverCanStillRing()
        {
            var (pc, phone) = _them.Two(s => { s.Add(At("Missed", Monday.AddHours(-4))); s.Add(At("Snoozed", Monday.AddHours(-10))); s.Add(At("Answered", Monday.AddHours(-2))); });
            phone.Store.SnoozeReminder(phone.Store.DueReminders(Monday.AddHours(-10)).Single(), Monday); phone.Store.DismissReminder(phone.Store.DueReminders(Now).Single(d => d.Title == "Answered")); phone.Sync(); pc.Sync();
            string[] all = ["01-12 04:45", "01-12 09:00 again"]; Assert.Equal(all, Open(phone)); phone.Lock(Now); Assert.Equal(all, Locked(phone.Look()));
            foreach (string title in new[] { "Missed", "Snoozed", "Answered" }) Change(pc, title, e => e.End = e.End.AddMinutes(5)); pc.Sync();
            var page = phone.Look(); Assert.Equal(3, page.News.Count); phone.Planned(page, Now); Assert.Equal(all, Said(phone.Reminders.OrderBy(p => p.Reminder.Fire))); phone.Restart(); phone.Sync(); Assert.Equal(all, Open(phone));
        }

        [Fact]
        public void WhatSomebodyReadsElsewhereIsRead()
        {
            var (pc, phone) = _them.Two(s => { s.Add(At("Dentist", Monday)); s.Add(At("Lunch", Monday.AddHours(3))); s.Add(Weekly("Standup", Monday.AddHours(1))); }); phone.Lock(Now);
            var at = Monday.AddHours(2.9); foreach (var due in pc.Store.DueReminders(at)) if (due.Title == "Lunch") pc.Store.SnoozeReminder(due, Monday.AddHours(3.5)); else pc.Store.DismissReminder(due);
            pc.Sync(); var page = phone.Look();
            Assert.Equal(["01-12 12:30 again", "01-19 09:45", "01-26 09:45"], Locked(page).Take(3));
            phone.Restart(); phone.Sync(); Assert.Equal(Open(phone), Locked(page));
        }

        [Fact]
        public void WhatThePhoneHasNotSentYetStays()
        {
            var (pc, phone) = _them.Two(s => { s.Add(At("Dentist", Monday)); s.Add(At("Lunch", Monday.AddHours(3))); s.Add(Weekly("Standup", Monday.AddHours(1))); });
            _them.Unreachable = true; Change(phone, "Dentist", e => { e.Start = e.Start.AddDays(2); e.End = e.End.AddDays(2); }); phone.Sync(); _them.Unreachable = false;
            phone.Store.Add(At("Surprise", Monday.AddHours(5))); phone.Store.Delete(phone.Find("Lunch").Id); phone.Store.DismissReminder(phone.Store.DueReminders(Monday.AddHours(1)).Single(d => d.Title == "Standup"));   // sync hasn't seen these
            string[] all = ["01-12 13:45", "01-14 08:45", "01-19 09:45"]; Assert.Equal(all, Open(phone).Take(3)); phone.Lock(Now);
            Change(pc, "Dentist", e => e.Title = "Dr. Jones"); pc.Sync(); var page = phone.Look();
            Assert.Equal(all, Locked(page).Take(3));
            phone.Restart(); phone.Sync(); Assert.Equal(all, Open(phone).Take(3)); Assert.Contains("Dr. Jones", phone.Titles);
        }

        /// <summary>
        /// Several changes wait when the phone is locked, and the PC has changed the last of them too. Every step counts one more, also
        /// a category, which has no time, so the phone's own time is the later one here. It has to ring at the one that counts in the end.
        /// </summary>
        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void TheLastOfSeveralWaitingChangesRingsAtTheTimeThatCounts(bool categories)
        {
            string[] titles = ["Breakfast", "Dentist", "Lunch", "Tea", "Dinner"];
            var (pc, phone) = _them.Two(s => { for (int i = 0; i < titles.Length; i++) s.Add(At(titles[i], Monday.AddHours(2 * i))); });
            static void Later(SyncedCalendars.Pc on, int hours, params string[] which) { foreach (string title in which) Change(on, title, e => { e.Start = e.Start.AddHours(hours); e.End = e.End.AddHours(hours); }); }
            if (categories) { phone.Store.AddCategory("Doctors", "#FF010203"); phone.Store.AddCategory("Friends", "#FF040506"); Later(phone, 24, "Dinner"); }
            else Later(phone, 24, "Breakfast", "Dentist", "Dinner");
            phone.Lock(Now);
            Later(pc, 72, "Tea", "Dinner"); pc.Sync();

            var page = phone.Look(); phone.Restart(); phone.Sync();
            // The time that didn't count is in a copy, which the phone itself makes only now.
            var open = Said(phone.Store.PlannedReminders(Now, TimeSpan.FromDays(60)).Where(p => titles.Contains(p.Reminder.Title)));
            Assert.Contains("01-13 16:45", open);   // the phone's: its third step, and only the PC's second
            Assert.Equal(open, Locked(page));
        }

        /// <summary>Somebody has answered on the locked phone. The calendar takes that in after the password, and until then the plan has to know it.</summary>
        [Fact]
        public void AnAnswerOnTheLockedPhoneCounts()
        {
            var (_, phone) = _them.Two(s => { s.Add(At("Dentist", Monday)); s.Add(Weekly("Standup", Monday.AddHours(1))); s.Add(new CalendarEvent { Title = "Fair", AllDay = true, Start = Monday.Date.AddDays(1), End = Monday.Date.AddDays(2), ReminderMinutes = 0 }); });
            Guid Of(string title) => phone.Find(title).Id; Guid dentist = Of("Dentist"), standup = Of("Standup"), fair = Of("Fair"); phone.Lock(Now); var page = phone.Look();
            Assert.Equal(["01-12 08:45", "01-12 09:00", "01-12 09:45", "01-19 09:45"], Locked(page).Take(4));
            Assert.Equal(["01-12 09:20 again", "01-19 09:45", "01-26 09:45"], Locked(page, new(dentist, Monday.ToUniversalTime(), false, Monday.AddMinutes(20).ToUniversalTime()),
                new(standup, Monday.AddHours(1).ToUniversalTime(), false, null), new(fair, Monday.Date.AddDays(1), true, null), new(Guid.NewGuid(), Monday, false, null)).Take(3));
        }

        [Fact]
        public void OnePastAppointmentIsNotKeptAndComesBackWhenItIsMoved()
        {
            var (pc, phone) = _them.Two(s => { s.Add(At("Dentist", Monday.AddDays(-3))); s.Add(At("Lunch", Monday.AddHours(3))); }); phone.Lock(Now);
            Assert.Single(phone.Look().All); Change(pc, "Dentist", e => { e.Start = Monday; e.End = Monday.AddHours(1); }); pc.Sync();
            Assert.Equal(["01-12 08:45", "01-12 11:45"], Locked(phone.Look()));
        }

        /// <summary>An appointment that's on another place's clock, or a series from there, has its times in a few more fields.</summary>
        [Fact]
        public void OneFromAnotherTimeZoneRingsAtTheSameMoment()
        {
            var (pc, phone) = _them.Two(); phone.Lock(Now);
            var one = Weekly("Call with Tokyo", Monday.AddHours(6)); one.RepeatTimeBasis = RecurrenceTimeBasis.SourceZone; one.RepeatZoneId = "Asia/Tokyo"; one.RepeatAnchor = TimeZoneInfo.ConvertTime(one.Start, TimeZones.Find("Asia/Tokyo")!); one.RepeatDays = [one.RepeatAnchor.Value.DayOfWeek];
            pc.Store.Add(one); pc.Sync(); var page = phone.Look(); Assert.Equal("01-12 14:45", Locked(page)[0]);
            phone.Restart(); phone.Sync(); Assert.Equal(Open(phone), Locked(page));
        }

        [Fact]
        public void NothingOutsideTheCalendarSaysWhatItIsAbout()
        {
            var (pc, phone) = _them.Two(s =>
            {
                s.AddCategory("Doctors", "#FF010203"); var one = At("Dentist", Monday); one.Location = "Main Street 5"; one.Description = "Bring the card"; one.Attendees = ["ann@example.com"]; one.Categories = "Doctors"; one.ExternalUid = "4711@invites"; s.Add(one);
                s.Add(Weekly("Standup", Monday)); Assert.Null(s.SaveTemplate(At("Pattern", Monday)));
            });
            var date = On(phone, Monday.AddDays(7).Date); date.Title = "Party"; phone.Store.SaveOccurrence(date); phone.Sync();
            var keys = phone.In(() => SyncLoop.KeysOf(phone.App)!); var ids = phone.In(() => ((ISyncStore)phone.App).All().Where(e => e.Name.Kind == EventStore.Syncing.Category).Select(e => e.Name.Id).ToList());
            phone.Lock(Now); var made = At("Lunch with Bob", Monday.AddHours(3)); pc.Store.Add(made); pc.Sync(); phone.Planned(phone.Look(), Now);
            byte[] page = phone.Outside.Single(b => b.Length > 500); string says = Encoding.UTF8.GetString(page);
            Assert.Contains("start=2026-01-", says);
            foreach (string word in new[] { "Dentist", "Main", "Bring", "ann@", "Doctors", "4711", "Standup", "Pattern", "Party", "Lunch", "Bob", "title", "people", "cat:", "Steve-PC", "Pixel", ".kcal" }) Assert.DoesNotContain(word, says);
            Assert.NotEmpty(ids); foreach (var id in ids) Assert.DoesNotContain(id.ToString(), says);
            foreach (byte[] secret in keys.All.Values.Concat(ids.Select(i => i.ToBytes())).Concat([keys.NumberOf(new ItemName("event", SyncId.Parse(made.Id.ToString("N"))))])) Assert.False(Has(page, secret));
        }
        private static bool Has(byte[] all, byte[] part) { for (int i = 0; i + part.Length <= all.Length; i++) if (all.Skip(i).Take(part.Length).SequenceEqual(part)) return true; return false; }

        /// <summary>It's written with every plan for the reminders, so it must not change anything or make the others hear of something.</summary>
        [Fact]
        public void WritingItLeavesTheCalendarAsItIs()
        {
            var (pc, phone) = _them.Two(s => { s.Add(At("Dentist", Monday)); s.Add(Weekly("Standup", Monday)); });
            phone.Store.Add(At("Lunch", Monday)); int told = 0; phone.Store.Changed += () => told++; int left = phone.In(() => phone.App.NotReported()); byte[] before = Bytes(phone.File);
            for (int i = 0; i < 3; i++) Assert.True(phone.App.AtOnce(() => Assert.NotNull(SyncTimes.Of(phone.App))));
            Assert.Equal((0, 1, 1), (told, left, phone.In(() => phone.App.NotReported()))); Assert.Equal(before, Bytes(phone.File));
            phone.Lock(Now); Assert.False(phone.App.AtOnce(() => Assert.Fail("it's closed")));
            phone.Restart(); phone.Sync(); pc.Sync(); Assert.Contains("Lunch", pc.Titles);
            static byte[] Bytes(string path) { using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete); var all = new byte[file.Length]; for (int at = 0; at < all.Length;) at += file.Read(all, at, all.Length - at); return all; }
        }

        /// <summary>While the file has more than the calendar shows, it would look as if somebody had deleted all of that.</summary>
        [Fact]
        public void ItWaitsForAnImport()
        {
            var (_, phone) = _them.Two(s => s.Add(At("Dentist", Monday))); bool Asked() => phone.App.AtOnce(() => { });
            var plan = phone.Store.PlanImport([At("Imported", Monday.AddHours(2))]); int rows = 0; phone.Store.WriteImport(plan, default, () => { rows++; Assert.False(Asked()); }); Assert.Equal((1, false), (rows, Asked()));
            phone.Store.PublishImport(plan); phone.Lock(Now); Assert.Equal(["01-12 08:45", "01-12 10:45"], Locked(phone.Look()));
        }
    }
}
