using System;
using System.Collections.Generic;
using System.Linq;
using Killendar.Models;

namespace Killendar.Services
{
    public partial class EventStore
    {
        // ============================================================
        // "This and following". The series is cut in two at the chosen date: the first half
        // ends the day before, the second is an identical new series from that date carrying
        // every later single-date edit and skipped date. An edit then goes to the second half
        // as a whole-series edit, so moving, renaming and re-patterning work exactly as they do
        // for a whole series. The second half is a new appointment to other calendars (no
        // imported UID), the way a series split is sent out. One undo step either way.
        // ============================================================

        /// <summary>True for one date of a series that can be split there.</summary>
        public bool CanSplit(CalendarEvent occurrence) =>
            GetSeriesMaster(occurrence) is CalendarEvent master &&
            PatternGives(master, Recurrence.CanonicalOccurrenceStart(master, occurrence));

        /// <summary>True when the pattern itself gives <paramref name="nominal"/>, not an extra date:
        /// a split there starts the later half on a date the pattern can carry on from. Like every
        /// nominal time here, it's on the series' own clock, which can be another place's.</summary>
        private static bool PatternGives(CalendarEvent master, DateTime nominal)
        {
            var pattern = Pattern(master);
            var day = ShownHere(master, nominal).Date;
            var end = day == DateTime.MaxValue.Date ? DateTime.MaxValue : day.AddDays(1);
            return Recurrence.Expand(pattern, day, end).Any(o => o.OccurrenceAnchor == nominal);
        }

        /// <summary>The dates of the pattern alone, as "ends after N times" counts them: no extra
        /// dates, none left out, and each where the pattern puts it, not where a day off moved it.</summary>
        private static CalendarEvent Pattern(CalendarEvent master)
        {
            var pattern = master.Clone();
            pattern.ExtraDates = [];
            pattern.RepeatShift = 0;
            pattern.SkipDates = [];
            pattern.SkipOccurrences = [];
            return pattern;
        }

        /// <summary>A time on the series' own clock, on this computer's.</summary>
        private static DateTime ShownHere(CalendarEvent master, DateTime nominal) =>
            Recurrence.UsesTimeBasis(master) ? Recurrence.FromTimeBasis(master, nominal).ToLocalTime() : nominal;

        /// <summary>Applies an edit to the chosen date and every later one.</summary>
        public void UpdateFollowing(CalendarEvent edited) => Recorded(() =>
        {
            var master = GetSeriesMaster(edited);
            if (master == null) { UpdateSeriesRows(edited); return; }
            var nominal = Recurrence.CanonicalOccurrenceStart(master, edited);
            // An extra date is not a place the pattern can be cut; that edit is to its one date.
            if (!PatternGives(master, nominal)) { SaveOccurrenceRows(edited); return; }
            var split = SplitAt(master, nominal);
            if (split == null) { UpdateSeriesRows(edited); return; }   // the first date: the whole series
            if (split.Failed) return;                                   // nothing changed; LoadError says why
            var tail = split.Tail;
            var forTail = edited.Clone();
            forTail.Id = tail.Id;
            forTail.SeriesId = tail.Id;
            forTail.OccurrenceStart = tail.Start;
            forTail.ExternalUid = "";
            // "Ends after N times" as the series had it means the times left from here on.
            if (forTail.RepeatCount == master.RepeatCount) forTail.RepeatCount = tail.RepeatCount;
            // The extra dates as the series had them: the later half keeps only its own.
            if (forTail.ExtraDates.Select(d => d.Date).OrderBy(d => d).SequenceEqual(master.ExtraDates.Select(d => d.Date).OrderBy(d => d)))
                forTail.ExtraDates = [.. tail.ExtraDates];
            UpdateSeriesRows(forTail);
            if (LoadError != null) Unsplit(split);
        });

        /// <summary>Deletes the chosen date and every later one. Later single-date edits go to
        /// Recently deleted with the rest of what was removed.</summary>
        public void DeleteFollowing(CalendarEvent occurrence) => Recorded(() =>
        {
            var master = GetSeriesMaster(occurrence);
            if (master == null) return;
            var nominal = Recurrence.CanonicalOccurrenceStart(master, occurrence);
            if (!PatternGives(master, nominal)) { DeleteOccurrenceRows(occurrence); return; }
            var split = SplitAt(master, nominal);
            if (split == null) { DeleteSeriesRows(master.Id); return; }   // the first date: the whole series
            if (split.Failed) return;                                      // nothing changed; LoadError says why
            DeleteSeriesRows(split.Tail.Id);
            if (LoadError != null) Unsplit(split);
        });

        /// <summary>A split as written: the rows it replaced, so a failed follow-up can put them back.</summary>
        private sealed class Split
        {
            internal bool Failed;
            internal CalendarEvent Master = null!;
            internal CalendarEvent Tail = null!;
            internal List<CalendarEvent> MovedFrom = [];
        }

