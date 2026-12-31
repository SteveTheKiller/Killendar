using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using KillerFamily.Sync;
using Killendar.Models;
using Killendar.Services;
using Xunit;

namespace Killendar.Tests
{
    /// <summary>
    /// Some computers with a real calendar file each, that sync with the real loop through a folder in
    /// memory. No network, no window and no waiting: a test says when a computer syncs.
    /// </summary>
    internal sealed class SyncedCalendars : IDisposable
    {
        private readonly string _root = Path.Combine(TestScratch.Root, "sync-" + Guid.NewGuid().ToString("N"));
        private readonly SyncKeys _keys = SyncKeys.Make();
        private readonly Shelf _shelf = new();
        private readonly string? _zone = Environment.GetEnvironmentVariable("TZ");
        private readonly List<Pc> _all = [];
        private SyncList _list;
        private readonly (Secrets Secrets, SyncSelf Me, string Name)[] _places;

        internal static readonly string[] Names = ["Steve-PC", "Laptop", "Pixel 8a", "Kitchen"];

        private readonly PretendServer? _server;
        private SyncWay Way => _server != null ? SyncWay.Server : SyncWay.Folder;
        /// <summary>Nobody gets through to the server.</summary>
        internal bool Unreachable { get => _server?.Unreachable == true; set => _server!.Unreachable = value; }
        private long Written => _shelf.Changes + (_server?.At ?? 0);

        /// <param name="server">There's a server in the middle and no folder. A locked phone only asks that one.</param>
        internal SyncedCalendars(bool server = false)
        {
            _server = server ? new PretendServer() : null;
            Directory.CreateDirectory(_root);
            _places = [.. Names.Select(n => { var s = new Secrets(); return (s, SyncSelf.Make(s, n), n); })];
            _list = SyncList.First(_places[0].Me.Keys, Names[0], DeviceKeys.Make().Public);
            foreach (var p in _places.Skip(1)) _list = _list.With(p.Me.Keys.Public, p.Name);
        }

        /// <summary>The next computer turns sync on, with whatever is in its calendar.</summary>
        /// <param name="asks">It compares first and asks, as the window does, and the answer is to join.</param>
        /// <param name="copy">A calendar file from somewhere else that it starts with.</param>
        internal Pc Add(Action<EventStore>? before = null, string? zone = null, bool asks = false, byte[]? copy = null)
        {
            var place = _places[_all.Count];
            if (copy != null) File.WriteAllBytes(Path.Combine(_root, place.Name + ".kcal"), copy);
            var pc = new Pc(this, Path.Combine(_root, place.Name + ".kcal"), place.Secrets, place.Me, place.Name, zone);
            before?.Invoke(pc.Store);
            Assert.Null(pc.Store.LoadError);
            Assert.True(Now(SyncLoop.Begin(pc.App, place.Me, _list, _keys, Way, default, ask: asks)));
            pc.Start();
            if (asks)
            {
                pc.Sync();
                Assert.Equal(SyncAsks.Joining, pc.Loop.Status!.Question!.Asks);
                Assert.True(Now(pc.Loop.Go(SyncChoice.Join, default)));
            }
            _all.Add(pc);
            return pc;
        }
        /// <summary>This computer's whole disk is copied to another one: the calendar, and what lies outside of it.</summary>
        internal Pc CopyOf(Pc pc)
        {
            string file = Path.Combine(_root, "copy.kcal");
            pc.Store.Close();
            File.Copy(pc.File, file);
            pc.Restart();
            var secrets = new Secrets(_places.Single(p => p.Name == pc.Name).Secrets);
            var copy = new Pc(this, file, secrets, pc.Me, pc.Name, pc.Zone);
            copy.Start();
            _all.Add(copy);
            return copy;
        }
        /// <summary>Two of them, in sync, with the same few things.</summary>
        internal (Pc First, Pc Second) Two(Action<EventStore>? before = null)
        {
            var first = Add(before); var second = Add();
            Sync();
            return (first, second);
        }

