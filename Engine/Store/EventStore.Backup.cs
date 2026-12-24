using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Data.Sqlite;

namespace Killendar.Services
{
    /// <summary>One verified snapshot in the Backups folder beside its calendar.</summary>
    public sealed record BackupInfo(string Path, DateTime Taken);

    public partial class EventStore
    {
        // ============================================================
        // Backups. A snapshot is exported through sqlcipher_export under the calendar's own key,
        // reopened and counted before it is given its final name, and only then are older ones
        // pruned. A backup that fails never costs an earlier one.
        // ============================================================

        private const string BackupStamp = "yyyy-MM-dd HHmmss";
        private const int DailyKept = 7, WeeklyKept = 4;

        /// <summary>The daily backup still reading the file, if any. Close waits for it, so a
        /// rename, password change or switch never finds the file held open.</summary>
        private Task? _backgroundBackup;

        /// <summary>Waits for a running daily backup to let go of the file.</summary>
        private void WaitForBackgroundBackup()
        {
            var running = _backgroundBackup;
            _backgroundBackup = null;
            try { running?.Wait(TimeSpan.FromSeconds(60)); } catch (AggregateException) { /* reported through LastBackupError */ }
        }

        /// <summary>Why the last backup failed; null after one that verified.</summary>
        private volatile string? _lastBackupError;

        /// <summary>Why the most recent backup failed, or null. Written by the background backup
        /// too, so a caller that needs ITS backup's outcome reads BackupIfDueWithErrorAsync.</summary>
        public string? LastBackupError { get => _lastBackupError; private set => _lastBackupError = value; }

        private string BackupDir => BackupDirFor(_file);

        internal static string BackupDirFor(string calendarPath) =>
            Path.Combine(Path.GetDirectoryName(calendarPath) ?? DataDir, "Backups");

        /// <summary>This calendar's backups, newest first.</summary>
        public List<BackupInfo> ListBackups() => ListBackupsFor(_file);

        /// <summary>The backups of the calendar at calendarPath, newest first. Manage Killendars
        /// uses this while the store is closed.</summary>
        public static List<BackupInfo> ListBackupsFor(string calendarPath)
        {
            if (string.IsNullOrEmpty(calendarPath)) return [];
            string dir = BackupDirFor(calendarPath);
            if (!Directory.Exists(dir)) return [];
            string prefix = Path.GetFileNameWithoutExtension(calendarPath) + " ";
            var found = new List<BackupInfo>();
            foreach (var path in Directory.GetFiles(dir, "*" + Extension))
            {
                string stem = Path.GetFileNameWithoutExtension(path);
                if (!stem.StartsWith(prefix, FileNames.Comparison)) continue;
                if (DateTime.TryParseExact(stem.Substring(prefix.Length), BackupStamp,
                        CultureInfo.InvariantCulture, DateTimeStyles.None, out var taken))
                    found.Add(new BackupInfo(path, taken));
            }
            return found.OrderByDescending(b => b.Taken).ToList();
        }

        /// <summary>The first open of each day takes a backup; later opens that day do not.</summary>
        public string? BackupIfDue(DateTime now) =>
            ListBackups().Any(b => b.Taken.Date == now.Date) ? null : BackupNow(now);

        /// <summary>
        /// The daily backup, on a worker thread so a large calendar opens without waiting for it.
        /// It reads the file through a connection of its own - the app's connection is never shared
        /// across threads - and SQLite's file locking keeps it consistent beside the app's writes.
        /// Completes with the backup's path, or null when none was due or it failed (then
        /// LastBackupError says why).
        /// </summary>
        public Task<string?> BackupIfDueAsync(DateTime now) =>
            BackupIfDueWithErrorAsync(now).ContinueWith(t => t.Result.Path, TaskScheduler.Default);

        /// <summary>The daily backup with its own outcome: the path written, or the error.</summary>
        public Task<(string? Path, string? Error)> BackupIfDueWithErrorAsync(DateTime now) =>
            _db == null || ListBackups().Any(b => b.Taken.Date == now.Date) ? Task.FromResult<(string?, string?)>((null, null)) : BackupWithErrorAsync(now);

