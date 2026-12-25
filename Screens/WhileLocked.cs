using Killendar.Services;
using KillerFamily.Sync;

namespace Killendar.Screens
{
    /// <summary>
    /// What the phone still does for a Killendar that's behind its password. For as long as that one is open, the app keeps in the
    /// phone's vault when things are, and never what they are about. With that the phone can ask the server what other devices have
    /// moved, and remind in time, without the password and without opening the file.
    /// </summary>
    internal static class WhileLocked
    {
        /// <summary>Plans the reminders of the open Killendar, and keeps what the phone has to know once it's locked.</summary>
        /// <param name="sync">Null where nothing can sync.</param>
        /// <returns>Whether the phone could go on by itself. Null if nobody can say that now.</returns>
        internal static bool? Plan(EventStore store, CalendarSync? sync, Words words, DateTimeOffset now, Host host)
        {
            // First, because what's kept says what was answered.
            ReminderBook.TakeAnswers(store, now.UtcDateTime);
            SyncTimes? page = null;
            bool isKnown = false;
            // Without the vault there are still reminders.
            try { isKnown = sync?.ForLocked(now.DateTime, out page) == true; }
            catch (Exception ex) when (ex is not OutOfMemoryException) { host.Log(ex); }
            // The plan comes first. If the phone ends the app in between, the same is new once more and changes nothing.
            ReminderBook.Plan(store, words, now.DateTime, page);
            if (!isKnown) return null;
            try { sync!.Keep(page); }
            catch (Exception ex) when (ex is not OutOfMemoryException) { host.Log(ex); return null; }
            return page != null;
        }

        /// <summary>Asks the server what has moved, and plans the reminders of that again. Whatever comes too late comes the next time.</summary>
        internal static async Task Look(Host host, Words words, Func<DateTimeOffset> now, CancellationToken stop)
        {
            string file = EventStore.ActiveFile, path = EventStore.ActivePath;
            if (host.SyncMeans is not { } means || !CheckBook.IsWanted || !File.Exists(path) || !EventStore.IsEncryptedFile(path)) return;
            var page = await Task.Run(() => SyncTimes.Look(means, path, EventStore.Syncing.Matters, stop), CancellationToken.None);
            if (page == null) { CheckBook.Set(file, false, now().UtcDateTime); return; }   // until somebody opens it again
            page.Finish(means, path, () => ReminderBook.Plan(page, words, now().DateTime));
        }

        /// <summary>This Killendar has another name now, or is gone.</summary>
        internal static void Forget(Host host, string file)
        {
            if (host.SyncMeans is { } means) SyncTimes.Forget(means, Calendars.PathOf(file));
        }
    }
}
