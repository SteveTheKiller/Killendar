using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using KillerFamily.Sync;
using Microsoft.Data.Sqlite;
using Killendar.Models;

namespace Killendar.Services
{
    public partial class EventStore
    {
        // ============================================================
        // What a phone knows of a calendar that's locked: when something is, and no title, place, person or
        // category. With that it can hear from the server that something was moved, and still remind in time.
        // ============================================================
        internal sealed partial class Syncing : ISyncTimes
        {
            /// <summary>For tests, which have a day of their own.</summary>
            internal Func<DateTime> Clock { get; set; } = () => DateTime.Now;

            public Func<string, bool>? TimesOf(string kind) => kind switch { Event => SaysWhen, Reminder => p => p == Rung, _ => null };
            private static bool SaysWhen(string part) => part is Time or Alarm or Replaces or Was || part.StartsWith(Skip, StringComparison.Ordinal) || part.StartsWith(Extra, StringComparison.Ordinal);

            /// <summary>Whether something that a locked phone has never heard of can matter to it. A series does without a reminder too, because its dates hang on it.</summary>
            internal static bool Matters(SyncItem times) => times.Kind == Reminder || times.Shown(Alarm) is { IsNone: false } || times.Shown(Replaces) is { IsNone: false } || Repeats(times);
            private static bool Repeats(SyncItem times) => times.Shown(Time)?.Here is { } time && Encoding.UTF8.GetString(time).Contains("\nevery=");

            /// <summary>
            /// The rows of the real calendar that something is new about. One date of a series speaks for all of it. Nothing says anymore
            /// what a deleted date belonged to, so then every series is one of them.
            /// </summary>
            internal static HashSet<Guid> News(SyncTimes page)
            {
                var events = page.All.Where(o => o.Times.Kind == Event).ToList(); var ids = new HashSet<SyncId>(page.News.Select(o => o.Times.Id));   // a reminder has its appointment's
                bool any = events.Any(o => o.News && o.Times.Deleted); var whole = new HashSet<string>(events.Where(o => ids.Contains(o.Times.Id) || any && Repeats(o.Times)).Select(o => Whole(o.Times)));
                return [.. events.Where(o => whole.Contains(Whole(o.Times))).Select(RowNumber)];
                static string Whole(SyncItem times) => times.Shown(Replaces)?.Here is { Length: > 32 } of ? Encoding.UTF8.GetString(of, 0, 32) : times.Id.ToString();
            }

            /// <summary>
            /// Whatever can still ring, all series with their changed dates, and what somebody has just changed. A single appointment
            /// that's over isn't here. If it's moved, it arrives whole, like a new one.
            /// </summary>
            public IReadOnlyList<SyncTime> ForLocked(IReadOnlyList<ItemName> also)
            {
                var now = Clock().ToUniversalTime();
                // Every step that waits counts one more, in the order of Changes(), and that decides whose time counts. Categories and
                // templates have none, but they go first.
                var changed = new Dictionary<ItemName, (PartChange[] Parts, int Step)>(); int step = CategoryChanges().Count + TemplateChanges().Count;
                foreach (var together in EventChanges(int.MaxValue).Concat(ReminderChanges())) { step++; foreach (var change in together) changed[change.Name] = (change.Parts, step); }
                var names = new HashSet<ItemName>(also.Concat(changed.Keys));
                foreach (var row in Places)
                {
                    var name = new ItemName(Event, row.Value.Item);
                    if (CanRing(row.Key, now)) names.Add(name);
                    if (names.Contains(name) && LastRung.ContainsKey(row.Key.Id)) names.Add(new ItemName(Reminder, name.Id));
                }
                return [.. names.Select(n => !changed.TryGetValue(n, out var its) ? new SyncTime(n, [], Own(n)) : its.Parts.Length == 0 ? SyncTime.Gone(n, its.Step) : new SyncTime(n, its.Parts, Own(n), its.Step))];

                // Only where the row's number isn't its item's.
                byte[] Own(ItemName name) => name.Kind == Event && RowOf(name.Id) is var row && row != RowId(name.Id) ? row.ToByteArray() : [];
            }

