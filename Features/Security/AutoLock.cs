using System;
using System.Runtime.InteropServices;
using Killendar.Services;

namespace Killendar.Features
{
    /// <summary>When an encrypted Killendar locks itself: after a chosen idle time, or when
    /// Windows locks. Both are off by default; the lock button's menu sets them.</summary>
    internal static class AutoLock
    {
        internal const string IdleSetting = "LockAfterIdleMinutes";
        internal const string WindowsSetting = "LockWithWindows";

        /// <summary>The idle choices the menu offers. Anything else in the setting means off.</summary>
        internal static readonly int[] IdleChoices = [5, 15, 30];

        internal static int IdleMinutes(string? setting) =>
            int.TryParse(setting, out int minutes) && Array.IndexOf(IdleChoices, minutes) >= 0 ? minutes : 0;

        internal static bool IdleDue(TimeSpan idle, int minutes) =>
            minutes > 0 && idle >= TimeSpan.FromMinutes(minutes);

        /// <summary>The time away on Windows. The time since input includes a sleep nobody ended with a key or the mouse,
        /// so the longer one counts and not their sum.</summary>
        internal static TimeSpan Away(TimeSpan sinceInput, TimeSpan slept) => slept > sinceInput ? slept : sinceInput;

#if !NET48
        internal static TimeSpan IdleTime() => KillerFamily.Security.IdleClock.Elapsed;
#else
        // The first runs on while the computer sleeps, the second stops.
        private static readonly SleepClock Sleep = new(
            () => TimeSpan.FromMilliseconds(GetTickCount64()),
            () => QueryUnbiasedInterruptTime(out ulong ticks) ? TimeSpan.FromTicks((long)ticks) : TimeSpan.FromMilliseconds(GetTickCount64()));

        /// <summary>Time since the last keyboard or mouse input anywhere in this Windows session,
        /// so reading another window counts as being there. The first reading after the computer wakes is
        /// at least the time it slept, because the key that woke it counts as input.</summary>
        internal static TimeSpan IdleTime()
        {
            var slept = Sleep.Take();
            var info = new LastInputInfo { Size = (uint)Marshal.SizeOf<LastInputInfo>() };
            if (!GetLastInputInfo(ref info)) return slept;
            return Away(TimeSpan.FromMilliseconds(unchecked((uint)Environment.TickCount - info.Time)), slept);
        }

        [DllImport("kernel32.dll")]
        private static extern ulong GetTickCount64();

        [DllImport("kernel32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool QueryUnbiasedInterruptTime(out ulong ticks);

        [StructLayout(LayoutKind.Sequential)]
        private struct LastInputInfo
        {
            public uint Size;
            public uint Time;
        }

        [DllImport("user32.dll")]
        private static extern bool GetLastInputInfo(ref LastInputInfo info);
#endif
    }
}
