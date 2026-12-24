using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using KillerFamily.Sync;
using Killendar.Models;

namespace Killendar.Services
{
    public partial class EventStore
    {
        // ============================================================
        // Categories. The calendar knows them by name, and an appointment holds the names. For the
        // others each one is an item with an ID, so renaming one is one change, and an appointment
        // names IDs. Which name belongs to which ID follows from all of these items together.
        // ============================================================
        internal sealed partial class Syncing
        {
            private const string Name = "name", Color = "color", Into = "into";

            /// <summary>Names are the same if only A to Z differ in case, as in the calendar's own table.</summary>
            private sealed class ByLetters : IEqualityComparer<string>
            {
                internal static readonly ByLetters Order = new();
                internal static string Fold(string name) => string.Concat(name.Select(c => c is >= 'A' and <= 'Z' ? (char)(c + 32) : c));
                public bool Equals(string? a, string? b) => a == null || b == null ? a == b : a.Length == b.Length && Fold(a) == Fold(b);
                public int GetHashCode(string name) => StringComparer.Ordinal.GetHashCode(Fold(name));
            }

            /// <summary>All categories that aren't deleted, as they follow from their states.</summary>
            private sealed class Categories
            {
                /// <summary>The one that each of them is shown as. Two with one name are one.</summary>
                internal readonly Dictionary<SyncId, SyncId> Root = [];
                internal readonly Dictionary<SyncId, (string Name, string? Color)> Shown = [];
                internal readonly Dictionary<string, SyncId> Ids = new(ByLetters.Order);
                /// <summary>Those that have the name of another one, and which one.</summary>
                internal readonly List<(SyncId Id, SyncId Into)> Same = [];

                internal Categories(IEnumerable<(SyncId Id, string Name, string? Color, SyncId? Into)> states)
                {
                    var all = states.OrderBy(s => s.Id).ToDictionary(s => s.Id);
                    var end = all.Keys.ToDictionary(id => id, End);
                    foreach (var id in all.Keys.Where(id => end[id].Equals(id))) if (!Ids.ContainsKey(all[id].Name)) Ids[all[id].Name] = id; else Same.Add((id, Ids[all[id].Name]));
                    foreach (var id in all.Keys) Root[id] = Ids[all[end[id]].Name];
                    foreach (var one in Root.GroupBy(r => r.Value, r => all[r.Key])) Shown[one.Key] = (all[one.Key].Name, all[one.Key].Color ?? one.Select(m => m.Color).FirstOrDefault(c => c != null));

                    // Which device hears of what first must not matter, so this goes to the end. In a circle it's the lowest one.
                    SyncId End(SyncId id)
                    {
                        var path = new List<SyncId>();
                        while (!path.Contains(id)) { path.Add(id); if (all[id].Into is not { } next || !all.ContainsKey(next)) return id; id = next; }
                        return path.Skip(path.IndexOf(id)).Min();
                    }
                }
            }

            private Categories? _standing, _before;
            /// <summary>Goes up when names may have changed, because then no row counts as compared anymore.</summary>
            private int _nameRound;
            private Categories Standing => _standing ??= new Categories(Entries.Values.Where(e => e.Name.Kind == Category && e.State is { Deleted: false }).Select(e => e.State!)
                .Select(s => (s.Id, Text(s, Name), Text(s, Color) is { Length: > 0 } color ? color : null, ReadId(Text(s, Into)))).Where(s => s.Item2.Length > 0));

            // ---- the names in this file ----

