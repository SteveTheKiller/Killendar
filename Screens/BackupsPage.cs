using System.Globalization;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Killendar.Services;

namespace Killendar.Screens
{
    /// <summary>A folder somebody picked, which Android lets the app write to again after a restart.</summary>
    internal sealed class PickedFolder(IStorageFolder folder) : IBackupFolder
    {
        public async Task<IReadOnlyList<string>> Names()
        {
            var names = new List<string>();
            await foreach (var item in folder.GetItemsAsync()) if (item is IStorageFile) names.Add(item.Name);
            return names;
        }

        public async Task<Stream> Create(string name) =>
            await ((await folder.CreateFileAsync(name)) ?? throw new IOException(name)).OpenWriteAsync();

        public async Task<Stream> Open(string name) => await (await File(name)).OpenReadAsync();

        public async Task Delete(string name) => await (await File(name)).DeleteAsync();

        private async Task<IStorageFile> File(string name) =>
            await folder.GetFileAsync(name) ?? throw new FileNotFoundException(name);
    }

    /// <summary>The engine's own backups of a calendar. They are inside the app and go when it is uninstalled.</summary>
    internal sealed class OwnBackups(string calendarPath) : IBackupFolder
    {
        public Task<IReadOnlyList<string>> Names() =>
            Task.FromResult<IReadOnlyList<string>>([.. EventStore.ListBackupsFor(calendarPath).Select(b => Path.GetFileName(b.Path))]);

        public Task<Stream> Open(string name) =>
            Task.FromResult<Stream>(new FileStream(Path.Combine(EventStore.BackupDirFor(calendarPath), name), FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete));

        // The engine writes them and lets go of the old ones.
        public Task<Stream> Create(string name) => throw new NotSupportedException();
        public Task Delete(string name) => throw new NotSupportedException();
    }

    /// <summary>Backups of the calendar in use to a folder outside the app, by hand and when the app is left.</summary>
    internal sealed class BackupsPage : Page
    {
        internal BackupsPage(AppView app) : base(app) => Fill();

        private static DateTime? Last(string calendarFile) =>
            DateTime.TryParse(Settings.Get(PhoneBackup.LastSetting(calendarFile)), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var when) ? when : null;

        /// <summary>What the Settings line says.</summary>
        internal static string Summary(AppView app)
        {
            var w = app.Kit.W;
            if (string.IsNullOrEmpty(Settings.Get(PhoneBackup.FolderSetting))) return w["Phone_BkNoFolder"];
            return Last(EventStore.ActiveFile) is { } last ? w.Of("Kc_LastBackup", w.InOrder(last.ToLocalTime().ToString("g", CultureInfo.CurrentCulture))) : w["Kc_NoBackups"];
        }

        private void Fill()
        {
            var all = new StackPanel();
            string? folderName = Settings.Get(PhoneBackup.FolderNameSetting);
            all.Children.Add(Line(W["Phone_BkFolder"], string.IsNullOrEmpty(folderName) ? W["Phone_BkPickFolder"] : folderName,
                K.Icon("right", 14, "MutedTextBrush"), () => _ = PickFolder()));

            int days = PhoneBackup.Days(Settings.Get(PhoneBackup.DaysSetting));
            string Every(int d) => W[d == 1 ? "Rep_Daily" : d == 7 ? "Rep_Weekly" : "Lock_IdleNever"];
            Pick(all, W["Phone_BkHowOften"], W["Phone_BkWhen"], Every(days),
                PhoneBackup.DayChoices.Select(d => (Every(d), d == days, (Action)(() => Options.Set(PhoneBackup.DaysSetting, d)))));
            int keep = PhoneBackup.Keep(Settings.Get(PhoneBackup.KeepSetting));
            Pick(all, W["Phone_BkKeep"], null, keep.ToString(CultureInfo.CurrentCulture),
                PhoneBackup.KeepChoices.Select(k => (k.ToString(CultureInfo.CurrentCulture), k == keep, (Action)(() => Options.Set(PhoneBackup.KeepSetting, k)))));

            var state = K.Text(Summary(App), 14, "MutedTextBrush");
            state.Margin = new(0, 16, 0, 0);
            all.Children.Add(state);
            if (Settings.Get(PhoneBackup.FailureSetting) is { Length: > 0 } failure)
            {
                var failed = K.Text(W.Of("Status_BackupFailed", failure), 13.5, "WarnBrush");
                failed.TextWrapping = TextWrapping.Wrap;
                all.Children.Add(failed);
            }

            var now = K.Primary("export", W["Phone_BkNow"], () => _ = BackUpNow(), words: true);
            now.Margin = new(0, 16, 0, 0);
            all.Children.Add(now);
            var restore = K.Act("import", W["Ctx_RestoreBackup"], () => _ = ChooseRestore(), words: true);
            restore.HorizontalAlignment = HorizontalAlignment.Center;
            all.Children.Add(restore);
            var note = K.Text(W[App.Store.HasPassword ? "Phone_BkLocked" : "Phone_BkPlain"], 13, "MutedTextBrush");
            note.TextWrapping = TextWrapping.Wrap;
            note.Margin = new(0, 8, 0, 0);
            all.Children.Add(note);
            Child = Titled(W["Card_ShownBackups"], all);
        }

