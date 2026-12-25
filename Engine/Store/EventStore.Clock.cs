using System;
using System.Collections.Generic;
using System.Linq;
using Killendar.Models;
using TimeZoneConverter;

namespace Killendar.Services
{
    public partial class EventStore
    {
        // ============================================================
        // Which clock a series repeats on. A start is stored as a moment, but a skipped date, a
        // changed date's original start and the weekdays are times on a clock, and a series made
        // here doesn't say whose: it means the clock of the computer it was made on. The file
        // keeps that place's zone. Opened by a computer on another clock, such series are first
        // written down as kept on the clock they were made on, the way an imported series is.
        // ============================================================

        private const string ClockKey = "clock_zone";

        /// <summary>The zone this computer was in when the rows were read. Their times in memory are on its clock.</summary>
        private string _readIn = "";

        /// <summary>For a program that stays open while the computer travels: reads the calendar again if
        /// the computer is in another time zone now. Until then, every time shown is the old place's,
        /// and saving an appointment would move it. Call it now and then, and when a phone app comes back.</summary>
        internal bool FollowClock()
        {
            if (_db == null || IsImporting || _unpublished) return false;
            TimeZoneInfo.ClearCachedData();   // .NET goes on with the zone it started in
            if (_readIn == TimeZoneInfo.Local.Id) return false;
            try { lock (_writeGate) SaveClocks(LoadIntoMemory()); }
            catch (Exception ex) { LoadError = ex.Message; return false; }
            Changed?.Invoke();
            return true;
        }

        /// <summary>For the tests: a calendar that was opened while this computer was in another zone.</summary>
        internal void OpenAsIfIn(string path, string zone)
        {
            _db = new Microsoft.Data.Sqlite.SqliteConnection(Cs(path, null));
            _db.Open();
            (_file, _readIn, _fileVersion) = (path, zone, FileVersion());
        }

        /// <summary>This computer's zone under the name every system knows.</summary>
        internal static string ClockHere => ClockName(TimeZoneInfo.Local.Id);

        private static string ClockName(string id) => TZConvert.TryWindowsToIana(id, out var iana) ? iana : id;

        /// <summary>True when two names mean one clock: Windows has one zone for several places.</summary>
        internal static bool SameClock(string a, string b) => string.Equals(ClockName(a), ClockName(b), StringComparison.OrdinalIgnoreCase) ||
            (TZConvert.TryIanaToWindows(ClockName(a), out var x) && TZConvert.TryIanaToWindows(ClockName(b), out var y) && x == y);

        /// <summary>One name for all places that share a clock, because Windows knows only one of them.</summary>
        private static string Common(string zone) => TZConvert.TryIanaToWindows(ClockName(zone), out var windows) && TZConvert.TryWindowsToIana(windows, out var common) ? common : zone;

        /// <summary>The rows of a series on the clock of the place it was made, wherever this computer is.
        /// Returns the ones that had to change. A file from before 2.0.2 names no place, so it's taken for this one.</summary>
        private List<CalendarEvent> KeepClocks(List<CalendarEvent> rows)
        {
            // Those keep what the file says, also when the file comes from a third place.
            var unknown = rows.Where(row => !Knows(row.RepeatZoneId) || !Knows(row.OccurrenceZoneId)).ToList();
            foreach (var row in unknown) ToThisClock(row);
            string? made = TableExists("meta") ? GetMeta(ClockKey) : null;
            if (made != null && (SameClock(made, ClockHere) || TimeZones.Find(made) == null)) made = null;
            var known = unknown.Count == 0 ? rows : [.. rows.Except(unknown)];
            var changed = known.Where(row => SayLastMoment(row, made)).ToList();
            if (made != null) changed.AddRange(SetClocks(known, made));
            return changed;
        }

        /// <summary>The series that were on the clock of <paramref name="made"/> without saying so, with their changed dates.</summary>
        private static List<CalendarEvent> SetClocks(List<CalendarEvent> rows, string made)
        {
            var changed = new List<CalendarEvent>();
            foreach (var master in rows.Where(OnThisClock).ToList())
            {
                SetClock(master, Common(made));
                changed.Add(master);
                foreach (var row in rows.Where(e => e.SeriesId == master.Id))
                {
                    SetClock(row, master);
                    changed.Add(row);
                }
            }
            // A changed date can say less than its series does, for example when it came back from Recently deleted.
            foreach (var row in rows.Where(e => e.OccurrenceAnchor.HasValue && e.OccurrenceBasis == OccurrenceTimeBasis.Floating))
            {
                var place = new CalendarEvent { RepeatTimeBasis = RecurrenceTimeBasis.SourceZone, RepeatZoneId = Common(made) };
                Recurrence.SetOccurrenceIdentity(row, place, row.OccurrenceAnchor!.Value);
                changed.Add(row);
            }
            return changed;
        }

