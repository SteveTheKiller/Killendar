using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using KillerFamily.Sync;
using Killendar.Models;

namespace Killendar.Services
{
    public partial class EventStore
    {
        // ============================================================
        // An appointment as the parts that travel, and back. Two rows say the same when their parts
        // are equal. So a row is never compared with a state itself, but with the row that follows
        // from it here: on this computer's clock, with this file's categories and series.
        // ============================================================
        internal sealed partial class Syncing
        {
            private const PartType Keep = PartType.Keep, Last = PartType.Last;
            private const string Title = "title", Where = "place", Words = "text", People = "people", Time = "time", Replaces = "of", Was = "was", Alarm = "alarm",
                Kept = "kept", Uid = "uid", Created = "created", Cat = "cat:", Skip = "skip:", Extra = "extra:";
            /// <summary>A skipped date at the series' own time. Anything else is another time on that day, which skips nothing.</summary>
            private const string Yes = "1";
            /// <summary>A longer value travels by itself, so no invitation can make an item too big.</summary>
            private const int Long = 64 * 1024;

            // ---- values ----

            /// <summary>Long texts that were made into files just now.</summary>
            private readonly Dictionary<SyncFile, byte[]> _long = [];

            private PartValue Value(string? text)
            {
                if (string.IsNullOrEmpty(text)) return PartValue.None;
                byte[] bytes = Encoding.UTF8.GetBytes(Lines(text!));
                if (bytes.Length <= Long) return PartValue.Of(bytes);
                var file = new SyncFile(SyncCrypto.Sha256(bytes));
                _long[file] = bytes;
                return PartValue.File(file);
            }
            private static string Lines(string text) => text.IndexOf('\r') < 0 ? text : text.Replace("\r\n", "\n").Replace('\r', '\n');

            /// <summary>What a part says, or "" if it says nothing. The file of a long one has to be here.</summary>
            private string Text(SyncItem item, string part) => item.Shown(part) is not { } v ? "" : v.Here is { } here ? Encoding.UTF8.GetString(here)
                : v.AsFile is { } file && (_long.TryGetValue(file, out var text) ? text : OpenFile(file)) is { } bytes ? Encoding.UTF8.GetString(bytes) : "";

            /// <summary>Several fields in one part, a line for each. The ones that say nothing are left out.</summary>
            private static string Pack(params (string Name, string? Value)[] fields) => string.Join("\n", fields.Where(f => !string.IsNullOrEmpty(f.Value))
                .Select(f => f.Name + "=" + Lines(f.Value!).Replace("\\", "\\\\").Replace("\n", "\\n")));
            private static Dictionary<string, string> Unpack(string text)
            {
                var fields = new Dictionary<string, string>(StringComparer.Ordinal);
                foreach (string line in text.Split('\n'))
                {
                    int at = line.IndexOf('=');
                    if (at <= 0) continue;
                    var value = new StringBuilder();
                    for (int i = at + 1; i < line.Length; i++)
                        if (line[i] == '\\' && i + 1 < line.Length) { i++; value.Append(line[i] == 'n' ? '\n' : line[i]); } else value.Append(line[i]);
                    fields[line.Substring(0, at)] = value.ToString();
                }
                return fields;
            }
            private static string Number(long n) => n.ToString(CultureInfo.InvariantCulture);
            private static long Number(Dictionary<string, string> fields, string name) =>
                fields.TryGetValue(name, out string? text) && long.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out long n) ? n : 0;
            private static string Field(Dictionary<string, string> fields, string name) => fields.TryGetValue(name, out string? text) ? text : "";

            private static SyncId Calculated(string what, string from) => SyncId.From(SyncCrypto.Sha256(Encoding.UTF8.GetBytes("killendar 1 " + what + "\n" + from)));
            private static SyncId ItemId(Guid id) => SyncId.Parse(id.ToString("N"));
            private static Guid RowId(SyncId id) => Guid.ParseExact(id.ToString(), "N");
            private static SyncId? ReadId(string hex) => hex.Length == 2 * SyncId.Size && SyncBytes.FromHex(hex) is { } bytes ? SyncId.From(bytes) : null;

            // ---- which item a row belongs to ----

            /// <summary>A row's item. One that replaces a date of a series has the series' row, and which date it is.</summary>
            private sealed class Place
            {
                internal Place(SyncId item, CalendarEvent? series = null, string of = "") { Item = item; Series = series; Of = of; }
                internal readonly SyncId Item;
                internal readonly CalendarEvent? Series;
                internal readonly string Of;
            }

