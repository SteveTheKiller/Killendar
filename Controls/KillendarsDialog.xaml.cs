using System;
using KillerFamily.Controls;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Killendar.Services;

namespace Killendar.Controls
{
    // Manage Killendars: list every .kcal in the data folder with size / modified / [encrypted] /
    // [active] flags; create (+), delete (with confirm), load one from elsewhere, reveal in
    // Explorer, rename inline via double-click, or pick one to switch to (Selected, for the
    // caller). The store is CLOSED while this dialog is up, so file operations - the active file
    // included - are safe.
    //
    // The folder controls can switch the whole catalog or place it beside the executable for a
    // genuinely self-contained portable copy.
    public partial class KillendarsDialog : Window
    {
        /// <summary>File name the user chose to open, or null if they just closed.</summary>
        public string? Selected { get; private set; }

        private static string Loc(string key) =>
            Application.Current.TryFindResource(key) as string ?? key;

        public KillendarsDialog()
        {
            InitializeComponent();

            // Segoe MDL2 glyphs assigned in code, never pasted into XAML: the private-use
            // characters do not survive tooling. Add / delete / bring-a-file-in / data folder.
            // E8DA points the arrow INTO the page; E8E5 was tried first and points out, which
            // reads as export. E838 is the folder glyph.
            NewBtn.Content      = ((char)0xE710).ToString();
            DeleteBtn.Content   = ((char)0xE74D).ToString();
            LoadBtn.Content     = ((char)0xE8DA).ToString();
            KillerFamily.Controls.CutIcon.SetNamed(LoadBtn, "import");
            StorageBtn.Content  = ((char)0xE838).ToString();

            Loaded += (_, _) => { Anim.FadeIn(RootBorder); FocusRow(); };
            DialogFade.Attach(this);
            RefreshList();
        }

        /// <summary>Gives the highlighted row the keyboard, for F2, Enter, Delete and the arrow keys.</summary>
        private void FocusRow()
        {
            KcList.UpdateLayout();   // a row just added can't take the keyboard yet
            SelectedItem?.Focus();
        }

        private void RefreshList(string? select = null)
        {
            // The new rows take the keyboard over from the old ones, but never from a button that was just clicked.
            bool keyboard = KcList.IsKeyboardFocusWithin;
            KcList.Items.Clear();
            string active = EventStore.ActiveFile;

            foreach (string name in EventStore.ListKillendars())
            {
                string full = Path.Combine(EventStore.DataDir, name);
                var fi = new FileInfo(full);
                bool isActive = string.Equals(name, active, StringComparison.OrdinalIgnoreCase);
                bool enc = EventStore.IsEncryptedFile(full);

                // Name and metadata are separate TextBlocks so inline rename can swap just the
                // name part for a TextBox.
                var row = new StackPanel { Orientation = Orientation.Horizontal };
                var nameText = new TextBlock { Text = name, FontSize = 12 };
                var meta = new TextBlock
                {
                    Text = $"   {fi.Length / 1024:N0} KB   {fi.LastWriteTime:yyyy-MM-dd HH:mm}"
                         + (enc ? "   [" + Loc("Str_Kc_FlagEncrypted") + "]" : "")
                         + (isActive ? "   [" + Loc("Str_Kc_FlagActive") + "]" : ""),
                    FontSize = 11,
                    VerticalAlignment = VerticalAlignment.Center,
                };
                row.Children.Add(nameText);
                row.Children.Add(meta);

                var item = new ListBoxItem { Tag = name, Content = row };
                SetRowColors(nameText, meta, isActive, selected: false);
                item.Selected   += (_, _) => SetRowColors(nameText, meta, isActive, selected: true);
                item.Unselected += (_, _) => SetRowColors(nameText, meta, isActive, selected: false);
                KcList.Items.Add(item);

                if (select != null
                        ? string.Equals(name, select, StringComparison.OrdinalIgnoreCase)
                        : isActive)
                    KcList.SelectedItem = item;
            }
            DlgStatus.Text = EventStore.DataDir;
            if (keyboard) FocusRow();
        }

        // Selected rows use the SelectionBg/SelectionFg pair, matching the picker rows.
        // Keep both labels fully opaque so the selected fill and text retain their contrast. Unselected:
        // the active Killendar's name in the accent, the rest normal. SetResourceReference rather
        // than a cached brush, so the colors follow a theme switch.
        private static void SetRowColors(TextBlock name, TextBlock meta, bool active, bool selected)
        {
            if (selected)
            {
                name.SetResourceReference(TextBlock.ForegroundProperty, "SelectionFg");
                meta.SetResourceReference(TextBlock.ForegroundProperty, "SelectionFg");
                meta.Opacity = 1;
            }
            else
            {
                meta.Opacity = 1;
                name.SetResourceReference(TextBlock.ForegroundProperty, active ? "PrimaryBrush" : "TextBrush");
                meta.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");
            }
        }

