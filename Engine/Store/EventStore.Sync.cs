using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using KillerFamily.Sync;
using Microsoft.Data.Sqlite;
using Killendar.Models;

namespace Killendar.Services
{
    public partial class EventStore
    {
        /// <summary>The open calendar, the way the shared sync loop works with it. It's for this file as it
        /// is open now: once the calendar is closed or locked, it says so and the loop ends.</summary>
        /// <param name="window">Runs something on the window's thread, where the appointments belong.
        /// Without it, whoever calls is on the right thread already.</param>
        internal Syncing Sync(Func<Action, CancellationToken, Task>? window = null) => new(this, window);

        /// <summary>
        /// Killendar's side of sync. The loop knows no appointments, and this knows no keys or servers.
        ///
        /// What every device agrees on is in the states (<see cref="SyncItem"/>). The rows of the calendar
        /// follow from them, and from nothing else: EventStore.SyncRows.cs turns one into the other.
        /// EventStore.SyncChanges.cs finds what somebody changed, by asking which row doesn't say what
        /// follows from its state. EventStore.SyncWrite.cs writes the rows that follow.
        ///
        /// The tables are made when sync is turned on. An older Killendar leaves them alone, and what
        /// it changes is found the same way.
        /// </summary>
        internal sealed partial class Syncing : ISyncApp, ISyncStore
        {
            internal const string Event = "event", Reminder = "reminder", Category = "category", Template = "template";

            private const string Tables =
                "CREATE TABLE IF NOT EXISTS sync_items (kind TEXT NOT NULL, id TEXT NOT NULL, state BLOB, held BLOB, missing INTEGER NOT NULL, PRIMARY KEY (kind, id));" +
                "CREATE TABLE IF NOT EXISTS sync_notes (name TEXT PRIMARY KEY, value BLOB NOT NULL);" +
                // Categories as they were called when this looked at them the last time.
                "CREATE TABLE IF NOT EXISTS sync_names (name TEXT PRIMARY KEY COLLATE NOCASE, id TEXT NOT NULL);" +
                // Only for rows whose number isn't their item's.
                "CREATE TABLE IF NOT EXISTS sync_rows (row TEXT PRIMARY KEY, id TEXT NOT NULL);" +
                // Series that make sense only together, see SayTogether.
                "CREATE TABLE IF NOT EXISTS sync_with (row TEXT NOT NULL, other TEXT NOT NULL);" +
                "CREATE TABLE IF NOT EXISTS sync_files (sha TEXT PRIMARY KEY, bytes BLOB NOT NULL);";
            private static readonly string[] TableNames = ["sync_items", "sync_notes", "sync_names", "sync_rows", "sync_with", "sync_files"];
            private const string CountKey = "sync_count";

            private readonly EventStore _store;
            private readonly SqliteConnection? _db;
            private readonly Func<Action, CancellationToken, Task>? _window;

            internal Syncing(EventStore store, Func<Action, CancellationToken, Task>? window) { _store = store; _db = store._db; _window = window; }

            /// <summary>Whether the appointment in this row is open with typing that isn't saved.</summary>
            internal Func<Guid, bool>? IsBeingEdited { get; set; }
            /// <summary>True while the calendar says that it has changed, and the change came from another device.</summary>
            internal bool Arriving { get; private set; }

            /// <summary>Says so when anything is written into this calendar, but not what sync writes itself. SQLite calls it in the
            /// middle of the statement, on whichever thread that is, so nothing can be asked of the calendar there. This way
            /// a reminder or a template is noticed too, which the calendar's own <see cref="Changed"/> doesn't mention.</summary>
            internal void WhenWritten(Action written)
            {
                if (_db == null) return;
                // A backup writes its rows into another file through the same connection.
                SQLitePCL.raw.sqlite3_update_hook(_db.Handle, (_, _, file, _, _) => { if (!_writes && file.utf8_to_string() == "main") written(); }, null);
            }