        private void Pick(StackPanel all, string title, string? hint, string now, IEnumerable<(string Text, bool IsChosen, Action Action)> choices) =>
            all.Children.Add(Line(title, hint, Choice(now), () => Dialogs.List(App, title, choices.Select(c => (c.Text, (string?)null, c.IsChosen, (Action)(() => { c.Action(); Fill(); }))))));

        private async Task PickFolder()
        {
            if (TopLevel.GetTopLevel(this)?.StorageProvider is not { } files) return;
            var picked = await files.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = W["Phone_BkPickFolder"] });
            if (picked.Count == 0) return;
            string? bookmark = picked[0].CanBookmark ? await picked[0].SaveBookmarkAsync() : null;
            if (bookmark == null) { App.Toast(W.Of("Status_BackupFailed", picked[0].Name)); return; }
            Settings.Set(PhoneBackup.FolderSetting, bookmark);
            Settings.Set(PhoneBackup.FolderNameSetting, picked[0].Name);
            Fill();
        }

        private static async Task<IBackupFolder?> Folder(AppView app)
        {
            if (Settings.Get(PhoneBackup.FolderSetting) is not { Length: > 0 } bookmark || TopLevel.GetTopLevel(app)?.StorageProvider is not { } files) return null;
            return await files.OpenFolderBookmarkAsync(bookmark) is { } folder ? new PickedFolder(folder) : null;
        }

        private async Task BackUpNow()
        {
            if (!App.Store.IsOpen) return;
            if (await Run(App, by: true) is { } name) App.Toast(W.Of("Phone_BkDone", name));
            Fill();
        }

        /// <summary>Backs up the calendar in use. Returns the name written, or null after saying what went wrong.</summary>
        private static async Task<string?> Run(AppView app, bool by)
        {
            var w = app.Kit.W;
            if (!app.Store.IsOpen) return null;
            string calendar = EventStore.ActiveFile;
            try
            {
                string written = PhoneBackup.Take(app.Store, DateTime.Now);
                if (await Folder(app) is not { } folder) { if (by) app.Toast(w["Phone_BkNoFolder"]); return null; }
                string name = await PhoneBackup.Copy(folder, written, calendar, PhoneBackup.Keep(Settings.Get(PhoneBackup.KeepSetting)));
                Settings.Set(PhoneBackup.LastSetting(calendar), DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture));
                Settings.Set(PhoneBackup.FailureSetting, "");
                return name;
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                app.Host.Log(ex);
                Settings.Set(PhoneBackup.FailureSetting, ex.Message);
                if (by) app.Toast(w.Of("Status_BackupFailed", ex.Message));
                return null;
            }
        }

        /// <summary>When the app is left: a backup, if one is due. It runs before a lock closes the calendar.</summary>
        internal static Task IfDue(AppView app)
        {
            if (!app.Store.IsOpen || string.IsNullOrEmpty(Settings.Get(PhoneBackup.FolderSetting))) return Task.CompletedTask;
            int days = PhoneBackup.Days(Settings.Get(PhoneBackup.DaysSetting));
            if (!PhoneBackup.IsDue(Last(EventStore.ActiveFile), days, DateTime.UtcNow)) return Task.CompletedTask;
            return Run(app, by: false);
        }

        private async Task ChooseRestore()
        {
            // The app makes one for itself every day, and before anything comes in from another device. One that is in the picked
            // folder too has the same name there.
            var found = new Dictionary<string, IBackupFolder>(StringComparer.OrdinalIgnoreCase);
            async Task Look(IBackupFolder folder) { foreach (string name in PhoneBackup.Of(await folder.Names(), EventStore.ActiveFile)) found.TryAdd(name, folder); }
            IBackupFolder? picked = null;
            try
            {
                await Look(new OwnBackups(EventStore.ActivePath));
                picked = await Folder(App);
                if (picked != null) await Look(picked);
            }
            catch (Exception ex) when (ex is not OutOfMemoryException) { App.Host.Log(ex); App.Toast(W.Of("Status_BackupFailed", ex.Message)); }
            if (found.Count > 0) Dialogs.List(App, W["Ctx_RestoreBackup"], found.OrderByDescending(f => f.Key, StringComparer.Ordinal).Select(f => (f.Key, (string?)"month", false, (Action)(() => _ = Restore(f.Value, f.Key)))));
            else App.Toast(W[picked == null ? "Kc_NoBackups" : "Phone_BkEmpty"]);
        }

        private async Task Restore(IBackupFolder folder, string name)
        {
            try
            {
                string file = await PhoneBackup.Restore(folder, name, App.Host.CacheFolder);
                App.Toast(W.Of("Kc_Restored", file));
            }
            catch (InvalidDataException) { App.Toast(W["Phone_NoKillendar"]); }
            catch (Exception ex) when (ex is not OutOfMemoryException) { App.Host.Log(ex); App.Toast(W.Of("Status_BackupFailed", ex.Message)); }
        }
    }
}