            private Dictionary<CalendarEvent, Place>? _places;
            private Dictionary<SyncId, CalendarEvent> _rows = [];
            private Dictionary<Guid, SyncId>? _mapped;
            private readonly Dictionary<CalendarEvent, (CalendarEvent Series, SyncId Item, string Of)> _dates = [];

            /// <summary>Rows whose number isn't their item's, such as a changed date that this device made and whose series is gone.</summary>
            private Dictionary<Guid, SyncId> Mapped => _mapped ??= HasTables ? Read("SELECT row, id FROM sync_rows", r => (Row: Guid.Parse(r.GetString(0)), Id: SyncId.Parse(r.GetString(1)))).ToDictionary(r => r.Row, r => r.Id) : [];

            private void Index()
            {
                if (_places != null) return;
                var events = _store._events; var places = new Dictionary<CalendarEvent, Place>(events.Count); var rows = new Dictionary<SyncId, CalendarEvent>(events.Count);
                if (_alike.Count > 2 * events.Count + 100) _alike.Clear();
                if (_dates.Count > 2 * events.Count + 100) _dates.Clear();
                SyncId Own(CalendarEvent row) => Mapped.TryGetValue(row.Id, out var id) ? id : ItemId(row.Id);

                var series = new Dictionary<Guid, (CalendarEvent Row, SyncId Item)>();
                foreach (var row in events) if (row.IsSeries) series[row.Id] = (row, Own(row));
                var dates = new Dictionary<string, List<CalendarEvent>>(StringComparer.Ordinal);
                foreach (var row in events)
                    if (row.SeriesId is Guid of && series.TryGetValue(of, out var its) && DateOf(row, its.Row, its.Item) is { Length: > 0 } date)
                    {
                        if (dates.TryGetValue(date, out var same)) same.Add(row); else dates[date] = [row];
                    }
                foreach (var date in dates)
                {
                    // Two rows for one date can only come from an old file. The other one goes along as an appointment of its own.
                    var id = Calculated("date", date.Key);
                    var row = date.Value.Count == 1 ? date.Value[0] : date.Value.OrderBy(r => Own(r).Equals(id) ? 0 : 1).ThenBy(r => r.Id.ToString("N"), StringComparer.Ordinal).First();
                    places[row] = new Place(id, series[row.SeriesId!.Value].Row, date.Key); rows[id] = row;
                }
                foreach (var row in events)
                {
                    if (places.ContainsKey(row)) continue;
                    var id = Own(row);
                    if (rows.ContainsKey(id)) id = ItemId(row.Id);
                    if (rows.ContainsKey(id)) id = Calculated("row", row.Id.ToString("N"));
                    places[row] = new Place(id); rows[id] = row;
                }
                _rows = rows; _places = places;
            }
            private Dictionary<CalendarEvent, Place> Places { get { Index(); return _places!; } }
            private CalendarEvent? RowFor(SyncId item) { Index(); return _rows.TryGetValue(item, out var row) ? row : null; }
            internal Guid RowOf(SyncId item) => RowFor(item)?.Id ?? RowId(item);

            /// <summary>The series and the date on its own clock, so moving the series to another hour changes nothing here. "" if it can't be found.</summary>
            private string DateOf(CalendarEvent row, CalendarEvent series, SyncId item)
            {
                if (_dates.TryGetValue(row, out var known) && ReferenceEquals(known.Series, series) && known.Item.Equals(item)) return known.Of;
                string of = Nominal(row, series) is { } at ? item + " " + at.ToString(DateOnly, CultureInfo.InvariantCulture) : "";
                _dates[row] = (series, item, of);
                return of;
            }

            /// <summary>Which start of the series this row replaces.</summary>
            private static DateTime? Nominal(CalendarEvent row, CalendarEvent series)
            {
                if (!row.OccurrenceStart.HasValue) return null;
                try { return Recurrence.CanonicalOccurrenceStart(series, row); }
                catch (Exception ex) when (CantTell(ex)) { }
                // The series doesn't fall there.
                try { return Recurrence.ToTimeBasis(series, row.OccurrenceStart.Value); }
                catch (Exception ex) when (CantTell(ex)) { return null; }
            }
            private static bool CantTell(Exception ex) => Recurrence.CantTell(ex);

