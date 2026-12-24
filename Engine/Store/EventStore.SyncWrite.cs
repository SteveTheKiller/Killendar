using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using KillerFamily.Sync;
using Killendar.Models;

namespace Killendar.Services
{
    public partial class EventStore
    {
        // ============================================================
        // What arrived goes into the rows, past the undo history. A row that says it already isn't
        // touched. This also gets what this device has just reported, and then there's nothing to do.
        // ============================================================
        internal sealed partial class Syncing
        {
            public void Write(IReadOnlyList<SyncItem> items)
            {
                MakeTables();
                if (Of(Category) is { Count: > 0 } categories) WriteCategories(categories);
                if (Of(Template) is { Count: > 0 } templates) WriteTemplates(templates);
                if (Of(Event) is { Count: > 0 } events) WriteEvents(events);
                foreach (var reminder in Of(Reminder)) WriteReminder(reminder);

                List<SyncItem> Of(string kind) => [.. items.Where(i => i.Kind == kind)];
            }

            // ---- the rows of the calendar ----

            private bool _copied, _rang;

            /// <summary>Writes rows into the file and the list. If the transaction fails, the list from before is still there.</summary>
            private void SaveRows(IReadOnlyCollection<CalendarEvent> rows)
            {
                if (rows.Count == 0) return;
                if (!_copied) { _store._events = [.. _store._events]; _copied = true; }
                var events = _store._events; var at = new Dictionary<Guid, int>(events.Count);
                for (int i = 0; i < events.Count; i++) at[events[i].Id] = i;
                using (var upsert = CreateUpsert(_db!))
                    foreach (var row in rows)
                    {
                        BindUpsert(upsert, row); upsert.ExecuteNonQuery();
                        if (at.TryGetValue(row.Id, out int i))
                        {
                            // Saving an appointment never changes when it was made. Here two devices can have made the same one.
                            if (events[i].Created != row.Created) Run("UPDATE events SET created_utc = $p0 WHERE id = $p1", ToStoreUtc(row.Created), row.Id.ToString());
                            events[i] = row;
                        }
                        else { at[row.Id] = events.Count; events.Add(row); }
                        _touched.Add(row.Id);
                    }
                _places = null;
            }

            private void RemoveRows(IReadOnlyCollection<CalendarEvent> rows)
            {
                if (rows.Count == 0) return;
                if (!_copied) { _store._events = [.. _store._events]; _copied = true; }
                var gone = new HashSet<Guid>(rows.Select(r => r.Id));
                // An appointment or a series with its changed dates is one entry in Recently deleted. A changed date alone isn't
                // one, just as when somebody deletes it here: it goes because its date was skipped, or its series has moved.
                var alone = rows.Where(r => !r.IsOverride || !_store._events.Any(e => e.Id == r.SeriesId)).ToList();
                if (alone.Count > 0) _store.Trash([.. alone.Select(a => new List<CalendarEvent>(new[] { a }.Concat(rows.Where(r => r.SeriesId == a.Id))))]);
                foreach (var id in gone)
                {
                    Run("DELETE FROM events WHERE id = $p0", id.ToString());
                    if (Mapped.Remove(id)) Run("DELETE FROM sync_rows WHERE row = $p0", id.ToString());
                }
                _store._events.RemoveAll(e => gone.Contains(e.Id));
                _touched.UnionWith(gone);
                _places = null;
            }

            /// <summary>Remembers which item a row belongs to, if its number doesn't say it. Its series does, as long as there is one.</summary>
            private void Map(CalendarEvent row, SyncId item)
            {
                if (row.SeriesId != null) return;
                bool mapped = Mapped.TryGetValue(row.Id, out var id);
                if ((mapped ? id : ItemId(row.Id)).Equals(item)) return;
                Run("INSERT OR REPLACE INTO sync_rows (row, id) VALUES ($p0, $p1)", row.Id.ToString(), item.ToString());
                Mapped[row.Id] = item; _places = null;
            }