        /// <summary>One more backup, however many there are from today. The window goes on meanwhile.</summary>
        internal Task<(string? Path, string? Error)> BackupWithErrorAsync(DateTime now)
        {
            if (_db == null) return Task.FromResult<(string?, string?)>((null, null));
            if (LoadError != null)
            {
                LastBackupError = LoadError;
                return Task.FromResult<(string?, string?)>((null, LoadError));
            }
            string file = _file;
            string? password = _password;
            var before = _backgroundBackup;   // two at once could write one file
            var work = Task.Run<(string?, string?)>(() =>
            {
                try
                {
                    before?.Wait();
                    var cs =new SqliteConnectionStringBuilder
                        { DataSource = file, Mode = SqliteOpenMode.ReadWriteCreate, Pooling = false };
                    // ReadWriteCreate: ATTACH creates the backup file under the same flags.
                    if (!string.IsNullOrEmpty(password)) cs.Password = password;
                    using var source = new SqliteConnection(cs.ToString());
                    source.Open();
                    string written = WriteBackup(source, file, password, now);
                    LastBackupError = null;
                    return (written, null);
                }
                catch (Exception ex)
                {
                    LastBackupError = ex.Message;
                    return (null, ex.Message);
                }
            });
            _backgroundBackup = work;
            return work;
        }

        /// <summary>Takes a verified backup and prunes the old ones. Returns its path, or null with
        /// LastBackupError set. Never throws: a backup is a safety net, not a reason to stop.</summary>
        public string? BackupNow(DateTime now) => BackupNowWithError(now).Path;

        /// <summary>BackupNow with its own outcome. The safety backups before a password change and
        /// an import read the error from here rather than LastBackupError, which the daily backup
        /// and the rekey pass also write.</summary>
        private (string? Path, string? Error) BackupNowWithError(DateTime now)
        {
            if (_db == null) return (null, null);
            if (LoadError != null)
            {
                LastBackupError = LoadError;   // a calendar that failed to load is not backed up over a good copy
                return (null, LoadError);
            }
            lock (_writeGate)
            {
                try
                {
                    string written = WriteBackup(_db, _file, _password, now);
                    LastBackupError = null;
                    return (written, null);
                }
                catch (Exception ex)
                {
                    LastBackupError = ex.Message;
                    return (null, ex.Message);
                }
            }
        }

        /// <summary>Exports, verifies and names one backup of <paramref name="file"/> read through
        /// <paramref name="source"/>, then prunes. Throws, leaving earlier backups as they were.</summary>
        private static string WriteBackup(SqliteConnection source, string file, string? password, DateTime now)
        {
            string dir = BackupDirFor(file);
            string final = Path.Combine(dir,
                Path.GetFileNameWithoutExtension(file) + " " + now.ToString(BackupStamp, CultureInfo.InvariantCulture) + Extension);
            Directory.CreateDirectory(dir);
            string staged = final + ".partial";
            ExportVerified(source, staged, password);
            // Same second: the newer copy wins, but the earlier one is only set aside until
            // the newer is in place, so a failed move costs nothing.
            string aside = final + ".old";
            try
            {
                TryDelete(aside);
                if (File.Exists(final)) File.Move(final, aside);
                File.Move(staged, final);
                TryDelete(aside);
            }
            catch
            {
                TryDelete(staged);
                try { if (!File.Exists(final) && File.Exists(aside)) File.Move(aside, final); } catch { /* best effort */ }
                throw;
            }
            Prune(file);
            return final;
        }

        /// <summary>Backups the last password change could not rewrite, which still open with the
        /// old password (or none). Empty when every one was rewritten.</summary>
        public List<string> BackupsNotRekeyed { get; } = [];

        /// <summary>After a password change, rewrites every backup under the new key, so a
        /// calendar that was just encrypted leaves no readable copy behind and an old password
        /// opens nothing. A backup that cannot be rewritten is left as it was and reported.</summary>

        /// <summary>Moves a rewritten backup into place. A test seam for a move that fails.</summary>
        internal Action<string, string> RekeyMove { get; set; } = File.Move;

