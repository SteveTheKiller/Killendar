using System.Text.Json;
using System.Text.Json.Serialization;
using Killendar.Services;

namespace Killendar.Screens
{
    /// <summary>
    /// When the phone wakes the app. There is one alarm for reminders and for looking for what other devices have changed, and a
    /// reminder must never be late or missing because of the other: before Android 16 a phone that sleeps may let an app have only
    /// one alarm in about ten minutes, and one that is rarely opened gets ten an hour. Times are UTC.
    /// </summary>
    internal static class CheckTimes
    {
        private static readonly TimeSpan Every = TimeSpan.FromMinutes(15), Before = TimeSpan.FromMinutes(10), Hour = TimeSpan.FromHours(1);
        private const int Most = 8;   // so that two are left for reminders that somebody makes meanwhile

        /// <param name="reminders">Those still to come, in order.</param>
        /// <param name="checks">Whether there is anything to look for.</param>
        /// <param name="last">When it looked the last time.</param>
        /// <param name="rang">The alarms of the last hour, for whatever they were.</param>
        internal static DateTime? Wake(DateTime now, IReadOnlyList<DateTime> reminders, bool checks, DateTime? last, IReadOnlyList<DateTime> rang)
        {
            DateTime? next = reminders.Count > 0 ? reminders[0] : null;
            if (!checks) return next;
            var at = (last < now ? last.Value : now) + Every;
            for (at = at > now ? at : now.AddMinutes(1); ; at = at.AddMinutes(5))
            {
                // It looks when that one comes.
                if (next is { } reminder && at > reminder - Before) return reminder;
                if (rang.Count(r => r > at - Hour) + 1 + reminders.Count(r => r < at + Hour) <= Most) return at;
            }
        }

        /// <summary>Whether to look now that the app is awake. The next reminder would have to wait until that is done.</summary>
        internal static bool IsDue(DateTime now, DateTime? reminder, DateTime? last) =>
            !(reminder - now < TimeSpan.FromSeconds(30)) && !(last <= now && now - last < TimeSpan.FromMinutes(5));
    }

    /// <summary>Which calendar it looks for, when it looked the last time, and the alarms of the last hour.</summary>
    internal sealed record CheckPage(string? File = null, DateTime? Last = null, List<DateTime>? Rang = null);

    [JsonSerializable(typeof(CheckPage))]
    internal sealed partial class CheckTypes : JsonSerializerContext;

    /// <summary>The same, in a file beside the settings, because Android ends the app between two alarms.</summary>
    internal static class CheckBook
    {
        private static readonly Lock Gate = new();
        private static string FilePath => Path.Combine(Path.GetDirectoryName(Settings.FilePath)!, "checks.json");

        private static CheckPage Read()
        {
            try { if (File.Exists(FilePath) && JsonSerializer.Deserialize(File.ReadAllText(FilePath), CheckTypes.Default.CheckPage) is { } page) return page; }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException) { }
            return new();
        }

        private static void Write(CheckPage page)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            File.WriteAllText(FilePath + ".tmp", JsonSerializer.Serialize(page, CheckTypes.Default.CheckPage));
            File.Move(FilePath + ".tmp", FilePath, overwrite: true);
        }

        private static bool Wants(CheckPage page) => page.File != null && page.File == EventStore.ActiveFile;

        /// <summary>Whether there is anything to look for: the calendar in use syncs, and can be opened without anybody or has left
        /// what a locked phone may know (<see cref="WhileLocked"/>).</summary>
        internal static bool IsWanted { get { lock (Gate) return Wants(Read()); } }

        /// <returns>False if that was known already.</returns>
        internal static bool Set(string file, bool wanted, DateTime now)
        {
            lock (Gate)
            {
                var page = Read();
                if (wanted == (page.File == file)) return false;
                Write(page with { File = wanted ? file : null, Last = now });
                return true;
            }
        }

        /// <summary>When the phone has to wake the app the next time.</summary>
        internal static DateTime? Next(DateTime now)
        {
            lock (Gate)
            {
                var page = Read();
                return CheckTimes.Wake(now, ReminderBook.Coming(now), Wants(page), page.Last, Hour(page, now));
            }
        }

        /// <summary>The alarm rang.</summary>
        /// <returns>Whether to look for something now.</returns>
        internal static bool Rang(DateTime now)
        {
            lock (Gate)
            {
                var page = Read();
                bool look = Wants(page) && CheckTimes.IsDue(now, ReminderBook.Coming(now) is [var next, ..] ? next : null, page.Last);
                Write(page with { Last = look ? now : page.Last, Rang = [.. Hour(page, now), now] });
                return look;
            }
        }

        private static List<DateTime> Hour(CheckPage page, DateTime now) => [.. (page.Rang ?? []).Where(r => r <= now && now - r < TimeSpan.FromHours(1))];
    }
}