        /// <summary>The same for what's in Recently deleted.</summary>
        private void SetDeletedClocks(string made)
        {
            if (!TableExists("deleted")) return;
            var texts = new List<(string Id, string Rows)>();
            using (var read = _db!.CreateCommand())
            {
                read.CommandText = "SELECT id, rows FROM deleted";
                using var r = read.ExecuteReader();
                while (r.Read()) texts.Add((r.GetString(0), r.GetString(1)));
            }
            foreach (var (id, text) in texts)
            {
                var rows = Rows(text);
                if (SetClocks(rows, made).Count == 0) continue;
                using var write = _db.CreateCommand();
                write.CommandText = "UPDATE deleted SET rows = $rows WHERE id = $id";
                write.Parameters.AddWithValue("$rows", ForDeleted(rows));
                write.Parameters.AddWithValue("$id", id);
                write.ExecuteNonQuery();
            }
        }

        private static bool Knows(string? zone) => string.IsNullOrEmpty(zone) || TimeZones.Find(zone) != null;

        /// <summary>For a place that only a newer system knows, or nothing could be shown at all. Only in memory: the file keeps
        /// what it says until somebody edits that series here.</summary>
        private static void ToThisClock(CalendarEvent row)
        {
            row.SkipOccurrences = [.. row.SkipOccurrences.Select(s => s.Date + row.Start.TimeOfDay)];
            row.RepeatTimeBasis = RecurrenceTimeBasis.Local;
            row.RepeatAnchor = row.OccurrenceAnchor = null;
            row.RepeatZoneId = row.OccurrenceZoneId = "";
            row.OccurrenceBasis = OccurrenceTimeBasis.Date;
        }

        private static bool OnThisClock(CalendarEvent ev) => ev.IsSeries && !ev.AllDay && !Recurrence.UsesTimeBasis(ev);

        /// <summary>A series on another place's clock that ends on a day says at which moment that day is over, or
        /// every computer would take it for a day on its own calendar. It's a day where somebody chose it: in
        /// <paramref name="zone"/>, or here. True if it hadn't said so.</summary>
        private static bool SayLastMoment(CalendarEvent ev, string? zone = null)
        {
            if (!ev.IsSeries || !Recurrence.UsesTimeBasis(ev) || ev.RepeatUntilExact.HasValue || ev.RepeatUntil is not DateTime last || last.Date >= DateTime.MaxValue.Date.AddDays(-2)) return false;
            var over = last.Date.AddDays(1);
            ev.RepeatUntilExact = (zone == null ? DateTime.SpecifyKind(over, DateTimeKind.Local).ToUniversalTime()
                : Recurrence.FromTimeBasis(new CalendarEvent { RepeatTimeBasis = RecurrenceTimeBasis.SourceZone, RepeatZoneId = zone }, over)).AddSeconds(-1);
            return true;
        }

        /// <summary>A series on this computer's clock, written down as one on <paramref name="zone"/>'s. Every date stays the same moment.</summary>
        private static void SetClock(CalendarEvent master, string zone)
        {
            master.RepeatTimeBasis = RecurrenceTimeBasis.SourceZone;
            master.RepeatZoneId = zone;
            master.RepeatAnchor = Recurrence.ToTimeBasis(master, master.Start);
            // Each date ends at the same time of day there, also when the clocks change before it does.
            if (master.DurationDays == 0) master.DurationTimeTicks = NominalDuration.OnItsClock(master, master.Start, master.End);
            // The last day and the skipped days are days in that place, not here.
            SayLastMoment(master, zone);
            var clock = master.RepeatAnchor.Value.TimeOfDay;
            master.SkipOccurrences = [.. master.SkipOccurrences.Union(master.SkipDates.Select(day => day.Date + clock))];
            master.SkipDates = [];
        }

        /// <summary>A changed date, on the same clock as its series.</summary>
        private static void SetClock(CalendarEvent row, CalendarEvent master)
        {
            if (row.OccurrenceStart.HasValue)
            {
                bool named = row.OccurrenceAnchor.HasValue && row.OccurrenceBasis == OccurrenceTimeBasis.Floating;
                Recurrence.SetOccurrenceIdentity(row, master, named ? row.OccurrenceAnchor!.Value : Recurrence.ToTimeBasis(master, row.OccurrenceStart.Value));
            }
            row.RepeatTimeBasis = master.RepeatTimeBasis;
            row.RepeatZoneId = master.RepeatZoneId;
            row.RepeatAnchor = master.RepeatAnchor;
        }

        /// <summary>After the rows were read from a file that can be written: they and the place are saved, in one step.</summary>
        private void SaveClocks(List<CalendarEvent> changed)
        {
            if (ClocksAreSaved(changed)) return;
            using var tx = _db!.BeginTransaction();
            WriteClocks(changed);
            tx.Commit();
        }

        private bool ClocksAreSaved(List<CalendarEvent> changed) => changed.Count == 0 && GetMeta(ClockKey) is string made && SameClock(made, ClockHere);

        private void WriteClocks(List<CalendarEvent> changed)
        {
            foreach (var row in changed) Upsert(row);
            if (GetMeta(ClockKey) is string made && !SameClock(made, ClockHere) && TimeZones.Find(made) != null) SetDeletedClocks(made);
            SetMeta(ClockKey, ClockHere);
        }
    }
}
