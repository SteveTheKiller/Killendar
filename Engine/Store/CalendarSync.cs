using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using KillerFamily.Sync;

namespace Killendar.Services
{
    /// <summary>
    /// Keeps the open calendar in sync for as long as it's open. An app makes one for the calendar in its window, and the rest goes
    /// by itself: opening, locking, switching and a new password are all heard from the calendar, and so is everything that's
    /// written into it. A calendar that nobody has turned sync on for stays as it is, and nothing connects.
    ///
    /// It belongs to the window's thread, like the calendar. What people see comes from <see cref="Host"/> and <see cref="Desk"/>.
    /// </summary>
    internal sealed class CalendarSync : IDisposable
    {
        /// <summary>How much one calendar may take up elsewhere. The server can't tell a calendar from a notepad, so nobody else counts it.</summary>
        internal const long Allowed = 50L * 1024 * 1024;
        /// <summary>What a phone's camera opens. The code stands behind it after a #, and a browser never sends that part.</summary>
        internal const string Link = "https://killendar.net/join";

        private readonly EventStore _store;
        private readonly Func<Action, CancellationToken, Task> _window;
        private EventStore.Syncing? _open;

        /// <param name="window">Runs something on the window's thread as soon as that has time for it.</param>
        internal CalendarSync(EventStore store, SyncMeans means, Func<Action, CancellationToken, Task> window)
        {
            _store = store; _window = window;
            Host = new SyncHost(means) { Allowed = Allowed };
            store.Opened += Start; store.Closed += End;
            if (store.IsOpen) Start();
        }

        /// <summary>Where this device's keys are, outside of the calendar.</summary>
        internal static string Folder => Path.Combine(AppPaths.LocalData, "Killendar", "sync");

        /// <summary>Our server, and nothing else so far.</summary>
        internal static SyncMeans Means(ISyncSeal seal) =>
            new(new SyncVault(Folder, seal), door => [new SyncServer(door.Copy, door.Token)], _ => SyncServer.ForBoxes()) { TakesOffers = true };

        internal SyncHost Host { get; }

        /// <summary>Whether somebody is typing into this appointment, or answers a question about it. What arrives for it waits until
        /// something is saved, or until <see cref="EditEnded"/>.</summary>
        internal Func<Guid, bool>? IsBeingEdited { get; set; }
        internal void EditEnded() => Host.Saved();

        /// <summary>True while the calendar says that it has changed, and the change came from another device.</summary>
        internal bool IsArriving => _open?.Arriving == true;

        /// <summary>For the sync window. Whoever shows it also says how to make a new Killendar for one that another device offers
        /// (<see cref="SyncDesk.NewFile"/>).</summary>
        /// <param name="device">What the other devices call this one.</param>
        internal SyncDesk Desk(string device) => new(Host, device, Link, async () => (await _store.BackupWithErrorAsync(DateTime.Now)).Error);

        /// <summary>
        /// What a phone has to know about this calendar as soon as it's locked: when things are, with what the phone has heard while
        /// it was locked and the calendar doesn't show yet.
        /// </summary>
        /// <param name="page">Null if there's nothing to know, because it has no password or doesn't sync with the server.</param>
        /// <returns>False if nobody can say that now.</returns>
        internal bool ForLocked(DateTime now, out SyncTimes? page)
        {
            page = null;
            if (_open is not { } open) return false;
            if (!_store.HasPassword) return true;
            var had = Host.Loop?.HasShown == true ? null : SyncTimes.Kept(Host.Means, _store.FilePath);
            open.Clock = () => now;
            SyncTimes? all = null;
            bool isDone = open.AtOnce(() => all = SyncTimes.Of(open, had));
            page = all;
            return isDone;
        }

        /// <summary>Keeps it outside of the calendar, or takes away what was there.</summary>
        internal void Keep(SyncTimes? page)
        {
            if (page == null) SyncTimes.Forget(Host.Means, _store.FilePath); else page.Save(Host.Means, _store.FilePath);
        }

        private void Start()
        {
            var open = _open = _store.Sync(_window);
            open.IsBeingEdited = id => IsBeingEdited?.Invoke(id) == true;
            open.WhenWritten(Host.Saved);
            // A changed date of a series isn't an appointment of its own to anybody.
            Host.Open(new SyncOpened(open, _store.FilePath, _store.DisplayName, () => _store.Events.Count(e => !e.IsOverride)));
        }

        private void End(bool locked) { _open = null; Host.Close(locked); }

        /// <summary>The window is gone. What's still running ends on its own.</summary>
        public void Dispose() { _store.Opened -= Start; _store.Closed -= End; End(false); }
    }
}