            /// <summary>For a changed date, its series and the date. Null for a copy of one, whose ID says that it isn't the one.</summary>
            private (SyncId Series, DateTime Date, string Of)? Of(SyncItem item)
            {
                if (item.Shown(Replaces) is null or { IsNone: true }) return null;
                string of = Text(item, Replaces);
                return of.Length == 43 && ReadId(of.Substring(0, 32)) is { } series &&
                    DateTime.TryParseExact(of.Substring(33), DateOnly, CultureInfo.InvariantCulture, DateTimeStyles.None, out var date) && Calculated("date", of).Equals(item.Id) ? (series, date, of) : null;
            }

            /// <summary>
            /// The series that a changed date hangs on here, and which date it is. None if the series is gone, or if it
            /// doesn't fall on that date anymore, because somebody made it shorter while somebody else changed the date.
            /// Then it stands as an appointment of its own, or the next edit of the series would take it away. A date that a
            /// file brought along with a series that never had it says where it belongs in <see cref="Was"/>.
            /// </summary>
            private Hook? SeriesOf(SyncItem item)
            {
                if (Of(item) is not { } of || RowFor(of.Series) is not { IsSeries: true } series) return null;
                try
                {
                    return item.Shown(Was) is { IsNone: false } || Falls(series, series.AllDay ? of.Date : of.Date + Recurrence.SeriesClockStart(series).TimeOfDay) ? new Hook(series, of.Date, of.Of) : null;
                }
                catch (Exception ex) when (CantTell(ex)) { return null; }
            }
            private static bool Falls(CalendarEvent series, DateTime nominal) => Recurrence.GeneratesCanonicalStart(series, nominal);

            private sealed class Hook
            {
                internal Hook(CalendarEvent series, DateTime date, string of) { Series = series; Date = date; Of = of; }
                internal readonly CalendarEvent Series;
                internal readonly DateTime Date;
                internal readonly string Of;
            }

            // ---- a row as parts ----

            /// <param name="categories">The row's categories in their order. Null stands for one that nobody has an ID for yet.</param>
            private Dictionary<string, PartChange> PartsOf(CalendarEvent row, Place place, IReadOnlyList<SyncId?> categories)
            {
                var parts = new Dictionary<string, PartChange>(StringComparer.Ordinal);
                void Say(string name, PartType type, string? text) { if (Value(text) is { IsNone: false } value) parts[name] = new PartChange(name, type, value); }
                Say(Title, Keep, row.Title);
                Say(Where, Keep, row.Location);
                Say(Words, Keep, row.Description);
                Say(People, Keep, JoinAttendees(row.Attendees ?? []));
                Say(Time, Keep, TimeOf(row, place));
                Say(Alarm, Last, row.ReminderMinutes is int minutes ? Number(minutes) : "");
                Say(Kept, Last, string.Join("\n", row.KeptProperties ?? []));
                Say(Uid, Last, row.ExternalUid);
                Say(Created, Last, ToStoreUtc(row.Created));
                for (int i = 0; i < categories.Count; i++) Say(Cat + (categories[i]?.ToString() ?? "?" + i), Last, Number(i));
                if (place.Series != null)
                {
                    Say(Replaces, Last, place.Of);
                    Say(Was, Last, WasOf(row, place.Series));
                }
                if (row.IsSeries)
                {
                    foreach (var day in SkippedBy(row)) Say(Skip + day.Key, Last, day.Value);
                    foreach (var day in row.ExtraDates ?? []) Say(Extra + day.ToString(DateOnly, CultureInfo.InvariantCulture), Last, Yes);
                }
                return parts;
            }

