using Killendar.Services;
using Killendar.Tests;
using Microsoft.Data.Sqlite;
using Xunit;

namespace Killendar.Screens.Tests
{
    /// <summary>Backups to a folder outside the app, which Android leaves alone when the app is uninstalled:
    /// a verified copy of the calendar in use, only the newest few kept, and a way back in as a calendar of its own.</summary>
    public sealed class BackupTests
    {
        /// <summary>A plain folder standing in for the one Android hands over.</summary>
        private sealed class DiskFolder(string path) : IBackupFolder
        {
            public Task<IReadOnlyList<string>> Names() =>
                Task.FromResult<IReadOnlyList<string>>([.. Directory.EnumerateFiles(path).Select(Path.GetFileName).OfType<string>()]);
            public Task<Stream> Create(string name) => Task.FromResult<Stream>(File.Create(Path.Combine(path, name)));
            public Task<Stream> Open(string name) => Task.FromResult<Stream>(File.OpenRead(Path.Combine(path, name)));
            public Task Delete(string name) { File.Delete(Path.Combine(path, name)); return Task.CompletedTask; }
        }

        /// <summary>A folder that can no longer be written to, as when the card it is on fills up.</summary>
        private sealed class FullFolder(string path) : IBackupFolder
        {
            private readonly DiskFolder _disk = new(path);
            public Task<IReadOnlyList<string>> Names() => _disk.Names();
            public Task<Stream> Create(string name) => throw new IOException("No space left on device");
            public Task<Stream> Open(string name) => _disk.Open(name);
            public Task Delete(string name) => _disk.Delete(name);
        }

        // Two backups in the same second share a name. The one already in the folder is not given up
        // for a copy that may not arrive; the newer one is still in the app's own Backups.
        [Fact]
        public async Task ABackupFromTheSameSecondIsKeptWhenTheNewCopyCannotBeWritten()
        {
            string path = NewFolder(), written = Path.Combine(NewFolder(), "Family 2026-12-14 093005.kcal");
            File.WriteAllText(written, "new");
            File.WriteAllText(Path.Combine(path, "Family 2026-12-14 093005.kcal"), "kept");
            await PhoneBackup.Copy(new FullFolder(path), written, "Family.kcal", 5);
            Assert.Equal("kept", File.ReadAllText(Path.Combine(path, "Family 2026-12-14 093005.kcal")));
        }

        private static readonly DateTime Monday = new(2026, 12, 14, 9, 30, 5);

        private static string NewFolder() =>
            Directory.CreateDirectory(Path.Combine(TestScratch.Profile, "out-" + Guid.NewGuid().ToString("N"))).FullName;

        private static void Family() => Phone.Calendar("Family", null, Phone.At(13, 15, "Family reunion"));

        [Fact]
        public void TheNameIsTheCalendarAndTheSecondTheWindowsAppUsesForItsOwnBackups()
        {
            Assert.Equal("Family 2026-12-14 093005.kcal", PhoneBackup.FileName("Family.kcal", Monday));
        }

        [Fact]
        public void ABackupIsDueWhenThereWasNoneOrTheLastIsAsOldAsTheInterval()
        {
            Assert.True(PhoneBackup.IsDue(null, 1, Monday));
            Assert.False(PhoneBackup.IsDue(Monday.AddHours(-23), 1, Monday));
            Assert.True(PhoneBackup.IsDue(Monday.AddHours(-24), 1, Monday));
            Assert.False(PhoneBackup.IsDue(Monday.AddDays(-6), 7, Monday));
            Assert.True(PhoneBackup.IsDue(Monday.AddDays(-7), 7, Monday));
            Assert.False(PhoneBackup.IsDue(null, 0, Monday));   // off
        }

        [Fact]
        public void KeepingIsThreeFiveOrSevenAndFiveUntilChosen()
        {
            Assert.Equal([3, 5, 7], PhoneBackup.KeepChoices);
            Assert.Equal(5, PhoneBackup.Keep(null));
            Assert.Equal(5, PhoneBackup.Keep("10"));
            Assert.Equal(7, PhoneBackup.Keep("7"));
        }