            // ---- one transaction ----

            private bool _inside;
            private volatile bool _writes;

            public ISyncStore Store => this;

            public async Task<bool> Together(Action work, CancellationToken stop)
            {
                while (true)
                {
                    stop.ThrowIfCancellationRequested();
                    bool open = false, wait = false;
                    void Do()
                    {
                        open = _db != null && ReferenceEquals(_store._db, _db);
                        wait = open && (Volatile.Read(ref _store._importsPending) > 0 || _store._unpublished);
                        if (open && !wait) InOneStep(work);
                    }
                    if (_window == null) Do(); else await _window(Do, stop).ConfigureAwait(false);
                    if (!wait) return open;
                    await Task.Delay(100, stop).ConfigureAwait(false);
                }
            }

            private void InOneStep(Action work)
            {
                bool again;
                lock (_store._writeGate)
                {
                    using var tx = _db!.BeginTransaction();
                    TimeZoneInfo.ClearCachedData();
                    // Another program has written to the file, or the computer is somewhere else now.
                    again = _store._unread || _store._readIn != TimeZoneInfo.Local.Id || _store._fileVersion != _store.FileVersion();
                    var before = _store._events;
                    try
                    {
                        _writes = true;
                        if (again)
                        {
                            Forget();
                            var moved = _store.LoadIntoMemory();
                            before = _store._events;
                            if (!_store.ClocksAreSaved(moved)) _store.WriteClocks(moved);
                        }
                        StartOver();
                        _inside = true;
                        work();
                        Tidy();
                        tx.Commit();
                    }
                    catch
                    {
                        _store._events = before;
                        _store._unread |= again;
                        Forget();
                        throw;
                    }
                    finally { _inside = _writes = false; }
                    if (_namesChanged) { _store.ForgetHistory(); CategoryDefinitions.Refresh(_store); }
                    else if (_touched.Count > 0) _store.ForgetSteps(_touched);
                }
                if (!again && _touched.Count == 0 && !_namesChanged && !_rang) return;
                Arriving = true;
                try { _store.Changed?.Invoke(); } finally { Arriving = false; }
            }

            /// <summary>Rows that were written in this transaction.</summary>
            private readonly HashSet<Guid> _touched = [];
            private bool _namesChanged, _put;

            /// <summary>Whatever the calendar itself changes, between two transactions.</summary>
            private void StartOver()
            {
                _touched.Clear(); _long.Clear(); _loose.Clear();
                _namesChanged = _put = _quiet = _copied = _rang = false;
                _places = null; _links = null; _rung = null; _known = null; _claimed = null; _before = null; _templates = null;
            }

            /// <summary>Nothing in memory counts anymore, because the transaction didn't happen or somebody else wrote to the file.</summary>
            private void Forget()
            {
                StartOver();
                _tables = null; _entries = null; _notes = null; _count = null; _files = null; _mapped = null; _standing = null; _nameRound++;
                _alike.Clear(); _dates.Clear();
            }

            private void Run(string sql, params object?[] values)
            {
                using var cmd = _db!.CreateCommand();
                cmd.CommandText = sql;
                for (int i = 0; i < values.Length; i++) cmd.Parameters.AddWithValue("$p" + i, values[i] ?? DBNull.Value);
                cmd.ExecuteNonQuery();
            }

            private List<T> Read<T>(string sql, Func<SqliteDataReader, T> row)
            {
                var all = new List<T>();
                using var cmd = _db!.CreateCommand();
                cmd.CommandText = sql;
                using var reader = cmd.ExecuteReader();
                while (reader.Read()) all.Add(row(reader));
                return all;
            }

            private bool? _tables;
            private bool HasTables => _tables ??= _store.TableExists("sync_items");
            private void MakeTables() { if (HasTables) return; Run(Tables); _tables = true; }

            // ---- what the core keeps ----

            private Dictionary<ItemName, SyncEntry>? _entries;
            private Dictionary<string, byte[]>? _notes;
            private long? _count;