        /// <summary>Everybody syncs until nothing is left. Then all of them have to show the same, and nobody may write anything more.</summary>
        internal void Sync()
        {
            for (int i = 0; ; i++)
            {
                long before = Written;
                foreach (var pc in _all) pc.Sync();
                if (Written == before) break;
                Assert.True(i < 30, "they never come to an end");
            }
            string[] first = _all[0].All.Split('\n');
            foreach (var pc in _all.Skip(1))
            {
                string[] other = pc.All.Split('\n');
                Assert.True(first.SequenceEqual(other), _all[0].Name + " shows\n" + string.Join("\n", first.Except(other)) + "\nand " + pc.Name + "\n" + string.Join("\n", other.Except(first)));
            }
            foreach (var pc in _all) pc.IsQuiet();
        }

        internal static T Now<T>(Task<T> task) => task.GetAwaiter().GetResult();
        internal IReadOnlyList<string> Files => [.. _shelf.Files.Keys];
        internal IReadOnlyList<byte[]> Contents => [.. _shelf.Files.Values];

        public void Dispose()
        {
            foreach (var pc in _all) pc.Store.Close();
            if (_all.Any(pc => pc.Zone != null)) { Environment.SetEnvironmentVariable("TZ", _zone); TimeZoneInfo.ClearCachedData(); }
            Directory.Delete(_root, true);
        }

        internal sealed class Pc
        {
            private readonly SyncedCalendars _them;
            private readonly Secrets _secrets;
            internal readonly EventStore Store = new();
            internal readonly string Name, File;
            internal EventStore.Syncing App;
            internal SyncLoop Loop = null!;
            private DateTime _time = new(2027, 1, 1, 12, 0, 0, DateTimeKind.Utc);

            /// <summary>Where this computer is. Only Linux lets a program say that about itself, so elsewhere they're all where the test runs.</summary>
            internal string? Zone;
            /// <summary>From here on, the time is the one on this computer's clock. Whatever a store has in memory only makes sense on its own.</summary>
            internal EventStore Enter()
            {
                if (Zone == null || Environment.GetEnvironmentVariable("TZ") == Zone) return Store;
                Environment.SetEnvironmentVariable("TZ", Zone);
                TimeZoneInfo.ClearCachedData();
                Assert.Equal(Zone, TimeZoneInfo.Local.Id);
                return Store;
            }

            internal Pc(SyncedCalendars them, string file, Secrets secrets, SyncSelf me, string name, string? zone)
            {
                _them = them; _secrets = secrets; File = file; Name = name; Me = me; Zone = zone;
                Enter();
                Store.Open(file);
                App = Store.Sync(OnTheWindow);
            }
            internal readonly SyncSelf Me;

            /// <summary>How long each step had the window to itself. Nobody can type in it meanwhile.</summary>
            internal readonly List<TimeSpan> Held = [];
            private Task OnTheWindow(Action work, CancellationToken stop)
            {
                var time = System.Diagnostics.Stopwatch.StartNew();
                try { work(); } finally { Held.Add(time.Elapsed); }
                return Task.CompletedTask;
            }

            /// <summary>As if the app was started just now.</summary>
            internal void Start()
            {
                Loop = Now(SyncLoop.Open(App, _secrets, Name, Ways, _ => false, default)) ?? throw new InvalidOperationException("sync is off");
                Loop.Now = () => _time;
                Loop.Pause = (_, _) => Task.CompletedTask;
                Slow = Slow;
            }
            /// <summary>Every item that arrives gets a transaction of its own, as if this computer took a second for each.</summary>
            internal bool Slow { get; set { field = value; if (value) { double time = 0; Loop.Spent = () => TimeSpan.FromSeconds(time++); } } }
            private IEnumerable<ISyncPlace> Ways(SyncDoor door)
            {
                var folder = new SyncFolder(_them._shelf, door) { Now = () => _time, Pause = TimeSpan.Zero };
                return [_them._server?.For(folder) ?? folder];
            }
            /// <param name="from">If it was open all the way from there, and hasn't noticed yet that it's here now.</param>
            internal void Restart(string? from = null)
            {
                Enter();
                Store.Close();
                if (from == null) Store.Open(File); else Store.OpenAsIfIn(File, from);
                Assert.Null(Store.LoadError);
                App = Store.Sync(OnTheWindow);
                Start();
            }

