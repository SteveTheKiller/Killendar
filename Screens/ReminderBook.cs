using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using Killendar.Services;
using KillerFamily.Sync;

namespace Killendar.Screens
{
    /// <summary>One reminder as the phone needs it to show it while the app is closed. Times are UTC, except
    /// those of an all-day appointment, which are the same on every clock.</summary>
    internal sealed record PlannedReminder(Guid Id, DateTime Occurrence, bool AllDay, DateTime Start, DateTime End, DateTime Fire,
        bool IsSnoozed, string Title, string Text, string Place, int Offset, bool Shown = false)
    {
        [JsonIgnore] public string Key => Id.ToString("N") + "|" + Occurrence.Ticks.ToString(CultureInfo.InvariantCulture);

        // Nine in the morning is nine in the morning wherever the phone is by then.
        [JsonIgnore] internal DateTime FireUtc => AllDay && !IsSnoozed ? Local(Fire).ToUniversalTime() : Fire;
        [JsonIgnore] internal DateTime StartUtc => AllDay ? Local(Start).ToUniversalTime() : Start;
        [JsonIgnore] internal DateTime EndUtc => AllDay ? Local(End).ToUniversalTime() : End;

        private static DateTime Local(DateTime clock) => DateTime.SpecifyKind(clock, DateTimeKind.Local);
    }

    /// <summary>What was answered on a notification and the calendar does not know yet.</summary>
    internal sealed record ReminderAnswer(Guid Id, DateTime Occurrence, bool AllDay, DateTime? Until, DateTime Given);

    /// <summary>The words on a notification, in the language of the app.</summary>
    internal sealed record ReminderWords(string Channel = "", string SnoozeShort = "", string SnoozeLong = "", string Dismiss = "", string Culture = "", string Clock = "");

    internal sealed record ReminderPage(List<PlannedReminder> Planned, List<ReminderAnswer> Answers, ReminderWords Words);

    [JsonSerializable(typeof(ReminderPage))]
    internal sealed partial class ReminderTypes : JsonSerializerContext;

    /// <summary>
    /// The reminders that are coming, in a file of their own beside the settings, so that the phone can show
    /// them and take an answer while the app is closed and the calendar locked. Of a calendar with a password
    /// it has the times and nothing else. The calendar itself is the one that counts: it makes the plan anew
    /// whenever it is open, after it has taken in the answers. While it is locked, only what other devices have
    /// moved is planned again (<see cref="WhileLocked"/>).
    /// </summary>
    internal static class ReminderBook
    {
        internal const int ShortSnooze = 10, LongSnooze = 60;

        private static readonly Lock Gate = new();

        internal static string FilePath => Path.Combine(Path.GetDirectoryName(Settings.FilePath)!, "reminders.json");

        /// <summary>Something was answered on a notification.</summary>
        internal static event Action? Answered;

        private static ReminderPage Read()
        {
            try
            {
                if (File.Exists(FilePath) && JsonSerializer.Deserialize(File.ReadAllText(FilePath), ReminderTypes.Default.ReminderPage) is { Planned: not null, Answers: not null, Words: not null } page) return page;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException) { }
            return new([], [], new());
        }

        private static void Write(ReminderPage page)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            // Whole or not at all: the phone may end the app in the middle of it.
            File.WriteAllText(FilePath + ".tmp", JsonSerializer.Serialize(page, ReminderTypes.Default.ReminderPage));
            File.Move(FilePath + ".tmp", FilePath, overwrite: true);
        }

        internal static ReminderWords Words { get { lock (Gate) return Read().Words; } }

        /// <summary>The new plan. What has been shown already stays shown.</summary>
        internal static void Plan(List<PlannedReminder> all, ReminderWords words)
        {
            lock (Gate)
            {
                var old = Read();
                var shown = old.Planned.Where(p => p.Shown).Select(p => (p.Key, p.Fire)).ToHashSet();
                Write(old with { Planned = [.. all.Select(p => p with { Shown = shown.Contains((p.Key, p.Fire)) })], Words = words });
            }
        }

