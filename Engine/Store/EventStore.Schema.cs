using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using Killendar.Models;

namespace Killendar.Services
{
    public partial class EventStore
    {
        // ============================================================
        // Schema
        // ============================================================

        // events_range covers GetInRange, which is the only hot query - every view repaint calls
        // it. Reads currently come from the in-memory mirror, so the index is insurance for the
        // day a query goes back to SQL, and it costs one B-tree on a table of a few thousand rows.
        private const string SchemaSql = @"
CREATE TABLE IF NOT EXISTS events (
    id           TEXT PRIMARY KEY,
    title        TEXT NOT NULL DEFAULT '',
    start_utc    TEXT NOT NULL,
    end_utc      TEXT NOT NULL,
    all_day      INTEGER NOT NULL DEFAULT 0,
    location     TEXT NOT NULL DEFAULT '',
    description  TEXT NOT NULL DEFAULT '',
    attendees    TEXT NOT NULL DEFAULT '',
    categories   TEXT NOT NULL DEFAULT '',
    created_utc  TEXT NOT NULL,
    modified_utc TEXT NOT NULL,
    repeat_freq      INTEGER NOT NULL DEFAULT 0,
    repeat_interval  INTEGER NOT NULL DEFAULT 1,
    repeat_days      TEXT    NOT NULL DEFAULT '',
    repeat_until     TEXT    NOT NULL DEFAULT '',
    repeat_count     INTEGER NOT NULL DEFAULT 0,
    skip_dates       TEXT    NOT NULL DEFAULT '',
    series_id        TEXT    NOT NULL DEFAULT '',
    occurrence_start TEXT    NOT NULL DEFAULT '',
    repeat_time_basis INTEGER NOT NULL DEFAULT 0,
    repeat_anchor TEXT NOT NULL DEFAULT '',
    repeat_zone_id TEXT NOT NULL DEFAULT '',
    repeat_week_start INTEGER NOT NULL DEFAULT 0,
    skip_occurrences TEXT NOT NULL DEFAULT '',
    repeat_until_exact TEXT NOT NULL DEFAULT '',
    occurrence_anchor TEXT NOT NULL DEFAULT '',
    occurrence_basis INTEGER NOT NULL DEFAULT 0,
    occurrence_zone_id TEXT NOT NULL DEFAULT '',
    duration_days INTEGER NOT NULL DEFAULT 0,
    duration_time_ticks INTEGER NOT NULL DEFAULT 0,
    external_uid TEXT NOT NULL DEFAULT '',
    kept_properties TEXT NOT NULL DEFAULT '',
    reminder_minutes INTEGER NOT NULL DEFAULT -1,
    repeat_month_week INTEGER NOT NULL DEFAULT 0,
    extra_dates      TEXT    NOT NULL DEFAULT '',
    repeat_shift     INTEGER NOT NULL DEFAULT 0
);
CREATE INDEX IF NOT EXISTS events_range ON events (start_utc, end_utc);
CREATE TABLE IF NOT EXISTS categories (
    name  TEXT PRIMARY KEY COLLATE NOCASE,
    color TEXT NOT NULL
);
CREATE TABLE IF NOT EXISTS meta (key TEXT PRIMARY KEY, value TEXT NOT NULL);
CREATE TABLE IF NOT EXISTS deleted (
    id          TEXT PRIMARY KEY,
    deleted_utc TEXT NOT NULL,
    title       TEXT NOT NULL DEFAULT '',
    start_utc   TEXT NOT NULL DEFAULT '',
    rows        TEXT NOT NULL
);
CREATE TABLE IF NOT EXISTS templates (
    name        TEXT PRIMARY KEY,
    json        TEXT NOT NULL,
    updated_utc TEXT NOT NULL
);
CREATE TABLE IF NOT EXISTS reminder_state (
    event_id     TEXT NOT NULL,
    occurrence   TEXT NOT NULL,
    dismissed    INTEGER NOT NULL DEFAULT 0,
    snooze_until TEXT NOT NULL DEFAULT '',
    updated_utc  TEXT NOT NULL,
    PRIMARY KEY (event_id, occurrence)
);";

        private void EnsureSchema()
        {
            // Captured BEFORE the CREATE, so the seed below can tell a brand new Killendar from
            // one whose categories the user has already emptied out.
            bool hadCategories = TableExists("categories");
            Exec(SchemaSql);
            EnsureColumns();
            // Seed ONLY when the categories table was just created: customizations and
            // deletions must never resurrect (KillerNotes tags design, same rule).
            if (!hadCategories) SeedDefaultCategories();
            SetMeta("schema_version", SchemaVersion.ToString());
            PurgeDeleted(DateTime.UtcNow);
            PurgeReminderState(DateTime.UtcNow);
            // Stamped once, for forensics on a file that turns up years later. Read straight off
            // the assembly rather than through About.cs, whose version helper is private to
            // MainWindow.
            if (GetMeta("app_version_created") == null)
                SetMeta("app_version_created",
                    typeof(EventStore).Assembly.GetName().Version?.ToString() ?? "0");
        }