            /// <summary>
            /// Everything that decides when it happens, the rule too, so of two edits one stays whole and never half of each.
            /// </summary>
            private static string TimeOf(CalendarEvent row, Place place)
            {
                bool rule = row.IsSeries; string clock = "", anchor = "";
                if (!row.AllDay)
                {
                    string its = ClockOf(row);
                    // A changed date says nothing if it's on its series' clock. A series on this computer's clock has to say
                    // which one that is, or another one somewhere else would repeat it on its own.
                    if (place.Series != null ? its != ClockOf(place.Series) : rule || its != Here) clock = its == Here && rule ? Home + Common(ClockHere) : its;
                    if (clock.Length > 0 && its != Here) anchor = ToStore(row.RepeatAnchor!.Value, true);
                }
                return Pack(("day", row.AllDay ? Yes : ""), ("start", ToStore(row.Start, row.AllDay)), ("end", ToStore(row.End, row.AllDay)),
                    ("days", row.DurationDays > 0 ? Number(row.DurationDays) : ""), ("ticks", row.DurationTimeTicks > 0 ? Number(row.DurationTimeTicks) : ""),
                    ("clock", clock), ("anchor", anchor),
                    ("every", rule ? Number((int)row.Repeat) + ":" + Number(Math.Max(1, row.RepeatInterval)) : ""),
                    ("on", rule ? JoinDays((row.RepeatDays ?? []).Distinct().OrderBy(d => d)) : ""),
                    ("week", rule && row.RepeatWeekStart != DayOfWeek.Sunday ? Number((int)row.RepeatWeekStart) : ""),
                    ("month", rule && row.Repeat == RepeatFreq.Monthly && row.RepeatMonthWeek != 0 ? Number(row.RepeatMonthWeek) : ""),
                    ("shift", rule && row.RepeatShift != 0 ? Number(Math.Sign(row.RepeatShift)) : ""),
                    ("count", rule && row.RepeatCount > 0 ? Number(row.RepeatCount) : ""),
                    ("until", rule ? ToStoreDate(row.RepeatUntil) : ""), ("last", rule ? ToStoreExact(row.RepeatUntilExact) : ""));
            }

            private const string Here = "local", Utc = "utc", Zone = "zone:", Home = "own:";
            private static string ClockOf(CalendarEvent row) => !Recurrence.UsesTimeBasis(row) ? Here : row.RepeatTimeBasis == RecurrenceTimeBasis.Utc ? Utc : Zone + row.RepeatZoneId;
            /// <summary>The original start, if it isn't simply the series' time on that date, or if the series never had that date.</summary>
            private static string WasOf(CalendarEvent row, CalendarEvent series)
            {
                if (Nominal(row, series) is { } nominal && (series.AllDay || nominal.TimeOfDay == Recurrence.SeriesClockStart(series).TimeOfDay) && Falls(series, nominal)) return "";
                bool date = row.OccurrenceAnchor.HasValue ? row.OccurrenceBasis == OccurrenceTimeBasis.Date : row.AllDay;
                return Pack(("day", date ? Yes : ""), ("start", ToStore(row.OccurrenceStart!.Value, date)), ("anchor", row.OccurrenceAnchor.HasValue ? ToStore(row.OccurrenceAnchor.Value, true) : ""),
                    ("basis", Number((int)row.OccurrenceBasis)), ("zone", row.OccurrenceZoneId));
            }

            /// <summary>The skipped dates on the series' own clock.</summary>
            private static SortedDictionary<string, string> SkippedBy(CalendarEvent series)
            {
                var days = new SortedDictionary<string, string>(StringComparer.Ordinal);
                var clock = series.AllDay ? TimeSpan.Zero : Recurrence.SeriesClockStart(series).TimeOfDay;
                foreach (var at in series.SkipOccurrences ?? [])
                {
                    string day = at.ToString(DateOnly, CultureInfo.InvariantCulture);
                    if (at.TimeOfDay == clock) days[day] = Yes; else if (!days.ContainsKey(day)) days[day] = at.TimeOfDay.ToString("c", CultureInfo.InvariantCulture);
                }
                foreach (var day in series.SkipDates ?? [])
                {
                    if (!Recurrence.UsesTimeBasis(series)) { days[day.ToString(DateOnly, CultureInfo.InvariantCulture)] = Yes; continue; }
                    // A day on this computer's calendar. The series may have another one there.
                    for (int i = -1; i <= 1; i++)
                        try { if (Recurrence.FromTimeBasis(series, day.Date.AddDays(i) + clock).ToLocalTime().Date == day.Date) days[day.AddDays(i).ToString(DateOnly, CultureInfo.InvariantCulture)] = Yes; }
                        catch (Exception ex) when (CantTell(ex)) { }
                }
                return days;
            }

            // ---- the row that follows from a state ----

