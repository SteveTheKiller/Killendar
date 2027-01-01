using System.Text;
using KillerFamily.Sync;
using Killendar.Models;
using Killendar.Services;
using Xunit;

namespace Killendar.Screens.Tests
{
    /// <summary>
    /// The phone's Killendar has a password and is locked, and somebody goes on at the PC. The phone still reminds at the right
    /// time. It never says of what, and nothing outside of the Killendar knows that either.
    /// </summary>
    public sealed class LockedPhoneTests
    {
        private static readonly TimeSpan Most = TimeSpan.FromSeconds(20);
        private static readonly DateTime Today = new(2026, 12, 13, 12, 0, 0, DateTimeKind.Utc);

        private static Task Look(Phone phone) => Checks.Run(phone.Host, Most, () => phone.Now);
        private static DateTime At(int day, int hour = 9, int minute = 0) => new DateTime(2026, 12, day, hour, minute, 0, DateTimeKind.Local).ToUniversalTime();
        /// <summary>Half an hour before an appointment at nine.</summary>
        private static DateTime Rings(int day) => At(day, 8, 30);
        private static List<DateTime> Coming => ReminderBook.Coming(Today);

        private static CalendarEvent Remind(EventStore store, string title, int day = 20)
        {
            var one = Phone.At(day, 9, title);
            one.ReminderMinutes = 30;
            store.Add(one);
            return one;
        }

        private static CalendarEvent Of(EventStore store, string title) => store.Events.Single(e => e.Title == title);
        private static void Move(SecondDevice second, string title, int days) => second.Change(Of(second.Store, title).Id, e => (e.Start, e.End) = (e.Start.AddDays(days), e.End.AddDays(days)));

        /// <summary>What lies in the phone's vault about when things are.</summary>
        private static byte[][] Pages(SecondDevice second) => [.. second.Vault.Values.Where(SaysWhen)];
        internal static bool SaysWhen(byte[] secret) => Has(secret, "start=2026-12-");
        private static bool Has(byte[] all, string text) => all.AsSpan().IndexOf(Encoding.UTF8.GetBytes(text)) >= 0;

        /// <summary>The two are in sync over the server, and the PC has made something with a reminder.</summary>
        private static Task Synced(Func<Phone, SecondDevice, Task> test) => SyncPageTests.Run(async (phone, second) =>
        {
            await SyncPageTests.Unlock(phone);
            await SyncPageTests.Together(phone, second);
            Remind(second.Store, "Dress rehearsal");
            await phone.Until(() => Coming.SequenceEqual([Rings(20)]) && CheckBook.IsWanted);
            await test(phone, second);
        }, SyncPageTests.Locked, server: true);

        private static void Away(Phone phone, bool closed) { if (closed) phone.Gone(); else phone.App.Lock(); }

