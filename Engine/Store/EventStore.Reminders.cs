using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Microsoft.Data.Sqlite;
using Killendar.Models;

namespace Killendar.Services
{
    public partial class EventStore
    {
        // ============================================================
        // Reminders. When each one fires is worked out from the appointments (Reminders.cs);
        // only what the user did about one - dismissed it, or snoozed it until when - is stored,
        // inside the calendar file, so it survives a restart and stays encrypted with the rest.
        // ============================================================

        private static readonly TimeSpan ReminderStateRetention = TimeSpan.FromDays(30);

        /// <summary>Reminders whose time has come and that were neither dismissed nor snoozed past
        /// now, earliest first. Includes those missed while Killendar was closed, until a day after
        /// their appointment ended, and only the latest date of a repeating one.</summary>
        public List<DueReminder> DueReminders(DateTime now)
        {
            if (_db == null) return [];
            if (!_events.Any(e => e.ReminderMinutes.HasValue)) return [];
            var lead = _events.Max(Reminders.Lead);
            var states = ReminderStates();
            var nowUtc = now.ToUniversalTime();
            // A missed date of a series is overtaken by the next one: only the latest due date of
            // each appointment counts, and dismissing or snoozing it quiets the older ones too.
            var latest = new Dictionary<Guid, (CalendarEvent Occ, DateTime Fire)>();
            // Range queries use calendar clocks. Whole days include both copies of a repeated
            // hour; the UTC predicates below then select the actual scheduling instants.
            foreach (var occ in GetInRange((nowUtc - Reminders.MissedGrace - lead).ToLocalTime().Date,
                         (nowUtc + lead + TimeSpan.FromMinutes(1)).ToLocalTime().Date.AddDays(1)))
            {
                if (Reminders.FireTime(occ) is not DateTime fire || fire.ToUniversalTime() > nowUtc) continue;
                if (occ.End.ToUniversalTime() <= nowUtc - Reminders.MissedGrace) continue;
                if (!latest.TryGetValue(occ.Id, out var seen) || occ.Start.ToUniversalTime() > seen.Occ.Start.ToUniversalTime()) latest[occ.Id] = (occ, fire);
            }
            var due = new List<DueReminder>();
            foreach (var (occ, fire) in latest.Values)
            {
                if (states.TryGetValue((occ.Id, OccurrenceKey(occ)), out var state) &&
                    (state.Dismissed || state.SnoozeUntil.ToUniversalTime() > nowUtc)) continue;
                due.Add(new DueReminder(occ.Id, occ.Start, occ.Title, occ.Location, occ.Start, occ.End, occ.AllDay,
                    state.SnoozeUntil.ToUniversalTime() > fire.ToUniversalTime() ? state.SnoozeUntil : fire));
            }
            return [.. due.OrderBy(d => d.Fire.ToUniversalTime()).ThenBy(d => d.Start.ToUniversalTime())];
        }

        /// <summary>When reminders will next come due in the coming span, snoozes included. Taken
        /// before a lock so the locked window can count arrivals without reading the calendar.</summary>
        public List<DateTime> UpcomingReminderTimes(DateTime now, TimeSpan ahead)
        {
            if (_db == null) return [];
            var states = ReminderStates();
            var times = new List<DateTime>();
            var nowUtc = now.ToUniversalTime();
            var untilUtc = nowUtc + ahead;
            var lead = _events.Count == 0 ? TimeSpan.Zero : _events.Max(Reminders.Lead);
            foreach (var occ in GetInRange(now.Date, (untilUtc + lead).ToLocalTime().Date.AddDays(1)))
                if (Reminders.FireTime(occ) is DateTime fire && fire.ToUniversalTime() > nowUtc && fire.ToUniversalTime() <= untilUtc &&
                    !(states.TryGetValue((occ.Id, OccurrenceKey(occ)), out var state) && state.Dismissed))
                    times.Add(fire);
            foreach (var state in states.Values)
                if (!state.Dismissed && state.SnoozeUntil.ToUniversalTime() > nowUtc && state.SnoozeUntil.ToUniversalTime() <= untilUtc) times.Add(state.SnoozeUntil);
            times.Sort((a, b) => a.ToUniversalTime().CompareTo(b.ToUniversalTime()));
            return times;
        }

