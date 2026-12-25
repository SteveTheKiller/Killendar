using System.Text;
using System.Text.Json;
using KillerFamily.Sync;
using Killendar.Services;
using Xunit;

namespace Killendar.Screens.Tests
{
    /// <summary>
    /// The PC takes the phone out of sync, as somebody does who has lost it. Then nothing of the Killendar may be left on the phone,
    /// whatever the phone was doing just then. And nothing else may ever erase it.
    /// </summary>
    public sealed class EraseTests
    {
        private const string Says = SecondDevice.Name + " removed this device from sync on ", Gone = ". This Killendar was deleted here.";

        private static readonly TimeSpan Most = TimeSpan.FromSeconds(20);
        private static Task Look(Phone phone) => Checks.Run(phone.Host, Most, () => phone.Now);

        /// <summary>Everything the app keeps: the calendars, their backups, the settings, and the plan for the reminders.</summary>
        private static string Everything => Path.GetDirectoryName(Settings.FilePath)!;
        private static string Shared(Phone phone) => Path.Combine(phone.Host.CacheFolder, "shared");

        private static string[] Left(string text)
        {
            return [.. Directory.GetFiles(Everything, "*", SearchOption.AllDirectories).Where(f => f.Contains(text, StringComparison.Ordinal) || Bytes(f).AsSpan().IndexOf(Encoding.UTF8.GetBytes(text)) >= 0)];
            static byte[] Bytes(string path)
            {
                using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                byte[] all = new byte[file.Length];
                file.ReadExactly(all);
                return all;
            }
        }

        private static void NothingIsLeft(Phone phone)
        {
            Assert.Empty(Left("Dentist"));
            Assert.Empty(Left("Dress rehearsal"));
            Assert.False(Directory.Exists(Shared(phone)));
            Assert.False(CheckBook.IsWanted);
            Assert.Empty(ReminderBook.Coming(new DateTime(2026, 12, 1)));
        }

        /// <summary>The phone and the PC are in sync, with a reminder, a backup, and a copy that went to another app.</summary>
        private static Task Synced(Func<Phone, SecondDevice, Task> test, Action? prepare = null, bool server = false) => SyncPageTests.Run(async (phone, second) =>
        {
            bool locks = !phone.App.Store.IsOpen;
            if (locks) await SyncPageTests.Unlock(phone);
            await SyncPageTests.Together(phone, second);
            var one = Phone.At(20, 9, "Dress rehearsal");
            one.ReminderMinutes = 30;
            second.Store.Add(one);
            await phone.Until(() => ReminderBook.Coming(new DateTime(2026, 12, 1)).Count == 1);
            Assert.NotNull(phone.App.Store.BackupNow(phone.Now.DateTime));
            File.WriteAllText(Path.Combine(Directory.CreateDirectory(Shared(phone)).FullName, "Family.ics"), "Dentist");
            Assert.True(locks || Left("Dentist").Length >= 2);
            await test(phone, second);
            Assert.Equal(["Dentist", "Dress rehearsal"], second.Titles);   // the PC keeps everything
        }, prepare, server: server);

        private static async Task Remove(SecondDevice second)
        {
            second.Desk.Remove(second.Desk.Status!.Devices.Single(d => !d.IsMe));
            await second.Desk.Remove();
            await second.Sends();
        }

        private static Task IsTold(Phone phone) => phone.Until(() => phone.Texts().Any(t => t == Says + DateTime.Now.ToString("yyyy-MM-dd") + Gone));

        [Fact]
        public Task WhileSomebodyLooksAtIt() => Synced(async (phone, second) =>
        {
            int before = phone.Host.Reminded;
            await Remove(second);
            await IsTold(phone);
            phone.Picture("sync-erased");
            NothingIsLeft(phone);
            Assert.True(phone.Host.Reminded > before);   // a notification that is there goes too
            Assert.True(phone.Shows("Family"));

            // It says so until somebody has read it, and then not even the name is left.
            phone.Again();
            await IsTold(phone);
            phone.Tap("OK");
            Assert.IsType<WelcomePage>(phone.App.Front);
            // Only the settings as they were before the last change, which name the file until the next one.
            Assert.Equal(["settings.json.bak"], Left("Family").Concat(Left(SecondDevice.Name)).Select(Path.GetFileName));
            phone.Again();
            await phone.Until(() => phone.App.Front is WelcomePage);
            Assert.False(phone.Shows(Gone));
        });

        [Fact]
        public Task WhileTheAppIsClosed() => Synced(async (phone, second) =>
        {
            phone.Gone();
            await Remove(second);
            await Look(phone);
            NothingIsLeft(phone);
            await Look(phone);
            phone.Back();
            await IsTold(phone);
            phone.Tap("OK");
            Assert.IsType<WelcomePage>(phone.App.Front);
        });