        /// <summary>The reminders to show at this moment. Of a repeating appointment that is the latest date.</summary>
        internal static List<PlannedReminder> Due(DateTime nowUtc)
        {
            lock (Gate)
            {
                var page = Read();
                return [.. page.Planned.Where(p => p.FireUtc <= nowUtc && p.EndUtc + Reminders.MissedGrace > nowUtc)
                    .GroupBy(p => p.Id).Select(g => g.MaxBy(p => p.StartUtc)!).OrderBy(p => p.FireUtc).Select(p => p with { Text = TextOf(p, page.Words) })];
            }
        }

        /// <summary>When something has to be shown from now on, in order.</summary>
        internal static List<DateTime> Coming(DateTime nowUtc)
        {
            lock (Gate) return [.. Read().Planned.Select(p => p.FireUtc).Where(t => t > nowUtc).Distinct().Order()];
        }

        internal static DateTime? Next(DateTime nowUtc) => Coming(nowUtc) is [var first, ..] ? first : null;

        // After a journey the clock shows another time than when the plan was made.
        private static string TextOf(PlannedReminder one, ReminderWords words)
        {
            if (one.AllDay || (int)TimeZoneInfo.Local.GetUtcOffset(one.Start).TotalMinutes == one.Offset) return one.Text;
            var culture = CultureInfo.GetCultureInfo(words.Culture);
            string At(DateTime utc) => utc.ToLocalTime().ToString(words.Clock, culture);
            string when = one.Start.ToLocalTime().ToString("M", culture) + " " + At(one.Start) + " - " + At(one.End);
            return one.Place.Length > 0 ? when + "\n" + one.Place : when;
        }

        internal static void MarkShown(IEnumerable<string> keys)
        {
            lock (Gate)
            {
                var page = Read();
                var all = keys.ToHashSet();
                Write(page with { Planned = [.. page.Planned.Select(p => all.Contains(p.Key) ? p with { Shown = true } : p)] });
            }
        }

        /// <summary>The phone was started again and has forgotten its notifications.</summary>
        internal static void ForgetShown()
        {
            lock (Gate)
            {
                var page = Read();
                Write(page with { Planned = [.. page.Planned.Select(p => p with { Shown = false })] });
            }
        }

        internal static void Dismiss(string key) => Answer(key, null, DateTime.UtcNow);

        internal static void Snooze(string key, int minutes, DateTime nowUtc) => Answer(key, nowUtc.AddMinutes(minutes), nowUtc);

        private static void Answer(string key, DateTime? until, DateTime given)
        {
            lock (Gate)
            {
                var page = Read();
                if (page.Planned.FirstOrDefault(p => p.Key == key) is not { } one) return;
                // As in the calendar, the answer also stands for the dates of a series that went before.
                var planned = page.Planned.Where(p => p.Id != one.Id || p.StartUtc > one.StartUtc).ToList();
                if (until is { } time) planned.Add(one with { Fire = time, IsSnoozed = true, Shown = false });
                var answers = page.Answers.Where(a => a.Id != one.Id || a.Occurrence != one.Occurrence);
                Write(page with { Planned = planned, Answers = [.. answers, new(one.Id, one.Occurrence, one.AllDay, until, given)] });
            }
            Answered?.Invoke();
        }

