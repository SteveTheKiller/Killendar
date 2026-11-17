using System;
using System.IO;
using System.Linq;
using Killendar.Models;
using Killendar.Services;
using Microsoft.Data.Sqlite;
using Xunit;

namespace Killendar.Tests
{
    /// <summary>
    /// Guards SQLCipher upgrades of the vendored e_sqlcipher.dll. The fixture under Fixtures was
    /// written by the previous native build (4.19.0), so every test here opens a calendar the
    /// current build did not create: the event, search, wrong-password refusal and a password
    /// change all have to survive the native swap.
    /// </summary>
    [Collection("Calendar settings")]
    public sealed class SqlCipherUpgradeCompatTests
    {
        private const string FixtureName = "sqlcipher-4.19.0-calendar.kdb";
        private const string FixturePassword = "compat 4.19 key";
        private const string FixtureTitle = "Quartz reliquary soundcheck";
        private static readonly DateTime FixtureStart = new(2026, 10, 1, 9, 0, 0);
        private const string ExpectedCipherVersion = "4.20.0 community";

        private static string FixturePath =>
            Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Fixtures", FixtureName);

        private static string CopyFixture()
        {
            string dir = Path.Combine(TestScratch.Root, "sqlcipher-compat", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            string path = Path.Combine(dir, "calendar.kdb");
            File.Copy(FixturePath, path);
            return path;
        }

        private static void Remove(string path)
        {
            SqliteConnection.ClearAllPools();
            try { Directory.Delete(Path.GetDirectoryName(path)!, recursive: true); } catch { /* best effort */ }
        }

        [Fact]
        public void BundledNativeReportsExpectedCipherVersion()
        {
            _ = new EventStore();   // static constructor loads the embedded native
            using var conn = new SqliteConnection("Data Source=:memory:");
            conn.Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "PRAGMA cipher_version;";
            Assert.Equal(ExpectedCipherVersion, cmd.ExecuteScalar() as string);
        }

        [Fact]
        public void OlderBuildCalendarOpensWithDataAndSearch()
        {
            string path = CopyFixture();
            var store = new EventStore();
            try
            {
                Assert.True(EventStore.IsEncryptedFile(path));
                store.Open(path, FixturePassword);
                var ev = Assert.Single(store.GetOnDay(FixtureStart.Date));
                Assert.Equal(FixtureTitle, ev.Title);
                Assert.Equal(FixtureStart, ev.Start);
                Assert.Equal(FixtureTitle, Assert.Single(store.Search("reliquary", SearchSpan.Any, FixtureStart)).Title);
                Assert.Empty(store.Search("nonexistentword", SearchSpan.Any, FixtureStart));
            }
            finally { store.Close(); Remove(path); }
        }

        [Fact]
        public void OlderBuildCalendarRefusesWrongPassword()
        {
            string path = CopyFixture();
            var store = new EventStore();
            try { Assert.Throws<SqliteException>(() => store.Open(path, "not the key")); }
            finally { store.Close(); Remove(path); }
        }

        [Fact]
        public void OlderBuildCalendarAcceptsPasswordChange()
        {
            string path = CopyFixture();
            var store = new EventStore();
            try
            {
                store.Open(path, FixturePassword);
                store.SetPassword("rekeyed on 4.20");
                store.Close();

                Assert.Throws<SqliteException>(() => new EventStore().Open(path, FixturePassword));
                var reopened = new EventStore();
                reopened.Open(path, "rekeyed on 4.20");
                Assert.Equal(FixtureTitle, Assert.Single(reopened.GetOnDay(FixtureStart.Date)).Title);
                reopened.Close();
            }
            finally { store.Close(); Remove(path); }
        }

        /// <summary>
        /// Writes a fresh fixture with whatever native is bundled. Run it only on the OLD build,
        /// right before swapping the DLL, by setting KILLENDAR_WRITE_SQLCIPHER_FIXTURE to the
        /// output path. Without the variable it does nothing.
        /// </summary>
        [Fact]
        public void WriteFixtureWhenRequested()
        {
            string? target = Environment.GetEnvironmentVariable("KILLENDAR_WRITE_SQLCIPHER_FIXTURE");
            if (string.IsNullOrEmpty(target)) return;

            string dir = Path.Combine(TestScratch.Root, "sqlcipher-compat", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            string path = Path.Combine(dir, "calendar.kdb");
            var store = new EventStore();
            store.Open(path);
            store.Add(new CalendarEvent { Title = FixtureTitle, Start = FixtureStart, End = FixtureStart.AddHours(1) });
            store.SetPassword(FixturePassword);
            store.Close();
            SqliteConnection.ClearAllPools();
            File.Copy(path, target, overwrite: true);
            Remove(path);
        }
    }
}