        /// <summary>The phone can't read who was removed before it has the password. Until then nobody else can read anything there either.</summary>
        [Fact]
        public Task ALockedOneGoesWhenItIsUnlocked() => Synced(async (phone, second) =>
        {
            phone.App.Lock();
            Assert.Contains(second.Vault.Values, LockedPhoneTests.SaysWhen);
            await Remove(second);
            await Look(phone);
            phone.Settle();
            Assert.Single(ReminderBook.Coming(new DateTime(2026, 12, 1)));
            Assert.True(File.Exists(EventStore.ActivePath));
            Assert.Empty(Erasing.All);
            phone.Host.Finger = new TestFinger { Kept = { ["Family.kcal"] = "kitchen sink", ["Other.kcal"] = "another" } };
            phone.Type("Password", "kitchen sink");
            phone.Tap("Unlock");
            await IsTold(phone);
            NothingIsLeft(phone);
            Assert.Empty(EventStore.ListKillendars());
            Assert.Equal(["Other.kcal"], phone.Host.Finger.Kept.Keys);
            Assert.DoesNotContain(second.Vault.Values, LockedPhoneTests.SaysWhen);
        }, SyncPageTests.Locked, server: true);

        [Fact]
        public Task InTheMiddleOfSomethingElse() => Synced(async (phone, second) =>
        {
            phone.OpenPanel();
            phone.Tap("New appointment");
            phone.Type("TITLE", "Dentist again");
            using var ends = new ManualResetEventSlim();
            var work = phone.App.Work(() => ends.Wait(), () => { }, _ => { });
            await Remove(second);
            await Task.Delay(500);
            phone.Settle();
            Assert.True(phone.App.Store.IsOpen);   // something still uses it
            Assert.True(CheckBook.IsWanted);   // the phone can end the app now, and then somebody has to go on with it
            ends.Set();
            await work;
            await IsTold(phone);
            NothingIsLeft(phone);
            phone.Tap("OK");

            // A new one with that name has nothing to do with it.
            Phone.Calendar("Family", null);
            phone.App.OpenCalendar();
            phone.Settle();
            Assert.Null(phone.App.Front);
            phone.Again();
            await phone.Until(() => phone.App.Store.IsOpen);
            Assert.Null(phone.App.Front);
        });

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public Task ItGoesOnAfterThePhoneHasEndedTheApp(bool isHalf) => Phone.Run(async phone =>
        {
            string path = EventStore.ActivePath;
            await phone.Until(() => EventStore.ListBackupsFor(path).Count > 0);   // the day's own
            phone.Gone();
            if (isHalf) File.Delete(path);
            Removed(new RemovedKillendar("Family.kcal", "Family", SecondDevice.Name, DateTime.UtcNow));
            phone.Back();
            await IsTold(phone);
            Assert.False(File.Exists(path));
            Assert.Empty(EventStore.ListBackupsFor(path));
            phone.Tap("OK");
            // The other Killendar on this phone was never in sync, and stays.
            Assert.Equal("Work.kcal", EventStore.ActiveFile);
            Assert.Equal("Meeting", Assert.Single(phone.App.Store.Events).Title);
            Assert.Null(phone.App.Front);
        }, () => { Phone.Calendar("Work", null, Phone.At(14, 9, "Meeting")); Phone.Calendar("Family", null, Phone.At(13, 15, "Dentist")); });

        /// <summary>The phone has ended the app before sync was turned off here, which would have taken the times along.</summary>
        [Fact]
        public Task ThenTheTimesOfALockedOneGoToo() => Synced(async (phone, second) =>
        {
            phone.App.Lock();
            Assert.Contains(second.Vault.Values, LockedPhoneTests.SaysWhen);
            phone.Gone();
            Removed(new RemovedKillendar("Family.kcal", "Family", SecondDevice.Name, DateTime.UtcNow));
            phone.Back();
            await IsTold(phone);
            NothingIsLeft(phone);
            Assert.DoesNotContain(second.Vault.Values, LockedPhoneTests.SaysWhen);
        }, SyncPageTests.Locked, server: true);