            private void WriteEvents(IReadOnlyList<SyncItem> items)
            {
                Index(); var before = _rows; var places = _places!; var direct = new HashSet<SyncId>(items.Select(i => i.Id));
                var gone = new List<CalendarEvent>(); var first = new List<(SyncItem Item, CalendarEvent? Row, CalendarEvent Now)>(); var dates = new List<SyncItem>();
                foreach (var item in items)
                {
                    before.TryGetValue(item.Id, out var row);
                    if (item.Deleted) { if (row != null) gone.Add(row); continue; }
                    if (Of(item) != null) { dates.Add(item); continue; }
                    if (Now(item, row, places) is { } now) first.Add((item, row, now));
                }

                // A series that changes takes its changed dates along: their original time is the series' own on that day, and
                // without the series each one stands for itself. Only those that said what follows from their state, though.
                // Whatever somebody changed in the others is still to be reported.
                var series = new HashSet<SyncId>(gone.Where(r => r.IsSeries).Select(r => places[r].Item).Concat(first.Where(f => f.Row?.IsSeries == true || f.Now.IsSeries).Select(f => f.Item.Id)));
                if (series.Count > 0)
                    foreach (var state in Entries.Values.Where(e => e.Name.Kind == Event && e.State is { Deleted: false } && !direct.Contains(e.Name.Id)).Select(e => e.State!))
                        if (Of(state) is { } of && series.Contains(of.Series) && (before.TryGetValue(state.Id, out var row) ? _quiet || Differs(row, places[row], state).Count == 0 : _quiet)) dates.Add(state);

                RemoveRows(gone);
                SaveRows([.. first.Select(f => f.Now)]);
                foreach (var (item, _, now) in first) Map(now, item.Id);

                var second = new List<(SyncItem Item, CalendarEvent? Row, CalendarEvent Now)>();
                foreach (var item in dates)
                {
                    before.TryGetValue(item.Id, out var row);
                    if (Now(item, row, Places) is { } now) second.Add((item, row, now));
                }
                SaveRows([.. second.Select(s => s.Now)]);
                foreach (var (item, _, now) in second) Map(now, item.Id);
                foreach (var (item, row, _) in first.Concat(second)) if (row == null && State(Reminder, item.Id) is { } reminder) WriteReminder(reminder);
            }

            /// <summary>Once nothing is left to report: every changed date goes to the series it belongs to, or stands alone.</summary>
            private void Hang()
            {
                if (_loose.Count == 0) return;
                var now = new List<(SyncId Item, CalendarEvent Now)>();
                foreach (var id in _loose)
                    if (RowFor(id) is { } row && State(Event, id) is { } state && Now(state, row, Places) is { } made) now.Add((id, made));
                _loose.Clear();
                SaveRows([.. now.Select(n => n.Now)]);
                foreach (var (item, row) in now) Map(row, item);
            }

            /// <summary>The row as it has to be now, or null if it's like that already.</summary>
            private CalendarEvent? Now(SyncItem item, CalendarEvent? row, Dictionary<CalendarEvent, Place> places)
            {
                if (Make(item) is not { } made) return null;
                var now = made.Row;
                if (row != null)
                {
                    // A day that's left out on this computer's calendar would be another one on the next computer's.
                    bool loose = row.IsSeries && Recurrence.UsesTimeBasis(row) && row.SkipDates.Count > 0;
                    if (!loose && row.SeriesId == now.SeriesId && places.TryGetValue(row, out var place) && Differs(row, place, item).Count == 0) return null;
                    now.Id = row.Id;
                }
                else if (_store._events.Any(e => e.Id == now.Id)) now.Id = Guid.NewGuid();
                now.Modified = DateTime.UtcNow;
                return now;
            }

            // ---- templates and reminders ----

            private void WriteTemplates(IReadOnlyList<SyncItem> items)
            {
                var before = _templates ?? TemplateNames(); var now = TemplateNames(); _templates = null;
                var rows = TemplateRows(); var direct = new HashSet<SyncId>(items.Select(i => i.Id));
                var changed = before.Keys.Union(now.Keys).Where(id => direct.Contains(id) || (before.TryGetValue(id, out string? a) ? a : null) != (now.TryGetValue(id, out string? b) ? b : null)).OrderBy(id => id).ToList();
                foreach (var id in changed)
                    if (before.TryGetValue(id, out string? was) && (!now.TryGetValue(id, out string? name) || name != was) && rows.ContainsKey(was)) Run("DELETE FROM templates WHERE name = $p0", was);
                foreach (var id in changed)
                {
                    if (!now.TryGetValue(id, out string? name)) continue;
                    var template = TemplateFrom(State(Template, id)!, name);
                    if (before.TryGetValue(id, out string? was) && was == name && rows.TryGetValue(name, out var row) && row != null && BodyOf(row) == BodyOf(template)) continue;
                    if (rows.TryGetValue(name, out var same) && same != null && was == null && BodyOf(same) == BodyOf(template)) continue;
                    Run("INSERT OR REPLACE INTO templates (name, json, updated_utc) VALUES ($p0, $p1, $p2)", name, JsonSerializer.Serialize(template, DeletedJson.For<CalendarEvent>()), DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture));
                }
            }

            private void WriteReminder(SyncItem item)
            {
                if (item.Deleted || RowFor(item.Id) is not { } row) return;
                var says = Unpack(Text(item, Rung)); string at = Field(says, "at"), until = Field(says, "until"); bool done = Field(says, "done") == Yes;
                if (at.Length == 0 || LastRung.TryGetValue(row.Id, out var mine) && (string.CompareOrdinal(mine.At, at) > 0 || mine == (at, done, until))) return;
                Run("INSERT INTO reminder_state (event_id, occurrence, dismissed, snooze_until, updated_utc) VALUES ($p0, $p1, $p2, $p3, $p4) " +
                    "ON CONFLICT(event_id, occurrence) DO UPDATE SET dismissed = $p2, snooze_until = $p3, updated_utc = $p4",
                    row.Id.ToString(), at, done ? 1 : 0, until, DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture));
                LastRung[row.Id] = (at, done, until);
                _rang = true;
            }
        }
    }
}
