using KillerFamily.Sync;
using Killendar.Services;
using Xunit;

namespace Killendar.Screens.Tests
{
    /// <summary>What the phone does for sync while nobody looks at the app. One alarm wakes it, for reminders and for this, and a
    /// reminder must never be late or missing because of it.</summary>
    public sealed class CheckTests
    {
        private static DateTime T(int hour, int minute) => new(2026, 12, 13, hour, minute, 0, DateTimeKind.Utc);
        private static DateTime? Wake(DateTime now, bool checks, DateTime? last, params DateTime[] reminders) => CheckTimes.Wake(now, reminders, checks, last, []);

        [Fact]
        public void EveryQuarterOfAnHourAndOnlyWhenSomethingSyncs()
        {
            Assert.Null(Wake(T(12, 0), false, null));
            Assert.Equal(T(15, 0), Wake(T(12, 0), false, null, T(15, 0)));
            Assert.Equal(T(12, 15), Wake(T(12, 0), true, null));
            Assert.Equal(T(12, 15), Wake(T(12, 5), true, T(12, 0), T(15, 0)));
            Assert.Equal(T(12, 1), Wake(T(12, 0), true, T(3, 0)));      // the phone was off
            Assert.Equal(T(12, 15), Wake(T(12, 0), true, T(18, 0)));    // its clock was set back
        }

        [Theory]
        [InlineData(5, 5)]
        [InlineData(15, 15)]
        [InlineData(20, 20)]
        [InlineData(24, 24)]
        [InlineData(25, 15)]
        [InlineData(40, 15)]
        public void InTheTenMinutesBeforeAReminderItWaitsForThat(int reminder, int wakes) =>
            Assert.Equal(T(12, wakes), Wake(T(12, 0), true, T(12, 0), T(12, reminder)));

        /// <summary>Android lets an app that's rarely opened have 10 alarms an hour, and a reminder needs its own.</summary>
        [Fact]
        public void ManyRemindersAreMoreImportant()
        {
            DateTime[] many = [.. Enumerable.Range(0, 8).Select(i => T(12, 30).AddMinutes(2 * i))];
            Assert.Equal(T(12, 30), Wake(T(12, 0), true, T(12, 0), many));
            // And after they have come.
            var next = CheckTimes.Wake(T(12, 46), [], true, T(12, 44), many);
            Assert.True(next > T(13, 30), next.ToString());
        }

        [Fact]
        public void ADayOfAlarms()
        {
            for (int seed = 0; seed < 300; seed++)
            {
                var random = new Random(seed);
                var all = Enumerable.Range(0, random.Next(40)).Select(_ => T(0, 0).AddMinutes(random.Next(24 * 60))).Distinct().Order().ToList();
                if (seed % 3 == 0) all = [.. all.Concat(Enumerable.Range(0, 12).Select(i => T(9, 0).AddMinutes(i * random.Next(1, 7)))).Distinct().Order()];
                var rang = new List<DateTime>();
                var (now, last) = (T(0, 0), T(0, 0));
                while (now < T(23, 0))
                {
                    var coming = all.Where(r => r > now).ToList();
                    var next = CheckTimes.Wake(now, coming, true, last, [.. rang.Where(r => now - r < TimeSpan.FromHours(1))])!.Value;
                    Assert.True(next > now, $"{seed}: {now} {next}");
                    if (coming.Count > 0) Assert.True(next <= coming[0], $"{seed}: {coming[0]} is late");
                    bool own = !all.Contains(next);
                    now = next;
                    rang.Add(now);
                    if (own)
                    {
                        Assert.DoesNotContain(all, r => r > now && r < now.AddMinutes(10));
                        for (var from = now.AddHours(-1); from <= now; from = from.AddMinutes(1))
                            Assert.True(rang.Count(r => r > from) + all.Count(r => r > now && r <= from.AddHours(1)) <= 8, $"{seed}: too many around {now}");
                        Assert.True(CheckTimes.IsDue(now, coming.Count > 0 ? coming[0] : null, last));
                    }
                    var after = all.FirstOrDefault(r => r > now);
                    if (CheckTimes.IsDue(now, after == default ? null : after, last)) last = now;
                    if (all.Count == 0) Assert.Equal(now, last);
                }
                if (all.Count == 0) Assert.Equal(92, rang.Count);
            }
        }

        // ---- A phone and a PC that sync ----

        private static readonly TimeSpan Most = TimeSpan.FromSeconds(20);

        private static Task Synced(Func<Phone, SecondDevice, Task> test, Action? prepare = null) => SyncPageTests.Run(async (phone, second) =>
        {
            await SyncPageTests.Together(phone, second);
            await phone.Until(() => CheckBook.IsWanted);
            await test(phone, second);
        }, prepare);

        private static Task Look(Phone phone, TimeSpan? most = null) => Checks.Run(phone.Host, most ?? Most, () => phone.Now);
        private static bool Reminds(EventStore store, string title) => store.PlannedReminders(new DateTime(2026, 12, 13), TimeSpan.FromDays(30)).Any(p => p.Reminder.Title == title);