        /// <summary>The phone was let in, and nobody has answered yet whether its own appointments go to the others too. So they're
        /// nowhere else, and nobody who removes the phone knows of them.</summary>
        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public Task WhatWasNeverSentStays(bool isClosed) => SyncPageTests.Run(async (phone, second) =>
        {
            second.Store.Add(Phone.At(14, 9, "School"));
            await SyncPageTests.Asked(phone, second);
            if (isClosed) phone.Gone();
            await Remove(second);
            if (isClosed)
            {
                await Look(phone);
                Assert.False(CheckBook.IsWanted);
                phone.Back();
            }
            string says = Says + DateTime.Now.ToString("yyyy-MM-dd") + ". Your appointments are still here.";
            await phone.Until(() => phone.Texts().Contains(says));
            phone.Picture("sync-kept");
            Assert.Equal("Dentist", Assert.Single(phone.App.Store.Events).Title);
            Assert.Empty(second.Vault);
            Assert.Empty(Left("School"));   // not in what the file has freed either
            phone.Tap("OK");
            await phone.Until(() => phone.App.Sync!.Host.IsOff && !phone.Shows(says));
            Assert.False(CheckBook.IsWanted);
            phone.Again();
            await phone.Until(() => phone.App.Sync!.Host.IsOff);
            Assert.False(phone.Shows(says));
            Assert.Single(phone.App.Store.Events);
        });

        /// <summary>Somebody can go right back in with the code from the other device.</summary>
        [Fact]
        public Task TheCameraIsHeardAfterTheMessage() => Synced(async (phone, second) =>
        {
            await Remove(second);
            await IsTold(phone);
            await second.Desk.Invite();
            await phone.Until(() => second.Desk.Invitation != null);
            phone.App.OpenLink(second.Desk.LinkOf(second.Desk.Invitation!.Code));
            await Task.Delay(300);
            phone.Settle();
            Assert.True(phone.Shows(Gone));
            phone.Tap("OK");
            await phone.Until(() => phone.Texts().Contains("Join " + SecondDevice.Name + "?"));
        });

        /// <summary>The first message hasn't been read when the next Killendar goes.</summary>
        [Fact]
        public Task EachOneIsTold() => Phone.Run(async phone =>
        {
            await phone.Until(() => phone.App.Store.IsOpen);
            phone.Gone();
            Assert.Equal("Family.kcal", EventStore.ActiveFile);
            Removed(new { File = "Work.kcal", Title = "Work", By = "Laptop", On = DateTime.UtcNow, IsGone = true, Device = (string?)null },
                new { File = "Family.kcal", Title = "Family", By = SecondDevice.Name, On = DateTime.UtcNow, IsGone = false, Device = (string?)null });
            phone.Back();
            await phone.Until(() => phone.Texts().Any(t => t.StartsWith("Laptop removed this device", StringComparison.Ordinal)));
            Assert.Empty(EventStore.ListKillendars());
            phone.Tap("OK");
            await IsTold(phone);
            phone.Tap("OK");
            phone.Settle();
            Assert.DoesNotContain(phone.Texts(), t => t.Contains(Gone, StringComparison.Ordinal));
            Assert.Empty(Left("Laptop"));
        }, () => Phone.Calendar("Family", null, Phone.At(13, 15, "Dentist")));

        private static void Removed(params object[] all) => File.WriteAllText(Path.Combine(Everything, "removed.json"), JsonSerializer.Serialize(all));

        /// <summary>The phone has ended the app in the middle of turning sync off, so this device's keys are still there.</summary>
        [Fact]
        public Task TheKeysGoAfterThePhoneHasEndedTheApp() => Synced(async (phone, second) =>
        {
            string device = phone.App.Sync!.Host.Loop!.Device;
            phone.Gone();
            Assert.NotEmpty(second.Vault);
            Removed(new { File = "Family.kcal", Title = "Family", By = SecondDevice.Name, On = DateTime.UtcNow, IsGone = false, Device = device });
            phone.Back();
            await IsTold(phone);
            Assert.Empty(second.Vault);
            Assert.Empty(Left(device));
        });

        /// <summary>Anybody who gets hold of the server could give these answers.</summary>
        [Fact]
        public Task WhatTheServerSaysErasesNothing() => Synced(async (phone, second) =>
        {
            foreach (var (problem, state) in new[] { (SyncProblem.LockedOut, SyncState.LockedOut), (SyncProblem.Gone, SyncState.Gone), (SyncProblem.Damaged, SyncState.Damaged) })
            {
                second.Refuses = problem;
                await Stands(phone, state);
                Assert.Equal(2, phone.App.Store.Events.Count);
                phone.Gone();
                await Look(phone);
                Assert.Empty(Erasing.All);
                Assert.True(CheckBook.IsWanted);
                phone.Back();
                await phone.Until(() => phone.App.Store.IsOpen);
            }
            second.Refuses = null;
            await Stands(phone, SyncState.UpToDate);
        });

        private static Task Stands(Phone phone, SyncState state)
        {
            var host = phone.App.Sync!.Host;
            host.Hurry();
            return phone.Until(() => host.Loop?.Status is { Ways: [var way] } && way.State == state);
        }
    }
}