        /// <summary>The Killendar that is locked while this dialog is open, or null when none is.
        /// Its file cannot be renamed or deleted from here: that would let someone without the
        /// password destroy it, backups included. Open and New still work.</summary>
        internal string? LockedFile
        {
            get => _lockedFile;
            set { _lockedFile = value; ShowAllowedActions(SelectedFile); }
        }
        private string? _lockedFile;

        private void ShowAllowedActions(string? name)
        {
            var allowed = AllowedFor(name);
            DeleteBtn.IsEnabled = allowed.CanDelete;
        }

        /// <summary>Which row actions the dialog offers for <paramref name="name"/> while
        /// <paramref name="lockedFile"/> is locked.</summary>
        internal static (bool CanRename, bool CanDelete) AllowedActions(string? lockedFile, string name)
        {
            bool locked = lockedFile != null && string.Equals(lockedFile, name, StringComparison.OrdinalIgnoreCase);
            return (!locked, !locked);
        }

        private (bool CanRename, bool CanDelete) AllowedFor(string? name)
            => name == null ? (true, true) : AllowedActions(LockedFile, name);

        private ListBoxItem? SelectedItem => KcList.SelectedItem as ListBoxItem;
        private string? SelectedFile => SelectedItem?.Tag as string;

        // ---- Row actions ----

        /// <summary>Double-click OPENS the Killendar. Everywhere else in Windows a double-click on
        /// a file list means "open this one", and rename is still on the right-click menu, the
        /// rename button and F2 - so nothing was lost by moving it off the double-click.</summary>
        private void KcList_MouseDoubleClick(object sender, MouseButtonEventArgs e) => Open_Click(sender, e);

        // ---- Inline rename (right-click > Rename, the rename button, or F2) ----

        /// <summary>Right-click selects the row under the cursor before the context menu opens.</summary>
        private void KcList_PreviewMouseRightButtonDown(object sender, MouseButtonEventArgs e)
        {
            var d = e.OriginalSource as DependencyObject;
            while (d != null && d is not ListBoxItem)
                d = VisualTreeHelper.GetParent(d);
            if (d is ListBoxItem item) item.IsSelected = true;
        }

        private void KcList_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (e.OriginalSource is TextBox || SelectedItem == null) return;
            if (e.Key == Key.Enter) Open_Click(sender, e);
            else if (e.Key == Key.F2) { if (AllowedFor(SelectedFile).CanRename) BeginRename(SelectedItem); }
            else if (e.Key == Key.Delete) Delete_Click(sender, e);
            else return;
            e.Handled = true;
        }

        private void RenameMenu_Click(object sender, RoutedEventArgs e)
        {
            if (SelectedItem is ListBoxItem item && AllowedFor(SelectedFile).CanRename) BeginRename(item);
        }

        private void BeginRename(ListBoxItem item)
        {
            if (item.Tag is not string oldName || item.Content is not StackPanel row) return;

            var box = new TextBox
            {
                Text = oldName,
                FontSize = 12,
                MinWidth = 180,
                Padding = new Thickness(2, 0, 2, 0),
                BorderThickness = new Thickness(1),
            };
            box.SetResourceReference(TextBox.ForegroundProperty, "TextBrush");
            box.SetResourceReference(TextBox.CaretBrushProperty, "TextBrush");
            box.SetResourceReference(TextBox.BorderBrushProperty, "PrimaryBrush");

            bool done = false;   // guard: Enter commits, then LostFocus fires again
            void Finish(bool commit)
            {
                if (done) return;
                done = true;
                if (!commit || !TryRename(oldName, box.Text)) RefreshList(oldName);
            }
            box.KeyDown += (_, ke) =>
            {
                if (ke.Key == Key.Enter) { Finish(true); ke.Handled = true; }
                else if (ke.Key == Key.Escape) { Finish(false); ke.Handled = true; }
            };
            box.LostFocus += (_, _) => Finish(true);

            row.Children.RemoveAt(0);          // the name TextBlock
            row.Children.Insert(0, box);
            box.Focus();
            // Preselect the stem without the extension, ready to overtype.
            int stem = oldName.LastIndexOf(EventStore.Extension, StringComparison.OrdinalIgnoreCase);
            box.Select(0, stem > 0 ? stem : oldName.Length);
        }

