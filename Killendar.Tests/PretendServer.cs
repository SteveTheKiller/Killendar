using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using KillerFamily.Sync;

namespace Killendar.Tests
{
    /// <summary>
    /// The server, in memory. It keeps one state of each item and never an older one again, as a folder does with a file for each
    /// device. The steps of the device list have one order for everybody. Big files and the boxes for pairing lie in a folder all the same.
    /// </summary>
    internal sealed class PretendServer
    {
        private readonly Dictionary<string, (byte[] Number, byte[] Bytes, long At)> _newest = [];
        private readonly List<SyncListStep> _steps = [];
        private long _at;

        /// <summary>Nobody gets through to it.</summary>
        internal volatile bool Unreachable;
        /// <summary>It goes up with everything that's stored.</summary>
        internal long At { get { lock (_newest) return _at; } }

        /// <summary>One device's way there.</summary>
        internal ISyncPlace For(SyncFolder folder) => new Way(this, folder);

        /// <summary>How many devices it lets in, without the recovery code.</summary>
        internal int Devices { get { lock (_in) return _in.Values.Count(d => !d.IsCode); } }
        private readonly Dictionary<string, SyncServerDevice> _in = [];

        private sealed class Way(PretendServer server, SyncFolder folder) : ISyncServer
        {
            private long _heard = server.At;

            private SyncFolder There => server.Unreachable ? throw new SyncPlaceException(SyncProblem.Unreachable) : folder;
            private static long Upto(byte[]? mark) => mark == null ? 0 : BitConverter.ToInt64(mark, 0);

            SyncWay ISyncPlace.Way => SyncWay.Server;
            public bool Ordered => true;

            public Task<SyncFound> Fetch(byte[]? since, CancellationToken stop)
            {
                _ = There;
                lock (server._newest)
                {
                    _heard = server._at;
                    return Task.FromResult(new SyncFound([.. server._newest.Values.Where(i => i.At > Upto(since)).OrderBy(i => i.At).Select(i => new SealedItem(i.Number, i.Bytes))], BitConverter.GetBytes(server._at)));
                }
            }

            /// <summary>Somebody who hasn't read the newest one yet has to do that first.</summary>
            public Task<IReadOnlyList<bool>> Store(IReadOnlyList<SealedItem> items, byte[]? since, CancellationToken stop)
            {
                _ = There;
                var stored = new List<bool>(); long upto = Upto(since);
                lock (server._newest)
                    foreach (var item in items)
                    {
                        string number = BitConverter.ToString(item.Number); bool fits = !server._newest.TryGetValue(number, out var has) || has.At <= upto;
                        if (fits) server._newest[number] = (item.Number, item.Bytes, ++server._at);
                        stored.Add(fits);
                    }
                return Task.FromResult<IReadOnlyList<bool>>(stored);
            }

            /// <summary>Something is new in one of the two. Without a connection it comes back too, and whoever asks next is told what the trouble is.</summary>
            public async Task Wait(CancellationToken stop)
            {
                if (server.Unreachable) { await Task.Delay(20, stop).ConfigureAwait(false); return; }
                using var done = CancellationTokenSource.CreateLinkedTokenSource(stop);
                var folders = folder.Wait(done.Token);
                while (!folders.IsCompleted && server.At == _heard) await Task.WhenAny(folders, Task.Delay(20, stop)).ConfigureAwait(false);
                done.Cancel();
                try { await folders.ConfigureAwait(false); } catch (OperationCanceledException) when (!stop.IsCancellationRequested) { }
            }

            public Task Drop(IReadOnlyList<byte[]> items, CancellationToken stop) => Task.CompletedTask;
            public Task<IReadOnlyList<SyncFileThere>> FilesThere(IReadOnlyList<byte[]> files, CancellationToken stop) => There.FilesThere(files, stop);
            public Task<byte[]?> LoadPart(byte[] file, int part, CancellationToken stop, Func<byte[], bool>? opens = null) => There.LoadPart(file, part, stop, opens);
            public Task SavePart(byte[] file, int part, int parts, byte[] bytes, CancellationToken stop) => There.SavePart(file, part, parts, bytes, stop);
            public Task Forget(IReadOnlyList<byte[]> files, CancellationToken stop) => There.Forget(files, stop);
            public Task<IReadOnlyList<SyncListStep>> Steps(byte[]? since, CancellationToken stop)
            {
                _ = There;
                lock (server._newest) return Task.FromResult<IReadOnlyList<SyncListStep>>([.. server._steps.Skip((int)Upto(since))]);
            }

            public Task AddStep(byte[] step, CancellationToken stop)
            {
                _ = There;
                lock (server._newest) { server._steps.Add(new(step, DateTime.UtcNow, BitConverter.GetBytes(server._steps.Count + 1L))); server._at++; }
                return Task.CompletedTask;
            }
            public Task Admit(byte[] device, byte[] pass, CancellationToken stop) { LetIn(device, isCode: false); return There.Admit(device, pass, stop); }
            public Task LockOut(byte[] device, CancellationToken stop) { _ = There; lock (server._in) server._in.Remove(BitConverter.ToString(device)); return There.LockOut(device, stop); }
            public Task Paper(byte[] device, byte[] pass, byte[] box, byte[] entry, CancellationToken stop) { LetIn(device, isCode: true); return There.Paper(device, pass, box, entry, stop); }

            // What only a server does. It knows who may come in, and it doesn't turn anybody away here.
            public Task Make(byte[] device, byte[] code, byte[] pass, byte[] box, byte[] entry, CancellationToken stop) { LetIn(device, isCode: false); return Paper(code, pass, box, entry, stop); }
            public Task<SyncServerInfo> Info(CancellationToken stop) { _ = There; lock (server._in) return Task.FromResult(new SyncServerInfo(0, 100 << 20, null, [.. server._in.Values])); }
            public Task End(CancellationToken stop) => Task.CompletedTask;
            public Task Stay(byte[]? code, CancellationToken stop) => Task.CompletedTask;
            public Task Push(byte[]? address, CancellationToken stop) => Task.CompletedTask;
            private void LetIn(byte[] device, bool isCode) { _ = There; lock (server._in) server._in[BitConverter.ToString(device)] = new(device, isCode, DateTime.UtcNow, null); }

            public Task<byte[]?> ReadBox(byte[] number, CancellationToken stop, Func<byte[], bool>? opens = null) => There.ReadBox(number, stop, opens);
            public Task WriteBox(byte[] number, byte[]? bytes, TimeSpan keep, CancellationToken stop) => There.WriteBox(number, bytes, keep, stop);
        }
    }
}
