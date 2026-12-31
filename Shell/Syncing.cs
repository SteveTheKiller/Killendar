using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Threading;
using KillerFamily.Sync;
using Killendar.Controls;
using Killendar.Services;

// Sync as the window sees it: the sign in the title bar with the sync window behind it, what has to be left alone while somebody
// works on it, and what has to be shown again when something arrives from another device. The calendar's side is in
// Engine/Store/CalendarSync.cs, and everything about devices, keys and servers is in Sync/.
namespace Killendar.Shell
{
    public partial class MainWindow
    {
        private CalendarSync? _sync;
        private volatile bool _signWaits;

        private void InitSync()
        {
#if NET48
            UseSync(CalendarSync.Means(new SyncWindowsSeal()));
#else
            var ring = new SyncKeyring(AppInfo.DisplayName);
            var means = CalendarSync.Means(new SyncKeySeal(ring.Find));
            means.AskAgain = ring.Again;
            UseSync(means);
#endif
            _store.Changed += ShowArrived;   // after the views have drawn it
            _appointments.EditEnded = () => _sync?.EditEnded();
            Closed += (_, _) => _sync?.Dispose();
        }

        /// <summary>From here on the open Killendar syncs with these.</summary>
        internal void UseSync(SyncMeans means)
        {
            _sync?.Dispose();
            _sync = new CalendarSync(_store, means, WhenTheMouseIsFree) { IsBeingEdited = _appointments.IsBusyWith };
            _sync.Host.Changed += SyncChanged;
            ShowSyncSign();
        }

        // ---- what arrives ----

        /// <summary>Behind typing and drawing, and not while a mouse button is down. What arrives draws the calendar again, and that
        /// would end a drag or lose a click.</summary>
        private async Task WhenTheMouseIsFree(Action work, CancellationToken stop)
        {
            for (bool done = false; !done;)
            {
                await Dispatcher.InvokeAsync(() => { if (MouseIsBusy()) return; work(); done = true; }, DispatcherPriority.Background, stop);
                if (!done) await Task.Delay(50, stop);
            }
        }

        private readonly Stopwatch _mouseBusy = new();
        // Some Linux desktops keep the end of a window's drag to themselves, and then the button seems to stay down.
        private bool MouseIsBusy()
        {
            if (Mouse.LeftButton != MouseButtonState.Pressed && Mouse.RightButton != MouseButtonState.Pressed) { _mouseBusy.Reset(); return false; }
            _mouseBusy.Start();
            return _mouseBusy.Elapsed.TotalSeconds < 30;
        }

        private void ShowArrived()
        {
            if (_sync?.IsArriving != true) return;
            // Which categories can be picked. What's picked in the panel stays.
            var picks = FieldCategories.Children.OfType<ToggleButton>().Select(c => c.Tag as string ?? "").Where(n => !_selectedCategories.Contains(n));
            var defined = CategoryDefinitions.Order.Select(d => d.Name).Where(n => !_selectedCategories.Contains(n));
            if (!picks.SequenceEqual(defined)) BuildCategoryChips(ReadCategoryChips());
            else RefreshCategoryChips();
            _appointments.Arrived();
            // One that was dismissed on another device goes, and one that's due already comes up now.
            Dispatcher.BeginInvoke(new Action(CheckReminders), DispatcherPriority.Background);
        }

        // ---- the sign and the window behind it ----

        private static SyncWriter SyncWords { get; } = new(LocaleManager.Loc,
            (at, time) => time ? DateFormatManager.Format(at) + " " + DateFormatManager.Time(at) : DateFormatManager.Format(at),
            SyncWriter.InBytes);

        /// <summary>From any thread, and often many times in a row.</summary>
        private void SyncChanged()
        {
            if (_signWaits) return;
            _signWaits = true;
            Dispatcher.BeginInvoke(new Action(() => { _signWaits = false; ShowSyncSign(); }), DispatcherPriority.Background);
        }

        /// <summary>Also after a change of language.</summary>
        private void ShowSyncSign()
        {
            if (_sync == null) return;
            SyncSign.Show(SyncButton, _sync.Host, SyncWords, Loc("Str_Sync_Locked"));
            // Its first line is the name, and that's where the keys go.
            string name = Loc("Str_Sync_Title");
            if (SyncButton.ToolTip is string tip && tip.StartsWith(name + "\n", StringComparison.Ordinal))
                SyncButton.ToolTip = WithShortcut(name, "Str_Sync_Title") + tip.Substring(name.Length);
        }

        private void SyncButton_Click(object sender, RoutedEventArgs e)
        {
            if (_security.IsLocked) { AskToUnlock(); return; }   // Lock.cs
            if (_sync is not { Host.IsOpen: true } sync) return;
            var desk = sync.Desk(Environment.MachineName);
            desk.NewFile = title => Task.FromResult(_security.OpenOffered(title));
            var app = new SyncDialogApp(SyncWords)
            {
                Unprotected = () => _store.HasPassword ? null : (Loc("Str_Sync_NoPassword"), Loc("Str_Btn_Encrypt"), _security.ToggleLock),
                Places = new List<(string, Action)> { (Loc("Str_Sync_Backups"),() => KillendarsButton_Click(this, new RoutedEventArgs())) },
                Update = ShowAboutOverlay,   // looks for the newer version by itself
            };
            new SyncDialog(this, sync.Host, desk, app).ShowDialog();
        }
    }
}