            /// <summary>All of them stay in memory, like the appointments. They're never changed, only replaced.</summary>
            private Dictionary<ItemName, SyncEntry> Entries
            {
                get
                {
                    if (!_inside) throw new InvalidOperationException("Sync works with the calendar only inside of Together.");
                    if (_entries != null) return _entries;
                    var all = new Dictionary<ItemName, SyncEntry>();
                    if (HasTables)
                        foreach (var e in Read("SELECT state, held, missing FROM sync_items", r => new SyncEntry(Item(r, 0), Item(r, 1), (SyncWay)r.GetInt32(2)))) all[e.Name] = e;
                    return _entries = all;
                }
            }
            private static SyncItem? Item(SqliteDataReader r, int at) => r.IsDBNull(at) ? null : SyncItem.Read((byte[])r[at]);

            private Dictionary<string, byte[]> Notes
            {
                get
                {
                    if (!_inside) throw new InvalidOperationException("Sync works with the calendar only inside of Together.");
                    return _notes ??= HasTables ? Read("SELECT name, value FROM sync_notes", r => (Name: r.GetString(0), Value: (byte[])r[1])).ToDictionary(n => n.Name, n => n.Value, StringComparer.Ordinal)
                        : new Dictionary<string, byte[]>(StringComparer.Ordinal);
                }
            }

            long ISyncStore.Count
            {
                get => _count ??= long.TryParse(_store.GetMeta(CountKey), NumberStyles.None, CultureInfo.InvariantCulture, out long n) ? n : 0;
                set
                {
                    if (value == ((ISyncStore)this).Count) return;
                    _store.SetMeta(CountKey, value.ToString(CultureInfo.InvariantCulture));
                    _count = value;
                }
            }

            private SyncEntry? Get(ItemName name) => Entries.TryGetValue(name, out var e) ? e : null;
            private SyncItem? State(string kind, SyncId id) => Get(new ItemName(kind, id))?.State is { Deleted: false } s ? s : null;

            SyncEntry? ISyncStore.Get(ItemName name) => Get(name);
            void ISyncStore.Put(SyncEntry entry)
            {
                var all = Entries;
                MakeTables();
                // What these were called until now. Write needs it, and by then the state is gone.
                if (entry.Name.Kind == Category) _before ??= Standing;
                if (entry.Name.Kind == Template) _templates ??= TemplateNames();
                Run("INSERT OR REPLACE INTO sync_items (kind, id, state, held, missing) VALUES ($p0, $p1, $p2, $p3, $p4)",
                    entry.Name.Kind, entry.Name.Id.ToString(), entry.State?.ToBytes(), entry.Held?.ToBytes(), (int)entry.Missing);
                all[entry.Name] = entry;
                _put = true;
                if (entry.Name.Kind == Category) { _standing = null; _nameRound++; }
            }
            IEnumerable<SyncEntry> ISyncStore.All() => [.. Entries.Values];
            IEnumerable<ItemName> ISyncStore.Waiting() => [.. Entries.Values.Where(e => e.Held != null).Select(e => e.Name)];
            IEnumerable<ItemName> ISyncStore.Lacking(SyncWay way) => [.. Entries.Values.Where(e => (e.Missing & way) != 0).Select(e => e.Name)];

            byte[]? ISyncStore.GetNote(string name) => Notes.TryGetValue(name, out var v) ? v : null;
            void ISyncStore.PutNote(string name, byte[]? value)
            {
                var notes = Notes;
                if (value == null)
                {
                    if (notes.Remove(name)) Run("DELETE FROM sync_notes WHERE name = $p0", name);
                    return;
                }
                if (notes.TryGetValue(name, out var had) && SyncBytes.Compare(had, value) == 0) return;
                MakeTables();
                Run("INSERT OR REPLACE INTO sync_notes (name, value) VALUES ($p0, $p1)", name, value);
                notes[name] = value;
            }
            IEnumerable<string> ISyncStore.Notes(string start) => [.. Notes.Keys.Where(n => n.StartsWith(start, StringComparison.Ordinal))];

