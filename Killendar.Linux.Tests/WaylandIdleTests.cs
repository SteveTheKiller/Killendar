using System.Buffers.Binary;
using System.Net.Sockets;
using System.Text;
using KillerFamily.Security;
using Xunit;

namespace Killendar.Linux.Tests
{
    /// <summary>The idle time a Wayland desktop tells, against a stand-in desktop that speaks the real wire format.</summary>
    public sealed class WaylandIdleTests
    {
        private const string Notifier = "ext_idle_notifier_v1";

        [Fact]
        public async Task TheTimeStartsWhenTheDesktopSaysIdleAndEndsWithInput()
        {
            using var desktop = new Desktop([("wl_compositor", 6), ("wl_seat", 9), (Notifier, 2)]);
            var idle = new WaylandIdle(TimeSpan.FromSeconds(10));
            var listening = idle.Listen(desktop.Path);
            var (opcode, after) = await desktop.Greet();
            Assert.Equal((2, 10_000u), (opcode, after));   // input alone, so a playing video doesn't count as being there
            await Until(() => idle.Idle != null);
            Assert.Equal(TimeSpan.Zero, idle.Idle);

            desktop.Send(6, 0);
            await Until(() => idle.Idle >= TimeSpan.FromSeconds(10));
            desktop.Send(6, 1);
            await Until(() => idle.Idle == TimeSpan.Zero);

            desktop.Dispose();
            await listening.WaitAsync(TimeSpan.FromSeconds(5));
            Assert.Null(idle.Idle);   // a desktop that went away says nothing
        }

        [Fact]
        public async Task AnOlderDesktopIsAskedTheOlderWay()
        {
            using var desktop = new Desktop([("wl_seat", 7), (Notifier, 1)]);
            var idle = new WaylandIdle(TimeSpan.FromSeconds(10));
            _ = idle.Listen(desktop.Path);
            Assert.Equal((1, 10_000u), await desktop.Greet());
        }

        [Fact]
        public async Task ADesktopWithoutItSaysNothing()
        {
            using var desktop = new Desktop([("wl_compositor", 6), ("wl_seat", 9)]);
            var idle = new WaylandIdle(TimeSpan.FromSeconds(10));
            var listening = idle.Listen(desktop.Path);
            await desktop.Globals();
            await listening.WaitAsync(TimeSpan.FromSeconds(5));
            Assert.Null(idle.Idle);
        }

        private static async Task Until(Func<bool> so)
        {
            for (int i = 0; i < 250 && !so(); i++) await Task.Delay(20);
            Assert.True(so());
        }

        /// <summary>Enough of a compositor to list its globals and take one idle request.</summary>
        private sealed class Desktop : IDisposable
        {
            private readonly Socket _door = new(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
            private readonly (string Name, uint Version)[] _globals;
            private Socket? _client;
            internal string Path { get; } = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "kd" + Guid.NewGuid().ToString("N")[..8]);

            internal Desktop((string, uint)[] globals)
            {
                _globals = globals;
                _door.Bind(new UnixDomainSocketEndPoint(Path));
                _door.Listen(1);
            }

            internal async Task Globals()
            {
                _client = await _door.AcceptAsync().WaitAsync(TimeSpan.FromSeconds(5));
                Assert.Equal((1u, 1, 2u), await Next());   // wl_display.get_registry
                Assert.Equal((1u, 0, 3u), await Next());   // wl_display.sync
                for (int i = 0; i < _globals.Length; i++) Send(2, 0, [.. Word((uint)i + 1), .. Text(_globals[i].Name), .. Word(_globals[i].Version)]);
                Send(3, 0, Word(0));
            }

            internal async Task<(int Opcode, uint After)> Greet()
            {
                await Globals();
                Assert.Equal((2u, 0), await Bound("wl_seat", 4));
                Assert.Equal((2u, 0), await Bound(Notifier, 5));
                var (id, opcode, body) = await Message();
                Assert.Equal(5u, id);
                Assert.Equal((6u, 4u), (Read(body, 0), Read(body, 8)));   // the new object, and the seat it watches
                return (opcode, Read(body, 4));
            }

            // A bind names the global by its number, then says its interface, a version no newer than offered, and the new id.
            private async Task<(uint, int)> Bound(string name, uint newId)
            {
                var (id, opcode, body) = await Message();
                int at = Array.FindIndex(_globals, g => g.Name == name);
                Assert.Equal((uint)at + 1, Read(body, 0));
                int length = (int)Read(body, 4);
                Assert.Equal(name, Encoding.UTF8.GetString(body, 8, length - 1));
                Assert.InRange(Read(body, body.Length - 8), 1u, _globals[at].Version);
                Assert.Equal(newId, Read(body, body.Length - 4));
                return (id, opcode);
            }

            internal void Send(uint id, int opcode, params byte[] body) =>
                _client!.Send([.. Word(id), .. Word((uint)((8 + body.Length) << 16 | opcode)), .. body]);

            private async Task<(uint, int, uint)> Next()
            {
                var (id, opcode, body) = await Message();
                return (id, opcode, Read(body, 0));
            }

            private async Task<(uint, int, byte[])> Message()
            {
                var head = await Take(8);
                uint size = Read(head, 4);
                return (Read(head, 0), (int)(size & 0xFFFF), await Take((int)(size >> 16) - 8));
            }

            private async Task<byte[]> Take(int count)
            {
                var bytes = new byte[count];
                for (int got = 0; got < count;)
                {
                    int more = await _client!.ReceiveAsync(bytes.AsMemory(got)).AsTask().WaitAsync(TimeSpan.FromSeconds(5));
                    Assert.NotEqual(0, more);
                    got += more;
                }
                return bytes;
            }

            private static uint Read(byte[] from, int at) => BinaryPrimitives.ReadUInt32LittleEndian(from.AsSpan(at));
            private static byte[] Word(uint value) => BitConverter.GetBytes(value);
            private static byte[] Text(string text)
            {
                var padded = new byte[(text.Length + 1 + 3) & ~3];
                Encoding.UTF8.GetBytes(text, padded);
                return [.. Word((uint)text.Length + 1), .. padded];
            }

            public void Dispose()
            {
                _client?.Dispose();
                _door.Dispose();
                File.Delete(Path);
            }
        }
    }
}
