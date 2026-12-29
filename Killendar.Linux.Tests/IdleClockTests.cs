using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Killendar.Services;
using KillerFamily.Security;
using Xunit;

namespace Killendar.Linux.Tests
{
    /// <summary>The idle lock counts the whole computer, as on Windows: input in another app keeps the calendar open, and
    /// a desktop that can't say how long it has been idle leaves only the time since input in Killendar.</summary>
    public sealed class IdleClockTests
    {
        [Fact]
        public Task EveryKindOfInputStartsTheClockAgain() => RealWindow.Run(_ =>
        {
            var window = new Window { Width = 200, Height = 100, Content = new Border { Background = Avalonia.Media.Brushes.Black } };
            window.KeyDown += (_, e) => e.Handled = true;   // handled input counts too
            window.Show();
            var at = new Point(50, 50);
            (string Name, Action Do)[] inputs =
            [
                ("key", () => window.KeyPress(Key.A, RawInputModifiers.None, PhysicalKey.A, "a")),
                ("move", () => window.MouseMove(at)),
                ("click", () => window.MouseDown(at, MouseButton.Left)),
                ("wheel", () => window.MouseWheel(at, new Vector(0, 1))),
            ];
            foreach (var (name, input) in inputs)
            {
                Thread.Sleep(50);
                var before = IdleClock.Elapsed;
                Assert.True(before >= TimeSpan.FromMilliseconds(40), "The clock stood still.");
                input();
                Assert.True(IdleClock.Elapsed < before, name + " did not start the clock again.");
            }
            window.MouseUp(at, MouseButton.Left);   // sync waits while a button is down, in the tests that follow too
            window.Close();
        });

        [Fact]
        public void WorkInAnotherAppKeepsTheCalendarOpen() =>
            Assert.Equal(TimeSpan.FromSeconds(3), IdleClock.Of(TimeSpan.FromMinutes(20), TimeSpan.FromSeconds(3)));

        [Fact]
        public void WithoutTheDesktopOnlyKillendarCounts() =>
            Assert.Equal(TimeSpan.FromMinutes(20), IdleClock.Of(TimeSpan.FromMinutes(20), null));

        [Fact]
        public void InputInKillendarSinceTheDesktopWasAskedCounts() =>
            Assert.Equal(TimeSpan.FromSeconds(10), IdleClock.Of(TimeSpan.FromSeconds(10), TimeSpan.FromMinutes(6)));

        [Fact]
        public void TimeAsleepCountsOnceTheComputerWakes()
        {
            // The clock the desktops count by stands still while the computer sleeps.
            var (ever, awake) = (TimeSpan.FromMinutes(30), TimeSpan.FromMinutes(20));
            var sleep = new SleepClock(() => ever, () => awake);
            Assert.Equal(TimeSpan.Zero, sleep.Take());   // slept before Killendar started
            (ever, awake) = (ever + TimeSpan.FromMinutes(1), awake + TimeSpan.FromMinutes(1));
            Assert.Equal(TimeSpan.Zero, sleep.Take());
            ever += TimeSpan.FromHours(2);
            Assert.Equal(TimeSpan.FromHours(2), sleep.Take());
            Assert.Equal(TimeSpan.Zero, sleep.Take());   // whoever woke it is there now
        }

        [Fact]
        public void AnX11ScreenSaverRecordGivesItsIdleTime()
        {
            // XScreenSaverInfo on 64-bit: window, state, kind, til_or_since, then idle in milliseconds at byte 24.
            var record = new byte[48];
            BitConverter.GetBytes(90_000UL).CopyTo(record, 24);
            Assert.Equal(TimeSpan.FromSeconds(90), IdleClock.FromScreenSaverInfo(record, 8));
        }

        // Runs the desktop poll for a number of rounds against stand-in sources, and gives what it reported each round
        // and how long it waited after each.
        private static async Task<(List<TimeSpan?> Heard, List<TimeSpan> Waits)> Poll(int rounds, params Func<int, TimeSpan?>[] sources)
        {
            var heard = new List<TimeSpan?>();
            var waits = new List<TimeSpan>();
            int round = 0;
            using var stop = new CancellationTokenSource();
            var asked = sources.Select(s => (Func<Task<TimeSpan?>>)(() => Task.FromResult(s(round)))).ToList();
            await IdleClock.Poll(asked, heard.Add, wait =>
            {
                waits.Add(wait);
                if (++round == rounds) stop.Cancel();
                return Task.CompletedTask;
            }, stop.Token);
            return (heard, waits);
        }

        [Fact]
        public async Task ADesktopThatFailsOnceIsAskedAgain()
        {
            // At login GNOME's idle monitor can answer a moment after Killendar first asks.
            var (heard, _) = await Poll(3, round => round == 0 ? throw new InvalidOperationException("not up yet") : TimeSpan.FromSeconds(7));
            Assert.Equal([null, TimeSpan.FromSeconds(7), TimeSpan.FromSeconds(7)], heard);
        }

        [Fact]
        public async Task TheFirstSourceThatAnswersCounts()
        {
            var (heard, _) = await Poll(2, _ => null, round => TimeSpan.FromSeconds(round + 1));
            Assert.Equal([TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(2)], heard);
        }

        [Fact]
        public async Task ADesktopThatNeverAnswersIsAskedLessOftenButStillAsked()
        {
            var (heard, waits) = await Poll(12, _ => null);
            Assert.All(heard, Assert.Null);
            Assert.Equal(TimeSpan.FromSeconds(10), waits[0]);
            Assert.True(waits[1] > waits[0], "it backs off");
            Assert.Equal(TimeSpan.FromMinutes(5), waits[^1]);
        }

        [Fact]
        public async Task AnAnswerAfterSilenceBringsBackTheUsualPace()
        {
            var (_, waits) = await Poll(6, round => round < 4 ? null : TimeSpan.FromSeconds(1));
            Assert.Equal(TimeSpan.FromSeconds(10), waits[^1]);
        }
    }
}
