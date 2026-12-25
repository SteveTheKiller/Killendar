using System.Diagnostics;
using System.Reflection;
using Avalonia.Threading;
using KillerFamily.Sync;
using Killendar.Models;
using Killendar.Services;
using Killendar.Tests;

namespace Killendar.Screens.Tests
{
    /// <summary>
    /// The same person's PC: a calendar of its own, and a folder on the disk where it meets the phone. At first nothing is in
    /// sync. One of the two turns it on, and the other one comes in with the code. It's made and used on the screen's thread.
    /// </summary>
    internal sealed class SecondDevice : IDisposable
    {
        internal const string Name = "Kitchen-PC", Title = "Work";
        private const int Faster = 20;
        private static readonly Stopwatch Time = Stopwatch.StartNew();

        private readonly string _folder = Directory.CreateDirectory(Path.Combine(TestScratch.Profile, "second-" + Guid.NewGuid().ToString("N"))).FullName;
        private readonly CalendarSync _sync;
        private readonly DispatcherTimer _clock = new() { Interval = TimeSpan.FromSeconds(0.1) };
        private int _asked;

        /// <param name="server">They meet on a server and not in a folder. A locked phone can ask only that one.</param>
        internal SecondDevice(bool server = false)
        {
            Server = server ? new PretendServer() : null;
            Directory.CreateDirectory(Shared);
            Here = Means(() => Interlocked.Increment(ref _asked), Refusing.Around(() => Refuses));
            _sync = new CalendarSync(Store, Means(() => { }), (work, stop) => Dispatcher.UIThread.InvokeAsync(work, DispatcherPriority.Background, stop).GetTask());
            Fast(_sync);
            Store.Open(Path.Combine(_folder, Title + EventStore.Extension));
            Desk = _sync.Desk(Name);
            _sync.Host.Changed += () => Dispatcher.UIThread.Post(() => Desk.Look());
            _clock.Tick += (_, _) => _ = Desk.Tick();
            _clock.Start();
        }

        /// <summary>What the phone gets for sync.</summary>
        internal SyncMeans Here { get; }
        /// <summary>How often the phone has asked for a way to somewhere else.</summary>
        internal int Asked => Volatile.Read(ref _asked);

        internal EventStore Store { get; } = new();
        internal SyncDesk Desk { get; private set; }
        internal SyncStatus? Status => _sync.Host.Loop?.Status;
        /// <summary>When everything that's in it now has been sent.</summary>
        internal Task Sends() => _sync.Host.Look(CancellationToken.None);

        /// <summary>What is in its calendar, by time.</summary>
        internal List<string> Titles => Store.IsOpen ? [.. Store.Events.OrderBy(e => e.Start).Select(e => e.Title)] : [];

        internal CalendarEvent Get(Guid id) => Store.GetById(id) ?? throw new InvalidOperationException("The PC doesn't have it.");

        internal void Change(Guid id, Action<CalendarEvent> how)
        {
            var one = Get(id).Clone();
            how(one);
            Store.Update(one);
        }

        private string Shared => Path.Combine(_folder, "shared");
        internal PretendServer? Server { get; }

        // Each has its own way there, as two devices have.
        private SyncMeans Means(Action asked, Func<ISyncPlace, ISyncPlace>? around = null) => new(new Secrets(),
            door =>
            {
                asked();
                var folder = new SyncFolder(new SyncDisk(Shared), door.Copy, door.Device) { Pause = TimeSpan.FromSeconds(0.1) };
                var way = Server == null ? folder : ServerOf(door.Copy).For(folder);
                return [around?.Invoke(way) ?? way];
            },
            _ => { asked(); return SyncFolder.ForBoxes(new SyncDisk(Shared)); }) { TakesOffers = Server != null };

        /// <summary>One for each calendar, beginning with <see cref="Server"/>.</summary>
        internal List<PretendServer> Servers { get; } = [];
        private readonly List<string> _copies = [];
        private PretendServer ServerOf(byte[] copy)
        {
            string name = Convert.ToHexString(copy);
            lock (_copies)
            {
                if (!_copies.Contains(name))
                {
                    _copies.Add(name);
                    Servers.Add(Servers.Count == 0 ? Server! : new PretendServer());
                }
                return Servers[_copies.IndexOf(name)];
            }
        }

        /// <summary>Another calendar on the PC, and the sync window for it.</summary>
        internal void Turn(string title)
        {
            Store.Close();
            Store.Open(Path.Combine(_folder, title + EventStore.Extension));
            Desk.Dispose();
            Desk = _sync.Desk(Name);
        }

        /// <summary>What the phone gets for an answer to everything, as if the way itself said so. Null when it works.</summary>
        internal SyncProblem? Refuses { get; set; }

        public class Refusing : DispatchProxy
        {
            private ISyncPlace _place = null!;
            private Func<SyncProblem?> _why = null!;

            internal static Func<ISyncPlace, ISyncPlace> Around(Func<SyncProblem?> why) => place =>
            {
                var one = place is ISyncServer ? Create<ISyncServer, Refusing>() : Create<ISyncPlace, Refusing>();
                (((Refusing)(object)one)._place, ((Refusing)(object)one)._why) = (place, why);
                return one;
            };

            protected override object? Invoke(MethodInfo? call, object?[]? with) =>
                call!.ReturnType.IsAssignableTo(typeof(Task)) && _why() is { } problem ? throw new SyncPlaceException(problem) : call.Invoke(_place, with);
        }

        /// <summary>Everything that lies in the phone's vault.</summary>
        internal IReadOnlyDictionary<string, byte[]> Vault => ((Secrets)Here.Secrets).All;

        /// <summary>The phone doesn't give out what lies in there.</summary>
        internal bool IsVaultClosed { set => ((Secrets)Here.Secrets).IsClosed = value; }

        private sealed class Secrets : ISyncSecrets
        {
            internal volatile bool IsClosed;
            private readonly Dictionary<string, byte[]> _kept = [];
            internal IReadOnlyDictionary<string, byte[]> All { get { lock (_kept) return new Dictionary<string, byte[]>(_kept); } }
            public byte[]? Load(string name) { lock (_kept) return IsClosed ? throw new SyncSecretsException("It's closed.") : _kept.GetValueOrDefault(name); }
            public void Save(string name, byte[]? secret) { lock (_kept) if (secret == null) _kept.Remove(name); else _kept[name] = secret; }
        }

        /// <summary>Its pauses take a twentieth of the time.</summary>
        internal static void Fast(CalendarSync sync)
        {
            sync.Host.Pause = Pause;
            sync.Host.Opening = loop => (loop.Pause, loop.Clock) = (Pause, () => Time.Elapsed * Faster);
            static Task Pause(TimeSpan time, CancellationToken stop) => Task.Delay(time / Faster, stop);
        }

        /// <summary>The shared folder is on a stick, and somebody pulls it out or puts it back.</summary>
        internal void Pull(bool isOut)
        {
            string away = Path.Combine(_folder, "away");
            for (var end = Time.Elapsed + TimeSpan.FromSeconds(10); ; Thread.Sleep(5))
                try
                {
                    Directory.Move(isOut ? Shared : away, isOut ? away : Shared);
                    return;
                }
                // Windows doesn't move a folder while one of the two reads a file in it.
                catch (IOException) when (Time.Elapsed < end) { }
        }

        public void Dispose()
        {
            _clock.Stop();
            Desk.Dispose();
            _sync.Dispose();
            Store.Close();
        }
    }
}