            /// <summary>Null if something in it isn't here yet or can't be read.</summary>
            private (CalendarEvent Row, Place Place, IReadOnlyList<SyncId?> Categories)? Make(SyncItem item) => Make(item, SeriesOf(item));
            /// <param name="on">The series that it hangs on, or null for an appointment of its own.</param>
            private (CalendarEvent Row, Place Place, IReadOnlyList<SyncId?> Categories)? Make(SyncItem item, Hook? on)
            {
                if (item.Files.Any(f => !Files.Contains(f) && !_long.ContainsKey(f))) return null;
                var time = Unpack(Text(item, Time)); bool allDay = Field(time, "day") == Yes;
                DateTime start = FromStore(Field(time, "start"), allDay), end = FromStore(Field(time, "end"), allDay);
                if (start == default || end == default) return null;
                var categories = CategoriesOf(item, Standing);
                var row = new CalendarEvent
                {
                    Id = RowId(item.Id), Start = start, End = end, AllDay = allDay,
                    DurationDays = (int)Math.Min(int.MaxValue, Math.Max(0, Number(time, "days"))), DurationTimeTicks = Math.Max(0, Number(time, "ticks")),
                    Title = TitleOf(item), Location = Text(item, Where), Description = Text(item, Words),
                    Attendees = SplitAttendees(Text(item, People)), ExternalUid = Text(item, Uid),
                    KeptProperties = Text(item, Kept) is { Length: > 0 } kept ? [.. kept.Split('\n')] : [],
                    ReminderMinutes = int.TryParse(Text(item, Alarm), NumberStyles.None, CultureInfo.InvariantCulture, out int minutes) && minutes <= Reminders.MaxMinutes ? minutes : null,
                    Created = Text(item, Created) is { Length: > 0 } created ? FromStoreUtc(created) : DateTime.SpecifyKind(DateTime.MinValue, DateTimeKind.Utc),
                    Categories = NormalizeCategories(string.Join(", ", categories.Select(c => Standing.Shown[c!.Value].Name))),
                };
                string clock = Field(time, "clock");
                // On the clock of a place that this computer doesn't know, nothing could be shown. So it's on this one's, and nobody calls that a change.
                if (clock == Utc || clock.StartsWith(Zone, StringComparison.Ordinal) && TimeZones.Find(clock.Substring(Zone.Length)) != null)
                {
                    row.RepeatTimeBasis = clock == Utc ? RecurrenceTimeBasis.Utc : RecurrenceTimeBasis.SourceZone;
                    row.RepeatZoneId = clock == Utc ? "" : clock.Substring(Zone.Length);
                    row.RepeatAnchor = FromStoreNullable(Field(time, "anchor"), true);
                }
                try
                {
                    if (on != null && Follow(item, row, on.Series, on.Date, clock)) return (row, new Place(item.Id, on.Series, on.Of), categories);
                    SetRule(item, row, time, clock);
                    return (row, new Place(item.Id), categories);
                }
                catch (Exception ex) when (CantTell(ex)) { return null; }   // such as a time zone that this computer doesn't know
            }

            private static void SetRule(SyncItem item, CalendarEvent row, Dictionary<string, string> time, string clock)
            {
                string[] every = Field(time, "every").Split(':');
                if (every.Length != 2 || !int.TryParse(every[0], NumberStyles.None, CultureInfo.InvariantCulture, out int freq) || ToFreq(freq) == RepeatFreq.None) return;
                row.Repeat = ToFreq(freq);
                row.RepeatInterval = int.TryParse(every[1], NumberStyles.None, CultureInfo.InvariantCulture, out int n) ? Math.Max(1, n) : 1;
                row.RepeatDays = SplitDays(Field(time, "on"));
                row.RepeatWeekStart = (DayOfWeek)Math.Max(0, Math.Min(6, Number(time, "week")));
                row.RepeatMonthWeek = row.Repeat == RepeatFreq.Monthly ? (int)Math.Max(-1, Math.Min(4, Number(time, "month"))) : 0;
                row.RepeatShift = Math.Sign(Number(time, "shift"));
                row.RepeatCount = (int)Math.Max(0, Math.Min(int.MaxValue, Number(time, "count")));
                row.RepeatUntil = FromStoreDate(Field(time, "until"));
                row.RepeatUntilExact = FromStoreExact(Field(time, "last"));

                var days = new List<DateTime>();
                foreach (string part in item.Parts)
                {
                    bool skip = part.StartsWith(Skip, StringComparison.Ordinal);
                    if (!skip && !part.StartsWith(Extra, StringComparison.Ordinal) || item.Shown(part) is not { Here: { } said }) continue;
                    if (!DateTime.TryParseExact(part.Substring(skip ? Skip.Length : Extra.Length), DateOnly, CultureInfo.InvariantCulture, DateTimeStyles.None, out var day)) continue;
                    if (!skip) row.ExtraDates.Add(day);
                    else if (Encoding.UTF8.GetString(said) is var at && at == Yes) days.Add(day);
                    else if (TimeSpan.TryParseExact(at, "c", CultureInfo.InvariantCulture, out var other) && other >= TimeSpan.Zero && other < TimeSpan.FromDays(1)) row.SkipOccurrences.Add(day + other);
                }
                row.SkipDates = days;
                if (row.AllDay) return;
                // On the clock of the place where it was made, if this isn't it, the way the store does it for the whole file.
                if (clock.StartsWith(Home, StringComparison.Ordinal) && clock.Substring(Home.Length) is var made && !SameClock(made, ClockHere) && TimeZones.Find(made) != null) { SetClock(row, Common(made)); return; }
                var time0 = Recurrence.SeriesClockStart(row).TimeOfDay;
                row.SkipOccurrences = [.. row.SkipOccurrences.Concat(days.Select(d => d + time0)).OrderBy(d => d)];
                row.SkipDates = [];
            }

