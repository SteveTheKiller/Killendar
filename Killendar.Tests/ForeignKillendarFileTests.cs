using System;
using System.IO;
using Killendar.Services;
using Microsoft.Data.Sqlite;
using Xunit;

namespace Killendar.Tests
{
    // KD-SEC-03: a .kcal from someone else is untrusted input, not a schema to run.
    [Collection("Calendar settings")]
    public sealed class ForeignKillendarFileTests
    {
        [Fact]
        public void TriggerInAForeignFileIsRefusedBeforeItCanFire()
        {
            WithFile(path =>
            {
                Seed(path, "CREATE TABLE sink (n INTEGER);",
                    "CREATE TABLE meta (key TEXT PRIMARY KEY, value TEXT NOT NULL);",
                    "CREATE TRIGGER planted AFTER INSERT ON meta BEGIN INSERT INTO sink VALUES (1); END;",
                    "CREATE TRIGGER planted_update AFTER UPDATE ON meta BEGIN INSERT INTO sink VALUES (2); END;");
                var store = new EventStore();
                Assert.ThrowsAny<Exception>(() => store.Open(path));
                Assert.False(store.IsOpen);
                Assert.Contains("trigger", store.LoadError!, StringComparison.OrdinalIgnoreCase);
                Assert.False(store.NeedsPassword);
                Assert.Equal(0L, Scalar(path, "SELECT count(*) FROM sink"));
            });
        }

        [Fact]
        public void ViewStandingInForATableIsRefused()
        {
            WithFile(path =>
            {
                Seed(path, "CREATE TABLE other (id TEXT);",
                    "CREATE INDEX events_range ON other (id);",
                    "CREATE VIEW events AS WITH RECURSIVE n(x) AS (SELECT 1 UNION ALL SELECT x + 1 FROM n) SELECT x AS id FROM n;");
                var store = new EventStore();
                Assert.ThrowsAny<Exception>(() => store.Open(path));
                Assert.Contains("view", store.LoadError!, StringComparison.OrdinalIgnoreCase);
            });
        }

        [Fact]
        public void ReadOnlyOpenRefusesAViewToo()
        {
            WithFile(path =>
            {
                Seed(path, "CREATE TABLE other (id TEXT);", "CREATE VIEW events AS SELECT id FROM other;");
                var store = new EventStore();
                var error = Assert.ThrowsAny<Exception>(() => store.OpenReadOnly(path));
                Assert.Contains("view", error.Message, StringComparison.OrdinalIgnoreCase);
            });
        }

        [Fact]
        public void OrdinaryKillendarStillOpens()
        {
            WithFile(path =>
            {
                var store = new EventStore();
                store.Open(path);
                store.Close();
                store.Open(path);
                Assert.True(store.IsOpen);
                Assert.Null(store.LoadError);
                store.Close();
            });
        }

        private static void Seed(string path, params string[] statements)
        {
            using (var db = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = path, Pooling = false }.ConnectionString))
            {
                db.Open();
                foreach (var sql in statements)
                {
                    using var cmd = db.CreateCommand();
                    cmd.CommandText = sql;
                    cmd.ExecuteNonQuery();
                }
            }
            SqliteConnection.ClearAllPools();
        }

        private static long Scalar(string path, string sql)
        {
            using var db = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = path, Pooling = false }.ConnectionString);
            db.Open();
            using var cmd = db.CreateCommand();
            cmd.CommandText = sql;
            return (long)cmd.ExecuteScalar()!;
        }

        private static void WithFile(Action<string> verify)
        {
            string root = Path.Combine(TestScratch.Root + @"\foreign-kcal", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            _ = new EventStore();   // its static constructor loads the SQLite provider
            try { verify(Path.Combine(root, "foreign.kcal")); }
            finally
            {
                SqliteConnection.ClearAllPools();
                try { Directory.Delete(root, true); } catch (IOException) { }
            }
        }
    }
}