        /// <summary>Validates and applies a rename; refreshes the list on success.</summary>
        internal enum RenameVerdict { Unchanged, Invalid, Exists, Go }

        /// <summary>
        /// Decides a rename. A name that differs only in letter case is a real rename (the file
        /// system sees the "new" name as the same file, so the exists check does not apply to it).
        /// </summary>
        internal static (RenameVerdict, string) JudgeRename(string oldName, string newNameRaw, Func<string, bool> exists)
        {
            string newName = newNameRaw.Trim();
            if (newName.Length == 0) return (RenameVerdict.Unchanged, oldName);
            if (!newName.EndsWith(EventStore.Extension, StringComparison.OrdinalIgnoreCase))
                newName += EventStore.Extension;
            if (string.Equals(oldName, newName, StringComparison.Ordinal)) return (RenameVerdict.Unchanged, newName);
            if (newName.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0) return (RenameVerdict.Invalid, newName);
            bool caseOnly = string.Equals(oldName, newName, StringComparison.OrdinalIgnoreCase);
            if (!caseOnly && exists(newName)) return (RenameVerdict.Exists, newName);
            return (RenameVerdict.Go, newName);
        }

        private bool TryRename(string oldName, string newNameRaw)
        {
            var (verdict, newName) = JudgeRename(oldName, newNameRaw,
                name => File.Exists(Path.Combine(EventStore.DataDir, name)));
            if (verdict == RenameVerdict.Unchanged) return false;
            if (verdict == RenameVerdict.Invalid)
            {
                DlgStatus.Text = Loc("Str_Kc_BadName");
                return false;
            }
            if (verdict == RenameVerdict.Exists)
            {
                DlgStatus.Text = string.Format(Loc("Str_Kc_Exists"), newName);
                return false;
            }
            try
            {
                EventStore.RenameKillendar(oldName, newName);
                RefreshList(newName);
                DlgStatus.Text = string.Format(Loc("Str_Kc_Renamed"), oldName, newName);
                return true;
            }
            catch (Exception ex)
            {
                DlgStatus.Text = string.Format(Loc("Str_Kc_RenameFailed"), ex.Message);
                return false;
            }
        }

        // ---- New: auto-named, then straight into inline rename ----

