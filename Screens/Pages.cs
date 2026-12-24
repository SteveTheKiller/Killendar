using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.LogicalTree;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Killendar.Services;
using Microsoft.Data.Sqlite;

namespace Killendar.Screens
{
    /// <summary>The first run: a new Killendar, or a copy of one from a computer.</summary>
    internal sealed class WelcomePage : Page
    {
        internal WelcomePage(AppView app) : base(app)
        {
            var sign = K.Wordmark(30);
            sign.HorizontalAlignment = HorizontalAlignment.Center;
            var all = new StackPanel { Spacing = 18, MaxWidth = 344, Margin = new(28), VerticalAlignment = VerticalAlignment.Center, Children = { Kit.AppIcon(76), sign, new Border { Height = 12 } } };
            FilesPage.AddNew(app, all);
            if (app.Sync != null)
            {
                var code = K.Act("sync", W["Phone_SyncWith"], Join, words: true);
                code.HorizontalAlignment = HorizontalAlignment.Center;
                all.Children.Insert(all.Children.Count - 2, code);   // the other way and its note belong together
            }
            Child = new DockPanel { Children = { Copyright(), new ScrollViewer { Content = all } } };
        }

        /// <summary>Everything is on another device. It comes into a new Killendar, with the code from there or the one from paper.</summary>
        private void Join()
        {
            string? file = null;
            _ = App.Work(() =>
            {
                file = EventStore.CreateKillendar("Killendar");
                EventStore.SetActive(file);
                App.Store.Open(EventStore.ActivePath);
            }, () => { App.Opened(); SyncingPage.Show(App, enter: true); }, ex =>
            {
                App.Store.Close();
                if (file != null) EventStore.DeleteKillendar(file);
                App.Toast(W.Of("Kc_CreateFailed", ex.Message));
            });
        }
    }

    /// <summary>Asks for the password of the Killendar in use.</summary>
    internal sealed class UnlockPage : Page
    {
        private readonly TextBox _box;
        private readonly TextBlock _wrong;
        private readonly Tap _unlock;
        private readonly StackPanel? _byFinger;
        private readonly string _file = EventStore.ActiveFile;

        internal UnlockPage(AppView app) : base(app)
        {
            var sign = K.Wordmark(30);
            sign.HorizontalAlignment = HorizontalAlignment.Center;
            var circle = new Border { Width = 44, Height = 44, CornerRadius = new(22), Background = K.Veil(0.12), Child = K.Icon("lock", 20, "PrimaryBrush"), Margin = new(0, 0, 14, 0) };
            DockPanel.SetDock(circle, Dock.Left);
            var what = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { K.Text(_file, 16.5), K.Text(W["Pw_UnlockHead"], 13, "MutedTextBrush") } };
            (var field, _box) = K.Password(W["Phone_Password"]);
            _box.KeyDown += (_, e) => { if (e.Key == Key.Enter) { e.Handled = true; _ = Unlock(_box.Text ?? ""); } };
            if (app.Sync != null)
            {
                // What other devices have sent since it was locked.
                var arrived = K.Text("", 14);
                arrived.Margin = new(0, 4, 0, 0);
                AutomationProperties.SetLiveSetting(arrived, AutomationLiveSetting.Polite);
                what.Children.Add(arrived);
                void Count() { arrived.Text = app.SyncArrived() ?? ""; arrived.IsVisible = arrived.Text.Length > 0; }
                AttachedToVisualTree += (_, _) => { app.SyncChanged += Count; Count(); };
                DetachedFromVisualTree += (_, _) => app.SyncChanged -= Count;
            }
            _wrong = Wrong();
            _unlock = K.Primary("unlock", W["Btn_Unlock"], () => _ = Unlock(_box.Text ?? ""));
            var all = new StackPanel
            {
                Spacing = 12, MaxWidth = 344, Margin = new(28, 24), VerticalAlignment = VerticalAlignment.Center,
                Children = { Kit.AppIcon(76), sign, new DockPanel { Margin = new(0, 26, 0, 4), Children = { circle, what } }, field, _wrong, _unlock },
            };
            if (app.Host.Fingerprint is { IsReady: true } finger && finger.Holds(_file))
            {
                var round = K.IconButton("fingerprint", W["Phone_UseFingerprint"], () => _ = UseFingerprint(), 34, 72, "PrimaryBrush");
                round.CornerRadius = new(36);
                round.BorderThickness = new(1);
                round.BorderBrush = K.P.Flat("InputBorderBrush");
                round.HorizontalAlignment = HorizontalAlignment.Center;
                round.Margin = new(0, 24, 0, 0);
                var label = K.Text(W["Phone_UseFingerprint"], 13.5, "MutedTextBrush");
                label.HorizontalAlignment = HorizontalAlignment.Center;
                all.Children.Add(_byFinger = new StackPanel { Spacing = 12, Children = { round, label } });
                AttachedToVisualTree += (_, _) => Greet();
            }
            var other = K.Button(new StackPanel { Orientation = Orientation.Horizontal, Spacing = 9, Children = { K.Text(W["Phone_OtherFile"], 16, "MutedTextBrush"), K.Icon("down", 11, "MutedTextBrush") } },
                W["Phone_OtherFile"], () => app.Show(new FilesPage(app, locked: true)));
            other.Padding = new(14, 0);
            other.HorizontalAlignment = HorizontalAlignment.Center;
            other.Margin = new(0, 0, 0, 6);
            DockPanel.SetDock(other, Dock.Bottom);
            Child = new DockPanel { Children = { Copyright(), other, Dialogs.Scroll(all) } };
        }