            /// <summary>Makes the row stand for one date of the series.</summary>
            private bool Follow(SyncItem item, CalendarEvent row, CalendarEvent series, DateTime date, string clock)
            {
                try
                {
                    var was = Unpack(Text(item, Was));
                    if (was.Count > 0)
                    {
                        row.OccurrenceStart = FromStore(Field(was, "start"), Field(was, "day") == Yes);
                        row.OccurrenceAnchor = FromStoreNullable(Field(was, "anchor"), true);
                        row.OccurrenceBasis = (OccurrenceTimeBasis)Math.Max(0, Math.Min(3, Number(was, "basis")));
                        row.OccurrenceZoneId = Field(was, "zone");
                    }
                    else Recurrence.SetOccurrenceIdentity(row, series, series.AllDay ? date : date + Recurrence.SeriesClockStart(series).TimeOfDay);
                    row.SeriesId = series.Id;
                    // Its series was made on another clock than this computer's, so the store has put both on that one.
                    bool elsewhere = Recurrence.UsesTimeBasis(series) && Of(item) is { } of && State(Event, of.Series) is { } its && Field(Unpack(Text(its, Time)), "clock").StartsWith(Home, StringComparison.Ordinal);
                    if (elsewhere && was.Count > 0) SetClock(row, series);
                    if (elsewhere || clock.Length == 0) { row.RepeatTimeBasis = series.RepeatTimeBasis; row.RepeatZoneId = series.RepeatZoneId; row.RepeatAnchor = series.RepeatAnchor; }
                    return true;
                }
                catch (Exception ex) when (CantTell(ex))
                {
                    row.SeriesId = null; row.OccurrenceStart = row.OccurrenceAnchor = null; row.OccurrenceBasis = OccurrenceTimeBasis.Date; row.OccurrenceZoneId = "";
                    return false;
                }
            }

            /// <summary>A copy has the device's name after its title. One that was deleted and brought back has it in the title itself.</summary>
            private string TitleOf(SyncItem item)
            {
                string title = Text(item, Title), after = item.Shown(SyncItem.CopyPart) is { IsNone: false } ? After(item) : "";
                return title.EndsWith(after, StringComparison.Ordinal) ? title : title + after;
            }

            /// <summary>What a copy has after its title: the device whose change it holds. The list keeps the names of removed ones too.</summary>
            private string After(SyncItem copy) => copy.Shown(SyncItem.CopyPart)?.Here is { Length: SyncId.Size } by && SyncLoop.ListOf(this)?.NameOf(SyncId.From(by)) is { Length: > 0 } name ? " (" + name + ")" : "";

            // ---- comparing ----

            private readonly Dictionary<CalendarEvent, (SyncItem State, CalendarEvent? Series, int Names, DateTime Modified)> _alike = [];
            /// <summary>Changed dates that say the right thing, but hang on a series they don't belong to, or on none although they do.
            /// Nobody has changed those. What they belong to has come back, gone, or lost that date. See <see cref="Hang"/>.</summary>
            private readonly HashSet<SyncId> _loose = [];