        private static void Remind(SecondDevice second, string title, int day = 20, int minutes = 30)
        {
            var one = Phone.At(day, 9, title);
            one.ReminderMinutes = minutes;
            second.Store.Add(one);
        }

        private static DateTime Nine(int day = 20) => new DateTime(2026, 12, day, 9, 0, 0, DateTimeKind.Local).ToUniversalTime();
        private static List<DateTime> Coming => ReminderBook.Coming(T(12, 0));

        [Fact]
        public Task AClosedAppPlansWhatThePcHasChanged() => Synced(async (phone, second) =>
        {
            phone.Gone();
            Remind(second, "Dress rehearsal");
            await second.Sends();
            Assert.DoesNotContain(Nine().AddMinutes(-30), Coming);
            int before = phone.Host.Reminded;
            await Look(phone);
            var due = Assert.Single(ReminderBook.Due(Nine().AddMinutes(-30)));
            Assert.Equal("Dress rehearsal", due.Title);
            Assert.Equal("12-20 9:00 AM - 10:00 AM", due.Text);
            Assert.Equal(before, phone.Host.Reminded);   // whoever started it sets the alarm, and only once

            // The next one finds nothing new, and the app opens with everything in it.
            await Look(phone);
            phone.Back();
            await phone.Until(() => phone.App.Store.Events.Any(e => e.Title == "Dress rehearsal"));
        });

        [Fact]
        public Task AnAnswerReachesTheOtherDevice() => Synced(async (phone, second) =>
        {
            Remind(second, "Dress rehearsal");
            Remind(second, "Concert", day: 21);
            await phone.Until(() => Coming.Contains(Nine().AddMinutes(-30)) && Coming.Contains(Nine(21).AddMinutes(-30)));
            phone.Gone();

            // On the phone's notification, and in the PC's window.
            ReminderBook.Dismiss(Assert.Single(ReminderBook.Due(Nine().AddMinutes(-30))).Key);
            second.Store.DismissReminder(second.Store.PlannedReminders(new DateTime(2026, 12, 13), TimeSpan.FromDays(30)).Single(p => p.Reminder.Title == "Concert").Reminder);
            await second.Sends();
            Assert.True(Reminds(second.Store, "Dress rehearsal"));
            await Look(phone);
            await phone.Until(() => !Reminds(second.Store, "Dress rehearsal"));
            Assert.Empty(Coming);
        });

        [Fact]
        public Task AnAppBehindOthersLooksToo() => Synced(async (phone, second) =>
        {
            // A phone that sleeps doesn't hear anything by itself.
            var loop = phone.App.Sync!.Host.Loop!;
            loop.Pause = (_, stop) => Task.Delay(Timeout.Infinite, stop);
            phone.App.Left();
            await Look(phone);
            Remind(second, "Dress rehearsal");
            await second.Sends();
            await Look(phone);
            Assert.Contains(Nine().AddMinutes(-30), Coming);
        });

        /// <summary>With thousands of appointments a plan takes a phone most of a second, and a first sync comes in hundreds of
        /// pieces. Somebody's own change never waits, and neither does anything once the app is out of sight.</summary>
        [Fact]
        public Task WhatArrivesInManyPiecesIsPlannedOnce() => Synced(async (phone, second) =>
        {
            async Task Arrives(int day, double took = 60)
            {
                phone.App.Planned(TimeSpan.FromSeconds(took));
                Remind(second, "Concert " + day, day);
                await phone.Until(() => phone.App.Store.Events.Any(e => e.Title == "Concert " + day));
                phone.Settle();
            }
            for (int day = 21; day < 25; day++) Remind(second, "Concert " + day, day);
            await Arrives(25);
            await phone.Until(() => phone.App.Store.Events.Count(e => e.Title.StartsWith("Concert", StringComparison.Ordinal)) == 5);
            Assert.Empty(Coming);

            var own = Phone.At(20, 9, "Dress rehearsal");
            own.ReminderMinutes = 30;
            phone.App.Store.Add(own);
            phone.Settle();
            Assert.Equal(6, Coming.Count);

            await Arrives(26);
            Assert.Equal(6, Coming.Count);
            phone.App.Left();
            Assert.Equal(7, Coming.Count);
            await Arrives(27);
            Assert.Equal(8, Coming.Count);
            phone.App.Returned();

            // It comes by itself, too.
            await Arrives(28, took: 0.05);
            await phone.Until(() => Coming.Count == 9);
        });

        [Fact]
        public Task ALookEndsWithThePlan() => Synced(async (phone, second) =>
        {
            var loop = phone.App.Sync!.Host.Loop!;
            loop.Pause = (_, stop) => Task.Delay(Timeout.Infinite, stop);
            await Look(phone);
            Remind(second, "Dress rehearsal");
            await second.Sends();
            phone.App.Planned(TimeSpan.FromMinutes(1));
            await Look(phone);
            Assert.Contains(Nine().AddMinutes(-30), Coming);
        });

