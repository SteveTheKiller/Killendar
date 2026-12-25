using System.Globalization;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using KillerFamily.Sync;
using Killendar.Services;

namespace Killendar.Screens
{
    // Sync with somebody's other devices. Whatever is open syncs, if somebody has turned that on for it.
    internal sealed partial class AppView
    {
        private IPointer? _finger;
        private IDisposable? _network;
        private bool _syncWaits, _online = true;

        /// <summary>Null where the system has nothing for it.</summary>
        internal CalendarSync? Sync { get; private set; }

        /// <summary>How it stands is different now. On the screen's thread, and once for many changes in a row.</summary>
        internal event Action? SyncChanged;

        private void StartSync()
        {
            if (Host.SyncMeans is not { } means) return;
            Sync = new CalendarSync(Store, means, WhenNobodyTouches) { IsBeingEdited = IsBeingEdited };
            Sync.Host.Changed += SyncSays;
            _network = Host.WatchNetwork(NetworkSays);
            if (_network != null) Sync.Host.IsOnline = () => Volatile.Read(ref _online);
            SyncChanged += Side.ShowSync;
            SyncChanged += TakeLink;
            SyncChanged += PlanOnceItHasShown;
            SyncChanged += PlanChecks;
            SyncChanged += EraseIfRemoved;
            Store.Changed += ShowArrived;
            AddHandler(PointerPressedEvent, (_, e) => _finger = e.Pointer, RoutingStrategies.Tunnel, true);
        }

        // What is still running ends on its own. A locked calendar is still counted for, and the sync of the next window waits
        // until nothing of this one runs anymore.
        private void EndSync()
        {
            if (Sync is not { } sync) return;
            _network?.Dispose();
            _network = null;
            sync.Host.Changed -= SyncSays;
            Store.Changed -= ShowArrived;
            sync.Dispose();
            Sync = null;
        }

        /// <summary>From any thread. What waited for a network goes out as soon as there is one again.</summary>
        private void NetworkSays(bool isThere)
        {
            bool was = Interlocked.Exchange(ref _online, isThere);
            if (isThere && !was) Sync?.Host.Hurry();
            SyncSays();
        }

        /// <summary>From any thread, and often many times in a row.</summary>
        private void SyncSays()
        {
            if (Interlocked.Exchange(ref _syncWaits, true)) return;
            Dispatcher.UIThread.Post(() => { Volatile.Write(ref _syncWaits, false); SyncChanged?.Invoke(); }, DispatcherPriority.Background);
        }

        /// <summary>Behind drawing and typing, and not while a finger is down: what arrives draws the calendar again, and that would
        /// take away what the finger is on. Never beside something slow that has the file on another thread.</summary>
        private async Task WhenNobodyTouches(Action work, CancellationToken stop)
        {
            for (bool done = false; !done;)
            {
                await Dispatcher.UIThread.InvokeAsync(() =>
                {
                    if (_working || _unlocking || _finger?.Captured != null) return;
                    work();
                    done = true;
                }, DispatcherPriority.Background, stop);
                if (!done) await Task.Delay(50, stop);
            }
        }

        // ---- While nobody looks ----

        private bool _hasShown;

        /// <summary>From here on the calendar says everything that was heard while it was locked, and what it says counts alone. It may
        /// also sync only since now, or have another password.</summary>
        private void PlanOnceItHasShown()
        {
            bool now = Sync?.Host.Loop?.HasShown == true;
            if (now && !_hasShown) PlanReminders();
            _hasShown = now;
        }

        /// <summary>The phone wakes the app now and then as long as this calendar syncs. One with a password too, if the phone knows
        /// enough about it for when nobody is there to type that.</summary>
        private void PlanChecks()
        {
            if (Sync?.Host is not { IsOpen: true, Problem: null } host || host is { Loop: null, IsJoining: false, IsOff: false }) return;
            if (Erasing.IsDue(host)) return;   // the phone can end the app before that is done, and then a check goes on with it
            if (CheckBook.Set(EventStore.ActiveFile, (!Store.HasPassword || _hearsLocked) && !host.IsOff && host.Loop?.Removed != true, _now().UtcDateTime)) Host.Remind();
        }

        private volatile bool _looking;