        /// <summary>
        /// The edit or delete after a split failed, so the split alone was saved. Puts the series
        /// back as it was, in one write, keeping the first failure's message: the user is told
        /// the change did not happen, and the calendar matches that.
        /// </summary>
        private void Unsplit(Split split)
        {
            string? error = LoadError;
            Commit(() =>
            {
                using var tx = _db!.BeginTransaction();
                Upsert(split.Master);
                foreach (var row in split.MovedFrom) Upsert(row);
                using (var cmd = _db.CreateCommand())
                {
                    cmd.CommandText = "DELETE FROM events WHERE id = $id";
                    cmd.Parameters.AddWithValue("$id", split.Tail.Id.ToString());
                    cmd.ExecuteNonQuery();
                }
                tx.Commit();
            });
            // Commit reloaded the mirror on the first failure and clears the message on success.
            if (LoadError == null) LoadIntoMemory();
            LoadError = error ?? LoadError;
        }

        /// <summary>
        /// Ends <paramref name="master"/> before <paramref name="nominal"/> and starts an identical
        /// series there, moving later edits and skips to it. Null when nominal is the first date,
        /// where there is nothing to split; Failed when the write did not go through.
        /// </summary>
        private Split? SplitAt(CalendarEvent master, DateTime nominal)
        {
            var here = ShownHere(master, nominal);
            bool elsewhere = Recurrence.UsesTimeBasis(master);
            int before = Recurrence.Expand(Pattern(master), master.Start, here).Count(o => o.OccurrenceAnchor < nominal);
            if (before == 0) return null;

            var head = master.Clone();
            var tail = master.Clone();
            tail.Id = Guid.NewGuid();
            tail.ExternalUid = "";
            tail.Start = here;
            if (elsewhere)
            {
                tail.RepeatAnchor = nominal;
                tail.End = (here.ToUniversalTime() + (master.End.ToUniversalTime() - master.Start.ToUniversalTime())).ToLocalTime();
            }
            else tail.End = nominal + (master.End - master.Start);
            if (NominalDuration.SaysEnd(tail)) tail.End = NominalDuration.EndAfterStartChange(tail, tail.Start);
            tail.Created = tail.Modified = head.Modified = DateTime.UtcNow;

            if (master.RepeatCount > 0)
            {
                head.RepeatCount = before;
                tail.RepeatCount = master.RepeatCount - before;
            }
            else
            {
                // The day before, on the series' own clock.
                head.RepeatUntilExact = elsewhere ? Recurrence.FromTimeBasis(master, nominal.Date).AddSeconds(-1) : null;
                head.RepeatUntil = head.RepeatUntilExact?.ToLocalTime().Date ?? nominal.Date.AddDays(-1);
            }
            head.ExtraDates = master.ExtraDates.Where(d => d.Date < nominal.Date).ToList();
            tail.ExtraDates = master.ExtraDates.Where(d => d.Date >= nominal.Date).ToList();
            head.SkipDates = master.SkipDates.Where(d => d.Date < here.Date).ToList();
            tail.SkipDates = master.SkipDates.Where(d => d.Date >= here.Date).ToList();
            head.SkipOccurrences = master.SkipOccurrences.Where(d => d < nominal).ToList();
            tail.SkipOccurrences = master.SkipOccurrences.Where(d => d >= nominal).ToList();

            var moved = new List<CalendarEvent>();
            var movedFrom = new List<CalendarEvent>();
            foreach (var row in _events.Where(e => e.SeriesId == master.Id && e.OccurrenceStart.HasValue))
            {
                if (Recurrence.CanonicalOccurrenceStart(master, row) < nominal) continue;
                movedFrom.Add(row);
                var copy = row.Clone();
                copy.SeriesId = tail.Id;
                copy.Modified = DateTime.UtcNow;
                moved.Add(copy);
            }

            Commit(() =>
            {
                using var tx = _db!.BeginTransaction();
                Upsert(head);
                Upsert(tail);
                foreach (var row in moved) Upsert(row);
                SayTogether(head.Id, tail.Id);
                tx.Commit();
                _cut = (head.Id, tail.Id);
                _events[_events.FindIndex(e => e.Id == master.Id)] = head;
                _events.Add(tail);
                foreach (var row in moved) _events[_events.FindIndex(e => e.Id == row.Id)] = row;
            });
            return new Split { Failed = LoadError != null, Master = master, Tail = tail, MovedFrom = movedFrom };
        }

        /// <summary>The two halves of the change that's being recorded, for its undo step.</summary>
        private (Guid Head, Guid Tail)? _cut;

        /// <summary>For sync: these two make sense only together, and nothing in their rows says so.
        /// It stays until they were reported.</summary>
        private void SayTogether(Guid head, Guid tail)
        {
            if (!TableExists("sync_with")) return;
            using var cmd = _db!.CreateCommand();
            cmd.CommandText = "INSERT INTO sync_with(row, other) VALUES ($row, $other)";
            cmd.Parameters.AddWithValue("$row", tail.ToString());
            cmd.Parameters.AddWithValue("$other", head.ToString());
            cmd.ExecuteNonQuery();
        }
    }
}