        private void New_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                string name = EventStore.CreateKillendar();
                RefreshList(name);
                if (SelectedItem is ListBoxItem item) BeginRename(item);
            }
            catch (Exception ex)
            {
                DlgStatus.Text = string.Format(Loc("Str_Kc_CreateFailed"), ex.Message);
            }
        }

        private void Delete_Click(object sender, RoutedEventArgs e)
        {
            if (SelectedFile is not string name) { DlgStatus.Text = Loc("Str_Kc_SelectFirst"); return; }
            if (!AllowedFor(name).CanDelete) return;

            var confirm = new ConfirmDialog(
                string.Format(Loc("Str_Kc_DeleteHead"), name),
                Loc("Str_Kc_DeleteBody"),
                Loc("Str_Btn_Delete"),
                Loc("Str_Btn_Cancel")) { Owner = this };
            confirm.DefaultToCancel();   // the file is gone for good
            confirm.ShowDialog();
            if (!confirm.Confirmed) return;

            try
            {
                // Deleting the active file retargets the setting, so the caller reopens something
                // that exists rather than resurrecting the name.
                EventStore.DeleteKillendarAndRetarget(name);
                RefreshList();
                DlgStatus.Text = string.Format(Loc("Str_Kc_Deleted"), name);
            }
            catch (Exception ex)
            {
                DlgStatus.Text = string.Format(Loc("Str_Kc_DeleteFailed"), ex.Message);
            }
        }

        /// <summary>Load a .kcal from anywhere. It is COPIED into the data folder rather than
        /// opened in place: a Killendar is written to constantly, and writing into someone's
        /// Downloads folder or a network share is not what "Load" should mean.</summary>
        private void Load_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new FileDialog(FileDialogMode.Open)
            {
                Title = Loc("Str_Kc_LoadTitle"),
                Filter = Loc("Str_Kc_Filter"),
                CheckFileExists = true,
            };
            if (dlg.ShowDialog(this) != true) return;
            try
            {
                string name = EventStore.ImportKillendar(dlg.FileName);
                RefreshList(name);
                DlgStatus.Text = string.Format(Loc("Str_Kc_Loaded"), name);
            }
            catch (Exception ex)
            {
                DlgStatus.Text = string.Format(Loc("Str_Kc_LoadFailed"), ex.Message);
            }
        }

        /// <summary>Under the data folder, when the backup was last taken for the selected row.</summary>
        private void KcList_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (SelectedFile is not string name) return;
            ShowAllowedActions(name);
            var last = EventStore.ListBackupsFor(Path.Combine(EventStore.DataDir, name)).FirstOrDefault();
            DlgStatus.Text = EventStore.DataDir + Environment.NewLine + (last == null
                ? Loc("Str_Kc_NoBackups")
                : string.Format(Loc("Str_Kc_LastBackup"), BackupTime(last.Taken)));
        }

        private static string BackupTime(DateTime taken) => DateFormatManager.Format(taken) + " " + DateFormatManager.Time(taken);

        /// <summary>Lists the selected calendar's backups under Restore a backup, newest first.</summary>
        private void RowMenu_Opened(object sender, RoutedEventArgs e)
        {
            ShowAllowedActions(SelectedFile);
            if (sender is ContextMenu card) BuildRowCard(card);
        }

        /// <summary>The row card, named for the calendar it acts on and rebuilt each time it opens:
        /// Delete in the header, then Open, Rename, Copy file, Show in Explorer and the backups.
        /// A locked calendar keeps Rename and Delete in place, dimmed.</summary>
        internal void BuildRowCard(ContextMenu card)
        {
            KillendarCards.Prepare(card);
            var allowed = AllowedFor(SelectedFile);
            string title = SelectedFile is string shown ? Path.GetFileNameWithoutExtension(shown) : Loc("Str_Ctx_Open");
            var run = new RoutedEventArgs();
            card.Items.Add(KillendarCards.Header(card, title, null, Loc("Str_Ctx_Delete"), "Delete",
                () => Delete_Click(this, run), allowed.CanDelete));
            var backups = SelectedFile is string name
                ? EventStore.ListBackupsFor(Path.Combine(EventStore.DataDir, name))
                : [];
            var rows = new List<object>();
            foreach (var backup in backups)
            {
                var item = new MenuItem { Header = BackupTime(backup.Taken), Tag = backup.Path };
                item.Click += RestoreBackup_Click;
                rows.Add(item);
            }
            card.Items.Add(KillendarCards.Grid(card, new[]
            {
                new CardTile("\uE8E5", Loc("Str_Ctx_Open"), "Enter", () => Open_Click(this, run)) { Icon = "calendar" },
                new CardTile("\uE8AC", Loc("Str_Ctx_Rename"), "F2", () => RenameMenu_Click(this, run), Enabled: allowed.CanRename),
                new CardTile("\uE8C8", Loc("Str_Ctx_CopyFile"), null, () => CopyFileMenu_Click(this, run)) { Hint = Loc("Str_TT_CopyFile") },
                new CardTile("\uE838", Loc("Str_Ctx_Reveal"), null, () => RevealMenu_Click(this, run)) { Shown = Loc("Str_Card_ShownExplorer") },
                KillendarCards.Flyout("\uE81C", Loc("Str_Ctx_RestoreBackup"), null, rows)
                    with { Hint = rows.Count == 0 ? Loc("Str_Kc_NoBackups") : null, Shown = Loc("Str_Card_ShownBackups") },
            }));
            // Enter stays with the focused tile, which starts on Open.
            var keys = new List<(Key, ModifierKeys, Action)>();
            if (allowed.CanRename) keys.Add((Key.F2, ModifierKeys.None, () => RenameMenu_Click(this, run)));
            if (allowed.CanDelete) keys.Add((Key.Delete, ModifierKeys.None, () => Delete_Click(this, run)));
            KillendarCards.Keys(card, keys.ToArray());
        }

        /// <summary>The storage card: open, choose or go portable, each tile with the full wording as its tooltip.</summary>
        private void BuildStorageCard()
        {
            KillendarCards.Prepare(StorageMenu);
            var run = new RoutedEventArgs();
            StorageMenu.Items.Add(KillendarCards.Header(StorageMenu, Loc("Str_TT_StorageOptions")));
            StorageMenu.Items.Add(KillendarCards.Grid(StorageMenu, new[]
            {
                new CardTile("\uE838", Loc("Str_Menu_OpenDataFolder"), null, () => Explorer_Click(this, run)) { Shown = Loc("Str_Kc_ShownOpenFolder") },
                new CardTile("\uE8B7", Loc("Str_Menu_ChooseDataFolder"), null, () => Folder_Click(this, run)) { Shown = Loc("Str_Kc_ShownChooseFolder") },
                new CardTile("\uE88E", Loc("Str_Menu_PortableDataFolder"), null, () => PortableFolder_Click(this, run)) { Shown = Loc("Str_Kc_ShownPortableFolder") },
            }));
        }

        /// <summary>A backup comes back as a calendar of its own beside the original, never over
        /// it: what changed since is still in the original, and the user picks what to keep.</summary>
        private void RestoreBackup_Click(object? sender, RoutedEventArgs e)
        {
            if ((sender as MenuItem)?.Tag is not string path) return;
            try
            {
                string name = EventStore.ImportKillendar(path);
                RefreshList(name);
                DlgStatus.Text = string.Format(Loc("Str_Kc_Restored"), name);
            }
            catch (Exception ex)
            {
                DlgStatus.Text = string.Format(Loc("Str_Kc_LoadFailed"), ex.Message);
            }
        }

        /// <summary>Puts the .kcal on the clipboard as a real file drop, so pasting into Explorer,
        /// Teams or an email copies or attaches the file itself.</summary>