        /// <summary>The phone has woken the app, and this window may be long out of sight.</summary>
        internal async Task Look(TimeSpan most)
        {
            if (Sync?.Host is not { } host) return;
            using var stop = new CancellationTokenSource(most);
            _looking = true;
            try
            {
                if (!host.IsOpen) { await WhileLocked.Look(Host, Kit.W, _now, stop.Token); return; }
                // What has come by the time that this is over is planned in any case. The phone was woken for that.
                try { await host.Look(stop.Token); }
                finally
                {
                    await Dispatcher.UIThread.InvokeAsync(PlanWhatWaits, DispatcherPriority.Background);
                    await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);   // behind the new plan
                }
                await _erase.WaitAsync(stop.Token);
            }
            catch (OperationCanceledException) { }
            finally { _looking = false; }
        }

        // ---- After another device has taken this one out ----

        private Task _erase = Task.CompletedTask;

        /// <summary>Not in the middle of something slow with the file. That asks for this again when it's done.</summary>
        private void EraseIfRemoved()
        {
            if (!_working && _erase.IsCompleted && Sync?.Host is { } host && Erasing.IsDue(host)) Watch(_erase = Erase(host));
        }

        private async Task Erase(SyncHost host)
        {
            string file = EventStore.ActiveFile;
            var fate = await Erasing.Begin(Store, host, Host);
            if (fate == Erasing.Fate.NotYet) return;
            if (fate == Erasing.Fate.Stays)
            {
                while (_working || _unlocking) await Task.Delay(50);
                if (_ended) return;
                if (Store.IsOpen && EventStore.ActiveFile == file) Erasing.Clean(Store, Host);
                host.Forget();
                host.Restart();   // it's off now
                foreach (var page in _layers.Select(l => l.View).OfType<SyncingPage>().ToArray()) Close(page);
                TellRemoved();
                return;
            }
            while (_working || _unlocking) await Task.Delay(50);
            PutAway();
            _unfinished.Remove(file);
            CloseAll();
            ClosePanel(atOnce: true);
            await Work(() => { host.Ended.Wait(); Erasing.Finish(Host); }, OpenIfWanted, ex => { OpenIfWanted(); Toast(ex.Message); });
            Host.Remind();   // takes back what is still shown

            void OpenIfWanted() { if (!_ended) OpenCalendar(); }
        }

        /// <summary>Until somebody has read it, after every start and with every Killendar that is opened.</summary>
        private void TellRemoved()
        {
            if (Erasing.News is not { } one) return;
            string on = SyncWriter.Date(one.On.ToLocalTime(), false), key = one.By == null ? "Sync_Removed" : "Sync_RemovedBy";
            // The computer's words say that the appointments are still there, which is what a computer always does.
            string says = string.Format(CultureInfo.InvariantCulture, one.IsKept ? Kit.W.OnAComputer(key) : Kit.W[key], one.By == null ? [on] : [one.By, on]);
            Dialogs.Choose(this, one.Title, says, LinkLater, ("tick", Kit.W["Btn_OK"], "PrimaryBrush", () => { Erasing.Forget(one); TellRemoved(); }));
        }

        // ---- The code from another device's screen ----

        private static readonly TimeSpan LinkLasts = TimeSpan.FromMinutes(10);
        private (string Text, DateTimeOffset Since)? _link;

        /// <summary>The phone's camera has read what another device shows, and opened the app with it. It waits for the password,
        /// and nothing is joined before somebody has seen with whom.</summary>
        internal void OpenLink(string link)
        {
            if (Sync == null) return;
            _link = (link, _now());
            LinkLater();
        }

        // Behind whatever else happens when the app comes to the front, such as locking.
        private void LinkLater() { if (_link != null) Dispatcher.UIThread.Post(TakeLink, DispatcherPriority.Background); }

        private void TakeLink()
        {
            if (_link is not { } link || Sync?.Host is not { } host || _working) return;
            if (_now() - link.Since >= LinkLasts) { _link = null; return; }
            // Any website can make such a link. Another device's code only leads to a question, and a recovery code would not.
            string code = SyncDesk.Read(link.Text) is { Kind: SyncCodeKind.Pairing } read ? read.ToString() : "";
            if (Front is WelcomePage) { _link = null; JoinNew(code); return; }
            if (!host.IsOpen || host is { Loop: null, Problem: null, IsJoining: false, IsOff: false }) return;   // it comes back here when that is known
            var open = _layers.Select(l => l.View).OfType<SyncingPage>().ToArray();
            if (open.Any(p => p.IsBusy)) return;
            _link = null;
            if (host.Loop != null) { Watch(JoinAnother(code)); return; }
            foreach (var page in open) Close(page);
            SyncingPage.Show(this, code: host.IsOff ? code : null);
        }

        private async Task JoinAnother(string code)
        {
            if (await Dialogs.Ask(this, Kit.W["Phone_SyncWith"], Kit.W["Phone_SyncAnother"], "sync", Kit.W["Phone_Continue"])) JoinNew(code);
        }