        [Fact]
        public Task OnlyTheNewestBackupsOfThisCalendarStayAndOthersAreLeftAlone() => Phone.Run(async phone =>
        {
            string path = NewFolder();
            File.WriteAllText(Path.Combine(path, "Work 2026-01-01 000000.kcal"), "x");
            File.WriteAllText(Path.Combine(path, "holiday.jpg"), "x");
            var folder = new DiskFolder(path);
            for (int day = 0; day < 7; day++) await PhoneBackup.Run(folder, phone.App.Store, Monday.AddDays(day), keep: 5);

            var mine = PhoneBackup.Of(await folder.Names(), EventStore.ActiveFile);
            Assert.Equal(5, mine.Count);
            Assert.Equal(PhoneBackup.FileName(EventStore.ActiveFile, Monday.AddDays(6)), mine[0]);
            Assert.Equal(PhoneBackup.FileName(EventStore.ActiveFile, Monday.AddDays(2)), mine[^1]);
            Assert.True(File.Exists(Path.Combine(path, "Work 2026-01-01 000000.kcal")));
            Assert.True(File.Exists(Path.Combine(path, "holiday.jpg")));
        }, Family);

        [Fact]
        public Task ABackupHoldsTheAppointmentsAndComesBackAsACalendarOfItsOwn() => Phone.Run(async phone =>
        {
            var folder = new DiskFolder(NewFolder());
            string name = await PhoneBackup.Run(folder, phone.App.Store, Monday, keep: 5);

            string before = EventStore.ActiveFile;
            string restored = await PhoneBackup.Restore(folder, name, phone.Host.CacheFolder);
            Assert.False(FileNames.Same(before, restored));   // the calendar in use is never replaced
            Assert.True(FileNames.Same(before, EventStore.ActiveFile));
            var copy = new EventStore();
            copy.Open(Path.Combine(EventStore.DataDir, restored));
            try { Assert.Contains(copy.GetInRange(new DateTime(2026, 1, 1), new DateTime(2028, 1, 1)), e => e.Title == "Family reunion"); }
            finally { copy.Close(); }
        }, Family);

        [Fact]
        public Task ABackupOfALockedCalendarStaysLockedWithTheSamePassword() => Phone.Run(async phone =>
        {
            phone.Type("Password", "hunter2");
            phone.Tap("Unlock");
            await phone.Until(() => phone.App.Store.IsOpen);
            string path = NewFolder();
            string name = await PhoneBackup.Run(new DiskFolder(path), phone.App.Store, Monday, keep: 5);
            string file = Path.Combine(path, name);
            Assert.ThrowsAny<SqliteException>(() => Count(file, null));
            Assert.Equal(1, Count(file, "hunter2"));
        }, () => Phone.Calendar("Family", "hunter2", Phone.At(13, 15, "Family reunion")));

        private static long Count(string file, string? password)
        {
            var cs = new SqliteConnectionStringBuilder { DataSource = file, Mode = SqliteOpenMode.ReadOnly, Pooling = false };
            if (password != null) cs.Password = password;
            using var db = new SqliteConnection(cs.ToString());
            db.Open();
            using var c = db.CreateCommand();
            c.CommandText = "SELECT count(*) FROM events";
            return (long)c.ExecuteScalar()!;
        }

        [Fact]
        public Task AFileThatIsNoCalendarIsNotRestored() => Phone.Run(async phone =>
        {
            string path = NewFolder();
            File.WriteAllText(Path.Combine(path, "Family 2026-12-14 093005.kcal"), "not a calendar at all");
            await Assert.ThrowsAsync<InvalidDataException>(() => PhoneBackup.Restore(new DiskFolder(path), "Family 2026-12-14 093005.kcal", phone.Host.CacheFolder));
        }, Family);
    }
}
