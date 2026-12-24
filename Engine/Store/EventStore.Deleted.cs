using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using Killendar.Models;

namespace Killendar.Services
{
    /// <summary>One deletion that can still be put back.</summary>
    public sealed class DeletedItem
    {
        public Guid Id { get; internal set; }
        public DateTime DeletedUtc { get; internal set; }
        public string Title { get; internal set; } = "";
        public DateTime Start { get; internal set; }
        public bool AllDay { get; internal set; }
        /// <summary>Rows the deletion removed: 1 for an appointment, more for a series with
        /// single-date edits.</summary>
        public int Rows { get; internal set; }
    }

    public partial class EventStore
    {
        // ============================================================
        // Recently deleted. Deleting an appointment or a whole series also files its rows in the
        // `deleted` table of the same .kcal, so they are encrypted with the calendar and travel
        // with it. Undo covers the session; this covers the next 30 days and a restart. Removing
        // one date of a series is not a deletion here: it only adds a skip to the series, which
        // undo reverses.
        // ============================================================

        internal static readonly TimeSpan DeletedRetention = TimeSpan.FromDays(30);

        private static readonly JsonSerializerOptions DeletedJson = EngineJson.Stored;

        /// <summary>Files rows in the trash. Called inside the deleting transaction, so the two
        /// can never disagree.</summary>
        private void Trash(List<CalendarEvent> rows)
        {
            if (rows.Count > 0) Trash(new[] { rows });
        }

        /// <summary>Several deletions at once, each an entry of its own.</summary>
        private void Trash(IReadOnlyCollection<List<CalendarEvent>> deletions)
        {
            // Deleted again after an undo: the newer filing replaces the older, stale one.
            var ids = new HashSet<Guid>(deletions.SelectMany(d => d).Select(r => r.Id));
            var superseded = new List<string>();
            using (var find = _db!.CreateCommand())
            {
                find.CommandText = "SELECT id, rows FROM deleted";
                using var r = find.ExecuteReader();
                while (r.Read())
                    if (Rows(r.GetString(1)).Any(row => ids.Contains(row.Id))) superseded.Add(r.GetString(0));
            }
            foreach (var old in superseded)
            {
                using var drop = _db.CreateCommand();
                drop.CommandText = "DELETE FROM deleted WHERE id = $id";
                drop.Parameters.AddWithValue("$id", old);
                drop.ExecuteNonQuery();
            }
            foreach (var rows in deletions) TrashEntry(rows);
        }

        private void TrashEntry(List<CalendarEvent> rows)
        {
            var head = rows.FirstOrDefault(r => !r.IsOverride) ?? rows[0];
            using var cmd = _db!.CreateCommand();
            cmd.CommandText = "INSERT INTO deleted(id, deleted_utc, title, start_utc, rows) VALUES ($id, $at, $ti, $st, $rows)";
            cmd.Parameters.AddWithValue("$id", Guid.NewGuid().ToString());
            cmd.Parameters.AddWithValue("$at", DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture));
            cmd.Parameters.AddWithValue("$ti", head.Title ?? "");
            cmd.Parameters.AddWithValue("$st", head.Start.ToUniversalTime().ToString("o", CultureInfo.InvariantCulture));
            cmd.Parameters.AddWithValue("$rows", ForDeleted(rows));
            cmd.ExecuteNonQuery();
        }

        /// <summary>The text that the rows are filed as. A moment is written with this computer's offset, and a day or a
        /// time on some clock without it, or a computer in another time zone would read the day before.</summary>
        private static string ForDeleted(List<CalendarEvent> rows)
        {
            static DateTime Moment(DateTime time) => time.Kind == DateTimeKind.Unspecified ? DateTime.SpecifyKind(time, DateTimeKind.Local) : time;
            static DateTime Clock(DateTime time) => DateTime.SpecifyKind(time, DateTimeKind.Unspecified);
            return JsonSerializer.Serialize([.. rows.Select(row =>
            {
                var copy = row.Clone();
                (copy.Start, copy.End) = row.AllDay ? (Clock(row.Start), Clock(row.End)) : (Moment(row.Start), Moment(row.End));
                bool date = row.OccurrenceAnchor.HasValue ? row.OccurrenceBasis == OccurrenceTimeBasis.Date : row.AllDay;
                if (row.OccurrenceStart is { } original) copy.OccurrenceStart = date ? Clock(original) : Moment(original);
                if (row.OccurrenceAnchor is { } anchor) copy.OccurrenceAnchor = Clock(anchor);
                if (row.RepeatAnchor is { } first) copy.RepeatAnchor = Clock(first);
                if (row.RepeatUntil is { } until) copy.RepeatUntil = Clock(until);
                copy.SkipDates = [.. row.SkipDates.Select(Clock)]; copy.SkipOccurrences = [.. row.SkipOccurrences.Select(Clock)]; copy.ExtraDates = [.. row.ExtraDates.Select(Clock)];
                return copy;
            })], DeletedJson.For<List<CalendarEvent>>());
        }