        /// <summary>A locked phone hears from a folder too when things are, as it does from the server (<see cref="LockedPhoneTests"/>),
        /// and says as little about them.</summary>
        [Fact]
        public Task ALockedCalendarInAFolderIsLookedForToo() =>SyncPageTests.Run(async (phone, second) =>
        {
            await SyncPageTests.Unlock(phone);
            await SyncPageTests.Together(phone, second);
            await phone.Until(() => CheckBook.IsWanted);
            var host = phone.App.Sync!.Host;
            phone.Gone();
            await host.Ended;
            Remind(second, "Dress rehearsal");
            await second.Sends();
            Assert.DoesNotContain(Nine().AddMinutes(-30), Coming);
            await Look(phone);
            var due = Assert.Single(ReminderBook.Due(Nine().AddMinutes(-30)));
            Assert.Equal(("Reminder", "12-20 9:00 AM - 10:00 AM", ""), (due.Title, due.Text, due.Place));
        }, SyncPageTests.Locked);

        /// <summary>For the same reason.</summary>
        [Fact]
        public Task ANewPasswordEndsTheChecksOfAFolder() =>Synced(async (phone, _) =>
        {
            Assert.NotNull(CheckBook.Next(T(12, 0)));
            phone.App.Store.SetPassword("kitchen sink");
            await phone.Until(() => !CheckBook.IsWanted);
            phone.App.Store.SetPassword(null);
            await phone.Until(() => CheckBook.IsWanted);
        });

        /// <summary>The phone takes the network away again after a few seconds.</summary>
        [Fact]
        public Task ItEndsInTimeAndGoesOnTheNextTime() => Synced(async (phone, second) =>
        {
            phone.Gone();
            for (int i = 0; i < 60; i++) Remind(second, "Show " + i, 14 + i % 10);
            await second.Sends();
            for (int most = 0; most < 60; most += 4)
            {
                var time = System.Diagnostics.Stopwatch.StartNew();
                await Look(phone, TimeSpan.FromMilliseconds(most));
                Assert.True(time.Elapsed.TotalSeconds < 5, $"{most}: {time.Elapsed}");
                Assert.True(CheckBook.IsWanted);
            }
            await Look(phone);
            Assert.Equal(10, Coming.Count);
            phone.Back();
            await phone.Until(() => phone.App.Store.Events.Count == 61);
            Assert.Equal(61, second.Store.Events.Count);
        });

        /// <summary>Two must never have the file open at once, or one of them would write over the other.</summary>
        [Theory]
        [InlineData(0)]
        [InlineData(5)]
        [InlineData(30)]
        [InlineData(100)]
        public Task SomebodyOpensTheAppInTheMiddleOfIt(int after) => Synced(async (phone, second) =>
        {
            phone.Gone();
            for (int i = 0; i < 30; i++) Remind(second, "Show " + i, 14 + i % 10);
            await second.Sends();
            var look = Look(phone);
            await Task.Delay(after);
            phone.Back();
            Assert.True(look.IsCompleted || !phone.App.Store.IsOpen);
            await phone.Until(() => phone.App.Store.IsOpen);
            Assert.True(look.IsCompleted);
            await phone.Until(() => phone.App.Store.Events.Count == 31);
            phone.App.Store.Add(Phone.At(13, 20, "From the phone"));
            await phone.Until(() => second.Titles.Contains("From the phone"));
        });

        [Fact]
        public Task WithoutSyncTheAppNeverWakesForIt() => SyncPageTests.Run(async (phone, second) =>
        {
            await phone.Until(() => phone.App.Sync!.Host.IsOff);
            Assert.False(CheckBook.IsWanted);
            Assert.Null(CheckBook.Next(T(12, 0)));
            phone.Gone();
            Assert.False(CheckBook.Rang(T(12, 0)));
            await Look(phone);
            Assert.Equal(0, second.Asked);
        });

        [Fact]
        public Task TurningItOffEndsTheChecks() => Synced(async (phone, _) =>
        {
            Assert.NotNull(CheckBook.Next(T(12, 0)));
            await phone.App.Sync!.Host.Loop!.TurnOff(CancellationToken.None);
            phone.App.Sync.Host.Restart();
            await phone.Until(() => !CheckBook.IsWanted);
        });

        [Fact]
        public void WhenItIsAwakeForAReminderAnyway()
        {
            Assert.True(CheckTimes.IsDue(T(12, 20), T(12, 25), T(12, 0)));
            Assert.False(CheckTimes.IsDue(T(12, 20), T(12, 20).AddSeconds(20), T(12, 0)));   // the next one would wait for it
            Assert.False(CheckTimes.IsDue(T(12, 20), null, T(12, 17)));
            Assert.True(CheckTimes.IsDue(T(12, 20), null, null));
            Assert.True(CheckTimes.IsDue(T(12, 20), null, T(18, 0)));
        }
    }
}