            internal void Sync()
            {
                Enter();
                _time = _time.AddMinutes(1);
                Loop.Heard();
                Assert.True(Now(Loop.Pass(default)));
                Assert.Null(Store.LoadError);
                // One that has stopped sends nothing more, and still has what its way said before.
                if (Loop.Status!.Stopped == SyncStop.None) Assert.Equal(_them.Unreachable ? SyncProblem.Unreachable : null, Loop.Trouble(_them.Way));
            }

            // ---- as a phone does it that has a password ----

            private SyncMeans Means => new(_secrets, Ways, _ => throw new InvalidOperationException("nobody pairs here"));
            /// <summary>What the phone is going to remind of, made by the open calendar and changed by what's heard while it's locked.</summary>
            internal List<(DueReminder Reminder, bool Snoozed)> Reminders = [];
            private static readonly TimeSpan Ahead = TimeSpan.FromDays(400);
            private void Plan(SyncTimes page, DateTime now)
            {
                var (rows, planned) = EventStore.NewsWhileLocked(page, [], now, Ahead);
                Reminders = [.. Reminders.Where(p => !rows.Contains(p.Reminder.Id)), .. planned];
            }

            /// <summary>The reminders are planned, and what a locked phone has to know goes outside of the calendar.</summary>
            internal void Plan(DateTime now)
            {
                Enter();
                App.Clock = () => now;
                SyncTimes? page = null;
                Assert.True(App.AtOnce(() => page = SyncTimes.Of(App, Loop.HasShown ? null : SyncTimes.Kept(Means, Name))));
                Assert.NotNull(page);
                Reminders = Store.PlannedReminders(now, Ahead);
                Plan(page!, now);
                page!.Save(Means, Name);
            }
            internal void Lock(DateTime now) { Plan(now); Store.Close(); }
            internal SyncTimes Look() { Enter(); return Now(SyncTimes.Look(Means, Name, EventStore.Syncing.Matters, default))!; }
            internal void Planned(SyncTimes page, DateTime now) { Enter(); Assert.True(page.Finish(Means, Name, () => Plan(page, now))); }
            internal IEnumerable<byte[]> Outside => _secrets.All;
            internal T In<T>(Func<T> work) { Enter(); T answer = default!; Assert.True(Now(App.Together(() => answer = work(), default))); return answer; }

            /// <summary>What was just written has to say what the states say, in memory and in the file.</summary>
            internal void IsQuiet()
            {
                Assert.Equal(0, In(() => App.NotReported()));
                var other = new EventStore();
                try
                {
                    other.OpenReadOnly(File);
                    Assert.Null(other.LoadError);
                    var shown = Rows(Store); var kept = Rows(other);
                    Assert.True(shown.SequenceEqual(kept), Name + " shows\n" + string.Join("\n", shown.Except(kept)) + "\nand its file has\n" + string.Join("\n", kept.Except(shown)));
                }
                finally { other.Close(); }
            }

            /// <summary>Another value than any app here would write, such as one from a computer in another place.</summary>
            internal void Say(ItemName item, string part, Func<string, string> change)
            {
                var state = In(() => ((ISyncStore)App).Get(item)!.State!);
                Say(ItemChange.Write(item, new PartChange(part, state.TypeOf(part)!.Value, PartValue.Of(Encoding.UTF8.GetBytes(change(Encoding.UTF8.GetString(state.Shown(part)!.Here!)))))));
            }
            internal void Say(ItemChange change, bool failing = false) => In(() =>
            {
                var store = (ISyncStore)App;
                App.Write(new SyncBook(store, Me.Keys, SyncLoop.ListOf(store)!, SyncLoop.KeysOf(store)!).Change([change]));
                return failing ? throw new IOException("The disk is full.") : true;
            });
            internal string TextOf(ItemName item, string part) => In(() => Encoding.UTF8.GetString(((ISyncStore)App).Get(item)!.State!.Shown(part)!.Here!));