            /// <summary>What the row says that its state doesn't. The same pair of row and state isn't compared twice.</summary>
            private IReadOnlyList<PartChange> Differs(CalendarEvent row, Place place, SyncItem? state)
            {
                if (state != null && _alike.TryGetValue(row, out var was) && ReferenceEquals(was.State, state) && ReferenceEquals(was.Series, place.Series) && was.Names == _nameRound && was.Modified == row.Modified) return [];
                var categories = CategoriesOf(row); var mine = PartsOf(row, place, categories);
                if (state == null) return AsTheOthersSayIt(place, mine);
                // Whether it hangs on its series isn't something that anybody says, so it's compared the way it is.
                var of = Of(state); bool hangs = ReferenceEquals(place.Series, SeriesOf(state)?.Series) && (place.Series != null || row.SeriesId == null);
                var made = Make(state, place.Series == null || of == null ? null : new Hook(place.Series, of.Value.Date, of.Value.Of)); var its = made?.Categories ?? CategoriesOf(state, Standing); var differ = new List<PartChange>();
                // If no row follows from it here, because this computer doesn't know its time zone, the words themselves are compared.
                var theirs = made is { } m ? PartsOf(m.Row, m.Place, m.Categories) : state.Parts.Where(p => p != SyncItem.CopyPart && !state.Shown(p)!.IsNone)
                    .ToDictionary(p => p, p => new PartChange(p, state.TypeOf(p)!.Value, state.Shown(p)!), StringComparer.Ordinal);
                foreach (string name in mine.Keys.Union(theirs.Keys))
                {
                    if (name.StartsWith(Cat, StringComparison.Ordinal)) continue;
                    var said = mine.TryGetValue(name, out var part) ? part : new PartChange(name, theirs[name].Type, PartValue.None);
                    if (theirs.TryGetValue(name, out var had) ? had.Value.SameAs(said.Value) : said.Value.IsNone) continue;
                    // Said again in the same words, it would never end.
                    if (state.Shown(name) is { } raw ? !raw.SameAs(said.Value) : !said.Value.IsNone) differ.Add(said);
                    // From now on the title is what somebody typed, without the device's name after it.
                    if (name == Title && state.Shown(SyncItem.CopyPart) is { IsNone: false }) differ.Add(new PartChange(SyncItem.CopyPart, Last, PartValue.None));
                }
                if (!categories.SequenceEqual(its))
                {
                    // All of them, or the others' order could move the first one, which gives the color.
                    foreach (string name in state.Parts.Where(p => p.StartsWith(Cat, StringComparison.Ordinal) && !mine.ContainsKey(p) && !state.Shown(p)!.IsNone)) differ.Add(new PartChange(name, Last, PartValue.None));
                    foreach (var c in mine.Values.Where(p => p.Name.StartsWith(Cat, StringComparison.Ordinal) && state.Shown(p.Name)?.SameAs(p.Value) != true)) differ.Add(c);
                }
                if (differ.Count > 0) return differ;
                if (!hangs) _loose.Add(state.Id);
                // One that stands alone is looked at every time, because its series can come back.
                else if (of == null || place.Series != null) _alike[row] = (state, place.Series, _nameRound, row.Modified);
                return differ;
            }

            /// <summary>This device never had a state for it. If the others have it, whatever says the same is said in their words, because the core compares those.</summary>
            private IReadOnlyList<PartChange> AsTheOthersSayIt(Place place, Dictionary<string, PartChange> mine)
            {
                if (Get(new ItemName(Event, place.Item))?.Held is not { Deleted: false, InConflict: false } held || Make(held) is not { } made) return [.. mine.Values];
                var theirs = PartsOf(made.Row, made.Place, made.Categories);
                bool categories = mine.Keys.Where(IsCategory).OrderBy(n => n, StringComparer.Ordinal).SequenceEqual(theirs.Keys.Where(IsCategory).OrderBy(n => n, StringComparer.Ordinal)) &&
                    mine.Values.Where(p => IsCategory(p.Name)).All(p => theirs[p.Name].Value.SameAs(p.Value));
                return [.. mine.Values.Select(p => (IsCategory(p.Name) ? categories : theirs.TryGetValue(p.Name, out var t) && t.Value.SameAs(p.Value)) && held.Shown(p.Name) is { IsNone: false } raw ? new PartChange(p.Name, p.Type, raw) : p)];
                static bool IsCategory(string name) => name.StartsWith(Cat, StringComparison.Ordinal);
            }
        }
    }
}
