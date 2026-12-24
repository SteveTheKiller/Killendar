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
            if (_db == null || IsImporting) return false;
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
            (_file, _readIn) = (path, zone);
        }

        /// <summary>This computer's zone under the name every system knows.</summary>
        internal static string ClockHere => ClockName(TimeZoneInfo.Local.Id);

        private static string ClockName(string id) => TZConvert.TryWindowsToIana(id, out var iana) ? iana : id;

        /// <summary>True when two names mean one clock: Windows has one zone for several places.</summary>
        internal static bool SameClock(string a, string b) => string.Equals(ClockName(a), ClockName(b), StringComparison.OrdinalIgnoreCase) ||
            (TZConvert.TryIanaToWindows(ClockName(a), out var x) && TZConvert.TryIanaToWindows(ClockName(b), out var y) && x == y);

        /// <summary>The rows of a series on the clock of the place it was made, wherever this computer is.
        /// Returns the ones that had to change. A file from before 2.0.2 names no place, so it's taken for this one.</summary>
        private List<CalendarEvent> KeepClocks(List<CalendarEvent> rows)
        {
            var changed = new List<CalendarEvent>();
            if (!TableExists("meta") || GetMeta(ClockKey) is not string made || SameClock(made, ClockHere) || TimeZones.Find(made) == null) return changed;
            foreach (var master in rows.Where(OnThisClock).ToList())
            {
                SetClock(master, made);
                changed.Add(master);
                foreach (var row in rows.Where(e => e.SeriesId == master.Id))
                {
                    SetClock(row, master);
                    changed.Add(row);
                }
            }
            return changed;
        }

        private static bool OnThisClock(CalendarEvent ev) => ev.IsSeries && !ev.AllDay && !Recurrence.UsesTimeBasis(ev);

        /// <summary>A series on this computer's clock, written down as one on <paramref name="zone"/>'s. Every date stays the same moment.</summary>
        private static void SetClock(CalendarEvent master, string zone)
        {
            master.RepeatTimeBasis = RecurrenceTimeBasis.SourceZone;
            master.RepeatZoneId = zone;
            master.RepeatAnchor = Recurrence.ToTimeBasis(master, master.Start);
            // The last day and the skipped days are days in that place, not here.
            if (master.RepeatUntil is DateTime last && !master.RepeatUntilExact.HasValue)
                master.RepeatUntilExact = last.Date >= DateTime.MaxValue.Date.AddDays(-2) ? null : Recurrence.FromTimeBasis(master, last.Date.AddDays(1)).AddSeconds(-1);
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
            if (changed.Count == 0 && GetMeta(ClockKey) is string made && SameClock(made, ClockHere)) return;
            using var tx = _db!.BeginTransaction();
            foreach (var row in changed) Upsert(row);
            SetMeta(ClockKey, ClockHere);
            tx.Commit();
        }
    }
}