            private static bool CanRing(CalendarEvent row, DateTime nowUtc) => row.IsSeries || row.IsOverride || row.ReminderMinutes != null && row.End.ToUniversalTime() + Reminders.MissedGrace > nowUtc;

            /// <summary>Puts all of it into this empty calendar, the same way as the whole items would go into the real one.</summary>
            /// <returns>The rows here, each with the number that it has in the real one.</returns>
            internal Dictionary<Guid, Guid> Take(SyncTimes page)
            {
                var rows = new Dictionary<Guid, Guid>(); var there = page.All.Where(o => !o.Times.Deleted).ToList();
                InOneStep(() =>
                {
                    foreach (var one in there) Entries[one.Times.Name] = new SyncEntry(one.Times, null, 0);
                    Write([.. there.Select(o => o.Times)]);
                    foreach (var one in there.Where(o => o.Times.Kind == Event)) if (RowFor(one.Times.Id) is { } row) rows[row.Id] = RowNumber(one);
                });
                return rows;
            }

            /// <summary>The row in the real calendar. One that it doesn't have yet will get its item's number there.</summary>
            internal static Guid RowNumber(SyncTimes.One one) => one.Own.Length == 16 ? new Guid(one.Own) : RowId(one.Times.Id);

            /// <summary>Runs this right now, on the calendar's own thread.</summary>
            /// <returns>False if the calendar is closed, or an import isn't done yet.</returns>
            internal bool AtOnce(Action work)
            {
                if (_db == null || !ReferenceEquals(_store._db, _db) || System.Threading.Volatile.Read(ref _store._importsPending) > 0 || _store._unpublished) return false;
                InOneStep(work);
                return true;
            }
        }

        /// <summary>The row for an item that a locked phone knew only by the item's own number. The number itself if there's none.</summary>
        internal Guid RowOfItem(Guid number) => Sync().RowOf(SyncId.Parse(number.ToString("N")));

        /// <summary>What was done about a reminder while the calendar was locked. It isn't in there yet.</summary>
        internal readonly record struct GivenAnswer(Guid Row, DateTime Occurrence, bool AllDay, DateTime? UntilUtc);

        /// <summary>
        /// What's different about the reminders because of what a phone has heard. Whatever nothing is new about stays as the open calendar
        /// has planned it, because that knows more.
        /// </summary>
        /// <returns>The rows that this speaks for, and all there is to remind of for those.</returns>
        internal static (HashSet<Guid> Rows, List<(DueReminder Reminder, bool Snoozed)> Planned) NewsWhileLocked(SyncTimes page, IEnumerable<GivenAnswer> answers, DateTime now, TimeSpan ahead)
        {
            var rows = Syncing.News(page);
            return (rows, rows.Count == 0 ? [] : PlannedWhileLocked(page, answers, now, ahead).FindAll(p => rows.Contains(p.Reminder.Id)));
        }

        /// <summary>
        /// What a phone has to remind of while the calendar is locked, worked out from the times alone. It's the calendar's own code on
        /// a calendar in memory that has only those, so it comes to the same as the real one will.
        /// </summary>
        /// <returns>Like <see cref="PlannedReminders"/>, with the numbers of the real rows. The titles are empty.</returns>
        internal static List<(DueReminder Reminder, bool Snoozed)> PlannedWhileLocked(SyncTimes page, IEnumerable<GivenAnswer> answers, DateTime now, TimeSpan ahead)
        {
            using var db = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = ":memory:", Pooling = false }.ToString());
            db.Open();
            var store = new EventStore { _db = db };
            store.EnsureSchema();
            var rows = store.Sync().Take(page); var back = new Dictionary<Guid, Guid>();
            foreach (var row in rows) back[row.Value] = row.Key;
            foreach (var answer in answers)
            {
                if (!back.TryGetValue(answer.Row, out var row)) continue;
                var start = answer.AllDay ? answer.Occurrence : answer.Occurrence.ToLocalTime();
                store.SaveReminderState(new DueReminder(row, start, "", "", start, start, answer.AllDay, start), answer.UntilUtc == null, answer.UntilUtc?.ToLocalTime() ?? DateTime.MinValue);
            }
            return [.. store.PlannedReminders(now, ahead).Select(p => (p.Reminder with { Id = rows[p.Reminder.Id] }, p.Snoozed))];
        }
    }
}