            /// <summary>Another program writes to the file while this one has it open.</summary>
            internal void Sql(string text, params string[] values)
            {
                using var db = new Microsoft.Data.Sqlite.SqliteConnection("Data Source=" + File + ";Pooling=False");
                db.Open();
                using var cmd = db.CreateCommand();
                cmd.CommandText = text;
                for (int i = 0; i < values.Length; i++) cmd.Parameters.AddWithValue("$p" + i, values[i]);
                Assert.True(cmd.ExecuteNonQuery() > 0);
            }

            /// <summary>Everything that a person sees, without the numbers and times that belong to this file.</summary>
            internal string All => string.Join("\n", Shown(Enter(), new DateTime(2026, 1, 1), new DateTime(2026, 7, 1))
                .Concat(Store.ListCategories().OrderBy(c => c.Name, StringComparer.Ordinal).Select(c => "category " + c.Name + " " + c.Color))
                .Concat(Store.ListTemplates().OrderBy(t => t.Title, StringComparer.Ordinal).Select(t => "template " + t.Title + "|" + t.Location + "|" + t.Description.Replace("\r\n", "\n") + "|" + Folded(t.Categories) + "|" + t.ReminderMinutes + "|" + t.AllDay + "|" + t.Start.TimeOfDay + "|" + (t.End - t.Start))));

            internal CalendarEvent Find(string title) => Store.Events.Single(e => e.Title == title).Clone();
            internal IEnumerable<string> Titles => Store.Events.Select(e => e.Title).OrderBy(t => t, StringComparer.Ordinal);
            internal IReadOnlyList<string> Days(string title) => [.. Store.GetInRange(new DateTime(2026, 1, 1), new DateTime(2026, 7, 1)).Where(e => e.Title == title).OrderBy(e => e.Start).Select(e => e.Start.ToString("MM-dd HH:mm", System.Globalization.CultureInfo.InvariantCulture))];
            internal SyncItem? State(string kind, Guid id) => In(() => ((ISyncStore)App).Get(new ItemName(kind, SyncId.Parse(id.ToString("N"))))?.State);
            internal IReadOnlyList<SyncItem> States(string kind) => In<IReadOnlyList<SyncItem>>(() => [.. ((ISyncStore)App).All().Where(e => e.Name.Kind == kind && e.State is { Deleted: false }).Select(e => e.State!)]);
        }

        /// <summary>"work" and "Work" are one category, and a row may say either.</summary>
        private static string Folded(string categories) => EventStore.NormalizeCategories(categories).ToLowerInvariant();

        /// <summary>The moment, which is the same everywhere, or the day, which is too.</summary>
        private static DateTime When(CalendarEvent e, DateTime time) => e.AllDay ? time : time.ToUniversalTime();

        /// <summary>Every date in the calendar with everything that it says.</summary>
        internal static IEnumerable<string> Shown(EventStore store, DateTime from, DateTime to) => store.GetInRange(from.AddDays(-3), to.AddDays(3)).Where(e => When(e, e.Start) >= from && When(e, e.Start) < to)
            .Select(e => string.Join("|", When(e, e.Start).ToString("yyyy-MM-dd HH:mm", System.Globalization.CultureInfo.InvariantCulture), When(e, e.End).ToString("yyyy-MM-dd HH:mm", System.Globalization.CultureInfo.InvariantCulture),
                e.AllDay ? "day" : "", e.IsOverride ? "changed" : "", e.IsOccurrence || e.IsSeries ? "repeats" : "", e.Title, e.Location, e.Description.Replace("\r\n", "\n"), string.Join(",", e.Attendees), Folded(e.Categories), e.ReminderMinutes, e.ExternalUid, string.Join("\n", e.KeptProperties)))
            .OrderBy(s => s, StringComparer.Ordinal);