#if NET48
        private void CopyFileMenu_Click(object sender, RoutedEventArgs e)
#else
        private async void CopyFileMenu_Click(object sender, RoutedEventArgs e)
#endif
        {
            if (SelectedFile is not string name) { DlgStatus.Text = Loc("Str_Kc_SelectFirst"); return; }
            try
            {
#if NET48
                var files = new System.Collections.Specialized.StringCollection
                    { Path.Combine(EventStore.DataDir, name) };
                Clipboard.SetFileDropList(files);
#else
                await KillerFamily.Compat.FileClipboard.Set(this, Path.Combine(EventStore.DataDir, name));
#endif
                DlgStatus.Text = string.Format(Loc("Str_Kc_Copied"), name);
            }
            catch (Exception ex)
            {
                DlgStatus.Text = string.Format(Loc("Str_Kc_CopyFailed"), ex.Message);
            }
        }

        private void RevealMenu_Click(object sender, RoutedEventArgs e)
        {
            if (SelectedFile is not string name) { Explorer_Click(sender, e); return; }
#if NET48
            try
            {
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(
                    "explorer.exe",
                    "/select,\"" + Path.Combine(EventStore.DataDir, name) + "\"") { UseShellExecute = true });
            }
            catch { /* best-effort */ }
#else
            _ = KillerFamily.Shell.FolderView.Show(Path.Combine(EventStore.DataDir, name));
#endif
        }

        private void Explorer_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                Directory.CreateDirectory(EventStore.DataDir);
#if NET48
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(
                    "explorer.exe", EventStore.DataDir) { UseShellExecute = true });
#else
                _ = KillerFamily.Shell.FolderView.Show(EventStore.DataDir);
#endif
            }
            catch { /* best-effort */ }
        }

        private void Storage_Click(object sender, RoutedEventArgs e)
        {
            BuildStorageCard();
            StorageMenu.PlacementTarget = StorageBtn;
            StorageMenu.IsOpen = true;
        }

        private void Folder_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new FileDialog(FileDialogMode.Folder)
            {
                Title = Loc("Str_Kc_DataFolderTitle"),
                InitialDirectory = EventStore.DataDir,
            };
            if (dlg.ShowDialog(this) == true) ChangeDataFolder(dlg.FileName);
        }

        private void PortableFolder_Click(object sender, RoutedEventArgs e)
            => ChangeDataFolder(AppDomain.CurrentDomain.BaseDirectory);

        private void ChangeDataFolder(string path)
        {
            try
            {
                EventStore.SetDataDir(path);
                RefreshList();
                DlgStatus.Text = string.Format(Loc("Str_Kc_DataFolderChanged"), EventStore.DataDir);
            }
            catch (Exception ex)
            {
                DlgStatus.Text = string.Format(Loc("Str_Kc_DataFolderFailed"), ex.Message);
            }
        }

        private void Open_Click(object sender, RoutedEventArgs e)
        {
            if (SelectedFile is not string name) { DlgStatus.Text = Loc("Str_Kc_SelectFirst"); return; }
            Selected = name;
            Close();
        }

        // Not the preview event: Escape in a rename box cancels the rename and stops there.
        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.Handled || e.Key != Key.Escape) return;
            e.Handled = true;
            Close();
        }

        private void Close_Click(object sender, RoutedEventArgs e) => Close();
    }
}