        private static async Task ComeBack(Phone phone, bool closed)
        {
            if (closed) phone.Back();
            await SyncPageTests.Unlock(phone);
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public Task ItHearsWhatThePcHasMovedMadeAndDeleted(bool closed) => Synced(async (phone, second) =>
        {
            Remind(second.Store, "Tax office", 23);
            await phone.Until(() => Coming.Contains(Rings(23)));
            Away(phone, closed);
            Move(second, "Dress rehearsal", 1);
            Remind(second.Store, "Concert", 22);
            second.Store.Delete(Of(second.Store, "Tax office").Id);
            await second.Sends();
            Assert.Equal([Rings(20), Rings(23)], Coming);
            await Look(phone);
            Assert.Equal([Rings(21), Rings(22)], Coming);
            var due = Assert.Single(ReminderBook.Due(Rings(22)), d => d.Fire == Rings(22));
            Assert.Equal(("Reminder", "12-22 9:00 AM - 10:00 AM", ""), (due.Title, due.Text, due.Place));

            // Neither the plan nor the vault says what any of it is about.
            Assert.Single(Pages(second));
            string folder = Path.GetDirectoryName(Settings.FilePath)!;
            foreach (string title in new[] { "Dentist", "rehearsal", "Concert", "Tax office" })
            {
                Assert.DoesNotContain(second.Vault.Values, v => Has(v, title));
                Assert.DoesNotContain(Directory.GetFiles(folder), f => Has(File.ReadAllBytes(f), title));
            }

            await Look(phone);
            Assert.Equal([Rings(21), Rings(22)], Coming);
            await ComeBack(phone, closed);
            await phone.Until(() => phone.App.Store.Events.Any(e => e.Title == "Concert"));
            phone.Settle();
            Assert.Equal([Rings(21), Rings(22)], Coming);
        });

        /// <summary>The reminder rings while the phone is locked, and somebody answers it there. The calendar hears of that after the password.</summary>
        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public Task AnAnswerCountsWhateverArrives(bool closed) => Synced(async (phone, second) =>
        {
            Away(phone, closed);
            string key = Assert.Single(ReminderBook.Due(Rings(20))).Key;
            ReminderBook.MarkShown([key]);
            second.Change(Of(second.Store, "Dress rehearsal").Id, e => e.End = e.End.AddHours(1));
            await second.Sends();
            await Look(phone);
            var due = Assert.Single(ReminderBook.Due(Rings(20)));
            Assert.Equal((key, true, At(20, 11)), (due.Key, due.Shown, due.EndUtc));   // it makes no sound again

            ReminderBook.Dismiss(key);
            second.Change(Of(second.Store, "Dress rehearsal").Id, e => e.End = e.End.AddHours(1));
            await second.Sends();
            await Look(phone);
            Assert.Empty(ReminderBook.Due(Rings(20)));
            await ComeBack(phone, closed);
            await phone.Until(() => second.Store.PlannedReminders(new DateTime(2026, 12, 13), TimeSpan.FromDays(30)).Count == 0);
            Assert.Empty(Coming);
        });

        /// <summary>
        /// Somebody has cut a series here, and a changed date of it comes back because the PC has changed that too. The locked phone knows
        /// it only by the number of its item, and the calendar's row for it can have another one.
        /// </summary>
        [Fact]
        public Task AnAnswerFindsTheRowByItsItem() => Synced(async (phone, second) =>
        {
            var series = Phone.At(21, 14, "Rehearsal");
            (series.ReminderMinutes, series.Repeat, series.RepeatDays) = (30, RepeatFreq.Weekly, [series.Start.DayOfWeek]);
            second.Store.Add(series);
            await phone.Until(() => phone.App.Store.Events.Any(e => e.Title == "Rehearsal"));
            var day = new DateTime(2026, 12, 28);
            var date = phone.App.Store.GetInRange(day, day.AddDays(1)).Single(e => e.Title == "Rehearsal").Clone();
            (date.Start, date.End) = (day.AddHours(10), day.AddHours(11));
            phone.App.Store.SaveOccurrence(date);
            await phone.Until(() => Coming.Contains(At(28, 9, 30)) && second.Store.Events.Any(e => e.Start == date.Start));
            var theirs = second.Store.Events.Single(e => e.Start == date.Start).Id;   // it came from the phone, so there it has its item's number
            Assert.Null(phone.App.Store.GetById(theirs));

            var one = ReminderBook.Due(At(28, 9, 30)).Single(d => d.Fire == At(28, 9, 30)) with { Id = theirs };
            ReminderBook.Plan([one], ReminderBook.Words);
            ReminderBook.Dismiss(one.Key);
            phone.App.PlanReminders();
            phone.Settle();
            Assert.DoesNotContain(At(28, 9, 30), Coming);
        });

        /// <summary>The calendar can't show yet what the locked phone has heard. The plan mustn't go back to what it says.</summary>
        [Fact]
        public Task UnlockedWithoutAConnection() => Synced(async (phone, second) =>
        {
            Remind(second.Store, "Concert", 22);
            await phone.Until(() => Coming.Contains(Rings(22)));
            phone.App.Lock();
            Move(second, "Dress rehearsal", 1);
            await second.Sends();
            await Look(phone);
            ReminderBook.MarkShown([Assert.Single(ReminderBook.Due(Rings(21))).Key]);

            second.Server!.Unreachable = true;
            await SyncPageTests.Unlock(phone);
            phone.App.PlanReminders();
            phone.Settle();
            Assert.Equal(At(20), Of(phone.App.Store, "Dress rehearsal").Start.ToUniversalTime());
            Assert.Equal([Rings(21), Rings(22)], Coming);
            Assert.True(Assert.Single(ReminderBook.Due(Rings(21))).Shown);

            // What somebody does now counts beside it, and so it stays after locking and in the calendar later.
            phone.App.Store.Delete(Of(phone.App.Store, "Concert").Id);
            phone.App.Lock();
            Assert.Equal([Rings(21)], Coming);
            second.Server.Unreachable = false;
            await second.Sends();   // by itself it would wait longer and longer before it tries again
            await Look(phone);
            Assert.Equal([Rings(21)], Coming);
            await SyncPageTests.Unlock(phone);
            await phone.Until(() => !second.Titles.Contains("Concert") && Of(phone.App.Store, "Dress rehearsal").Start.ToUniversalTime() == At(21));
            phone.Settle();
            Assert.Equal([Rings(21)], Coming);
            Assert.True(Assert.Single(ReminderBook.Due(Rings(21))).Shown);
        });

        /// <summary>Something was made on the phone without a connection, and nobody else has heard of it.</summary>
        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public Task WhatThePhoneHasNotSentYetStays(bool closed) => Synced(async (phone, second) =>
        {
            second.Server!.Unreachable = true;
            Remind(phone.App.Store, "Surprise", 24);
            Away(phone, closed);   // at once, before anything else could happen with it
            Assert.Equal([Rings(20), Rings(24)], Coming);
            second.Server.Unreachable = false;
            Move(second, "Dress rehearsal", 1);
            await second.Sends();
            await Look(phone);
            Assert.Equal([Rings(21), Rings(24)], Coming);
            await ComeBack(phone, closed);
            await phone.Until(() => second.Titles.Contains("Surprise"));
            Assert.Equal([Rings(21), Rings(24)], Coming);
        });

        /// <summary>The app opens the calendar while a check is still on its way, or two checks come at once.</summary>
        [Theory]
        [InlineData(0)]
        [InlineData(5)]
        [InlineData(30)]
        [InlineData(100)]
        public Task SomebodyUnlocksItInTheMiddle(int after) => Synced(async (phone, second) =>
        {
            phone.App.Lock();
            Move(second, "Dress rehearsal", 1);
            for (int i = 0; i < 20; i++) Remind(second.Store, "Show " + i, 22 + i % 5);
            await second.Sends();
            Task one = Look(phone), two = Look(phone);
            await Task.Delay(after);
            await SyncPageTests.Unlock(phone);
            await Task.WhenAll(one, two);
            await phone.Until(() => phone.App.Store.Events.Count == 22 && Coming.Count == 6);
            phone.Settle();
            Assert.Equal([Rings(21), .. Enumerable.Range(22, 5).Select(Rings)], Coming);
        });

        /// <summary>What lies outside of the Killendar goes as soon as it's of no use anymore.</summary>
        [Theory]
        [InlineData("the password goes")]
        [InlineData("sync is off")]
        [InlineData("another name")]
        [InlineData("deleted")]
        public Task NothingOutsideOutlivesIt(string why) => Synced(async (phone, second) =>
        {
            Assert.Single(Pages(second));
            switch (why)
            {
                case "the password goes": phone.App.Store.SetPassword(null); break;
                case "sync is off":
                    await phone.App.Sync!.Host.Loop!.TurnOff(CancellationToken.None);
                    phone.App.Sync.Host.Restart();
                    await phone.Until(() => !CheckBook.IsWanted);
                    break;
                case "another name":
                    phone.App.PutAway();
                    EventStore.RenameKillendar("Family.kcal", "Home.kcal");
                    WhileLocked.Forget(phone.Host, "Family.kcal");
                    break;
                default:
                    phone.App.PutAway();
                    EventStore.DeleteKillendarAndRetarget("Family.kcal");
                    WhileLocked.Forget(phone.Host, "Family.kcal");
                    break;
            }
            await phone.Until(() => Pages(second).Length == 0);
            if (why != "the password goes") return;
            await phone.Until(() => CheckBook.IsWanted);
            phone.App.Store.SetPassword("kitchen sink");
            await phone.Until(() => Pages(second).Length == 1);
            Assert.True(CheckBook.IsWanted);
        });

        /// <summary>Sync was turned off by another device's order, or the vault has lost it. Then nobody has to wake up for it.</summary>
        [Fact]
        public Task WithNothingToGoByTheChecksEnd() => Synced(async (phone, second) =>
        {
            phone.Gone();
            WhileLocked.Forget(phone.Host, "Family.kcal");
            int asked = second.Asked;
            await Look(phone);
            Assert.Equal(asked, second.Asked);
            Assert.False(CheckBook.IsWanted);
            Assert.Equal([Rings(20)], Coming);
            await ComeBack(phone, closed: true);
            await phone.Until(() => CheckBook.IsWanted);
        });
    }
}