        private bool _asking;

        /// <summary>Asks for the finger by itself, as soon as somebody is there to give it.</summary>
        internal void Greet()
        {
            if (App.Host.Fingerprint is { IsReady: true } finger && finger.Holds(_file))
                Dispatcher.UIThread.Post(() => { if (!App.IsAway) _ = UseFingerprint(); }, DispatcherPriority.Background);
        }

        private async Task UseFingerprint()
        {
            if (_asking || App.Host.Fingerprint is not { } finger || !ReferenceEquals(App.Front, this)) return;
            _asking = true;
            try
            {
                string? password = await finger.Get(_file, W.Of("Phone_UnlockTitle", _file), W["Phone_UsePassword"]);
                if (password != null) { await Unlock(password, fromFinger: true); return; }
                // The phone gave the password up, as it does when a new finger was registered.
                if (!finger.Holds(_file)) Say(W["Phone_FingerprintGone"]);
                Kit.Focus(_box);
            }
            finally { _asking = false; }
        }

        private void Say(string text)
        {
            _wrong.Say(text);
            // The phone may not have the password anymore.
            if (_byFinger != null) _byFinger.IsVisible = App.Host.Fingerprint?.Holds(_file) == true;
        }

        internal async Task Unlock(string password, bool fromFinger = false)
        {
            if (password.Length == 0 || !_unlock.IsEnabled) return;
            _unlock.IsEnabled = false;
            _wrong.IsVisible = false;
            bool opened;
            try { opened = await App.Unlock(EventStore.ActivePath, password); }
            catch (SqliteException ex) when (EventStore.IsKeyFailure(ex))
            {
                if (fromFinger) App.Host.Fingerprint?.Forget(_file);   // changed on another device
                Say(W["Pw_WrongPw"]);
                _box.SelectAll();
                Kit.Focus(_box);
                return;
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                App.Host.Log(ex);
                Say(W.Of("Status_LoadError", ex.Message));
                return;
            }
            finally { _unlock.IsEnabled = true; }
            _box.Text = "";
            if (opened) App.Opened();
        }
    }

    /// <summary>The Killendars on this phone: open one, make one, bring one in, hand one on.</summary>
    internal sealed class FilesPage : Page
    {
        // Reached from the lock: a Killendar can be opened from here and nothing else, since
        // deleting, renaming or handing one on would skip the password nobody has given.
        private readonly bool _locked;

        internal FilesPage(AppView app, bool locked = false) : base(app)
        {
            _locked = locked;
            Fill();
        }

        private void Fill()
        {
            var rows = new StackPanel();
            foreach (string file in EventStore.ListKillendars())
            {
                bool active = Calendars.IsActive(file) && App.Store.IsOpen, locked = EventStore.IsEncryptedFile(Calendars.PathOf(file));
                string flags = string.Join(", ", new[] { active ? W["Kc_FlagActive"] : null, locked ? W["Kc_FlagEncrypted"] : null }.OfType<string>());
                var more = K.IconButton("more", file + ", " + W["Phone_Actions"], () => Menu(file));
                DockPanel.SetDock(more, Dock.Right);
                rows.Children.Add(new DockPanel { Children = { more, K.Row(file, () => Open(App, file), locked ? "lock" : "month", active, flags.Length > 0 ? flags : null) } });
            }
            rows.Children.Add(new Border { Height = 18 });
            AddNew(App, rows);
            Child = Titled(W["Kc_Title"], rows);
        }

        /// <summary>The two ways to another Killendar, and what a copy means.</summary>
        internal static void AddNew(AppView app, StackPanel to)
        {
            var (k, w) = (app.Kit, app.Kit.W);
            var copy = k.Act("import", w["Phone_OpenCopy"], () => _ = Import(app), words: true);
            copy.HorizontalAlignment = HorizontalAlignment.Center;
            var note = k.Text(w["Phone_CopyNote"], 13.5, "MutedTextBrush");
            note.TextAlignment = TextAlignment.Center;
            to.Children.AddRange([k.Primary("plus", w["TT_NewKcal"], () => Create(app), words: true), copy, note]);
        }

        private void Menu(string file)
        {
            var choices = new List<(string, string?, bool, Action)> { (W["Btn_Open"], "month", false, () => Open(App, file)) };
            if (_locked) { Dialogs.List(App, file, choices); return; }
            choices.Add((W["Ctx_Rename"], "rename", false, () => _ = Rename(file)));
            if (App.Host.Share is { } share) choices.Add((W["Phone_Share"], "share", false, () => Share(file, share)));
            choices.Add((W["Phone_SaveCopy"], "export", false, () => _ = SaveCopy(file)));
            choices.Add((W["Ctx_Delete"], "trash", false, () => _ = Delete(file)));
            Dialogs.List(App, file, choices);
        }

        internal static void Open(AppView app, string file)
        {
            if (Calendars.IsActive(file) && app.Store.IsOpen) { app.CloseAll(); return; }
            app.PutAway();
            EventStore.SetActive(file);
            app.CloseAll();
            app.OpenCalendar();
        }

        private async Task Rename(string file)
        {
            string? name = await Dialogs.Line(App, W["Ctx_Rename"], System.IO.Path.GetFileNameWithoutExtension(file), W["Btn_OK"], text =>
            {
                if (text.Length == 0) return W["Phone_NeedName"];
                if (Calendars.Clean(text) != text) return W["Kc_BadName"];
                string to = text + EventStore.Extension;
                return !FileNames.Same(to, file) && File.Exists(Calendars.PathOf(to)) ? W.Of("Kc_Exists", to) : null;
            });
            string target = name + EventStore.Extension;
            if (name == null || target == file) return;
            bool wasOpen = Calendars.IsActive(file) && App.Store.IsOpen;
            if (wasOpen) App.PutAway();
            try
            {
                EventStore.RenameKillendar(file, target);
                App.Host.Fingerprint?.Forget(file);   // the password was kept under the old name
                App.Toast(W.Of("Kc_Renamed", file, target));
            }
            catch (Exception ex) when (ex is not OutOfMemoryException) { App.Host.Log(ex); App.Toast(W.Of("Kc_RenameFailed", ex.Message)); }
            if (wasOpen) { App.CloseAll(); App.OpenCalendar(); } else Fill();
        }

        // The other app reads the file after this one is out of sight, so it gets a copy that stays as it is.
        private void Share(string file, Action<string, string> share)
        {
            try
            {
                string copy = Transfer.ToShare(App, file);
                File.Copy(Calendars.PathOf(file), copy);
                share(copy, Transfer.TypeOf(copy));
            }
            catch (Exception ex) when (ex is not OutOfMemoryException) { App.Host.Log(ex); App.Toast(W.Of("Kc_CopyFailed", ex.Message)); }
        }

        private async Task SaveCopy(string file)
        {
            if (TopLevel.GetTopLevel(this)?.StorageProvider is not { } files) return;
            try
            {
                // Android puts the ending after whatever name it is given.
                var to = await files.SaveFilePickerAsync(new FilePickerSaveOptions { SuggestedFileName = System.IO.Path.GetFileNameWithoutExtension(file), DefaultExtension = EventStore.Extension[1..] });
                if (to == null) return;
                await using (var target = await to.OpenWriteAsync())
                await using (var from = new FileStream(Calendars.PathOf(file), FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                    await from.CopyToAsync(target);
                App.Toast(W.Of("Status_Saved", to.Name));
            }
            catch (Exception ex) when (ex is not OutOfMemoryException) { App.Host.Log(ex); App.Toast(W.Of("Kc_CopyFailed", ex.Message)); }
        }

        private async Task Delete(string file)
        {
            if (!await Dialogs.Ask(App, W.Of("Kc_DeleteHead", file), W["Kc_DeleteBody"], "trash", W["Btn_Delete"])) return;
            bool active = Calendars.IsActive(file);
            if (active) App.PutAway();
            try
            {
                EventStore.DeleteKillendarAndRetarget(file);
                App.Host.Fingerprint?.Forget(file);
                if (active) App.ForgetReminders();   // the next one may be locked and not say anything for a while
                App.Toast(W.Of("Kc_Deleted", file));
            }
            catch (Exception ex) when (ex is not OutOfMemoryException) { App.Host.Log(ex); App.Toast(W.Of("Kc_DeleteFailed", ex.Message)); }
            if (!active) { Fill(); return; }
            App.CloseAll();
            App.OpenCalendar();
        }

        /// <summary>Asks for a name and, if wanted, a password.</summary>
        internal static void Create(AppView app)
        {
            var (k, w) = (app.Kit, app.Kit.W);
            var name = k.Box(w["Phone_Name"]);
            name.Text = "Killendar";
            var (field, box) = k.Password(w["Phone_PasswordOptional"]);
            var (again, second) = k.Password(w["Phone_ConfirmPassword"]);
            var wrong = Dialogs.Wrong(k);
            Dialog dialog = null!;
            var make = k.Primary("tick", w["Phone_Create"], () =>
            {
                string stem = (name.Text ?? "").Trim(), password = box.Text ?? "";
                if (stem.Length == 0) { wrong.Say(w["Phone_NeedName"]); return; }
                if (Calendars.Clean(stem) != stem) { wrong.Say(w["Kc_BadName"]); return; }
                if (password != (second.Text ?? "")) { wrong.Say(w["Status_PwMismatch"]); return; }
                string before = EventStore.ActiveFile;
                string? file = null;
                app.PutAway();
                app.Close(dialog);
                _ = app.Work(() =>
                {
                    file = EventStore.CreateKillendar(stem);
                    EventStore.SetActive(file);
                    app.Store.Open(EventStore.ActivePath);
                    if (password.Length > 0) app.Store.SetPassword(password);
                    if (!app.Store.IsOpen) app.Store.Open(EventStore.ActivePath, password);
                }, app.Opened, ex =>
                {
                    // One that did not get its password must not stay behind without it.
                    app.Store.Close();
                    if (file != null) EventStore.DeleteKillendar(file);
                    EventStore.SetActive(before);
                    app.CloseAll();
                    app.OpenCalendar();
                    app.Toast(w.Of("Kc_CreateFailed", ex.Message));
                });
            });
            dialog = Dialogs.Custom(app, w["TT_NewKcal"], new StackPanel { Spacing = 10, Children = { k.Field(name), field, again, wrong, k.Text(w["Pw_NoRecovery"], 13, "MutedTextBrush"), make } });
        }

        /// <summary>Brings in a Killendar from a computer as a copy of its own.</summary>
        private static async Task Import(AppView app)
        {
            var w = app.Kit.W;
            if (TopLevel.GetTopLevel(app)?.StorageProvider is not { } files) return;
            var picked = await files.OpenFilePickerAsync(new FilePickerOpenOptions { Title = w["Phone_OpenCopy"] });
            if (picked.Count == 0) return;
            await using var from = await picked[0].OpenReadAsync();
            await Receive(app, from, picked[0].Name);
        }

        /// <summary>A file that was picked here or sent by another app.</summary>
        internal static async Task Receive(AppView app, Stream from, string name)
        {
            var w = app.Kit.W;
            string file;
            try { file = await Calendars.Import(from, name, app.Host.CacheFolder); }
            catch (InvalidDataException) { app.Toast(w["Phone_NoKillendar"]); return; }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                app.Host.Log(ex);
                app.Toast(w.Of("Kc_LoadFailed", ex.Message));
                return;
            }
            Open(app, file);
            app.Toast(w.Of("Kc_Loaded", file));
        }
    }

    /// <summary>Sets, changes or takes off the password of the open Killendar, and locks it.</summary>
    internal sealed class PasswordPage : Page
    {
        /// <param name="app">The app it is in.</param>
        /// <param name="then">What comes after a new password, for a page that asked for one and stays open behind this one.</param>
        internal PasswordPage(AppView app, Action? then = null) : base(app)
        {
            bool has = app.Store.HasPassword;
            var all = new StackPanel { Spacing = 12, Margin = new(0, 8, 0, 0) };
            if (has)
            {
                var now = K.Primary("lock", W["Lock_Now"], app.Lock, words: true);
                now.Margin = new(0, 0, 0, 14);
                all.Children.Add(now);
                all.Children.Add(K.Text(W["Pw_ChangeHead"], 18));
            }
            all.Children.Add(K.Text(W[has ? "Pw_ChangeBody" : "Pw_SetBody"], 14.5, "MutedTextBrush"));
            var (field, box) = K.Password(W["Phone_Password"]);
            var (again, second) = K.Password(W["Phone_ConfirmPassword"]);
            var wrong = Wrong();
            var apply = K.Primary(has ? "tick" : "lock", W[has ? "Btn_Apply" : "Btn_Encrypt"], async () =>
            {
                string password = box.Text ?? "";
                if (password != (second.Text ?? "")) { wrong.Say(W["Status_PwMismatch"]); return; }
                if (password.Length == 0 && !has) { Kit.Focus(box); return; }
                if (password.Length == 0 && !await Dialogs.Ask(app, W["Phone_RemovePassword"], null, "unlock", W["Phone_Remove"])) return;
                string file = EventStore.ActiveFile;
                string? retained = null;
                _ = app.Work(() =>
                {
                    var outcome = app.Store.SetPassword(password);
                    if (outcome.RetainedBackup is { } copy) retained = W.Of(outcome.RetainedBackupIsUnencrypted ? "Status_PwPlainBackupKept" : "Status_PwBackupKept", copy);
                    else if (app.Store.BackupsNotRekeyed.Count > 0) retained = W.Of("Status_BackupNotRekeyed", string.Join(", ", app.Store.BackupsNotRekeyed.Select(System.IO.Path.GetFileName)));
                    if (!app.Store.IsOpen) app.Store.Open(EventStore.ActivePath, password);
                }, () =>
                {
                    app.Host.Fingerprint?.Forget(file);   // it holds the old one
                    if (then == null) app.Opened();
                    else { app.Reopened(); app.Close(this); then(); }
                    app.Toast(retained ?? W[password.Length == 0 ? "Status_PwRemoved" : has ? "Status_PwChanged" : "Status_Encrypted"]);
                }, ex =>
                {
                    if (!app.Store.IsOpen) { app.CloseAll(); app.OpenCalendar(); }
                    app.Toast(W.Of("Status_PwFailed", ex.Message));
                });
            });
            all.Children.AddRange([field, again, wrong, K.Text(W["Pw_NoRecovery"], 13, "MutedTextBrush"), apply]);
            Child = Titled(W[has ? "Lock_Change" : "Pw_SetHead"], all);
        }
    }

    internal sealed class SettingsPage : Page
    {
        private Border? _sync;

        internal SettingsPage(AppView app) : base(app)
        {
            Fill();
            AttachedToVisualTree += (_, _) => app.SyncChanged += ShowSync;
            DetachedFromVisualTree += (_, _) => app.SyncChanged -= ShowSync;
        }

        private string HowSyncStands() => App.Sync!.Host.Say().Headline.Say(App.SyncWriter);

        private void ShowSync()
        {
            if (_sync?.Child is not Tap line || !SyncingPage.IsThere(App)) return;
            string now = HowSyncStands();
            line.GetLogicalDescendants().OfType<TextBlock>().First().Text = now;
            AutomationProperties.SetName(line, now);
        }

        private void Fill()
        {
            double at = ScrolledTo;   // a choice fills the page again, and what was in sight stays there
            var all = new StackPanel();
            void Switch(string title, string? hint, string setting, bool otherwise = false, Action? then = null) =>
                all.Children.Add(Line(title, hint, K.Switch(Options.Is(setting, otherwise), title, on => { Options.Set(setting, on); then?.Invoke(); })));

            all.Children.Add(Heading(W["Phone_Display"]));
            Switch(W["Phone_FullScreen"], W["Phone_FullScreenHint"], "FullScreen", then: App.ApplyFullScreen);

            all.Children.Add(Heading(W["Phone_Lock"]));
            bool has = App.Store.HasPassword;
            if (App.Host.Fingerprint is { IsReady: true } finger)
                all.Children.Add(Line(W["Phone_Fingerprint"], W[has ? "Phone_FingerprintHint" : "Phone_NeedsPassword"],
                    has ? K.Switch(finger.Holds(EventStore.ActiveFile), W["Phone_Fingerprint"], on => _ = Fingerprint(finger, on)) : null));
            Switch(W["Phone_LockScreen"], null, LockRules.OnScreenLock, true);
            int minutes = LockRules.Minutes;
            string After(int m) => m < 0 ? W["Lock_IdleNever"] : m == 0 ? W["Phone_AtOnce"] : m == 1 ? W["Phone_OneMinute"] : W.Of("Lock_IdleMinutes", m);
            Pick(all, W["Phone_LockAfter"], After(minutes), LockRules.Choices.Select(m => (After(m), m == minutes, (Action)(() => Options.Set(LockRules.AfterMinutes, m)))));

            all.Children.Add(Heading(W["TT_DateSettings"]));
            FillDates(all);

            _sync = null;
            if (SyncingPage.IsThere(App))
            {
                all.Children.Add(Heading(W["Sync_Title"]));
                all.Children.Add(_sync = Line(HowSyncStands(), null, K.Icon("right", 14, "MutedTextBrush"), () => SyncingPage.Show(App, Fill)));
            }

            all.Children.Add(Heading(W["Card_ShownBackups"]));
            all.Children.Add(Line(BackupsPage.Summary(App), null, K.Icon("right", 14, "MutedTextBrush"), () => App.Show(new BackupsPage(App), Fill)));

            Child = Titled(W["Settings_Title"], all);
            ScrolledTo = at;
        }

        private void FillDates(StackPanel all)
        {
            var names = CultureInfo.CurrentCulture.DateTimeFormat;
            // The Windows app has these as small headings that begin without a capital.
            string Name(string key) { string text = W[key]; return char.ToUpper(text[0], CultureInfo.CurrentCulture) + text[1..]; }
            (string, bool, Action) One(string text, bool isOn, Action action) => (text, isOn, () => { action(); App.Calendar.Refresh(); });
            void Work(string setting, string value)
            {
                Settings.Set(setting, value);
                WorkSchedule.Load(Settings.Get(WorkSchedule.DaysSetting), Settings.Get(WorkSchedule.HoursSetting));
            }

            string Date(DateStyle style) => W["Date_" + style];
            Pick(all, Name("Lbl_DateFormat"), Date(DateFormatManager.Current), Enum.GetValues<DateStyle>().Select(s => One(Date(s), s == DateFormatManager.Current, () => DateFormatManager.Apply(s))));
            string Clock(TimeStyle style) => W[style switch { TimeStyle.TwelveHour => "Time_12", TimeStyle.TwentyFourHour => "Time_24", _ => "Date_FollowWindows" }];
            Pick(all, Name("Lbl_TimeFormat"), Clock(DateFormatManager.CurrentTime), Enum.GetValues<TimeStyle>().Select(s => One(Clock(s), s == DateFormatManager.CurrentTime, () => DateFormatManager.ApplyTime(s))));
            string Start(WeekStartStyle style) => style switch { WeekStartStyle.Sunday => names.GetDayName(DayOfWeek.Sunday), WeekStartStyle.Monday => names.GetDayName(DayOfWeek.Monday), _ => W["Date_FollowWindows"] };
            Pick(all, Name("Lbl_WeekStart"), Start(WeekStartManager.Current), Enum.GetValues<WeekStartStyle>().Select(s => One(Start(s), s == WeekStartManager.Current, () => WeekStartManager.Apply(s))));

            all.Children.Add(K.Text(Name("Lbl_WorkDays")));
            all.Children[^1].Margin = new(0, 14, 0, 8);
            var days = new Avalonia.Controls.Primitives.UniformGrid { Columns = 7, ColumnSpacing = 5 };
            for (int i = 0; i < 7; i++)
            {
                var day = (DayOfWeek)(((int)WeekStartManager.FirstDay + i) % 7);
                var chip = K.Chip(names.GetShortestDayName(day), WorkSchedule.IsWorkday(day), () =>
                {
                    var chosen = WorkSchedule.Days.ToHashSet();
                    if (!chosen.Remove(day)) chosen.Add(day);
                    if (chosen.Count > 0) Work(WorkSchedule.DaysSetting, WorkSchedule.FormatDays(chosen));
                    App.Calendar.Refresh();
                    Fill();
                }, heard: names.GetDayName(day));
                (chip.Padding, chip.MinWidth, chip.HorizontalAlignment) = (default, 0, HorizontalAlignment.Stretch);
                days.Children.Add(chip);
            }
            all.Children.Add(new Border { Child = days, Padding = new(0, 0, 0, 12), BorderBrush = K.P.Flat("MenuBorderBrush"), BorderThickness = new(0, 0, 0, 1) });

            string Hour(int hour) => hour == 24 ? W["Work_EndOfDay"] : DateFormatManager.Time(DateTime.Today.AddHours(hour));
            int from = WorkSchedule.StartHour, to = WorkSchedule.EndHour;
            Pick(all, W["Work_StartsA11y"], Hour(from), Enumerable.Range(0, to).Select(h => One(Hour(h), h == from, () => Work(WorkSchedule.HoursSetting, WorkSchedule.FormatHours(h, to)))));
            Pick(all, W["Work_EndsA11y"], Hour(to), Enumerable.Range(from + 1, 24 - from).Select(h => One(Hour(h), h == to, () => Work(WorkSchedule.HoursSetting, WorkSchedule.FormatHours(from, h)))));

            string Length(int count) => W.Of("Agenda_Days", count);
            Pick(all, Name("Lbl_AgendaDays"), Length(AgendaView.Days), AgendaView.Lengths.Select(d => One(Length(d), d == AgendaView.Days, () => Options.Set("AgendaDays", d))));
            string Ahead(int? minutes) => Reminders.Label(minutes, false, key => W[key["Str_".Length..]]);
            int? reminder = Reminders.ParseDefault(Settings.Get(Reminders.DefaultSetting));
            Pick(all, Name("Lbl_DefaultReminder"), Ahead(reminder), Reminders.Choices.Select(m => (int?)m).Prepend(null).Select(m =>
                (Ahead(m), m == reminder, (Action)(() => Settings.Set(Reminders.DefaultSetting, m?.ToString(CultureInfo.InvariantCulture) ?? "")))));
            if (App.Host.MayRemind == false) all.Children.Add(Line(W["Phone_NotifyOff"], W["Phone_NotifyOffHint"], K.Icon("right", 12, "MutedTextBrush"), App.Host.AskToRemind));
        }

        private void Pick(StackPanel all, string title, string now, IEnumerable<(string Text, bool IsChosen, Action Action)> choices) =>
            all.Children.Add(Line(title, null, Choice(now), () => Dialogs.List(App, title, choices.Select(c => (c.Text, (string?)null, c.IsChosen, (Action)(() => { c.Action(); Fill(); }))))));

        private async Task Fingerprint(IFingerprint finger, bool on)
        {
            string file = EventStore.ActiveFile;
            if (!on) { finger.Forget(file); return; }
            // The app does not keep the password anywhere it could read it from.
            var done = new TaskCompletionSource<string?>();
            var (field, box) = K.Password(W["Phone_Password"]);
            var wrong = Wrong();
            string? password = null;
            Dialog dialog = null!;
            async void Check()
            {
                string typed = box.Text ?? "";
                if (!await Task.Run(() => Calendars.Opens(file, typed))) { wrong.Say(W["Pw_WrongPw"]); return; }
                password = typed;
                App.Close(dialog);
            }
            box.KeyDown += (_, e) => { if (e.Key == Key.Enter) { e.Handled = true; Check(); } };
            dialog = Dialogs.Custom(App, W["Phone_Fingerprint"], new StackPanel { Spacing = 10, Children = { field, wrong, K.Primary("tick", W["Phone_Continue"], Check) } }, W["Phone_FingerprintAsk"], () => done.TrySetResult(password));
            Kit.Focus(box);
            if (await done.Task is { } right)
            {
                try { await finger.Keep(file, right, W["Phone_Fingerprint"], W["Btn_Cancel"]); }
                catch (Exception ex) when (ex is not OutOfMemoryException) { App.Host.Log(ex); App.Toast(W["Phone_FingerprintFailed"]); }
            }
            Fill();
        }
    }

    internal sealed class AboutPage : Page
    {
        internal AboutPage(AppView app) : base(app)
        {
            var signature = app.Host.Signature;
            var sum = Code(W["About_Computing"]);
            var facts = new StackPanel { Spacing = 14, Children = { Fact(W["About_Version"], K.Text(app.Host.Version, 15, "PrimaryBrush")) } };
            facts.Children.Add(Fact(W["About_Publisher"], K.Text(signature?.Publisher ?? W["About_Unsigned"], 15)));
            if (signature is { } signed) facts.Children.Add(Fact(W["About_Thumbprint"], Code(signed.Thumbprint)));
            // The Windows app is an EXE and this one is an APK. The rest of the label is the same.
            if (app.Host.AppFile is { } file)
            {
                facts.Children.Add(Fact(W["About_Sha"].Replace("EXE", "APK", StringComparison.Ordinal), sum));
                _ = Sum(file, sum);
            }
            var brand = new Viewbox
            {
                StretchDirection = StretchDirection.DownOnly, HorizontalAlignment = HorizontalAlignment.Left,
                Child = K.Brand(58, 26, 15),
            };
            var about = Titled(W["TT_About"], new StackPanel
            {
                Spacing = 14, Margin = new(0, 10, 0, 0),
                Children =
                {
                    brand,
                    Description(),
                    new StackPanel { Children = { Link("killendar.net"), Link("github.com/SteveTheKiller/Killendar"), Link("killendar.net/privacy", W["Phone_PrivacyPolicy"]) } },
                    new Border
                    {
                        Child = facts, Padding = new(14, 12), Background = K.P["InputFieldBrush"],
                        BorderBrush = K.P["InputBorderBrush"], BorderThickness = new(1), CornerRadius = K.P.Corner("PanelCornerRadius"),
                    },
                },
            });
            Child = new DockPanel { Children = { Copyright(), about } };
        }

        // The sentence of the Windows app, with the same link in it.
        private TextBlock Description()
        {
            const string tools = "Killer Tools";
            var link = K.Button(K.Text(tools, 14.5, "PrimaryBrush", TextWrapping.NoWrap), tools, () => App.Browse("killertools.net"), 0);
            // A finger gets more than the line of text, and the lines stay as close as they are.
            (link.Padding, link.Margin) = (new(0, 10), new(0, -10));
            // Without this it would stand on the line like a picture.
            TextBlock.SetBaselineOffset(link, new FormattedText(tools, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface(Kit.Sans), 14.5, null).Baseline);
            var text = K.Text("", 14.5, "MutedTextBrush");
            text.Inlines = [new Run(W["About_DescA"]), new InlineUIContainer(link), new Run(W["About_DescB"])];
            AutomationProperties.SetName(text, W["About_DescA"] + tools + W["About_DescB"]);
            return text;
        }

        private StackPanel Fact(string name, Control value) => new() { Spacing = 2, Children = { K.Text(name, 12, "DimTextBrush"), value } };

        // Letters and digits that mean the same in every language, so they always read from left to right.
        private TextBlock Code(string text)
        {
            var code = K.Text(Halves(text), 12.5, "MutedTextBrush");
            code.FlowDirection = FlowDirection.LeftToRight;
            return code;
        }

        // A SHA-256 is too long for one line, and two halves are easier to compare than a line and a rest.
        private static string Halves(string text) => text.Length == 64 ? text[..32] + "\n" + text[32..] : text;

        private Tap Link(string address, string? words = null)
        {
            var link = K.TextButton(words ?? address, () => App.Browse(address));
            link.HorizontalAlignment = HorizontalAlignment.Left;
            link.Padding = default;
            link.MinHeight = 40;
            return link;
        }

        private async Task Sum(string file, TextBlock into)
        {
            try
            {
                into.Text = await Task.Run(() =>
                {
                    using var bytes = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                    return Halves(Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes)));
                });
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { App.Host.Log(ex); into.Text = ex.Message; }
        }
    }
}