        /// <summary>What is due now and what comes due in the coming span, earliest first, for a system
        /// that has to show it while Killendar is closed.</summary>
        internal List<(DueReminder Reminder, bool Snoozed)> PlannedReminders(DateTime now, TimeSpan ahead)
        {
            if (_db == null || !_events.Any(e => e.ReminderMinutes.HasValue)) return [];
            var states = ReminderStates();
            var nowUtc = now.ToUniversalTime();
            var lead = _events.Max(Reminders.Lead);
            bool Snoozed(Guid id, string key) => states.TryGetValue((id, key), out var s) && !s.Dismissed && s.SnoozeUntil > DateTime.MinValue;
            var all = DueReminders(now).ConvertAll(d => (d, Snoozed(d.Id, ToStore(d.Occurrence, d.AllDay))));
            foreach (var occ in GetInRange((nowUtc - Reminders.MissedGrace - lead).ToLocalTime().Date, (nowUtc + ahead + lead).ToLocalTime().Date.AddDays(1)))
            {
                if (Reminders.FireTime(occ) is not DateTime fire) continue;
                string key = OccurrenceKey(occ);
                if (states.TryGetValue((occ.Id, key), out var state) && state.Dismissed) continue;
                bool snoozed = Snoozed(occ.Id, key);
                if (snoozed && state.SnoozeUntil.ToUniversalTime() > fire.ToUniversalTime()) fire = state.SnoozeUntil;
                if (fire.ToUniversalTime() <= nowUtc || fire.ToUniversalTime() > nowUtc + ahead) continue;
                all.Add((new DueReminder(occ.Id, occ.Start, occ.Title, occ.Location, occ.Start, occ.End, occ.AllDay, fire), snoozed));
            }
            return [.. all.OrderBy(a => a.Item1.Fire.ToUniversalTime())];
        }

        public void DismissReminder(DueReminder reminder) => SaveReminderState(reminder, dismissed: true, DateTime.MinValue);

        public void SnoozeReminder(DueReminder reminder, DateTime until) => SaveReminderState(reminder, dismissed: false, until);

        private void SaveReminderState(DueReminder reminder, bool dismissed, DateTime snoozeUntil)
        {
            if (_db == null) return;
            lock (_writeGate)
            {
                using var cmd = _db.CreateCommand();
                cmd.CommandText =
                    "INSERT INTO reminder_state(event_id, occurrence, dismissed, snooze_until, updated_utc) " +
                    "VALUES($id, $occ, $dis, $until, $now) ON CONFLICT(event_id, occurrence) DO UPDATE SET " +
                    "dismissed=$dis, snooze_until=$until, updated_utc=$now";
                cmd.Parameters.AddWithValue("$id", reminder.Id.ToString());
                cmd.Parameters.AddWithValue("$occ", ToStore(reminder.Occurrence, reminder.AllDay));
                cmd.Parameters.AddWithValue("$dis", dismissed ? 1 : 0);
                cmd.Parameters.AddWithValue("$until", snoozeUntil == DateTime.MinValue ? ""
                    : snoozeUntil.ToUniversalTime().ToString("o", CultureInfo.InvariantCulture));
                cmd.Parameters.AddWithValue("$now", DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture));
                // Not LoadError: that would block backups and read as a failed undo. A reminder that
                // could not be marked simply shows again on the next check.
                try { cmd.ExecuteNonQuery(); }
                catch (SqliteException) { }
            }
        }

        private static string OccurrenceKey(CalendarEvent occ) => ToStore(occ.Start, occ.AllDay);

        private Dictionary<(Guid, string), (bool Dismissed, DateTime SnoozeUntil)> ReminderStates()
        {
            var states = new Dictionary<(Guid, string), (bool, DateTime)>();
            if (!TableExists("reminder_state")) return states;
            using var cmd = _db!.CreateCommand();
            cmd.CommandText = "SELECT event_id, occurrence, dismissed, snooze_until FROM reminder_state";
            using var r = cmd.ExecuteReader();
            while (r.Read())
            {
                if (!Guid.TryParse(r.GetString(0), out var id)) continue;
                var until = DateTime.TryParse(r.GetString(3), CultureInfo.InvariantCulture,
                    DateTimeStyles.RoundtripKind, out var u) ? u.ToLocalTime() : DateTime.MinValue;
                // A dotted key from a 1.4.0 row matches the ':' key OccurrenceKey builds today.
                states[(id, RepairDottedTime(r.GetString(1)))] = (r.GetInt64(2) != 0, until);
            }
            return states;
        }

        /// <summary>Forgets what was done about reminders a month on; their appointments are past.</summary>
        internal void PurgeReminderState(DateTime nowUtc)
        {
            if (_db == null || !TableExists("reminder_state")) return;
            using var cmd = _db.CreateCommand();
            cmd.CommandText = "DELETE FROM reminder_state WHERE updated_utc < $cut";
            cmd.Parameters.AddWithValue("$cut", (nowUtc - ReminderStateRetention).ToString("o", CultureInfo.InvariantCulture));
            cmd.ExecuteNonQuery();
        }
    }
}