        private void RekeyBackups(string calendarPath, string? oldPassword, string? newPassword)
        {
            BackupsNotRekeyed.Clear();
            SweepRekeyLeftovers(calendarPath, BackupsNotRekeyed);
            foreach (var backup in ListBackupsFor(calendarPath))
            {
                string staged = backup.Path + ".rekey";
                string aside = backup.Path + ".rekey-old";
                bool keepStaged = false;
                bool published = false;
                try
                {
                    using (var source = new SqliteConnection(new SqliteConnectionStringBuilder
                        { DataSource = backup.Path, Password = oldPassword ?? "", Pooling = false }.ToString()))
                    {
                        source.Open();
                        ExportVerified(source, staged, newPassword);
                    }
                    // The original is only set aside until the rewrite is in place, so a failed
                    // move costs nothing; if even the put-back fails, the rewrite is kept too.
                    File.Delete(aside);
                    File.Move(backup.Path, aside);
                    try { RekeyMove(staged, backup.Path); }
                    catch
                    {
                        try { File.Move(aside, backup.Path); }
                        catch { keepStaged = true; }
                        throw;
                    }
                    published = true;
                    File.Delete(aside);
                }
                catch (Exception ex)
                {
                    if (!keepStaged) TryDelete(staged);
                    LastBackupError = ex.Message;
                    string retained = published || keepStaged ? aside : backup.Path;
                    if (!BackupsNotRekeyed.Contains(retained)) BackupsNotRekeyed.Add(retained);
                    if (!published && File.Exists(aside) && !BackupsNotRekeyed.Contains(aside))
                        BackupsNotRekeyed.Add(aside);
                }
            }
        }

        /// <summary>Exports source into a new file under key, then reopens that file and checks it
        /// holds every row the source does, table by table. Throws, leaving no file, when it does not.</summary>
        private static void ExportVerified(SqliteConnection source, string destination, string? key)
        {
            TryDelete(destination);
            try
            {
                using (var attach = source.CreateCommand())
                {
                    attach.CommandText = "ATTACH DATABASE $file AS backup KEY $key";
                    attach.Parameters.AddWithValue("$file", destination);
                    attach.Parameters.AddWithValue("$key", key ?? "");
                    attach.ExecuteNonQuery();
                }
                Dictionary<string, long> counts;
                bool failed = false;
                try
                {
                    // One read transaction around the counts and the export (ATTACH cannot run
                    // inside one, so it comes first): the daily backup reads beside the app, and
                    // every table is copied and counted from the same moment, whatever is saved meanwhile.
                    using (var begin = source.CreateCommand()) { begin.CommandText = "BEGIN"; begin.ExecuteNonQuery(); }
                    try
                    {
                        counts = CountTables(source, "main");
                        using var export = source.CreateCommand();
                        export.CommandText = "SELECT sqlcipher_export('backup')";
                        export.ExecuteNonQuery();
                        using var end = source.CreateCommand();
                        end.CommandText = "COMMIT";
                        end.ExecuteNonQuery();
                    }
                    catch
                    {
                        // SQLite may already have rolled back (a full disk or an I/O error does);
                        // either way the export's own error is the one reported, not this cleanup's.
                        try
                        {
                            using var rollback = source.CreateCommand();
                            rollback.CommandText = "ROLLBACK";
                            rollback.ExecuteNonQuery();
                        }
                        catch (SqliteException) { }
                        throw;
                    }
                }
                catch
                {
                    failed = true;
                    throw;
                }
                finally
                {
                    // A DETACH that fails after an earlier failure must not replace that failure.
                    try
                    {
                        using var detach = source.CreateCommand();
                        detach.CommandText = "DETACH DATABASE backup";
                        detach.ExecuteNonQuery();
                    }
                    catch (SqliteException) when (failed) { }
                }

                var check = new SqliteConnectionStringBuilder
                    { DataSource = destination, Mode = SqliteOpenMode.ReadOnly, Pooling = false };
                if (!string.IsNullOrEmpty(key)) check.Password = key;
                using var copy = new SqliteConnection(check.ToString());
                copy.Open();
                using var verify = copy.CreateCommand();
                verify.CommandText = "PRAGMA integrity_check";
                if (!string.Equals(verify.ExecuteScalar() as string, "ok", StringComparison.Ordinal))
                    throw new IOException("The backup failed its integrity check.");
                var copied = CountTables(copy, "main");
                foreach (var table in counts)
                    if (!copied.TryGetValue(table.Key, out long rows) || rows != table.Value)
                        throw new IOException("The backup is missing rows from " + table.Key + ".");
            }
            catch
            {
                TryDelete(destination);
                throw;
            }
        }

        /// <summary>Keeps every backup of the latest day, the newest of each of the six days before it
        /// that have one, and the newest of each of the four weeks before those.</summary>
        private static void Prune(string file)
        {
            SweepRekeyLeftovers(file);
            var all = ListBackupsFor(file);
            var days = all.GroupBy(b => b.Taken.Date).Take(DailyKept).ToList();
            var keep = new HashSet<string>(days.Select(d => d.First().Path), FileNames.Comparer);
            if (days.Count > 0) keep.UnionWith(days[0].Select(b => b.Path));   // today's stay until tomorrow
            var dailyDates = new HashSet<DateTime>(days.Select(d => d.Key));
            foreach (var week in all.Where(b => !dailyDates.Contains(b.Taken.Date))
                                    .GroupBy(b => WeekOf(b.Taken)).Take(WeeklyKept))
                keep.Add(week.First().Path);
            foreach (var old in all.Where(b => !keep.Contains(b.Path)))
                TryDelete(old.Path);
        }