        internal bool TableExists(string name)
        {
            using var cmd = _db!.CreateCommand();
            cmd.CommandText = "SELECT count(*) FROM sqlite_master WHERE type='table' AND name = $n";
            cmd.Parameters.AddWithValue("$n", name);
            return (long)cmd.ExecuteScalar()! > 0;
        }

        // Outlook-style starter set in the family palette (the same hexes as the accent row).
        private static readonly (string Name, string Color)[] DefaultCategories =
        [
            ("Red",   "#DD504B"), ("Orange", "#E8962C"), ("Yellow", "#E8D44B"),
            ("Green", "#1EA54C"), ("Blue",   "#50AEE8"), ("Purple", "#B982E3"),
        ];

        private void SeedDefaultCategories()
        {
            if (_db != null) SeedDefaultCategories(_db);
        }

        // Takes the connection explicitly for the same reason Upsert does: the events.json
        // migration builds a database that is not the open one, and it runs SchemaSql itself,
        // so it must seed there or EnsureSchema will later see the table already present and
        // skip the seed - leaving a migrated Killendar with no categories at all.
        private static void SeedDefaultCategories(SqliteConnection db)
        {
            foreach (var (name, color) in DefaultCategories) AddCategory(db, name, color);
        }

        /// <summary>Additive columns from v2 through v12. ALTER-on-open is needed because CREATE TABLE
        /// IF NOT EXISTS never touches an existing table, so a Killendar written by 1.0.0 keeps its
        /// original events table; PRAGMA-checking first keeps this idempotent and cheap.
        ///
        /// Defaults preserve older appointments and their native local recurrence basis.
        /// </summary>
        private void EnsureColumns()
        {
            var have = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            using (var cmd = _db!.CreateCommand())
            {
                cmd.CommandText = "PRAGMA table_info(events)";
                using var r = cmd.ExecuteReader();
                while (r.Read()) have.Add(r.GetString(1));
            }

            void AddColumn(string name, string decl)
            {
                if (!have.Contains(name))
                    Exec("ALTER TABLE events ADD COLUMN " + name + " " + decl);
            }

            AddColumn("categories",       "TEXT NOT NULL DEFAULT ''");
            AddColumn("repeat_freq",      "INTEGER NOT NULL DEFAULT 0");
            AddColumn("repeat_interval",  "INTEGER NOT NULL DEFAULT 1");
            AddColumn("repeat_days",      "TEXT NOT NULL DEFAULT ''");
            AddColumn("repeat_until",     "TEXT NOT NULL DEFAULT ''");
            AddColumn("repeat_count",     "INTEGER NOT NULL DEFAULT 0");
            AddColumn("skip_dates",       "TEXT NOT NULL DEFAULT ''");
            AddColumn("series_id",        "TEXT NOT NULL DEFAULT ''");
            AddColumn("occurrence_start", "TEXT NOT NULL DEFAULT ''");
            AddColumn("repeat_time_basis", "INTEGER NOT NULL DEFAULT 0");
            AddColumn("repeat_anchor", "TEXT NOT NULL DEFAULT ''");
            AddColumn("repeat_zone_id", "TEXT NOT NULL DEFAULT ''");
            AddColumn("repeat_week_start", "INTEGER NOT NULL DEFAULT 0");
            AddColumn("skip_occurrences", "TEXT NOT NULL DEFAULT ''");
            AddColumn("repeat_until_exact", "TEXT NOT NULL DEFAULT ''");
            AddColumn("occurrence_anchor", "TEXT NOT NULL DEFAULT ''");
            AddColumn("occurrence_basis", "INTEGER NOT NULL DEFAULT 0");
            AddColumn("occurrence_zone_id", "TEXT NOT NULL DEFAULT ''");
            AddColumn("duration_days", "INTEGER NOT NULL DEFAULT 0");
            AddColumn("duration_time_ticks", "INTEGER NOT NULL DEFAULT 0");
            AddColumn("external_uid", "TEXT NOT NULL DEFAULT ''");
            AddColumn("kept_properties", "TEXT NOT NULL DEFAULT ''");
            AddColumn("reminder_minutes", "INTEGER NOT NULL DEFAULT -1");
            AddColumn("repeat_month_week", "INTEGER NOT NULL DEFAULT 0");
            AddColumn("extra_dates",      "TEXT NOT NULL DEFAULT ''");
            AddColumn("repeat_shift",     "INTEGER NOT NULL DEFAULT 0");
        }

