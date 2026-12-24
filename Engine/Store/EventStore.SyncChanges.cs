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
        // What somebody changed, here or with an older Killendar: whatever a row says that doesn't
        // follow from its state. Categories come first, because the appointments name them.
        // ============================================================
        internal sealed partial class Syncing
        {
            /// <summary>So many steps are given out at a time. Nobody can type before they're all in the file.</summary>
            private const int Some = 25;
            /// <summary>Nothing was left to report the last time this was asked.</summary>
            private bool _quiet;

            public IReadOnlyList<IReadOnlyList<ItemChange>> Changes()
            {
                _quiet = false;
                LeaveOutTheStart(); TakeColors();
                var steps = CategoryChanges();
                if (steps.Count == 0) steps.AddRange(TemplateChanges());
                if (steps.Count == 0) steps.AddRange(EventChanges(Some));
                if (steps.Count == 0) steps.AddRange(ReminderChanges());
                foreach (var part in steps.SelectMany(s => s).SelectMany(c => c.Parts)) if (part.Value.AsFile is { } file && _long.TryGetValue(file, out var text)) Save(file, text);
                if (steps.Count == 0) { KeepNames(); Hang(); _quiet = true; }
                return steps;
            }

            public int NotReported() => CategoryChanges().Count + TemplateChanges().Count + EventChanges(int.MaxValue).Count + ReminderChanges().Count;

            // ---- appointments ----

            private List<(Guid Row, Guid Other)>? _links;
            /// <summary>See <see cref="SayTogether"/>.</summary>
            private List<(Guid Row, Guid Other)> Links => _links ??= HasTables ? Read("SELECT row, other FROM sync_with", r => (Guid.Parse(r.GetString(0)), Guid.Parse(r.GetString(1)))) : [];

            /// <summary>
            /// A series and its changed dates are one step, and so are the two halves of one that was cut, or another device would
            /// show a date twice or not at all until the rest arrives. Everything else goes by itself.
            /// </summary>
            private List<IReadOnlyList<ItemChange>> EventChanges(int most)
            {
                var places = Places; var steps = new Dictionary<SyncId, List<ItemChange>>(); var halves = new Dictionary<SyncId, SyncId>();
                SyncId Item(Guid row) => _store._events.FirstOrDefault(e => e.Id == row) is { } there ? places[there].Item : Mapped.TryGetValue(row, out var id) ? id : ItemId(row);
                SyncId First(SyncId id) { while (halves.TryGetValue(id, out var other)) id = other; return id; }
                foreach (var (row, other) in Links) { SyncId a = First(Item(row)), b = First(Item(other)); if (!a.Equals(b)) halves[a] = b; }
                void Add(SyncId step, ItemChange change) { if (steps.TryGetValue(step, out var some)) some.Add(change); else steps[step] = [change]; }

                foreach (var (row, place) in places.Select(p => (p.Key, p.Value)))
                {
                    var step = First(place.Series != null ? places[place.Series].Item : place.Item);
                    if (steps.Count >= most && !steps.ContainsKey(step)) continue;
                    if (Differs(row, place, Get(new ItemName(Event, place.Item))?.State is { Deleted: false } state ? state : null) is { Count: > 0 } parts) Add(step, ItemChange.Write(new ItemName(Event, place.Item), [.. parts]));
                }
                foreach (var state in Entries.Values.Where(e => e.Name.Kind == Event && e.State is { Deleted: false } && !_rows.ContainsKey(e.Name.Id)).Select(e => e.State!))
                {
                    var step = First(Of(state)?.Series ?? state.Id);
                    if (steps.Count >= most && !steps.ContainsKey(step)) continue;
                    // One that this computer can't show was never a row here, so nobody has deleted it.
                    if (Make(state) == null) continue;
                    Add(step, ItemChange.Delete(state.Name));
                    if (State(Reminder, state.Id) is { } reminder) Add(step, ItemChange.Delete(reminder.Name));
                }
                return [.. steps.Values];
            }

            // ---- templates ----

            private Dictionary<SyncId, string>? _templates;
            /// <summary>What each template is called here. A copy has the name of the device after it.</summary>
            private Dictionary<SyncId, string> TemplateNames()
            {
                var names = new Dictionary<SyncId, string>(); var taken = new HashSet<string>(StringComparer.Ordinal);
                foreach (var state in Entries.Values.Where(e => e.Name.Kind == Template && e.State is { Deleted: false }).Select(e => e.State!)
                    .OrderBy(s => s.Shown(SyncItem.CopyPart) is { IsNone: false } ? 1 : 0).ThenBy(s => s.Id))
                {
                    string name = Text(state, Name) + (state.Shown(SyncItem.CopyPart) is { IsNone: false } ? After(state) : ""), free = name;
                    if (string.IsNullOrWhiteSpace(name)) continue;
                    for (int n = 2; !taken.Add(free); n++) free = name + " " + Number(n);
                    names[state.Id] = free;
                }
                return names;
            }

            private const string Body = "body";
            /// <summary>Only what a template has, written one way. The file's own text also has a number and the time when it was saved.</summary>
            private static string BodyOf(CalendarEvent template) => Pack(("place", template.Location), ("text", template.Description), ("categories", NormalizeCategories(template.Categories)),
                ("alarm", template.ReminderMinutes is int minutes ? Number(minutes) : ""), ("day", template.AllDay ? Yes : ""),
                ("at", template.AllDay ? "" : template.Start.TimeOfDay.ToString("c", CultureInfo.InvariantCulture)), ("long", (template.End - template.Start).ToString("c", CultureInfo.InvariantCulture)));

            /// <summary>The templates in this file by their names. Null for one that can't be read.</summary>
            private Dictionary<string, CalendarEvent?> TemplateRows()
            {
                var rows = new Dictionary<string, CalendarEvent?>(StringComparer.Ordinal);
                foreach (var (name, json) in Read("SELECT name, json FROM templates", r => (r.GetString(0), r.GetString(1)))) rows[name] = ReadTemplate(json);
                return rows;
            }

            private List<IReadOnlyList<ItemChange>> TemplateChanges()
            {
                var steps = new List<IReadOnlyList<ItemChange>>(); var names = TemplateNames(); var ids = names.ToDictionary(n => n.Value, n => n.Key, StringComparer.Ordinal); var here = new HashSet<SyncId>();
                foreach (var row in TemplateRows())
                {
                    if (string.IsNullOrWhiteSpace(row.Key)) continue;
                    bool known = ids.TryGetValue(row.Key, out var id); if (!known) id = Calculated("template", row.Key);
                    if (!here.Add(id) || row.Value == null) continue;
                    var body = Value(BodyOf(row.Value)); var state = State(Template, id);
                    if (state == null) steps.Add([ItemChange.Write(new ItemName(Template, id), new PartChange(Name, Keep, Value(row.Key)), new PartChange(Body, Keep, body))]);
                    else if (known && state.Shown(Body)?.SameAs(body) != true && Value(BodyOf(TemplateFrom(state, row.Key))) is var its && !its.SameAs(body)) steps.Add([ItemChange.Write(state.Name, new PartChange(Body, Keep, body))]);
                }
                foreach (var gone in names.Keys.Where(id => !here.Contains(id))) steps.Add([ItemChange.Delete(new ItemName(Template, gone))]);
                return steps;
            }

            private CalendarEvent TemplateFrom(SyncItem state, string name)
            {
                var body = Unpack(Text(state, Body)); var start = new DateTime(2000, 1, 1, 0, 0, 0, DateTimeKind.Unspecified);
                TimeSpan Span(string field) => TimeSpan.TryParseExact(Field(body, field), "c", CultureInfo.InvariantCulture, out var span) && span.Duration() < TimeSpan.FromDays(36500) ? span : TimeSpan.Zero;
                if (Span("at") is var at && at > TimeSpan.Zero && at < TimeSpan.FromDays(1)) start += at;
                return new CalendarEvent
                {
                    Title = name, Location = Field(body, "place"), Description = Field(body, "text"), Categories = Field(body, "categories"), AllDay = Field(body, "day") == Yes,
                    ReminderMinutes = int.TryParse(Field(body, "alarm"), NumberStyles.None, CultureInfo.InvariantCulture, out int minutes) && minutes <= Reminders.MaxMinutes ? minutes : null,
                    Start = start, End = start + Span("long"),
                };
            }

            // ---- reminders ----

            private const string Rung = "rung";
            private Dictionary<Guid, (string At, bool Done, string Until)>? _rung;
            /// <summary>What was done about the latest date of each appointment. That one speaks for the dates before it.</summary>
            private Dictionary<Guid, (string At, bool Done, string Until)> LastRung
            {
                get
                {
                    if (_rung != null) return _rung;
                    var last = new Dictionary<Guid, (string At, bool Done, string Until)>();
                    foreach (var (row, at, done, until) in Read("SELECT event_id, occurrence, dismissed, snooze_until FROM reminder_state", r => (r.GetString(0), RepairDottedTime(r.GetString(1)), r.GetInt64(2) != 0, r.GetString(3))))
                        if (Guid.TryParse(row, out var id) && (!last.TryGetValue(id, out var other) || string.CompareOrdinal(at, other.At) > 0))
                            last[id] = (at, done, !done && FromStoreExact(until) is { } time ? ToStoreUtc(time) : "");
                    return _rung = last;
                }
            }
            private static string RungOf((string At, bool Done, string Until) what) => Pack(("at", what.At), ("done", what.Done ? Yes : ""), ("until", what.Until));

            /// <summary>
            /// It's an item of its own, or a phone that dismisses one offline would bring back an appointment that the PC has
            /// deleted. A row that isn't there is no change, because the file forgets them after 30 days, and neither is an older date.
            /// </summary>
            private List<IReadOnlyList<ItemChange>> ReminderChanges()
            {
                var steps = new List<IReadOnlyList<ItemChange>>();
                if (LastRung.Count == 0) return steps;
                foreach (var row in _store._events)
                {
                    if (!LastRung.TryGetValue(row.Id, out var mine)) continue;
                    var id = Places[row].Item; var state = State(Reminder, id); string says = RungOf(mine);
                    if (state != null && (Text(state, Rung) == says || string.CompareOrdinal(mine.At, Field(Unpack(Text(state, Rung)), "at")) < 0)) continue;
                    steps.Add([ItemChange.Write(new ItemName(Reminder, id), new PartChange(Rung, Last, Value(says)))]);
                }
                return steps;
            }
        }
    }
}