        /// <summary>A deleted calendar's backups go with it: the delete promises the appointments
        /// are gone, and a new calendar of the same name must not inherit them.</summary>
        private static void DeleteBackups(string calendarPath)
        {
            SweepRekeyLeftovers(calendarPath);
            foreach (var backup in ListBackupsFor(calendarPath)) TryDelete(backup.Path);
        }

        /// <summary>
        /// Settles what a rekey pass that died between its two moves left behind. A .rekey-old
        /// whose backup is missing is that backup, set aside under the previous key: it is put
        /// back, so it is listed, pruned and rewritten like any other, because it may be the only
        /// copy of that day. One whose backup is in place is a stale copy under the previous key
        /// and is deleted, as is a staged .rekey beside a backup that is in place.
        /// </summary>
        private static void SweepRekeyLeftovers(string calendarPath, List<string>? retained = null)
        {
            if (string.IsNullOrEmpty(calendarPath)) return;
            string dir = BackupDirFor(calendarPath);
            if (!Directory.Exists(dir)) return;
            string prefix = Path.GetFileNameWithoutExtension(calendarPath) + " ";
            foreach (string suffix in new[] { ".rekey-old", ".rekey" })
            {
                string[] leftovers;
                try { leftovers = Directory.GetFiles(dir, "*" + Extension + suffix); }
                catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { return; }
                foreach (string leftover in leftovers)
                {
                    if (!leftover.EndsWith(suffix, StringComparison.OrdinalIgnoreCase)) continue;
                    string backup = leftover.Substring(0, leftover.Length - suffix.Length);
                    string stem = Path.GetFileNameWithoutExtension(backup);
                    if (!stem.StartsWith(prefix, FileNames.Comparison) ||
                        !DateTime.TryParseExact(stem.Substring(prefix.Length), BackupStamp,
                            CultureInfo.InvariantCulture, DateTimeStyles.None, out _)) continue;
                    if (File.Exists(backup)) TryDelete(leftover);
                    else if (suffix == ".rekey-old")
                    {
                        try { File.Move(leftover, backup); } catch { /* best effort; tried again next pass */ }
                    }
                    if (suffix == ".rekey-old" && File.Exists(leftover) && retained != null && !retained.Contains(leftover))
                        retained.Add(leftover);
                }
            }
        }

        /// <summary>Renames a calendar's backups along with it, so they stay listed under it.</summary>
        private static void RenameBackups(string oldPath, string newPath)
        {
            string stem = Path.GetFileNameWithoutExtension(newPath) + " ";
            foreach (var backup in ListBackupsFor(oldPath))
            {
                string target = Path.Combine(Path.GetDirectoryName(backup.Path)!,
                    stem + backup.Taken.ToString(BackupStamp, CultureInfo.InvariantCulture) + Extension);
                try { if (!File.Exists(target)) File.Move(backup.Path, target); } catch { /* best effort */ }
            }
        }

        private static DateTime WeekOf(DateTime taken) =>
            taken.Date.AddDays(-(((int)taken.DayOfWeek + 6) % 7));   // the Monday that starts it

        /// <summary>Rows in every table of a schema, by table name.</summary>
        private static Dictionary<string, long> CountTables(SqliteConnection db, string schema)
        {
            var names = new List<string>();
            using (var list = db.CreateCommand())
            {
                list.CommandText = "SELECT name FROM " + schema + ".sqlite_master WHERE type = 'table' AND name NOT LIKE 'sqlite_%'";
                using var r = list.ExecuteReader();
                while (r.Read()) names.Add(r.GetString(0));
            }
            var counts = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
            foreach (var name in names)
            {
                using var count = db.CreateCommand();
                count.CommandText = "SELECT count(*) FROM " + schema + ".\"" + name.Replace("\"", "\"\"") + "\"";
                counts[name] = (long)count.ExecuteScalar()!;
            }
            return counts;
        }

        private static void TryDelete(string path)
        {
            try { if (File.Exists(path)) File.Delete(path); } catch { /* best effort */ }
        }
    }
}