        /// <summary>Everything is on another device. It comes into a new Killendar, with the code from there or the one from paper.</summary>
        /// <param name="code">What the camera has read. Null for somebody who types it.</param>
        internal void JoinNew(string? code = null)
        {
            string before = EventStore.ActiveFile;
            string? file = null;
            PutAway();
            _ = Work(() =>
            {
                file = EventStore.CreateKillendar("Killendar");
                EventStore.SetActive(file);
                Store.Open(EventStore.ActivePath);
            }, () => { Opened(); SyncingPage.Show(this, enter: true, code: code); }, ex =>
            {
                Store.Close();
                if (file != null) EventStore.DeleteKillendar(file);
                EventStore.SetActive(before);
                CloseAll();
                OpenCalendar();
                Toast(Kit.W.Of("Kc_CreateFailed", ex.Message));
            });
        }

        /// <summary>An empty Killendar for one that another device offers. The page where somebody said yes stays in front of it.</summary>
        /// <returns>False if that didn't work. The one from before is open again then.</returns>
        internal Task<bool> OpenOffered(string title, Avalonia.Controls.Control page)
        {
            var done = new TaskCompletionSource<bool>();
            string before = EventStore.ActiveFile;
            string? file = null;
            PutAway();
            foreach (var other in _layers.Select(l => l.View).Where(v => v != page).ToArray()) Close(other);
            _ = Work(() =>
            {
                file = EventStore.CreateOffered(title);
                EventStore.SetActive(file);
                Store.Open(EventStore.ActivePath);
            }, () => { Reopened(); done.TrySetResult(true); }, ex =>
            {
                done.TrySetResult(false);
                Store.Close();
                if (file != null) EventStore.DeleteKillendar(file);
                EventStore.SetActive(before);
                CloseAll();
                OpenCalendar();
                Toast(Kit.W.Of("Kc_CreateFailed", ex.Message));
            });
            return done.Task;
        }

        // ---- What arrives ----

        /// <summary>Whether somebody is changing this appointment. One that was still open when the app locked itself counts too.</summary>
        private bool IsBeingEdited(Guid row)
        {
            bool Is(Draft? draft) => draft?.Original is { } one && (one.Id == row || one.SeriesKey == row);
            return Editors.Any(p => p.IsBusy && Is(p.Draft)) || Is(_unfinished.GetValueOrDefault(EventStore.ActiveFile));
        }

        private IEnumerable<EditorPage> Editors => _layers.Select(l => l.View).OfType<EditorPage>();

        private void ShowArrived()
        {
            if (Sync?.IsArriving != true) return;
            Calendar.Arrived();
            foreach (var page in Editors.ToArray()) page.Arrived();
            foreach (var page in _layers.Select(l => l.View).OfType<CategoriesPage>().ToArray()) page.Fill();
        }

        /// <summary>Something in front of the calendar was closed, so what waited because of it can come in.</summary>
        private void LetIn(bool wasEditing) { if (wasEditing) Sync?.EditEnded(); }

        // ---- What there is to say ----

        /// <summary>For the small sign. Null for a calendar that does not sync, and for as long as nobody knows whether it does.</summary>
        internal (string Text, SyncTone Tone)? SyncSign()
        {
            if (Sync?.Host is not { IsOpen: true } host || host.Loop == null && host.Problem == null && host is { IsJoining: false, IsOff: false }) return null;
            var says = host.Say();
            string off = SyncSentences.Start + nameof(SyncOff.Off), working = SyncSentences.Start + nameof(SyncState.Working);
            if (says.Headline.Key == off) return null;
            var tone = says.Tone == SyncTone.Asks ? SyncTone.Asks : says.Headline.Key == working ? SyncTone.Fine : says.Headline.Tone;   // or it blinks after every save
            return (says.Sign(SyncWriter), tone);
        }

        /// <summary>For the password's screen. Null if nothing has arrived, or nobody can tell.</summary>
        internal string? SyncArrived() =>
            Sync?.Host is { IsOpen: false, Arrived: > 0 and var count } ? string.Format(CultureInfo.CurrentCulture, Kit.W["Sync_Locked"], count) : null;

        internal SyncWriter SyncWriter => new(Kit.W.Whole,
            (at, time) => DateFormatManager.Format(at) + (time ? " " + DateFormatManager.Time(at) : ""),
            size => (size / 1024.0 / 1024.0).ToString("0.#", CultureInfo.CurrentCulture) + " MB");
    }
}