            private Dictionary<string, SyncId>? _known;
            private Dictionary<SyncId, string>? _claimed;
            /// <summary>Which category a name was, the last time this was looked at. The store changes it when somebody renames
            /// one, or that would look like one that was deleted and another one that's new.</summary>
            private Dictionary<string, SyncId> Known => _known ??= (HasTables ? Read("SELECT name, id FROM sync_names", r => (Name: r.GetString(0), Id: SyncId.Parse(r.GetString(1)))) : [])
                .ToDictionary(n => n.Name, n => n.Id, ByLetters.Order);
            private void SetKnown(Dictionary<string, SyncId> names)
            {
                if (!HasTables || names.Count == Known.Count && names.All(n => Known.TryGetValue(n.Key, out var id) && id.Equals(n.Value))) return;
                Run("DELETE FROM sync_names");
                foreach (var n in names) Run("INSERT INTO sync_names (name, id) VALUES ($p0, $p1)", n.Key, n.Value.ToString());
                _known = new Dictionary<string, SyncId>(names, ByLetters.Order); _claimed = null;
            }

            /// <summary>The category that this name stands for in this file, by the states as they were before what's being written now.</summary>
            private SyncId? IdOf(string name, Categories standing)
            {
                if (Known.TryGetValue(name, out var id) && standing.Root.TryGetValue(id, out var root)) return root;
                // The one with this name in the states may have been renamed here, and this is another one.
                _claimed ??= Known.GroupBy(k => k.Value).ToDictionary(k => k.Key, k => k.First().Key);
                return standing.Ids.TryGetValue(name, out id) && !_claimed.ContainsKey(id) ? id : null;
            }
            private IReadOnlyList<SyncId?> CategoriesOf(CalendarEvent row) => CategoriesOf(row, Standing);
            private IReadOnlyList<SyncId?> CategoriesOf(CalendarEvent row, Categories standing)
            {
                if (string.IsNullOrEmpty(row.Categories)) return [];
                var all = new List<SyncId?>();
                foreach (string name in SplitCategories(NormalizeCategories(row.Categories))) if (IdOf(name, standing) is var id && (id == null || !all.Contains(id))) all.Add(id);
                return all;
            }
            private IReadOnlyList<SyncId?> CategoriesOf(SyncItem state, Categories standing)
            {
                List<(long Place, SyncId Id)>? all = null;
                foreach (string part in state.Parts)
                    if (part.StartsWith(Cat, StringComparison.Ordinal) && !state.Shown(part)!.IsNone && ReadId(part.Substring(Cat.Length)) is { } id && standing.Root.TryGetValue(id, out var root))
                        (all ??= []).Add((long.TryParse(Text(state, part), NumberStyles.None, CultureInfo.InvariantCulture, out long place) ? place : long.MaxValue, root));
                return all == null ? [] : [.. all.OrderBy(c => c.Place).ThenBy(c => c.Id).Select(c => c.Id).Distinct().Select(c => (SyncId?)c)];
            }

            // ---- what somebody changed ----

            /// <summary>
            /// Nothing here was ever compared, and the others have things already, so this device is joining. The colors that a
            /// new calendar starts with aren't anybody's then, unless something uses them. If they came along, every new computer
            /// would bring back the ones that somebody has deleted.
            /// </summary>
            private bool Joining => !Entries.Values.Any(e => e.State != null && IsOurs(e.Name.Kind)) && Entries.Values.Any(e => e.Held != null && IsOurs(e.Name.Kind));
            private void LeaveOutTheStart()
            {
                if (!Joining) return;
                var used = UsedNames(); var all = _store.ListCategories(); var stay = all.Where(c => used.Contains(c.Name) || !DefaultCategories.Contains(c)).ToList();
                if (stay.Count < all.Count) SetCategories(stay);
            }
            /// <summary>
            /// An appointment here has a category that nobody gave a color on this computer, and the others' category of that name,
            /// which arrives just now, has one. This one gets it too. Without that, it would look like a color that was taken away
            /// here, and it would be gone everywhere.
            /// </summary>
            private void TakeColors()
            {
                if (!Entries.Values.Any(e => e.Name.Kind == Category && e.State == null && e.Held is { Deleted: false })) return;
                var all = _store.ListCategories(); var standing = Standing; int before = all.Count;
                foreach (string name in UsedNames().Where(u => !all.Any(c => ByLetters.Order.Equals(c.Name, u)) && IdOf(u, standing) == null).ToArray())
                    if (Get(new ItemName(Category, Calculated("category", ByLetters.Fold(name)))) is { State: null, Held: { Deleted: false } held } && ByLetters.Order.Equals(Text(held, Name), name) && Text(held, Color) is { Length: > 0 } color) all.Add((name, color));
                if (all.Count > before) SetCategories(all);
            }
            private HashSet<string> UsedNames()
            {
                var used = new HashSet<string>(ByLetters.Order);
                foreach (string some in _store._events.Select(e => e.Categories).Where(c => !string.IsNullOrEmpty(c)).Distinct()) used.UnionWith(SplitCategories(some));
                return used;
            }