        /// <summary>Newest first. A deletion whose appointment is already back (undone) is not
        /// listed: restoring it would add nothing.</summary>
        public List<DeletedItem> ListDeleted()
        {
            var list = new List<DeletedItem>();
            if (_db == null || !TableExists("deleted")) return list;
            var present = new HashSet<Guid>(_events.Select(e => e.Id));
            using var cmd = _db.CreateCommand();
            cmd.CommandText = "SELECT id, deleted_utc, title, start_utc, rows FROM deleted ORDER BY deleted_utc DESC";
            using var r = cmd.ExecuteReader();
            while (r.Read())
            {
                var rows = Rows(r.GetString(4));
                if (rows.Count == 0 || rows.All(row => present.Contains(row.Id))) continue;
                list.Add(new DeletedItem
                {
                    Id = Guid.Parse(r.GetString(0)),
                    DeletedUtc = DateTime.Parse(r.GetString(1), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind),
                    Title = r.GetString(2),
                    Start = DateTime.Parse(r.GetString(3), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind).ToLocalTime(),
                    Rows = rows.Count,
                    AllDay = (rows.FirstOrDefault(row => !row.IsOverride) ?? rows[0]).AllDay,
                });
            }
            return list;
        }

        /// <summary>Puts a deletion's rows back, skipping any already present, and removes the
        /// entry. It is an ordinary change, so Ctrl+Z takes it away again.</summary>
        public bool RestoreDeleted(Guid id) => Recorded(() =>
        {
            if (_db == null) return false;
            List<CalendarEvent> rows;
            using (var read = _db.CreateCommand())
            {
                read.CommandText = "SELECT rows FROM deleted WHERE id = $id";
                read.Parameters.AddWithValue("$id", id.ToString());
                if (read.ExecuteScalar() is not string json) return false;
                rows = Rows(json);
            }
            var present = new HashSet<Guid>(_events.Select(e => e.Id));
            var back = rows.Where(row => !present.Contains(row.Id)).ToList();
            foreach (var row in back) SayLastMoment(row);   // it may be from before 2.0.2
            // The series can be here already, because somebody changed it on another device while it was deleted here.
            foreach (var row in back.Where(r => r.IsOverride && !back.Any(b => b.Id == r.SeriesId)).ToList()) if (!HasRoomFor(row)) StandAlone(row);
            return Commit(() =>
            {
                using (var tx = _db.BeginTransaction())
                {
                    foreach (var row in back) Upsert(row);
                    using var remove = _db.CreateCommand();
                    remove.CommandText = "DELETE FROM deleted WHERE id = $id";
                    remove.Parameters.AddWithValue("$id", id.ToString());
                    remove.ExecuteNonQuery();
                    tx.Commit();
                }
                _events.AddRange(back);
            });
        });

        /// <summary>True if the row's series still repeats, has that date, and no other row stands for it.</summary>
        private bool HasRoomFor(CalendarEvent row)
        {
            if (_events.FirstOrDefault(e => e.Id == row.SeriesId) is not { IsSeries: true } series || !row.OccurrenceStart.HasValue) return false;
            try
            {
                long date = Recurrence.OccurrenceKey(series, row);
                return Recurrence.GeneratesCanonicalStart(series, Recurrence.CanonicalOccurrenceStart(series, row)) &&
                    !_events.Any(e => e.SeriesId == series.Id && e.OccurrenceStart.HasValue && Recurrence.OccurrenceKey(series, e) == date);
            }
            catch (Exception ex) when (Recurrence.CantTell(ex)) { return false; }
        }

        /// <summary>A changed date without its series is an appointment of its own. Otherwise nobody could edit it.</summary>
        private static void StandAlone(CalendarEvent row)
        {
            row.SeriesId = null;
            row.OccurrenceStart = row.OccurrenceAnchor = null;
            row.OccurrenceBasis = OccurrenceTimeBasis.Date;
            row.OccurrenceZoneId = "";
            if (Recurrence.UsesTimeBasis(row)) row.RepeatAnchor = Recurrence.ToTimeBasis(row, row.Start);
        }

        /// <summary>Drops entries past the retention period. Runs when a calendar opens.</summary>
        internal void PurgeDeleted(DateTime nowUtc)
        {
            if (_db == null || !TableExists("deleted")) return;
            using var cmd = _db.CreateCommand();
            cmd.CommandText = "DELETE FROM deleted WHERE deleted_utc < $cut";
            cmd.Parameters.AddWithValue("$cut", (nowUtc - DeletedRetention).ToString("o", CultureInfo.InvariantCulture));
            cmd.ExecuteNonQuery();
        }

        private static List<CalendarEvent> Rows(string json)
        {
            try { return JsonSerializer.Deserialize(json, DeletedJson.For<List<CalendarEvent>>()) ?? []; }
            catch (JsonException) { return []; }
        }
    }
}
