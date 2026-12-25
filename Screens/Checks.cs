using Killendar.Services;

namespace Killendar.Screens
{
    /// <summary>
    /// Looks for what other devices have changed while nobody looks at the app, and plans the reminders again. The phone wakes the
    /// app for it (<see cref="CheckTimes"/>), and lets it use the internet for a few seconds only, so it can end anywhere and goes
    /// on the next time. The calendar's file belongs to one at a time: if there is a window, that one looks.
    /// </summary>
    internal static class Checks
    {
        private static readonly Lock Gate = new();
        private static AppView? _window;
        private static CancellationTokenSource? _stop;
        private static Task _alone = Task.CompletedTask;

        /// <summary>A window has come, and will open the calendar.</summary>
        /// <returns>When it can, because nothing else has the file open anymore.</returns>
        internal static Task Open(AppView window)
        {
            lock (Gate)
            {
                _window = window;
                _stop?.Cancel();
                return _alone;
            }
        }

        internal static void Close(AppView window)
        {
            lock (Gate) if (_window == window) _window = null;
        }

        /// <param name="host">What the system can do without a window.</param>
        /// <param name="most">How long it may take.</param>
        internal static Task Run(Host host, TimeSpan most, Func<DateTimeOffset>? now = null)
        {
            lock (Gate)
            {
                if (_window is { } window) return window.Look(most);
                if (!_alone.IsCompleted) return _alone;
                var stop = _stop = new CancellationTokenSource(most);
                return _alone = Task.Run(async () =>
                {
                    try { await Alone(host, now ?? (() => DateTimeOffset.Now), stop.Token); }
                    catch (Exception ex) when (ex is not OutOfMemoryException) { host.Log(ex); }
                    finally { lock (Gate) { if (_stop == stop) _stop = null; stop.Dispose(); } }
                });
            }
        }

        private static async Task Alone(Host host, Func<DateTimeOffset> now, CancellationToken stop)
        {
            Erasing.Finish(host);
            string file = EventStore.ActiveFile, path = EventStore.ActivePath;
            if (host.SyncMeans is not { } means || !CheckBook.IsWanted || !File.Exists(path)) return;
            var words = new Words(Settings.Get("Locale") ?? Words.For(host.Region));
            lock (Gate)
            {
                // A window that came meanwhile has told the engine about itself, and that stays.
                if (stop.IsCancellationRequested) return;
                Serving.Start(() => words, host);
            }
            if (EventStore.IsEncryptedFile(path)) { await WhileLocked.Look(host, words, now, stop); return; }
            var store = new EventStore();
            store.Open(path);
            var sync = new CalendarSync(store, means, (work, _) => { work(); return Task.CompletedTask; });
            Erasing.Fate? fate = null;
            try
            {
                ReminderBook.TakeAnswers(store, now().UtcDateTime);   // so that the others hear of them now
                bool isOff = false;
                try { isOff = !await sync.Host.Look(stop) && sync.Host.IsOff; }
                catch (OperationCanceledException) when (stop.IsCancellationRequested) { }
                if (Erasing.IsDue(sync.Host)) isOff = (fate = await Erasing.Begin(store, sync.Host, host)) == Erasing.Fate.Stays;
                if (isOff) CheckBook.Set(file, false, now().UtcDateTime);   // one that has to go still needs somebody who does that
            }
            finally
            {
                sync.Dispose();
                await sync.Host.Ended;
            }
            if (fate == Erasing.Fate.Stays) Erasing.Clean(store, host);
            try { if (!Erasing.All.Any(o => o.Waits)) ReminderBook.Plan(store, words, now().DateTime); }
            finally { store.Close(); }
            Erasing.Finish(host);
        }
    }
}