            private List<IReadOnlyList<ItemChange>> CategoryChanges()
            {
                var steps = new List<IReadOnlyList<ItemChange>>(); var standing = Standing; var here = new HashSet<SyncId>(); var made = new HashSet<SyncId>();
                var defined = _store.ListCategories().Where(c => !string.IsNullOrWhiteSpace(c.Name)).ToList(); var used = UsedNames();
                var names = defined.Select(c => (c.Name, Color: (string?)c.Color)).Concat(used.Where(u => !defined.Any(c => ByLetters.Order.Equals(c.Name, u))).Select(u => (Name: u, Color: (string?)null)));
                foreach (var (name, color) in names)
                {
                    if (IdOf(name, standing) is not { } id)
                    {
                        id = Fresh(name, made); made.Add(id);
                        steps.Add([ItemChange.Write(new ItemName(Category, id), color == null ? [Says(Name, name)] : [Says(Name, name), Says(Color, color)])]);
                        continue;
                    }
                    if (!here.Add(id)) continue;   // two of one name can't be told apart
                    var was = standing.Shown[id]; var changes = new Dictionary<SyncId, List<PartChange>>();
                    void Change(SyncId of, PartChange part) { if (changes.TryGetValue(of, out var some)) some.Add(part); else changes[of] = [part]; }
                    if (color != null ? was.Name != name : !ByLetters.Order.Equals(was.Name, name))
                    {
                        Change(id, Says(Name, name));
                        // The others of that name go along. Nobody says so before this, because two can have one name only for a
                        // moment, while somebody's new names are still arriving, and that must not make them one for good.
                        foreach (var (other, _) in standing.Same.Where(s => s.Into.Equals(id))) Change(other, Says(Into, id.ToString()));
                    }
                    if (color != null && was.Color != color) Change(id, Says(Color, color));
                    if (color == null && was.Color != null) foreach (var one in Members(id).Where(m => Text(State(Category, m)!, Color).Length > 0)) Change(one, Says(Color, null));
                    if (changes.Count > 0) steps.Add([.. changes.Select(c => ItemChange.Write(new ItemName(Category, c.Key), [.. c.Value]))]);
                }
                // One without a color was never defined, so it isn't missing. The ones that were joined to it would stand for themselves again.
                foreach (var gone in standing.Shown.Where(c => c.Value.Color != null && !here.Contains(c.Key))) steps.Add([.. Members(gone.Key).Select(m => ItemChange.Delete(new ItemName(Category, m)))]);
                return steps;

                IEnumerable<SyncId> Members(SyncId root) => standing.Root.Where(r => r.Value.Equals(root)).Select(r => r.Key).ToArray();
                PartChange Says(string part, string? text) => new(part, Last, Value(text));
            }

            /// <summary>Calculated from the name, so two devices that make the same one have one. But not if that ID was used for
            /// something else, or a new "Work" would get back every appointment of the one that was deleted.</summary>
            private SyncId Fresh(string name, HashSet<SyncId> made)
            {
                var id = Calculated("category", ByLetters.Fold(name)); var entry = Get(new ItemName(Category, id));
                bool free = entry == null || entry.State == null && entry.Held is { Deleted: false } held && ByLetters.Order.Equals(Text(held, Name), name);
                return free && !made.Contains(id) ? id : SyncId.From(SyncCrypto.Random(SyncId.Size));
            }