            public void Clear()
            {
                foreach (string table in TableNames) Run("DROP TABLE IF EXISTS " + table);
                Run("DELETE FROM meta WHERE key = $p0", CountKey);
                Forget();
            }

            // ---- long texts, which travel by themselves ----

            private HashSet<SyncFile>? _files;
            private HashSet<SyncFile> Files => _files ??= HasTables ? [.. Read("SELECT sha FROM sync_files", r => new SyncFile(SyncBytes.FromHex(r.GetString(0))!))] : [];
            private static string Sha(SyncFile file) => SyncBytes.ToHex(file.Sha256);

            private void Save(SyncFile file, byte[] bytes)
            {
                if (Files.Contains(file)) return;
                MakeTables();
                Run("INSERT OR REPLACE INTO sync_files (sha, bytes) VALUES ($p0, $p1)", Sha(file), bytes);
                Files.Add(file);
            }

            public byte[]? OpenFile(SyncFile file)
            {
                if (!Files.Contains(file)) return null;
                using var cmd = _db!.CreateCommand();
                cmd.CommandText = "SELECT bytes FROM sync_files WHERE sha = $sha";
                cmd.Parameters.AddWithValue("$sha", Sha(file));
                return cmd.ExecuteScalar() as byte[];
            }

            public void TakeFiles(IReadOnlyList<KeyValuePair<SyncFile, byte[]>> files) { foreach (var f in files) Save(f.Key, f.Value); }

            public IReadOnlyList<SyncFile> FilesToLoad() => [.. Entries.Values.Where(e => IsOurs(e.Name.Kind)).SelectMany(e => e.Full.Files).Where(f => !Files.Contains(f)).Distinct()];

            private static bool IsOurs(string kind) => kind is Event or Reminder or Category or Template;

            /// <summary>At the end of a transaction: what nothing needs anymore.</summary>
            private void Tidy()
            {
                if (!HasTables) return;
                if (_quiet && Links.Count > 0) { Run("DELETE FROM sync_with"); _links = null; }
                if (!_put || Files.Count == 0) return;
                var named = new HashSet<SyncFile>(Entries.Values.SelectMany(e => e.Full.Files));
                // Whoever has sent an item keeps its long texts until every way has them.
                foreach (var gone in Files.Where(f => !named.Contains(f) && !Notes.ContainsKey(SyncBook.Owed + Sha(f))).ToArray())
                {
                    Run("DELETE FROM sync_files WHERE sha = $p0", Sha(gone));
                    Files.Remove(gone);
                }
            }

            // ---- the rest of what the loop asks ----

            /// <summary>Nothing. Recently deleted belongs to each device, and a deletion is a deletion for all of them.</summary>
            public IReadOnlyList<ItemName> Dropped() => [];

            /// <summary>An appointment or a series. One changed date isn't a thing of its own to anybody, and moving a series
            /// to another day replaces all of those, which must not look like a mass deletion.</summary>
            public bool Counts(SyncItem item) => item.Kind == Event && item.Shown("of") is null or { IsNone: true };

            public bool Ready(SyncItem item)
            {
                if (!IsOurs(item.Kind) || item.Deleted && item.Kind != Event) return true;
                if (item.Files.Any(f => !Files.Contains(f))) return false;
                if (item.Kind != Event) return true;
                if (IsBeingEdited is { } edited)
                {
                    if (edited(RowOf(item.Id))) return false;
                    // Somebody types into one date of a series, and that date has no row yet.
                    var of = Of(item) ?? (Get(item.Name)?.State is { } was ? Of(was) : null);
                    if (of != null && edited(RowOf(of.Value.Series))) return false;
                }
                return item.Deleted || Make(item) != null;
            }
        }
    }
}