        private string? GetMeta(string key)
        {
            using var cmd = _db!.CreateCommand();
            cmd.CommandText = "SELECT value FROM meta WHERE key = $k";
            cmd.Parameters.AddWithValue("$k", key);
            return cmd.ExecuteScalar() as string;
        }

        private void SetMeta(string key, string value)
        {
            using var cmd = _db!.CreateCommand();
            cmd.CommandText = "INSERT INTO meta(key, value) VALUES($k, $v) " +
                              "ON CONFLICT(key) DO UPDATE SET value = $v";
            cmd.Parameters.AddWithValue("$k", key);
            cmd.Parameters.AddWithValue("$v", value);
            cmd.ExecuteNonQuery();
        }

        /// <summary>Writes the open file anew, without anything that was deleted from it.</summary>
        internal void Rebuild() => Exec("VACUUM");

        private void Exec(string sql)
        {
            using var cmd = _db!.CreateCommand();
            cmd.CommandText = sql;
            cmd.ExecuteNonQuery();
        }

        // ============================================================
        // Row mapping. UTC on disk, local in memory - see the class remarks.
        // ============================================================

        private const string RoundTrip = "yyyy-MM-ddTHH:mm:ss.fffffffK";

        /// <summary>Formats an appointment boundary for storage. All-day events are floating
        /// calendar dates and MUST NOT be shifted into UTC.</summary>
        private static string ToStore(DateTime local, bool allDay) => allDay
            ? DateTime.SpecifyKind(local, DateTimeKind.Unspecified).ToString(RoundTrip, System.Globalization.CultureInfo.InvariantCulture)
            : local.ToUniversalTime().ToString(RoundTrip, System.Globalization.CultureInfo.InvariantCulture);

        // Parses a stored boundary with the invariant culture. 1.4.0 formatted stamps under the
        // UI culture, and all 20 of its UI cultures write ':' by default, so a row that reads like
        // 10.30.00 only comes from a Windows user whose region matched the UI culture and who
        // changed the time separator to '.' in the region settings. When the plain parse fails,
        // retry with only the HH.mm.ss separators turned back into ':'.
        private static bool TryParseStored(string s, System.Globalization.DateTimeStyles styles, out DateTime result)
        {
            var invariant = System.Globalization.CultureInfo.InvariantCulture;
            if (DateTime.TryParse(s, invariant, styles, out result)) return true;
            string fixedUp = RepairDottedTime(s);
            return fixedUp != s && DateTime.TryParse(fixedUp, invariant, styles, out result);
        }

        // Turns the HH.mm.ss separators of a dotted stamp back into ':' and leaves the fractional
        // seconds alone. A well-formed stamp comes back unchanged.
        private static string RepairDottedTime(string? s)
        {
            string fixedUp = System.Text.RegularExpressions.Regex.Replace(
                s ?? "", @"(?<=T\d{2})\.(?=\d{2}\.\d{2})", ":");
            return System.Text.RegularExpressions.Regex.Replace(
                fixedUp, @"(?<=T\d{2}:\d{2})\.(?=\d{2})", ":");
        }
        private static DateTime FromStore(string s, bool allDay)
        {
            var styles = allDay
                ? System.Globalization.DateTimeStyles.None
                : System.Globalization.DateTimeStyles.AdjustToUniversal |
                  System.Globalization.DateTimeStyles.AssumeUniversal;
            if (!TryParseStored(s, styles, out var dt))
                return default;
            if (allDay) return DateTime.SpecifyKind(dt, DateTimeKind.Unspecified);
            return DateTime.SpecifyKind(dt, DateTimeKind.Utc).ToLocalTime();
        }

        // Created and Modified are already UTC in the model, so they are stored and read straight
        // through with no zone conversion.
        private static string ToStoreUtc(DateTime utc) =>
            (utc.Kind == DateTimeKind.Local ? utc.ToUniversalTime() : utc).ToString(RoundTrip, System.Globalization.CultureInfo.InvariantCulture);

        private static DateTime FromStoreUtc(string s) =>
            TryParseStored(s, System.Globalization.DateTimeStyles.AdjustToUniversal |
                System.Globalization.DateTimeStyles.AssumeUniversal, out var dt)
                ? DateTime.SpecifyKind(dt, DateTimeKind.Utc) : DateTime.UtcNow;

        // Attendees are newline separated. A newline cannot appear in an ICS ATTENDEE value, so
        // there is nothing to escape and nothing round-trips wrong.
        private static string JoinAttendees(IEnumerable<string> a) =>
            string.Join("\n", a.Where(x => !string.IsNullOrWhiteSpace(x)));