            /// <summary>When nothing is left to report, the names are what the states say.</summary>
            private void KeepNames() => SetKnown(Standing.Shown.ToDictionary(c => c.Value.Name, c => c.Key, ByLetters.Order));

            // ---- what arrived ----

            private void SetCategories(List<(string Name, string Color)> all)
            {
                // The order is the file's own, and so is each row's number, which nobody uses for anything else.
                Run("DELETE FROM categories");
                foreach (var (name, color) in all) AddCategory(_db!, name, color);
                _namesChanged = true;
            }

            /// <summary>
            /// The definitions, and the names in the appointments. While something is still to be reported, only what these items
            /// are about changes, so nothing that somebody did here gets lost.
            /// </summary>
            private void WriteCategories(IReadOnlyList<SyncItem> items)
            {
                var before = _before ?? Standing; var now = Standing; _before = null;
                var direct = new HashSet<SyncId>(items.Select(i => i.Id));
                foreach (var r in before.Root) if (direct.Contains(r.Key)) direct.Add(r.Value);
                foreach (var r in now.Root) if (direct.Contains(r.Key) || !before.Root.TryGetValue(r.Key, out var was) || !was.Equals(r.Value)) { direct.Add(r.Key); direct.Add(r.Value); }

                var ids = new Dictionary<string, SyncId?>(ByLetters.Order); SyncId? Id(string name) => ids.TryGetValue(name, out var id) ? id : ids[name] = IdOf(name, before);
                string? NameNow(SyncId id) => now.Root.TryGetValue(id, out var root) ? now.Shown[root].Name : null;

                var defined = _store.ListCategories(); var stay = new List<(string Name, string Color)>(); var done = new HashSet<SyncId>(); var taken = new HashSet<string>(ByLetters.Order);
                void Add(string name, string color) { if (taken.Add(name)) stay.Add((name, color)); }
                foreach (var (name, color) in defined)
                {
                    if (Id(name) is not { } id || !direct.Contains(id)) { Add(name, color); continue; }
                    if (now.Root.TryGetValue(id, out var root) && done.Add(root) && now.Shown[root].Color is { } its) Add(now.Shown[root].Name, its);
                }
                foreach (var one in now.Shown.Where(c => direct.Contains(c.Key) && !done.Contains(c.Key) && c.Value.Color != null).OrderBy(c => c.Key)) Add(one.Value.Name, one.Value.Color!);

                var rows = new List<CalendarEvent>();
                foreach (var row in _store._events)
                {
                    var had = SplitCategories(NormalizeCategories(row.Categories)); var state = State(Event, Places[row].Item);
                    if (had.Count == 0 && state == null) continue;
                    var said = had.Select(Id).ToList(); List<string> names;
                    // If the row said what follows from its state, it says what follows now. Otherwise only the names change.
                    if (state != null && said.Distinct().SequenceEqual(CategoriesOf(state, before))) names = [.. CategoriesOf(state, now).Select(c => NameHere(c!.Value))];
                    else names = [.. had.Zip(said, (name, id) => id is { } known && direct.Contains(known) ? NameNow(known) : name).OfType<string>()];
                    string text = NormalizeCategories(string.Join(", ", names));
                    if (text == NormalizeCategories(row.Categories)) continue;
                    var changed = row.Clone(); changed.Categories = text; rows.Add(changed);
                }

                var known = Known.Where(k => !direct.Contains(k.Value) && now.Root.ContainsKey(k.Value)).ToDictionary(k => k.Key, k => k.Value, ByLetters.Order);
                foreach (var one in now.Shown.Where(c => direct.Contains(c.Key))) known[one.Value.Name] = one.Key;
                if (!stay.SequenceEqual(defined)) SetCategories(stay);
                if (rows.Count > 0) { SaveRows(rows); _namesChanged = true; }
                SetKnown(known);

                // One that isn't among these items can have a new name here that nobody was told yet.
                string NameHere(SyncId id) => !direct.Contains(id) && Known.FirstOrDefault(k => k.Value.Equals(id)).Key is { } mine ? mine : now.Shown[id].Name;
            }
        }
    }
}