        /// <summary>The rows as they are, but for the time of the last change and for what a row can say only in memory.</summary>
        internal static IReadOnlyList<string> Rows(EventStore store) => [.. store.Events.OrderBy(e => e.Id.ToString("N"), StringComparer.Ordinal).Select(e => string.Join("|", e.Id, e.Title, e.Start.Ticks, e.End.Ticks, e.AllDay, e.DurationDays, e.DurationTimeTicks,
            e.Location, e.Description.Replace("\r\n", "\n"), string.Join(",", e.Attendees), EventStore.NormalizeCategories(e.Categories), e.ReminderMinutes, e.Repeat, e.RepeatInterval, string.Join(",", e.RepeatDays.OrderBy(d => d)), e.IsSeries ? e.RepeatWeekStart : 0, e.Repeat == RepeatFreq.Monthly ? e.RepeatMonthWeek : 0, e.IsSeries ? e.RepeatShift : 0, e.RepeatCount, e.RepeatUntil?.Ticks, e.RepeatUntilExact?.Ticks,
            e.RepeatTimeBasis, e.RepeatZoneId, e.RepeatAnchor?.Ticks, string.Join(",", e.SkipDates.OrderBy(d => d).Select(d => d.Ticks)), string.Join(",", e.SkipOccurrences.OrderBy(d => d).Select(d => d.Ticks)), e.IsSeries ? string.Join(",", e.ExtraDates.OrderBy(d => d).Select(d => d.Ticks)) : "",
            e.SeriesId, e.OccurrenceStart?.Ticks, e.OccurrenceAnchor?.Ticks, e.OccurrenceBasis, e.OccurrenceZoneId, e.ExternalUid, string.Join("\n", e.KeptProperties), e.Created.Ticks))];

        private sealed class Shelf : ISyncFiles
        {
            internal readonly SortedDictionary<string, byte[]> Files = new(StringComparer.Ordinal);
            internal long Changes;
            public Task<IReadOnlyList<SyncListed>> List(string folder, CancellationToken stop)
            {
                string start = folder.Length == 0 ? "" : folder + "/"; var found = new Dictionary<string, SyncListed>();
                foreach (var f in Files.Where(f => f.Key.StartsWith(start, StringComparison.Ordinal)))
                {
                    string rest = f.Key.Substring(start.Length); int at = rest.IndexOf('/'); string name = at < 0 ? rest : rest.Substring(0, at);
                    found[name] = new SyncListed(name, at < 0 ? f.Value.Length : 0, at >= 0);
                }
                return Task.FromResult<IReadOnlyList<SyncListed>>([.. found.Values]);
            }
            public Task<byte[]?> Read(string file, int most, CancellationToken stop) => Task.FromResult(Files.TryGetValue(file, out var b) ? b.Length > most ? [] : b : null);
            public Task Write(string file, byte[] bytes, CancellationToken stop) { Files[file] = bytes; Changes++; return Task.CompletedTask; }
            public Task Delete(string file, CancellationToken stop) { if (Files.Remove(file)) Changes++; return Task.CompletedTask; }
        }

        internal sealed class Secrets : ISyncSecrets
        {
            private readonly Dictionary<string, byte[]> _kept = [];
            internal Secrets() { }
            internal Secrets(Secrets copied) { foreach (var one in copied._kept) _kept[one.Key] = [.. one.Value]; }
            internal IEnumerable<byte[]> All => _kept.Values;
            public byte[]? Load(string name) => _kept.TryGetValue(name, out var b) ? b : null;
            public void Save(string name, byte[]? secret) { if (secret == null) _kept.Remove(name); else _kept[name] = secret; }
        }
    }
}