        /// <summary>Puts into the open calendar what was answered about its appointments. Answers for another
        /// calendar wait until that one is open, for as long as a calendar would keep them.</summary>
        internal static void TakeAnswers(EventStore store, DateTime nowUtc)
        {
            lock (Gate)
            {
                var page = Read();
                if (page.Answers.Count == 0) return;
                var own = store.Events.Select(e => e.Id).ToHashSet();
                var rest = new List<ReminderAnswer>();
                foreach (var answer in page.Answers)
                {
                    var row = own.Contains(answer.Id) ? answer.Id : store.RowOfItem(answer.Id);
                    if (!own.Contains(row)) { if (nowUtc - answer.Given < TimeSpan.FromDays(30)) rest.Add(answer); continue; }
                    var start = answer.AllDay ? answer.Occurrence : answer.Occurrence.ToLocalTime();
                    var reminder = new DueReminder(row, start, "", "", start, start, answer.AllDay, start);
                    if (answer.Until is { } until) store.SnoozeReminder(reminder, until.ToLocalTime()); else store.DismissReminder(reminder);
                }
                Write(page with { Answers = rest });
            }
        }

        /// <summary>There is no calendar anymore that could remind of anything.</summary>
        internal static void Clear()
        {
            lock (Gate) if (File.Exists(FilePath)) Write(Read() with { Planned = [] });
        }

        // ---- From the open calendar ----

        private const int Most = 400;
        private static readonly TimeSpan Ahead = TimeSpan.FromDays(400);

        /// <summary>The plan for the open calendar.</summary>
        /// <param name="page">With what the phone has heard while it was locked, if the calendar doesn't show all of that yet.</param>
        internal static void Plan(EventStore store, Words w, DateTime now, SyncTimes? page = null)
        {
            TakeAnswers(store, now.ToUniversalTime());
            var all = store.PlannedReminders(now, Ahead).Take(Most).Select(p => One(p.Reminder, p.Snoozed, store.HasPassword, w)).ToList();
            var culture = CultureInfo.CurrentCulture;
            Plan(WithNews(all, page, w, now),
                new(w["Rem_Head"], w.Of("Phone_Snooze", ShortSnooze), w["Phone_SnoozeHour"], w["Rem_Dismiss"], culture.Name,
                    DateFormatManager.ClockFormat(culture).ShortTimePattern));
        }

        /// <summary>The calendar is locked, and the phone has heard of something. Everything else stays as it was planned.</summary>
        internal static void Plan(SyncTimes page, Words w, DateTime now)
        {
            lock (Gate)
            {
                var old = Read();
                Plan(WithNews(old.Planned, page, w, now), old.Words);
            }
        }

        private static List<PlannedReminder> WithNews(List<PlannedReminder> all, SyncTimes? page, Words w, DateTime now)
        {
            if (page == null) return all;
            List<ReminderAnswer> answers;
            lock (Gate) answers = Read().Answers;
            var (rows, news) = EventStore.NewsWhileLocked(page, answers.Select(a => new EventStore.GivenAnswer(a.Id, a.Occurrence, a.AllDay, a.Until)), now, Ahead);
            if (rows.Count == 0) return all;
            return [.. all.Where(p => !rows.Contains(p.Id)).Concat(news.Select(p => One(p.Reminder, p.Snoozed, true, w))).OrderBy(p => p.FireUtc).Take(Most)];
        }

        private static PlannedReminder One(DueReminder r, bool snoozed, bool secret, Words w)
        {
            string place = secret ? "" : r.Location.Trim();
            string when = DateFormatManager.MonthDay(r.Start) + (r.AllDay ? "" : " " + DateFormatManager.Time(r.Start) + " - " + DateFormatManager.Time(r.End));
            DateTime Kept(DateTime time) => r.AllDay ? DateTime.SpecifyKind(time, DateTimeKind.Unspecified) : time.ToUniversalTime();
            return new(r.Id, Kept(r.Occurrence), r.AllDay, Kept(r.Start), Kept(r.End), snoozed ? r.Fire.ToUniversalTime() : Kept(r.Fire), snoozed,
                secret ? w["Phone_Reminder"] : string.IsNullOrWhiteSpace(r.Title) ? w["Cal_NoTitle"] : r.Title,
                place.Length > 0 ? when + "\n" + place : when, place, r.AllDay ? 0 : (int)TimeZoneInfo.Local.GetUtcOffset(r.Start).TotalMinutes);
        }
    }
}