        private static List<string> SplitAttendees(string s) =>
            string.IsNullOrEmpty(s)
                ? []
                : [.. s.Split('\n').Where(x => !string.IsNullOrWhiteSpace(x))];

        // ── Repeat columns ────────────────────────────────────────────────────────────────
        // Weekdays and skipped dates are short comma-separated lists rather than side tables:
        // they belong to exactly one appointment, are read whole every time, and are never
        // queried across events. Same reasoning as the categories assignment string.

        private const string DateOnly = "yyyy-MM-dd";

        private static string JoinDays(IEnumerable<DayOfWeek> days) =>
            string.Join(",", days.Select(d => ((int)d).ToString(System.Globalization.CultureInfo.InvariantCulture)));

        private static List<DayOfWeek> SplitDays(string s)
        {
            var list = new List<DayOfWeek>();
            if (string.IsNullOrWhiteSpace(s)) return list;
            foreach (var part in s.Split(','))
            {
                if (int.TryParse(part.Trim(), out int n) && n >= 0 && n <= 6 &&
                    !list.Contains((DayOfWeek)n))
                    list.Add((DayOfWeek)n);
            }
            list.Sort();
            return list;
        }

        // Skipped dates and the until date are calendar DATES, not instants: they are floating,
        // exactly like an all-day event, and must never be shifted into UTC or a user east of
        // Greenwich loses the wrong day.
        private static string JoinDates(IEnumerable<DateTime> dates) =>
            string.Join(",", dates.Select(d => d.Date.ToString(DateOnly,
                System.Globalization.CultureInfo.InvariantCulture)));

        private static List<DateTime> SplitDates(string s)
        {
            var list = new List<DateTime>();
            if (string.IsNullOrWhiteSpace(s)) return list;
            foreach (var part in s.Split(','))
            {
                if (DateTime.TryParseExact(part.Trim(), DateOnly,
                        System.Globalization.CultureInfo.InvariantCulture,
                        System.Globalization.DateTimeStyles.None, out var d))
                    list.Add(d.Date);
            }
            return list;
        }

        private static string ToStoreDate(DateTime? d) => d.HasValue
            ? d.Value.Date.ToString(DateOnly, System.Globalization.CultureInfo.InvariantCulture)
            : "";

        private static DateTime? FromStoreDate(string s) =>
            DateTime.TryParseExact(s, DateOnly, System.Globalization.CultureInfo.InvariantCulture,
                System.Globalization.DateTimeStyles.None, out var d)
                ? d.Date : (DateTime?)null;

        /// <summary>An unknown number reads as "does not repeat". A Killendar written by a LATER
        /// Killendar that has more patterns must not throw here: the appointment still shows, it
        /// just shows once, which is the same honest degradation the .ics importer makes.</summary>
        private static RepeatFreq ToFreq(long n) =>
            n >= (long)RepeatFreq.None && n <= (long)RepeatFreq.Yearly
                ? (RepeatFreq)n : RepeatFreq.None;

        private static Guid? ParseGuid(string s) =>
            Guid.TryParse(s, out var g) ? g : (Guid?)null;

        /// <summary>Empty column reads as null rather than 0001-01-01.</summary>
        private static DateTime? FromStoreNullable(string s, bool allDay) =>
            string.IsNullOrWhiteSpace(s) ? null : FromStore(s, allDay);

        private static string ToStoreExact(DateTime? value) => value.HasValue
            ? DateTime.SpecifyKind(value.Value, value.Value.Kind == DateTimeKind.Utc ? DateTimeKind.Utc : DateTimeKind.Unspecified)
                .ToString(RoundTrip, System.Globalization.CultureInfo.InvariantCulture) : "";

        // Same dotted-time fallback as TryParseStored, for the skipped dates and the exact repeat end.
        private static DateTime? FromStoreExact(string value)
        {
            var invariant = System.Globalization.CultureInfo.InvariantCulture;
            var styles = System.Globalization.DateTimeStyles.RoundtripKind;
            if (DateTime.TryParseExact(value, RoundTrip, invariant, styles, out var stamp)) return stamp;
            string fixedUp = RepairDottedTime(value);
            return fixedUp != value && DateTime.TryParseExact(fixedUp, RoundTrip, invariant, styles, out stamp)
                ? stamp : (DateTime?)null;
        }

        private static string JoinOccurrences(IEnumerable<DateTime> values) => string.Join(",", values.Select(value => ToStore(value, true)));

        private static List<DateTime> SplitOccurrences(string value)
        {
            var result = new List<DateTime>();
            foreach (string part in value.Split(','))
            {
                var parsed = FromStoreExact(part);
                if (parsed.HasValue) result.Add(DateTime.SpecifyKind(parsed.Value, DateTimeKind.Unspecified));
            }
            return result;
        }
    }
}
